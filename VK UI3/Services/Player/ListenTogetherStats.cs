using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using MusicX.Core.Models;
using MusicX.Core.Services;
using MusicX.Shared.ListenTogether;
using MusicX.Shared.Player;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using VK_UI3.Helpers;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using VkNet.Abstractions;
using Windows.Media.Playback;

namespace VK_UI3.Services.Player
{
    /// <summary>
    /// Координирует синхронизацию воспроизведения:
    /// - Отправляет состояние владельца сессии слушателям (смена трека, пауза, воспроизведение, таймлайн).
    /// - Принимает команды от владельца сессии и воспроизводит их у слушателя.
    /// - Громкость у слушателя НЕ синхронизируется (каждый настраивает звук сам).
    /// </summary>
    public class ListenTogetherStats
    {
        private readonly ListenTogetherService _listenTogetherService;
        private readonly IVkApi _vkApi;
        private bool _isSubscribed = false;

        public ListenTogetherStats(ListenTogetherService listenTogetherService, IVkApi vkApi)
        {
            _listenTogetherService = listenTogetherService;
            _vkApi = vkApi;
        }

        public void Subscribe()
        {
            if (_isSubscribed) return;
            _isSubscribed = true;

            // Локальные события плеера (когда мы Хост)
            MediaPlayerService.AudioPlayedChangeEvent += OnLocalTrackChanged;
            MediaPlayerService.PositionChanged += OnLocalPositionChanged;
            MediaPlayerService.MediaPlayer.PlaybackSession.PlaybackStateChanged += OnLocalPlaybackStateChanged;
            _listenTogetherService.ListenerConnected += OnHostListenerConnected;

            // Входящие события от сервера (когда мы Слушатель)
            _listenTogetherService.ConnectedToSession += OnIncomingConnectedToSession;
            _listenTogetherService.TrackChanged += OnIncomingTrackChanged;
            _listenTogetherService.PlayStateChanged += OnIncomingPlayStateChanged;
            _listenTogetherService.SessionStoped += OnSessionEnded;
            _listenTogetherService.SessionOwnerStoped += OnSessionEnded;
            _listenTogetherService.LeaveSession += OnSessionEnded;
        }

        public void Unsubscribe()
        {
            if (!_isSubscribed) return;
            _isSubscribed = false;

            MediaPlayerService.AudioPlayedChangeEvent -= OnLocalTrackChanged;
            MediaPlayerService.PositionChanged -= OnLocalPositionChanged;
            MediaPlayerService.MediaPlayer.PlaybackSession.PlaybackStateChanged -= OnLocalPlaybackStateChanged;
            _listenTogetherService.ListenerConnected -= OnHostListenerConnected;

            _listenTogetherService.ConnectedToSession -= OnIncomingConnectedToSession;
            _listenTogetherService.TrackChanged -= OnIncomingTrackChanged;
            _listenTogetherService.PlayStateChanged -= OnIncomingPlayStateChanged;
            _listenTogetherService.SessionStoped -= OnSessionEnded;
            _listenTogetherService.SessionOwnerStoped -= OnSessionEnded;
            _listenTogetherService.LeaveSession -= OnSessionEnded;
        }

        #region Хост (Отправка состояния)

        private async void OnLocalTrackChanged(object sender, EventArgs e)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Owner) return;

            var playingTrack = MediaPlayerService.PlayingTrack;
            if (playingTrack?.audio == null) return;

            var playlistTrack = ConvertToPlaylistTrack(playingTrack);
            if (playlistTrack != null)
            {
                try
                {
                    await _listenTogetherService.ChangeTrackAsync(playlistTrack);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ListenTogether] Error sending track change: {ex.Message}");
                }
            }
        }

        private int _positionCounter = 0;

        private async void OnLocalPositionChanged(object sender, TimeSpan position)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Owner) return;

            // Отправляем позицию каждый 3-й раз для разгрузки сети
            _positionCounter++;
            if (_positionCounter < 3) return;
            _positionCounter = 0;

            var isPaused = MediaPlayerService.MediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Paused;
            try
            {
                await _listenTogetherService.ChangePlayStateAsync(position, isPaused);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ListenTogether] Error sending position: {ex.Message}");
            }
        }

        private async void OnLocalPlaybackStateChanged(MediaPlaybackSession sender, object args)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Owner) return;

            var isPaused = sender.PlaybackState == MediaPlaybackState.Paused;
            var position = MediaPlayerService.MediaPlayer.Position;
            try
            {
                // Мгновенно отправляем изменение паузы/воспроизведения без ожидания таймера
                await _listenTogetherService.ChangePlayStateAsync(position, isPaused);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ListenTogether] Error sending play state: {ex.Message}");
            }
        }

        private PlaylistTrack ConvertToPlaylistTrack(ExtendedAudio extendedAudio)
        {
            if (extendedAudio?.audio == null) return null;

            var audio = extendedAudio.audio;
            var mainArtists = new List<TrackArtist>();

            if (!string.IsNullOrEmpty(audio.Artist))
            {
                mainArtists.Add(new TrackArtist(audio.Artist, null));
            }

            var trackData = new VkTrackData(
                audio.Url?.ToString() ?? "",
                false,
                false,
                null,
                TimeSpan.FromSeconds(audio.Duration),
                new IdInfo(audio.Id, audio.OwnerId, audio.AccessKey ?? ""),
                "",
                null,
                null
            );

            return new PlaylistTrack(
                audio.Title ?? "Unknown",
                audio.Artist ?? "Unknown",
                null,
                mainArtists,
                null,
                trackData
            );
        }

        private async Task OnHostListenerConnected(User user)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Owner) return;

            try
            {
                var isPaused = MediaPlayerService.MediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Paused;
                var position = MediaPlayerService.MediaPlayer.Position;
                await _listenTogetherService.ChangePlayStateAsync(position, isPaused);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ListenTogether] Error sending play state to new listener: {ex.Message}");
            }
        }

        #endregion

        #region Слушатель (Приём и воспроизведение)

        private async Task OnIncomingConnectedToSession(PlaylistTrack track, PlayState? state)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Listener) return;
            var isPaused = state?.Pause ?? false;
            var position = state?.Position;
            await PlayJointTrackAsync(track, position, isPaused);
        }

        private async Task OnIncomingTrackChanged(PlaylistTrack track)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Listener) return;
            await PlayJointTrackAsync(track, TimeSpan.Zero, false);
        }

        private Task OnIncomingPlayStateChanged(TimeSpan position, bool isPaused)
        {
            if (_listenTogetherService.PlayerMode != PlayerMode.Listener) return Task.CompletedTask;

            var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
            void applyState()
            {
                try
                {
                    var mp = MediaPlayerService.MediaPlayer;
                    if (isPaused)
                    {
                        if (mp.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
                        {
                            mp.Pause();
                        }
                    }
                    else
                    {
                        if (mp.PlaybackSession.PlaybackState != MediaPlaybackState.Playing)
                        {
                            mp.Play();
                        }
                    }

                    // Синхронизируем позицию только при заметном расхождении (> 1.5 сек), чтобы не дергать звук
                    var diff = Math.Abs((mp.Position - position).TotalSeconds);
                    if (diff > 1.5)
                    {
                        mp.Position = position;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ListenTogether] Error applying play state: {ex.Message}");
                }
            }

            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(applyState);
            }
            else
            {
                applyState();
            }

            return Task.CompletedTask;
        }

        private Task OnSessionEnded()
        {
            var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
            void stop()
            {
                try
                {
                    _listenTogetherService.PlayerMode = PlayerMode.None;
                    MediaPlayerService.StopPlayback();
                }
                catch { }
            }

            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(stop);
            }
            else
            {
                stop();
            }

            return Task.CompletedTask;
        }

        private async Task PlayJointTrackAsync(PlaylistTrack playlistTrack, TimeSpan? position, bool startPaused)
        {
            if (playlistTrack == null) return;

            try
            {
                var audio = new VkNet.Model.Attachments.Audio
                {
                    Title = playlistTrack.Title ?? "Unknown",
                    Artist = playlistTrack.Subtitle ?? playlistTrack.MainArtists?.FirstOrDefault()?.Name ?? "Unknown",
                    Duration = (int)(playlistTrack.Data?.Duration.TotalSeconds ?? 0)
                };

                if (playlistTrack.Data is VkTrackData vkData)
                {
                    if (!string.IsNullOrEmpty(vkData.Url))
                    {
                        try { audio.Url = new Uri(vkData.Url); } catch { }
                    }
                    if (vkData.Info != null)
                    {
                        audio.Id = vkData.Info.Id;
                        audio.OwnerId = vkData.Info.OwnerId;
                        audio.AccessKey = vkData.Info.AccessKey;
                    }
                }
                else if (!string.IsNullOrEmpty(playlistTrack.Data?.Url))
                {
                    try { audio.Url = new Uri(playlistTrack.Data.Url); } catch { }
                }

                // Если URL трека пустой или протух, запрашиваем свежий через API VK
                if ((audio.Url == null || string.IsNullOrWhiteSpace(audio.Url.ToString())) && audio.Id != 0)
                {
                    try
                    {
                        var trackIdStr = string.IsNullOrEmpty(audio.AccessKey)
                            ? $"{audio.OwnerId}_{audio.Id}"
                            : $"{audio.OwnerId}_{audio.Id}_{audio.AccessKey}";

                        var fetched = await _vkApi.Audio.GetByIdAsync(new[] { trackIdStr });
                        var first = fetched.FirstOrDefault();
                        if (first != null)
                        {
                            audio = first;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ListenTogether] Failed to fetch track by id: {ex.Message}");
                    }
                }

                var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
                var simpleAudio = new SimpleAudio(dispatcher);
                var extendedAudio = new ExtendedAudio(audio, simpleAudio);
                simpleAudio.listAudio.Add(extendedAudio);
                simpleAudio.currentTrack = 0;

                await MediaPlayerService.PlayJointTrack(extendedAudio, position, startPaused);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ListenTogether] Error playing joint track: {ex.Message}");
            }
        }

        #endregion
    }
}
