using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using MusicX.Services.Player;
using MusicX.Services.Player.Sources;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.DownloadTrack;
using VK_UI3.Helpers;
using VK_UI3.Models;
using VK_UI3.Services.Player;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace VK_UI3.Services
{
    public class MediaPlayerService
    {
        #region Constants and Static Fields

        public const int MEDIA_KEY_DEBOUNCE_MS = 250;
        public static readonly IEnumerable<ITrackMediaSource> _mediaSources = App._host.Services.GetRequiredService<IEnumerable<ITrackMediaSource>>();
        public static MediaPlayer _mediaPlayer = new MediaPlayer();
        public static IVKGetAudio _iVKGetAudio = null;
        public static AudioEqualizer _equalizer = null;
        public static ExtendedAudio _trackDataThis;
        public static ExtendedAudio _playingTrack = null;
        public static ExtendedAudio _nextTrack = null;
        public static CancellationTokenSource? _tokenSource;
        public static CancellationTokenSource? _nextTrackTokenSource;

        // ===== Кроссфейд =====
        private static CancellationTokenSource? _crossfadeCts = null;
        private static double _fadeMultiplier = 1.0;
        private static bool _isCrossfading = false;

        private static bool _isInitialized = false;
        private static Window _mainWindow;

        #endregion

        #region Events

        public static event EventHandler oniVKUpdate;
        public static event EventHandler onClickonTrack;
        public static event EventHandler AudioPlayedChangeEvent;
        public static event EventHandler<VolumeChangedEventArgs> VolumeChanged;
        public static event EventHandler<TimeSpan> PositionChanged;
        public static event EventHandler ManualQueueChanged;

        // ===== Ручная очередь («Играть следующим» / «Добавить в очередь») =====
        private static readonly object _manualQueueLock = new();
        private static readonly List<ExtendedAudio> _manualQueue = new();

        public static void EnqueuePlayNext(ExtendedAudio track)
        {
            if (track == null) return;
            lock (_manualQueueLock)
            {
                _manualQueue.Insert(0, track);
            }
            ManualQueueChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void EnqueueAddToQueue(ExtendedAudio track)
        {
            if (track == null) return;
            lock (_manualQueueLock)
            {
                _manualQueue.Add(track);
            }
            ManualQueueChanged?.Invoke(null, EventArgs.Empty);
        }

        public static List<ExtendedAudio> GetManualQueueSnapshot()
        {
            lock (_manualQueueLock)
            {
                return new List<ExtendedAudio>(_manualQueue);
            }
        }

        public static ExtendedAudio? PeekManualQueue()
        {
            lock (_manualQueueLock)
            {
                return _manualQueue.Count > 0 ? _manualQueue[0] : null;
            }
        }

        public static void RemoveFromManualQueue(int index)
        {
            bool changed = false;
            lock (_manualQueueLock)
            {
                if (index >= 0 && index < _manualQueue.Count)
                {
                    _manualQueue.RemoveAt(index);
                    changed = true;
                }
            }
            if (changed) ManualQueueChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void MoveManualQueueItem(int fromIndex, int toIndex)
        {
            bool changed = false;
            lock (_manualQueueLock)
            {
                if (fromIndex >= 0 && fromIndex < _manualQueue.Count &&
                    toIndex >= 0 && toIndex < _manualQueue.Count &&
                    fromIndex != toIndex)
                {
                    var item = _manualQueue[fromIndex];
                    _manualQueue.RemoveAt(fromIndex);
                    _manualQueue.Insert(toIndex, item);
                    changed = true;
                }
            }
            if (changed) ManualQueueChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void ClearManualQueue()
        {
            bool changed = false;
            lock (_manualQueueLock)
            {
                if (_manualQueue.Count > 0)
                {
                    _manualQueue.Clear();
                    changed = true;
                }
            }
            if (changed) ManualQueueChanged?.Invoke(null, EventArgs.Empty);
        }

        public static async Task PlayManualQueueItemAsync(int index)
        {
            ExtendedAudio? item = null;
            lock (_manualQueueLock)
            {
                if (index >= 0 && index < _manualQueue.Count)
                {
                    item = _manualQueue[index];
                    _manualQueue.RemoveAt(index);
                }
            }
            ManualQueueChanged?.Invoke(null, EventArgs.Empty);
            if (item == null) return;

            bool loaded = await LoadAndPlayTrack(item, null, autoPlay: true);
            if (loaded)
            {
                Interlocked.Exchange(ref _consecutiveMediaFailedCount, 0);
                SendPlaybackStatistics(item);
                SendVKStartEvent(item);
                SetVKStatus(item);
            }
        }

        public static string GetSavedAudioOutputDeviceId()
        {
            return SettingsTable.GetSetting("audioOutputDeviceId")?.settingValue ?? "";
        }

        public static async Task SetAudioOutputDeviceAsync(string? deviceId)
        {
            try
            {
                if (_mediaPlayer != null)
                {
                    if (string.IsNullOrWhiteSpace(deviceId))
                    {
                        _mediaPlayer.AudioDevice = null;
                    }
                    else
                    {
                        var dev = await Windows.Devices.Enumeration.DeviceInformation.CreateFromIdAsync(deviceId);
                        if (dev != null)
                        {
                            _mediaPlayer.AudioDevice = dev;
                        }
                    }
                }
                SettingsTable.SetSetting("audioOutputDeviceId", deviceId ?? "");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AudioDevice] Failed to switch device: {ex.Message}");
                try
                {
                    if (_mediaPlayer != null) _mediaPlayer.AudioDevice = null;
                }
                catch { }
            }
        }

        #endregion

        #region Properties

        public static Windows.Media.Playback.MediaPlayer MediaPlayer
        {
            get { return _mediaPlayer; }
            set { _mediaPlayer = value; }
        }

        public static IVKGetAudio iVKGetAudio
        {
            get { return _iVKGetAudio; }
            set
            {
                if (_iVKGetAudio == value) return;
                _iVKGetAudio = value;
                NotifyoniVKUpdate();
            }
        }

        public static AudioEqualizer Equalizer
        {
            get { return _equalizer; }
            set
            {
                _equalizer = value;
            }
        }

        public static async Task ReloadCurrentTrackWithEqualizer()
        {
            try
            {
                if (_mediaPlayer?.PlaybackSession != null && _mediaPlayer.Source != null && PlayingTrack != null)
                {
                    var pos = _mediaPlayer.PlaybackSession.Position;
                    await PlayTrack(position: pos);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Equalizer] Reload error: {ex}");
            }
        }

        public static ExtendedAudio PlayingTrack
        {
            get { return _playingTrack; }
            set { _playingTrack = value; }
        }

        private static double _volume = 1.0;
        public static double Volume
        {
            get => _volume;
            set
            {
                var clamped = Math.Clamp(value, 0.0, 1.0);
                if (Math.Abs(_volume - clamped) > 0.0001)
                {
                    _volume = clamped;
                    ApplyEffectiveVolume();
                    VolumeChanged?.Invoke(null, new VolumeChangedEventArgs(_volume, _isMuted));
                }
            }
        }

        public static void ApplyEffectiveVolume()
        {
            if (_mediaPlayer != null)
            {
                _mediaPlayer.Volume = Math.Clamp(_volume * _fadeMultiplier, 0.0, 1.0);
            }
        }

        public static double FadeMultiplier
        {
            get => _fadeMultiplier;
            set
            {
                _fadeMultiplier = Math.Clamp(value, 0.0, 1.0);
                ApplyEffectiveVolume();
            }
        }

        public static void ResetFadeMultiplier()
        {
            _fadeMultiplier = 1.0;
            _isCrossfading = false;
            ApplyEffectiveVolume();
        }

        private static bool _isMuted = false;
        public static bool IsMuted
        {
            get => _isMuted;
            set
            {
                if (_isMuted != value)
                {
                    _isMuted = value;
                    _mediaPlayer.IsMuted = _isMuted;
                    VolumeChanged?.Invoke(null, new VolumeChangedEventArgs(_volume, _isMuted));
                }
            }
        }

        #endregion

        #region Initialization and Cleanup

        public static void Initialize(Window window)
        {
            if (_isInitialized) return;
            _mainWindow = window;

            // Настраиваем медиаплеер
            InitializeMediaPlayer();

            // Настраиваем SystemMediaTransportControls
            SetupSystemMediaTransportControls();

            _isInitialized = true;
        }

        private static void InitializeMediaPlayer()
        {
            try
            {
                // Настраиваем медиаплеер как в старом коде
                _mediaPlayer.AudioCategory = MediaPlayerAudioCategory.Media;

                // ВКЛЮЧАЕМ CommandManager — это КРИТИЧЕСКИ важно для глобальной обработки
                // медиа-клавиш через SystemMediaTransportControls, даже когда окно свёрнуто.
                // Когда CommandManager включён, Windows сама маршрутизирует медиа-клавиши
                // в приложение через SMTC, независимо от состояния окна.
                _mediaPlayer.CommandManager.IsEnabled = true;

                // Настраиваем правила включения для всех медиа-команд
                _mediaPlayer.CommandManager.NextBehavior.EnablingRule = MediaCommandEnablingRule.Always;
                _mediaPlayer.CommandManager.PreviousBehavior.EnablingRule = MediaCommandEnablingRule.Always;
                _mediaPlayer.CommandManager.PlayBehavior.EnablingRule = MediaCommandEnablingRule.Always;
                _mediaPlayer.CommandManager.PauseBehavior.EnablingRule = MediaCommandEnablingRule.Always;

                // Подписываемся на события CommandManager
                _mediaPlayer.CommandManager.NextReceived += CommandManager_NextReceived;
                _mediaPlayer.CommandManager.PreviousReceived += CommandManager_PreviousReceived;
                _mediaPlayer.CommandManager.PauseReceived += CommandManager_PauseReceived;
                _mediaPlayer.CommandManager.PlayReceived += CommandManager_PlayReceived;

                // Подписываемся на другие события медиаплеера
                _mediaPlayer.VolumeChanged += OnMediaPlayerVolumeChanged;
                _mediaPlayer.IsMutedChanged += OnMediaPlayerMuteChanged;
                _mediaPlayer.MediaOpened += MediaPlayer_MediaOpened;
                _mediaPlayer.MediaEnded += MediaPlayer_MediaEnded;
                _mediaPlayer.MediaFailed += MediaPlayer_MediaFailed;
                _mediaPlayer.CurrentStateChanged += MediaPlayer_CurrentStateChanged;
                _mediaPlayer.SourceChanged += MediaPlayer_SourceChanged;

                try
                {
                    _equalizer = VK_UI3.Views.ModalsPages.EqualizerControl.LoadSavedEqualizer();
                }
                catch { }

                try
                {
                    var savedDeviceId = GetSavedAudioOutputDeviceId();
                    if (!string.IsNullOrWhiteSpace(savedDeviceId))
                    {
                        _ = SetAudioOutputDeviceAsync(savedDeviceId);
                    }
                }
                catch { }

                // Подписываемся на события сессии
                _mediaPlayer.PlaybackSession.PositionChanged += PlaybackSession_PositionChanged;
                _mediaPlayer.PlaybackSession.PlaybackStateChanged += PlaybackSession_PlaybackStateChanged;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error initializing media player: {ex.Message}");
            }
        }

        private static void SetupSystemMediaTransportControls()
        {
            try
            {
                var systemControls = _mediaPlayer.SystemMediaTransportControls;

                // Включить кнопки
                systemControls.IsPlayEnabled = true;
                systemControls.IsPauseEnabled = true;
                systemControls.IsNextEnabled = true;
                systemControls.IsPreviousEnabled = true;
                systemControls.IsStopEnabled = true;

                // Подписаться на события
                systemControls.ButtonPressed += SystemControls_ButtonPressed;

                // Настроить отображение
                systemControls.DisplayUpdater.Type = MediaPlaybackType.Music;
                systemControls.DisplayUpdater.AppMediaId = "Velox";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error setting up system media controls: {ex.Message}");
            }
        }

        private static void SystemControls_ButtonPressed(SystemMediaTransportControls sender,
            SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            MainWindow.mainWindow.DispatcherQueue.TryEnqueue(() =>
            {
                switch (args.Button)
                {
                    case SystemMediaTransportControlsButton.Play:
                        _mediaPlayer.Play();
                        break;
                    case SystemMediaTransportControlsButton.Pause:
                        _mediaPlayer.Pause();
                        break;
                    case SystemMediaTransportControlsButton.Next:
                        PlayNextTrack();
                        break;
                    case SystemMediaTransportControlsButton.Previous:
                        HandlePreviousTrack();
                        break;
                    case SystemMediaTransportControlsButton.Stop:
                        _mediaPlayer.Pause();
                        _mediaPlayer.Position = TimeSpan.Zero;
                        break;
                }
            });
        }

        #endregion

        #region Media Player Event Handlers

        private static void MediaPlayer_MediaOpened(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            Interlocked.Exchange(ref _consecutiveMediaFailedCount, 0);

            // Update track duration when a new track is loaded
            if (PlayingTrack?.audio?.Duration > 0)
            {
                // The AudioPlayer will update its TrackDurationMs property when AudioPlayedChangeEvent is raised
                NotifyAudioPlayedChange(PlayingTrack);
            }
        }

        private static void MediaPlayer_MediaFailed(Windows.Media.Playback.MediaPlayer sender, MediaPlayerFailedEventArgs args)
        {
            System.Diagnostics.Debug.WriteLine($"[MediaFailed] Error={args?.Error}, Extended={args?.ExtendedErrorCode?.Message}, Message={args?.ErrorMessage}");

            lock (_ctsLock)
            {
                if (_tokenSource?.IsCancellationRequested == true)
                    return;
            }

            if (iVKGetAudio == null)
                return;

            int fails = Interlocked.Increment(ref _consecutiveMediaFailedCount);
            if (fails > 10)
            {
                System.Diagnostics.Debug.WriteLine($"[MediaFailed] Stopped after {fails} consecutive playback failures");
                return;
            }

            if (PlayingTrack?.NumberInList is long failedIdx)
            {
                iVKGetAudio.InvalidateDirectTrackCache(failedIdx);
            }

            var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
            if (dispatcher != null)
            {
                dispatcher.TryEnqueue(async () =>
                {
                    try
                    {
                        iVKGetAudio?.setNextTrackForPlay();
                        await PlayTrack(skipDirection: 1);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[MediaFailed] Skip error: {ex.Message}");
                    }
                });
            }
            else
            {
                iVKGetAudio?.setNextTrackForPlay();
                _ = PlayTrack(skipDirection: 1);
            }
        }

        private static void MediaPlayer_MediaEnded(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            if (SleepTimerService.IsActive && SleepTimerService.StopAtEndOfTrack)
            {
                SleepTimerService.TriggerEndOfTrack();
                return;
            }

            // Проверяем режим повтора
            var repeatMode = SettingsTable.GetSetting("playNext")?.settingValue ?? "RepeatAll";

            // Если режим "Повторять один", то перезапускаем текущий трек
            if (repeatMode == "RepeatOne")
            {
                // Перезапускаем текущий трек
                if (PlayingTrack != null)
                {
                    var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
                    if (dispatcher != null)
                    {
                        dispatcher.TryEnqueue(async () =>
                        {
                            try
                            {
                                await PlayTrack();
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Error repeating track: {ex.Message}");
                            }
                        });
                    }
                    else
                    {
                        _ = PlayTrack();
                    }
                }
            }
            else
            {
                // Автопереход к следующему треку
                PlayNextTrack();
            }
        }

        private static void MediaPlayer_CurrentStateChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            // Обновить UI состояния воспроизведения
        }

        private static void MediaPlayer_SourceChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            // Обновить отображение текущего трека
            if (PlayingTrack != null)
            {
                NotifyAudioPlayedChange(PlayingTrack);
            }
        }

        private static void PlaybackSession_PositionChanged(MediaPlaybackSession sender, object args)
        {
            // Обновить позицию воспроизведения
            PositionChanged?.Invoke(null, sender.Position);
        }

        private static void PlaybackSession_PlaybackStateChanged(MediaPlaybackSession sender, object args)
        {
            if (sender.PlaybackState != MediaPlaybackState.Playing)
            {
                ListeningStatsService.FlushPendingStats();
            }
        }

        #endregion

        #region Command Manager Event Handlers

        private static void CommandManager_NextReceived(MediaPlaybackCommandManager sender,
            MediaPlaybackCommandManagerNextReceivedEventArgs args)
        {
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
            {
                PlayNextTrack();
            });
        }

        private static void CommandManager_PreviousReceived(MediaPlaybackCommandManager sender,
            MediaPlaybackCommandManagerPreviousReceivedEventArgs args)
        {
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
            {
                HandlePreviousTrack();
            });
        }

        private static void CommandManager_PauseReceived(MediaPlaybackCommandManager sender,
            MediaPlaybackCommandManagerPauseReceivedEventArgs args)
        {
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
            {
                _mediaPlayer.Pause();
            });
        }

        private static void CommandManager_PlayReceived(MediaPlaybackCommandManager sender,
            MediaPlaybackCommandManagerPlayReceivedEventArgs args)
        {
            Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().TryEnqueue(() =>
            {
                _mediaPlayer.Play();
            });
        }

        #endregion

        #region Cleanup

        public static void Cleanup()
        {
            System.Diagnostics.Debug.WriteLine("[MemoryLeakDebug] Cleanup started");
            if (!_isInitialized) return;

            if (_mediaPlayer != null)
            {
                // Отписываемся от CommandManager
                _mediaPlayer.CommandManager.NextReceived -= CommandManager_NextReceived;
                _mediaPlayer.CommandManager.PreviousReceived -= CommandManager_PreviousReceived;
                _mediaPlayer.CommandManager.PauseReceived -= CommandManager_PauseReceived;
                _mediaPlayer.CommandManager.PlayReceived -= CommandManager_PlayReceived;

                // Отписываемся от SystemMediaTransportControls
                var systemControls = _mediaPlayer.SystemMediaTransportControls;
                if (systemControls != null)
                {
                    systemControls.ButtonPressed -= SystemControls_ButtonPressed;
                }

                // Отписываемся от других событий
                _mediaPlayer.VolumeChanged -= OnMediaPlayerVolumeChanged;
                _mediaPlayer.IsMutedChanged -= OnMediaPlayerMuteChanged;
                _mediaPlayer.MediaOpened -= MediaPlayer_MediaOpened;
                _mediaPlayer.MediaEnded -= MediaPlayer_MediaEnded;
                _mediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;
                _mediaPlayer.SourceChanged -= MediaPlayer_SourceChanged;

                _mediaPlayer.PlaybackSession.PositionChanged -= PlaybackSession_PositionChanged;
                _mediaPlayer.PlaybackSession.PlaybackStateChanged -= PlaybackSession_PlaybackStateChanged;

                // Освобождаем ресурсы медиаплеера
                _mediaPlayer.Dispose();
                System.Diagnostics.Debug.WriteLine("[MemoryLeakDebug] MediaPlayer disposed");
            }

            _isInitialized = false;
            System.Diagnostics.Debug.WriteLine("[MemoryLeakDebug] Cleanup completed");
        }

        private static void OnMediaPlayerVolumeChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            if (_isCrossfading || Math.Abs(_fadeMultiplier - 1.0) > 0.01)
                return;

            if (Math.Abs(_volume - sender.Volume) > 0.001)
            {
                _volume = sender.Volume;
                _isMuted = sender.IsMuted;
                VolumeChanged?.Invoke(null, new VolumeChangedEventArgs(_volume, _isMuted));
            }
        }

        private static void OnMediaPlayerMuteChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            _isMuted = sender.IsMuted;
            VolumeChanged?.Invoke(null, new VolumeChangedEventArgs(_volume, _isMuted));
        }

        #endregion

        #region Media Key Handling

        private static async void HandleMediaKey(MediaKey key)
        {
            try
            {
                switch (key)
                {
                    case MediaKey.PlayPause:
                        await TogglePlayPause();
                        break;
                    case MediaKey.Next:
                        PlayNextTrack();
                        break;
                    case MediaKey.Previous:
                        HandlePreviousTrack();
                        break;
                    case MediaKey.Stop:
                        StopPlayback();
                        break;
                }
            }
            finally
            {
                await Task.Delay(MEDIA_KEY_DEBOUNCE_MS);
            }
        }

        public static async Task TogglePlayPause()
        {
            if (_mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
            {
                _mediaPlayer.Pause();
            }
            else
            {
                // Если трек не загружен, пытаемся загрузить текущий
                if (_mediaPlayer.Source == null && iVKGetAudio?.currentTrack != null)
                {
                    _ = PlayTrack();
                }
                else
                {
                    _mediaPlayer.Play();
                }
            }
        }

        public static void StopPlayback()
        {
            _mediaPlayer.Pause();
            _mediaPlayer.PlaybackSession.Position = TimeSpan.Zero;
        }

        #endregion

        #region Public Methods

        public static void NotifyoniVKUpdate()
        {
            oniVKUpdate?.Invoke(null, EventArgs.Empty);
        }

        public static void NotifyonClickonTrack()
        {
            if (onClickonTrack != null && PlayingTrack != null)
            {
                onClickonTrack.Invoke(PlayingTrack, EventArgs.Empty);
            }
        }

        public static void NotifyAudioPlayedChange(ExtendedAudio trackdata)
        {
            var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() =>
                {
                    AudioPlayedChangeEvent?.Invoke(trackdata, EventArgs.Empty);
                });
            }
            else
            {
                AudioPlayedChangeEvent?.Invoke(trackdata, EventArgs.Empty);
            }
        }

        private static readonly object _trackSwitchLock = new object();
        private static DateTime _lastTrackSwitchTime = DateTime.MinValue;

        public static void PlayNextTrack()
        {
            // Более надежный debounce с блокировкой
            if (!Monitor.TryEnter(_trackSwitchLock))
            {
                System.Diagnostics.Debug.WriteLine("[TrackSwitch] PlayNextTrack blocked by lock");
                return;
            }

            try
            {
                var now = DateTime.Now;
                if ((now - _lastTrackSwitchTime).TotalMilliseconds < MEDIA_KEY_DEBOUNCE_MS)
                {
                    System.Diagnostics.Debug.WriteLine("[TrackSwitch] PlayNextTrack debounced");
                    return;
                }

                _lastTrackSwitchTime = now;

                MainWindow.mainWindow.DispatcherQueue.TryEnqueue(async () =>
                {
                    try
                    {
                        if (await TryPlayNextFromSharedQueueAsync())
                            return;

                        if (await TryPlayNextFromManualQueueAsync())
                            return;

                        iVKGetAudio?.setNextTrackForPlay();
                        await PlayTrack();
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Error in PlayNextTrack: {ex.Message}");
                    }
                });
            }
            finally
            {
                Monitor.Exit(_trackSwitchLock);
            }
        }


        private static async Task<bool> TryPlayNextFromManualQueueAsync()
        {
            ExtendedAudio? next = null;
            lock (_manualQueueLock)
            {
                if (_manualQueue.Count == 0)
                    return false;
                next = _manualQueue[0];
                _manualQueue.RemoveAt(0);
            }

            ManualQueueChanged?.Invoke(null, EventArgs.Empty);
            if (next == null || ShouldSkipTrack(next))
                return false;

            bool loaded = await LoadAndPlayTrack(next, null, autoPlay: true);
            if (loaded)
            {
                Interlocked.Exchange(ref _consecutiveMediaFailedCount, 0);
                SendPlaybackStatistics(next);
                SendVKStartEvent(next);
                SetVKStatus(next);
            }
            return loaded;
        }

        private static async Task<bool> TryPlayNextFromSharedQueueAsync()
        {
            try
            {
                var lt = App._host.Services.GetRequiredService<MusicX.Core.Services.ListenTogetherService>();
                if (lt == null || lt.PlayerMode != MusicX.Core.Models.PlayerMode.Owner || lt.SharedQueue == null || lt.SharedQueue.Count == 0)
                    return false;

                var queued = await lt.PopQueueTrackAsync();
                if (queued?.Data is not MusicX.Shared.Player.VkTrackData vkData)
                    return false;

                VkNet.Model.Attachments.Audio audio = null;
                try
                {
                    string idStr = string.IsNullOrEmpty(vkData.Info.AccessKey)
                        ? $"{vkData.Info.OwnerId}_{vkData.Info.Id}"
                        : $"{vkData.Info.OwnerId}_{vkData.Info.Id}_{vkData.Info.AccessKey}";
                    var fetched = await VK.api.Audio.GetByIdAsync(new[] { idStr });
                    audio = fetched?.FirstOrDefault();
                }
                catch { }

                audio ??= new VkNet.Model.Attachments.Audio
                {
                    Id = vkData.Info.Id,
                    OwnerId = vkData.Info.OwnerId,
                    AccessKey = vkData.Info.AccessKey,
                    Title = queued.Title,
                    Artist = queued.MainArtists?.FirstOrDefault()?.Name ?? "",
                    Duration = (int)vkData.Duration.TotalSeconds,
                    Url = string.IsNullOrEmpty(vkData.Url) ? null : new Uri(vkData.Url)
                };

                var ext = new ExtendedAudio(audio, iVKGetAudio);
                await LoadAndPlayTrack(ext, null);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void PlayPreviousTrack()
        {
            // Используем ту же блокировку, что и для PlayNextTrack
            if (!Monitor.TryEnter(_trackSwitchLock))
            {
                System.Diagnostics.Debug.WriteLine("[TrackSwitch] PlayPreviousTrack blocked by lock");
                return;
            }

            try
            {
                var now = DateTime.Now;
                if ((now - _lastTrackSwitchTime).TotalMilliseconds < MEDIA_KEY_DEBOUNCE_MS)
                {
                    System.Diagnostics.Debug.WriteLine("[TrackSwitch] PlayPreviousTrack debounced");
                    return;
                }

                _lastTrackSwitchTime = now;

                MainWindow.mainWindow.DispatcherQueue.TryEnqueue(async () =>
                {
                    try
                    {
                        iVKGetAudio?.setPreviusTrackForPlay();
                        await PlayTrack(skipDirection: -1);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Error in PlayPreviousTrack: {ex.Message}");
                    }
                });
            }
            finally
            {
                Monitor.Exit(_trackSwitchLock);
            }
        }


        public static async void PlayList(IVKGetAudio userAudio)
        {
            if (userAudio.listAudio.Count == 0)
            {
                var tcs = new TaskCompletionSource<bool>();
                EventHandler handler = null;
                handler = (sender, args) =>
                {
                    userAudio.onListUpdate -= handler;
                    tcs.SetResult(true);
                };
                userAudio.onListUpdate += handler;

                userAudio.GetTracks();
                await tcs.Task;
            }

            if (userAudio.listAudio.Count == 0) return;

            iVKGetAudio = userAudio;
            _ = PlayTrack();
        }

        #endregion

        #region Private Methods

        private static readonly object _previousTrackLock = new object();
        private static DateTime _lastPreviousTrackTime = DateTime.MinValue;

        /// <summary>
        /// Handles the previous track logic consistently across all input methods
        /// </summary>
        public static void HandlePreviousTrack()
        {
            lock (_previousTrackLock)
            {
                var now = DateTime.Now;

                // Проверяем, прошло ли достаточно времени с последнего вызова
                if ((now - _lastPreviousTrackTime).TotalMilliseconds < MEDIA_KEY_DEBOUNCE_MS)
                {
                    return; // Слишком частый вызов - игнорируем
                }

                _lastPreviousTrackTime = now;

                // Основная логика метода
                if (_mediaPlayer.Position.TotalSeconds >= 3)
                {
                    _mediaPlayer.Position = TimeSpan.Zero;
                    // Перезапускаем текущий трек
                    if (PlayingTrack != null)
                    {
                        var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
                        if (dispatcher != null)
                        {
                            dispatcher.TryEnqueue(async () =>
                            {
                                try
                                {
                                    await PlayTrack();
                                }
                                catch (Exception ex)
                                {
                                    System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Error restarting track: {ex.Message}");
                                }
                            });
                        }
                        else
                        {
                            _ = PlayTrack();
                        }
                    }
                }
                else
                {
                    PlayPreviousTrack();
                }
            }
        }

        private static readonly SemaphoreSlim _playTrackSemaphore = new SemaphoreSlim(1, 1);
        private static readonly object _ctsLock = new object();
        private static int _consecutiveMediaFailedCount = 0;

        private static void CancelCurrentLoad()
        {
            lock (_ctsLock)
            {
                try { _tokenSource?.Cancel(); } catch { }
            }
        }

        private static void AdvanceTrackIndex(int direction)
        {
            if (direction < 0)
                iVKGetAudio?.setPreviusTrackForPlay();
            else
                iVKGetAudio?.setNextTrackForPlay();
        }

        private async static Task PlayTrack(long? v = 0, TimeSpan? position = null, int skipDirection = 1)
        {
            // Немедленно отменяем подвисшую предыдущую загрузку ДО ожидания семафора
            CancelCurrentLoad();

            // Ограничиваем количество одновременных вызовов PlayTrack
            if (!await _playTrackSemaphore.WaitAsync(TimeSpan.FromSeconds(8)))
            {
                System.Diagnostics.Debug.WriteLine("[TrackSwitch] PlayTrack semaphore timeout");
                return;
            }

            try
            {
                if (iVKGetAudio == null && PlayingTrack?.iVKGetAudio != null)
                    iVKGetAudio = PlayingTrack.iVKGetAudio;

                if (iVKGetAudio == null)
                    return;

                CancellationToken loadToken;
                lock (_ctsLock)
                {
                    try { _tokenSource?.Dispose(); } catch { }
                    _tokenSource = new CancellationTokenSource();
                    loadToken = _tokenSource.Token;
                }

                // Отменяем предзагрузку предыдущего следующего трека
                try { _nextTrackTokenSource?.Cancel(); } catch { }
                try { _nextTrackTokenSource?.Dispose(); } catch { }
                _nextTrackTokenSource = null;
                _nextTrack = null;

                // Кроссфейд: плавно убавляем громкость текущего трека перед переключением
                StopCrossfade(restoreFullVolume: false);
                if (IsCrossfadeEnabled())
                {
                    if (_mediaPlayer.Source != null &&
                        _mediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing)
                    {
                        _crossfadeCts = new CancellationTokenSource();
                        await FadeMultiplierAsync(0.0, GetCrossfadeDurationMs() / 2, _crossfadeCts.Token);
                    }
                }

                if (loadToken.IsCancellationRequested)
                    return;

                _mediaPlayer.Position = new TimeSpan(0);
                _mediaPlayer.Source = null;

                await EnsureTrackListLoaded();

                if (loadToken.IsCancellationRequested)
                    return;

                if (iVKGetAudio.listAudio.Count == 0 && (iVKGetAudio.countTracks ?? 0) <= 0)
                    return;

                if (v != null && iVKGetAudio.currentTrack == null)
                    iVKGetAudio.currentTrack = (long)v;

                int totalTracks = (iVKGetAudio.shuffle && iVKGetAudio.shuffleList?.Count > 0)
                    ? iVKGetAudio.shuffleList.Count
                    : (int)(iVKGetAudio.countTracks > 0 ? iVKGetAudio.countTracks.Value : iVKGetAudio.listAudio.Count);
                int maxAttempts = Math.Clamp(totalTracks, 1, 30);

                for (int attempt = 0; attempt < maxAttempts; attempt++)
                {
                    if (loadToken.IsCancellationRequested)
                        return;

                    var trackdata = await _TrackDataThisGet(true);
                    if (loadToken.IsCancellationRequested)
                        return;

                    if (trackdata == null || ShouldSkipTrack(trackdata))
                    {
                        System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Skipping unavailable/blocked track (attempt {attempt + 1}/{maxAttempts}): {trackdata?.audio?.Title ?? "null"}");
                        if (attempt + 1 >= maxAttempts)
                            break;

                        AdvanceTrackIndex(skipDirection);
                        position = null;
                        continue;
                    }

                    bool loaded = await LoadAndPlayTrack(trackdata, position, autoPlay: true, cancellationToken: loadToken);
                    if (loadToken.IsCancellationRequested)
                        return;

                    if (loaded)
                    {
                        Interlocked.Exchange(ref _consecutiveMediaFailedCount, 0);
                        SendPlaybackStatistics(trackdata);
                        SendVKStartEvent(trackdata);
                        SetVKStatus(trackdata);
                        return;
                    }

                    System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Failed to load track (attempt {attempt + 1}/{maxAttempts}), skipping: {trackdata.audio?.Title}");
                    if (trackdata.NumberInList.HasValue)
                    {
                        iVKGetAudio?.InvalidateDirectTrackCache(trackdata.NumberInList.Value);
                    }

                    if (attempt + 1 >= maxAttempts)
                        break;

                    AdvanceTrackIndex(skipDirection);
                    position = null;
                }
            }
            finally
            {
                _playTrackSemaphore.Release();
            }
        }

        /// <summary>
        /// Воспроизводит трек сессии совместного прослушивания (для слушателя)
        /// </summary>
        public static async Task PlayJointTrack(ExtendedAudio trackdata, TimeSpan? position = null, bool startPaused = false)
        {
            if (trackdata?.audio == null) return;

            if (!await _playTrackSemaphore.WaitAsync(TimeSpan.FromMilliseconds(1000)))
                return;

            try
            {
                _tokenSource?.Cancel();
                _tokenSource?.Dispose();
                _tokenSource = new();

                _nextTrackTokenSource?.Cancel();
                _nextTrackTokenSource?.Dispose();
                _nextTrack = null;

                StopCrossfade();

                _mediaPlayer.Position = new TimeSpan(0);
                _mediaPlayer.Source = null;

                if (trackdata.iVKGetAudio != null)
                {
                    _iVKGetAudio = trackdata.iVKGetAudio;
                }

                await LoadAndPlayTrack(trackdata, position, autoPlay: !startPaused);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListenTogether] Error in PlayJointTrack: {ex.Message}");
            }
            finally
            {
                _playTrackSemaphore.Release();
            }
        }
        
        #region Crossfade

        /// <summary>
        /// Проверяет, включён ли кроссфейд в настройках (по умолчанию включён).
        /// </summary>
        private static bool IsCrossfadeEnabled()
        {
            var s = SettingsTable.GetSetting("crossfadeEnabled");
            if (s == null)
                return true;
            return s.settingValue != "0";
        }

        /// <summary>
        /// Возвращает сохраненную скорость воспроизведения (по умолчанию 1.0x).
        /// </summary>
        public static double GetCurrentPlaybackRate()
        {
            var s = SettingsTable.GetSetting("Audio_PlaybackRate", "1.0");
            if (s != null && double.TryParse(s.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double rate))
            {
                return Math.Clamp(rate, 0.5, 2.0);
            }
            return 1.0;
        }

        /// <summary>
        /// Применяет скорость воспроизведения на лету и сохраняет настройку.
        /// </summary>
        public static void ApplyPlaybackRate(double rate)
        {
            try
            {
                rate = Math.Clamp(rate, 0.5, 2.0);
                SettingsTable.SetSetting("Audio_PlaybackRate", rate.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                if (_mediaPlayer?.PlaybackSession != null)
                {
                    _mediaPlayer.PlaybackSession.PlaybackRate = rate;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MediaPlayerService] Error applying playback rate: {ex}");
            }
        }

        /// <summary>
        /// Возвращает длительность кроссфейда в миллисекундах (по умолчанию 1200 мс).
        /// </summary>
        private static int GetCrossfadeDurationMs()
        {
            var s = SettingsTable.GetSetting("crossfadeDurationMs");
            if (s == null || !int.TryParse(s.settingValue, out int v))
                return 1200;
            return Math.Clamp(v, 500, 15000);
        }

        private static void StopCrossfade(bool restoreFullVolume = true)
        {
            try { _crossfadeCts?.Cancel(); } catch { }
            _crossfadeCts = null;
            _isCrossfading = false;
            if (restoreFullVolume)
            {
                _fadeMultiplier = 1.0;
                ApplyEffectiveVolume();
            }
        }

        /// <summary>
        /// Плавно меняет коэффициент кроссфейда от текущего к указанному значению.
        /// Громкость пользователя (_volume) при этом изолирована и не перезаписывается!
        /// </summary>
        private static async Task FadeMultiplierAsync(double targetMultiplier, int durationMs, CancellationToken token)
        {
            if (durationMs <= 0)
            {
                _fadeMultiplier = targetMultiplier;
                ApplyEffectiveVolume();
                _isCrossfading = false;
                return;
            }

            _isCrossfading = true;
            double from = _fadeMultiplier;
            if (Math.Abs(from - targetMultiplier) < 0.001)
            {
                _fadeMultiplier = targetMultiplier;
                ApplyEffectiveVolume();
                _isCrossfading = false;
                return;
            }

            const int steps = 25;
            int stepMs = Math.Max(1, durationMs / steps);
            for (int i = 1; i <= steps; i++)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }
                _fadeMultiplier = from + (targetMultiplier - from) * (i / (double)steps);
                ApplyEffectiveVolume();
                try { await Task.Delay(stepMs, token); }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            _fadeMultiplier = targetMultiplier;
            ApplyEffectiveVolume();
            if (Math.Abs(_fadeMultiplier - 1.0) < 0.001)
            {
                _isCrossfading = false;
            }
        }

        #endregion

        private async static void SetVKStatus(ExtendedAudio trackdata)
        {
            var share = SettingsTable.GetSetting("shareFriend");
            if (share.settingValue == "true" && trackdata != null)

                await VK.api.Audio.SetBroadcastAsync(
                   trackdata.audio.OwnerId + "_" + trackdata.audio.Id
                );

        }

        private static async Task EnsureTrackListLoaded()
        {
            VK.EnsureAuthorized();
            if (iVKGetAudio.listAudio.Count == 0)
            {
                var tcs = new TaskCompletionSource<bool>();
                EventHandler handler = null;
                handler = (sender, args) =>
                {
                    iVKGetAudio.onListUpdate -= handler;
                    tcs.SetResult(true);
                };
                iVKGetAudio.onListUpdate += handler;

                iVKGetAudio.GetTracks();
                await tcs.Task;
            }
        }

        private static void SendPlaybackStatistics(ExtendedAudio trackdata)
        {
            ExtendedAudio previousTrack = PlayingTrack;
            int? previousTrackPlayedSeconds = null;

            if (previousTrack != null)
            {
                previousTrackPlayedSeconds = (int)_mediaPlayer.Position.TotalSeconds;
            }

            _ = KrotosVK.sendVKAudioPlayStat(
                trackdata,
                previousTrack,
                previousTrackPlayedSeconds
            );
        }

        private static void SendVKStartEvent(ExtendedAudio trackdata)
        {
            if (iVKGetAudio is PlayListVK playlistVK)
            {
                VK.sendStartEvent((long)trackdata.audio.Id,
                    (long)trackdata.audio.OwnerId,
                    playlistVK.playlist.Id);
            }
            else
            {
                VK.sendStartEvent((long)trackdata.audio.Id,
                    (long)trackdata.audio.OwnerId);
            }
        }

        public static bool IsTrackUnavailable(ExtendedAudio? trackdata)
        {
            var audio = trackdata?.audio;
            if (audio == null) return true;
            if (audio.ContentRestricted.HasValue && audio.ContentRestricted.Value != 0) return true;
            if (audio is MusicX.Core.Models.Audio ma && !ma.IsAvailable) return true;

            try
            {
                if (TrackCacheManager.IsTrackCached(audio.OwnerId, audio.Id))
                    return false;
            }
            catch { }

            string? urlStr = audio.Url?.ToString();
            if (string.IsNullOrWhiteSpace(urlStr)) return true;
            if (urlStr.Contains("audio_api_unavailable", StringComparison.OrdinalIgnoreCase)) return true;
            if (!Uri.TryCreate(urlStr, UriKind.Absolute, out _)) return true;

            return false;
        }

        private static bool ShouldSkipTrack(ExtendedAudio trackdata)
        {
            return IsTrackUnavailable(trackdata) ||
                   new DB.SkipPerformerDB().skipIsSet(trackdata.audio.Artist);
        }

        // Храним ссылку на текущий хендлер MediaOpened для кеширования, чтобы отписывать старый
        private static Windows.Foundation.TypedEventHandler<Windows.Media.Playback.MediaPlayer, object> _currentCacheOnOpenHandler = null;

        private static async Task<bool> LoadAndPlayTrack(ExtendedAudio trackdata, TimeSpan? position, bool autoPlay = true, CancellationToken cancellationToken = default)
        {
            System.Diagnostics.Debug.WriteLine($"[TrackSwitch] LoadAndPlayTrack started for track: {trackdata?.audio?.Title}");
            if (trackdata?.audio == null) return false;

            // Освобождаем предыдущие ресурсы перед загрузкой нового трека
            if (_mediaPlayer.Source is MediaPlaybackItem oldItem)
            {
                oldItem.AudioTracksChanged -= MediaPlaybackItem_AudioTracksChanged;
                oldItem.TimedMetadataTracksChanged -= MediaPlaybackItem_TimedMetadataTracksChanged;
            }

            // Отписываем старый хендлер кеширования, если он был
            if (_currentCacheOnOpenHandler != null)
            {
                _mediaPlayer.MediaOpened -= _currentCacheOnOpenHandler;
                _currentCacheOnOpenHandler = null;
            }

            try
            {
                // Проверяем кеш треков
                bool isCachedTrack = false;
                long ownerId = (long)trackdata.audio.OwnerId;
                long audioId = (long)trackdata.audio.Id;

                string? cachedPath = await TrackCacheManager.GetCachedTrackPathAsync(ownerId, audioId);
                if (cachedPath != null && File.Exists(cachedPath))
                {
                    isCachedTrack = true;
                    System.Diagnostics.Debug.WriteLine($"[TrackCache] Using cached track: {cachedPath}");
                }

                bool ffmpegExists = new CheckFFmpeg().IsExist();
                bool useFfmpeg = true;
                var setting = SettingsTable.GetSetting("useFfmpegForPlayback");
                if (setting != null && setting.settingValue == "0")
                {
                    useFfmpeg = false;
                }

                // Если включён FFmpeg — проигрываем через него (включая кешированные треки), чтобы работал эквалайзер и эффекты
                if (ffmpegExists && useFfmpeg)
                {
                    System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Using FFmpeg path (cached={isCachedTrack})");
                    bool ok = await LoadWithMediaSources(trackdata, cancellationToken);
                    if (!ok || cancellationToken.IsCancellationRequested)
                        return false;
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Using basic media item path");
                    Windows.Media.Core.MediaSource? mediaSource = null;
                    if (isCachedTrack && cachedPath != null)
                    {
                        var fileUri = new Uri("file:///" + cachedPath.Replace('\\', '/'));
                        mediaSource = Windows.Media.Core.MediaSource.CreateFromUri(fileUri);
                    }
                    else if (trackdata.audio.Url != null &&
                             Uri.TryCreate(trackdata.audio.Url.ToString(), UriKind.Absolute, out var trackUri))
                    {
                        mediaSource = Windows.Media.Core.MediaSource.CreateFromUri(trackUri);
                    }

                    if (mediaSource == null)
                        return false;

                    var mediaPlaybackItem = new Windows.Media.Playback.MediaPlaybackItem(mediaSource);
                    mediaPlaybackItem.AudioTracksChanged += MediaPlaybackItem_AudioTracksChanged;
                    mediaPlaybackItem.TimedMetadataTracksChanged += MediaPlaybackItem_TimedMetadataTracksChanged;
                    LoadBasicMediaItem(trackdata, mediaPlaybackItem);
                }

                if (cancellationToken.IsCancellationRequested)
                    return false;

                PlayingTrack = trackdata;

                if (position != null)
                {
                    _mediaPlayer.Position = position.Value;
                }

                iVKGetAudio?.ChangePlayAudio(trackdata);
                NotifyAudioPlayedChange(trackdata);

                // Обновить отображение в SystemMediaTransportControls
                UpdateSystemMediaDisplay(trackdata);

                // Кроссфейд: начинаем новый трек с нулевого коэффициента громкости и плавно его наращиваем
                if (IsCrossfadeEnabled() && autoPlay)
                {
                    _fadeMultiplier = 0.0;
                    ApplyEffectiveVolume();
                }

                if (autoPlay)
                {
                    _mediaPlayer.Play();
                }
                else
                {
                    _mediaPlayer.Pause();
                }

                // Плавно возвращаем громкость к уровню пользователя (кроссфейд)
                if (IsCrossfadeEnabled() && autoPlay)
                {
                    StopCrossfade(restoreFullVolume: false);
                    _crossfadeCts = new CancellationTokenSource();
                    _ = FadeMultiplierAsync(1.0, GetCrossfadeDurationMs() / 2, _crossfadeCts.Token);
                }
                else
                {
                    _fadeMultiplier = 1.0;
                    ApplyEffectiveVolume();
                }

                System.Diagnostics.Debug.WriteLine($"[TrackSwitch] LoadAndPlayTrack completed for track: {trackdata.audio.Title}");

                // Если кеш включён и трек не был в кеше — сохраняем в фоне сразу после начала проигрывания
                if (CacheSettingsManager.IsTrackCacheEnabled() && !isCachedTrack && trackdata.audio.Url != null)
                {
                    var url = trackdata.audio.Url;
                    var capturedOwnerId = ownerId;
                    var capturedAudioId = audioId;

                    System.Diagnostics.Debug.WriteLine($"[TrackCache] Scheduling background cache for track {capturedOwnerId}_{capturedAudioId}");

                    // Подписываемся на MediaOpened — когда трек начал играть, начинаем кеширование в фоне
                    Windows.Foundation.TypedEventHandler<Windows.Media.Playback.MediaPlayer, object> onOpenedHandler = null;
                    onOpenedHandler = async (s, e) =>
                    {
                        _mediaPlayer.MediaOpened -= onOpenedHandler;
                        if (_currentCacheOnOpenHandler == onOpenedHandler)
                            _currentCacheOnOpenHandler = null;

                        System.Diagnostics.Debug.WriteLine($"[TrackCache] Track started playing, saving to cache in background: {capturedOwnerId}_{capturedAudioId}");
                        TrackCacheManager.CacheTrackInBackground(url, capturedOwnerId, capturedAudioId);
                    };
                    _currentCacheOnOpenHandler = onOpenedHandler;
                    _mediaPlayer.MediaOpened += onOpenedHandler;
                }

                // Начинаем предзагрузку следующих 5 треков очереди (метаданные + аудиокэш)
                _ = PreloadNextQueueAsync(5);
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Error in LoadAndPlayTrack: {ex.Message}");
                return false;
            }
        }

        private static void UpdateSystemMediaDisplay(ExtendedAudio trackdata)
        {
            try
            {
                if (trackdata is null)
                    return;

                var systemControls = _mediaPlayer.SystemMediaTransportControls;
                var updater = systemControls.DisplayUpdater;

                updater.ClearAll();
                updater.Type = MediaPlaybackType.Music;
                updater.MusicProperties.Title = trackdata.audio.Title ?? "Unknown Title";
                updater.MusicProperties.Artist = trackdata.audio.Artist ?? "Unknown Artist";

                if (trackdata.audio.Album != null)
                {
                    updater.MusicProperties.AlbumTitle = trackdata.audio.Album.Title ?? string.Empty;
                }

                var thumbObj = trackdata.audio.Album?.Thumb ?? trackdata.audio.Thumb;
                if (thumbObj != null)
                {
                    var thumbnailUrl = thumbObj.Photo600 ??
                                     thumbObj.Photo300 ??
                                     thumbObj.Photo270 ??
                                     thumbObj.Photo1200 ??
                                     thumbObj.Photo135 ??
                                     thumbObj.Photo68 ??
                                     thumbObj.Photo34;

                    if (thumbnailUrl != null)
                    {
                        try
                        {
                            RandomAccessStreamReference imageStreamRef =
                                RandomAccessStreamReference.CreateFromUri(new Uri(thumbnailUrl));
                            updater.Thumbnail = imageStreamRef;
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Error setting thumbnail: {ex.Message}");
                        }
                    }
                }

                updater.Update();

                // Обновить статус воспроизведения
                systemControls.PlaybackStatus = _mediaPlayer.PlaybackSession.PlaybackState switch
                {
                    MediaPlaybackState.Playing => MediaPlaybackStatus.Playing,
                    MediaPlaybackState.Paused => MediaPlaybackStatus.Paused,
                    MediaPlaybackState.Buffering => MediaPlaybackStatus.Changing,
                    _ => MediaPlaybackStatus.Stopped
                };
                AudioPlayedChangeEvent?.Invoke(trackdata, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error updating system media display: {ex.Message}");
            }
        }

        private static async Task<bool> LoadWithMediaSources(ExtendedAudio trackdata, CancellationToken cancellationToken = default)
        {
            var token = cancellationToken == CancellationToken.None
                ? (_tokenSource?.Token ?? CancellationToken.None)
                : cancellationToken;

            System.Diagnostics.Debug.WriteLine($"[MemoryLeakDebug] LoadWithMediaSources started for track: {trackdata.audio.Title}");
            var allSourcesTask = Task.WhenAll(_mediaSources.Select(b =>
                b.OpenWithMediaPlayerAsync(_mediaPlayer, trackdata.audio, token, equalizer: _equalizer)));

            try
            {
                await allSourcesTask;
                System.Diagnostics.Debug.WriteLine($"[MemoryLeakDebug] LoadWithMediaSources completed for track: {trackdata.audio.Title}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MemoryLeakDebug] LoadWithMediaSources failed for track: {trackdata.audio.Title}: {ex.Message}");
                return false;
            }

            if (token.IsCancellationRequested)
                return false;

            if (!allSourcesTask.Result.Any(b => b))
            {
                System.Diagnostics.Debug.WriteLine($"[MemoryLeakDebug] No sources succeeded for track: {trackdata.audio.Title}");
                return false;
            }

            return true;
        }

        private static void LoadBasicMediaItem(ExtendedAudio trackdata, MediaPlaybackItem mediaPlaybackItem)
        {
            System.Diagnostics.Debug.WriteLine($"[MemoryLeakDebug] LoadBasicMediaItem started for track: {trackdata.audio.Title}");

            MediaItemDisplayProperties props = mediaPlaybackItem.GetDisplayProperties();
            props.Type = Windows.Media.MediaPlaybackType.Music;
            props.MusicProperties.Title = trackdata.audio.Title;
            props.MusicProperties.AlbumArtist = trackdata.audio.Artist;

            var thumbObjProps = trackdata.audio.Album?.Thumb ?? trackdata.audio.Thumb;
            if (thumbObjProps != null)
            {
                var thumbnailUrl = thumbObjProps.Photo600 ??
                                 thumbObjProps.Photo270 ??
                                 thumbObjProps.Photo300 ??
                                 thumbObjProps.Photo1200 ??
                                 thumbObjProps.Photo135 ??
                                 thumbObjProps.Photo68 ??
                                 thumbObjProps.Photo34;

                if (thumbnailUrl != null)
                {
                    RandomAccessStreamReference imageStreamRef =
                        RandomAccessStreamReference.CreateFromUri(new Uri(thumbnailUrl));
                    props.Thumbnail = imageStreamRef;
                }
            }

            mediaPlaybackItem.ApplyDisplayProperties(props);

            // Сначала устанавливаем Source, потом Position (иначе PlaybackSession может быть недоступен)
            _mediaPlayer.Source = mediaPlaybackItem;
            _mediaPlayer.PlaybackSession.Position = TimeSpan.FromMilliseconds(1);

            System.Diagnostics.Debug.WriteLine($"[MemoryLeakDebug] LoadBasicMediaItem completed for track: {trackdata.audio.Title}");
        }

        public static async Task<ExtendedAudio> _TrackDataThisGet(bool forced = false)
        {
            if (iVKGetAudio != null && iVKGetAudio.countTracks != 0)
            {
                return await iVKGetAudio.GetTrackPlay(forced);
            }
            return _trackDataThis;
        }

        #endregion

        private static void MediaPlaybackItem_AudioTracksChanged(MediaPlaybackItem sender, Windows.Foundation.Collections.IVectorChangedEventArgs args)
        {
            System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Audio tracks changed: {args.CollectionChange}");
        }

        private static void MediaPlaybackItem_TimedMetadataTracksChanged(MediaPlaybackItem sender, Windows.Foundation.Collections.IVectorChangedEventArgs args)
        {
            System.Diagnostics.Debug.WriteLine($"[TrackSwitch] Metadata tracks changed: {args.CollectionChange}");
        }

        // Debounce для предотвращения дублирования WM_APPCOMMAND
        // между глобальным хуком (GlobalMediaKeyHook) и оконной процедурой (NewWindowProc).
        private static readonly object _appCommandLock = new object();
        private static DateTime _lastAppCommandTime = DateTime.MinValue;

        /// <summary>
        /// Обрабатывает WM_APPCOMMAND (медиа-клавиши с клавиатуры).
        /// Вызывается из MainWindow.NewWindowProc и GlobalMediaKeyHook.
        /// </summary>
        public static void HandleAppCommand(int cmd)
        {
            // Debounce: если команда была обработана менее 300 мс назад — игнорируем.
            // Это защита от дублирования, когда WM_APPCOMMAND приходит и через глобальный хук,
            // и через оконную процедуру одновременно.
            lock (_appCommandLock)
            {
                var now = DateTime.Now;
                if ((now - _lastAppCommandTime).TotalMilliseconds < MEDIA_KEY_DEBOUNCE_MS)
                {
                    System.Diagnostics.Debug.WriteLine($"[MediaPlayerService] WM_APPCOMMAND cmd={cmd} debounced (too frequent)");
                    return;
                }
                _lastAppCommandTime = now;
            }

            // Проверяем, не назначена ли эта медиа-клавиша в HotkeyService.
            // Если назначена - пропускаем, т.к. она будет обработана через WM_HOTKEY.
            if (HotkeyService.Instance != null)
            {
                int vkCode = AppCommandToVkCode(cmd);
                if (vkCode != 0 && HotkeyService.Instance.IsMediaKeyRegistered(vkCode))
                {
                    System.Diagnostics.Debug.WriteLine($"[MediaPlayerService] WM_APPCOMMAND cmd={cmd} skipped - handled by HotkeyService (VK=0x{vkCode:X2})");
                    return;
                }
            }

            MediaKey? key = null;

            switch (cmd)
            {
                case 8:  // APPCOMMAND_VOLUME_MUTE
                    IsMuted = !IsMuted;
                    return;
                case 9:  // APPCOMMAND_VOLUME_DOWN
                    Volume = Math.Max(0.0, Volume - 0.05);
                    return;
                case 10: // APPCOMMAND_VOLUME_UP
                    Volume = Math.Min(1.0, Volume + 0.05);
                    return;
                case 11: // APPCOMMAND_MEDIA_NEXTTRACK
                    key = MediaKey.Next;
                    break;
                case 12: // APPCOMMAND_MEDIA_PREVIOUSTRACK
                    key = MediaKey.Previous;
                    break;
                case 13: // APPCOMMAND_MEDIA_STOP
                    key = MediaKey.Stop;
                    break;
                case 14: // APPCOMMAND_MEDIA_PLAY_PAUSE
                case 46: // APPCOMMAND_MEDIA_PLAY
                case 47: // APPCOMMAND_MEDIA_PAUSE
                    key = MediaKey.PlayPause;
                    break;
            }

            if (key.HasValue)
            {
                HandleMediaKey(key.Value);
            }
        }

        /// <summary>
        /// Преобразует APPCOMMAND код в Win32 VirtualKey код.
        /// </summary>
        private static int AppCommandToVkCode(int cmd)
        {
            return cmd switch
            {
                8  => 0xB4, // APPCOMMAND_VOLUME_MUTE → VK_VOLUME_MUTE
                9  => 0xB6, // APPCOMMAND_VOLUME_DOWN → VK_VOLUME_DOWN
                10 => 0xB5, // APPCOMMAND_VOLUME_UP → VK_VOLUME_UP
                11 => 0xB2, // APPCOMMAND_MEDIA_NEXTTRACK → VK_MEDIA_NEXT_TRACK
                12 => 0xB1, // APPCOMMAND_MEDIA_PREVIOUSTRACK → VK_MEDIA_PREV_TRACK
                13 => 0xB3, // APPCOMMAND_MEDIA_STOP → VK_MEDIA_STOP
                14 or 46 or 47 => 0xB0, // APPCOMMAND_MEDIA_PLAY_PAUSE/PLAY/PAUSE → VK_MEDIA_PLAY_PAUSE
                _ => 0
            };
        }

        /// <summary>
        /// Выполняет указанное действие плеера. Используется горячими клавишами.
        /// </summary>
        public static void ExecuteAction(PlayerAction action)
        {
            switch (action)
            {
                case PlayerAction.PlayPause:
                    _ = TogglePlayPause();
                    break;

                case PlayerAction.NextTrack:
                    PlayNextTrack();
                    break;

                case PlayerAction.PreviousTrack:
                    HandlePreviousTrack();
                    break;

                case PlayerAction.VolumeUp:
                    Volume = Math.Min(1.0, Volume + 0.05);
                    break;

                case PlayerAction.VolumeDown:
                    Volume = Math.Max(0.0, Volume - 0.05);
                    break;

                case PlayerAction.Mute:
                    IsMuted = !IsMuted;
                    break;

                case PlayerAction.Stop:
                    StopPlayback();
                    break;
            }
        }

        private static async Task PreloadNextQueueAsync(int queueDepth = 5)
        {
            try
            {
                try { _nextTrackTokenSource?.Cancel(); } catch { }
                _nextTrackTokenSource = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                var token = _nextTrackTokenSource.Token;

                var ivk = iVKGetAudio;
                if (ivk == null) return;

                if (ivk.shuffle && (ivk.shuffleList == null || ivk.shuffleList.Count == 0) && ivk.listAudio.Count > 0)
                {
                    ivk.FillAndShuffleList();
                }

                long basePos = ivk.currentTrack ?? 0;
                long total = ivk.shuffle && ivk.shuffleList != null && ivk.shuffleList.Count > 0
                    ? ivk.shuffleList.Count
                    : (ivk.countTracks.HasValue && ivk.countTracks.Value > 0 ? ivk.countTracks.Value : ivk.listAudio.Count);

                if (total <= 0) return;

                // Поддерживаем скользящий буфер из 40 треков вперёд (автоматически догружается при переходе во вторую половину окна)
                _ = ivk.EnsureUpcomingBufferAsync(VK_UI3.VKs.IVK.IVKGetAudio.ShuffleRollingWindowSize, forceFullWindow: false);

                int toPreload = (int)Math.Min(queueDepth, Math.Max(1, total - 1));
                for (int offset = 1; offset <= toPreload; offset++)
                {
                    if (token.IsCancellationRequested || iVKGetAudio != ivk) return;

                    long logicalIdx = (basePos + offset) % total;
                    long realIdx = (ivk.shuffle && ivk.shuffleList != null && logicalIdx < ivk.shuffleList.Count)
                        ? ivk.shuffleList[(int)logicalIdx]
                        : logicalIdx;

                    ExtendedAudio? track = null;
                    if (realIdx >= 0 && realIdx < ivk.listAudio.Count)
                    {
                        track = ivk.listAudio[(int)realIdx];
                    }
                    else if (realIdx >= 0)
                    {
                        track = await ivk.GetTrackPlayAsync(realIdx, prinud: true);
                    }

                    if (token.IsCancellationRequested || iVKGetAudio != ivk) return;
                    if (IsTrackUnavailable(track)) continue;

                    if (_nextTrack == null)
                    {
                        _nextTrack = track;
                    }

                    if (CacheSettingsManager.IsTrackCacheEnabled() &&
                        track.audio.Url != null &&
                        !track.audio.Url.IsFile &&
                        !TrackCacheManager.IsTrackCached(track.audio.OwnerId, track.audio.Id))
                    {
                        await TrackCacheManager.CacheTrackAsync(track.audio.Url, track.audio.OwnerId, track.audio.Id);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Preload] Error preloading next queue: {ex.Message}");
            }
        }
    }
}