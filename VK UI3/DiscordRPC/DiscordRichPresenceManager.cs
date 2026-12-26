using DiscordRPC;
using System;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.Helpers;
using Windows.Media.Playback;

namespace VK_UI3.DiscordRPC
{
    public class DiscordRichPresenceManager : IDisposable
    {
        private DiscordRpcClient _client;
        private Timer _reconnectTimer;
        private string _currentTrack;
        private string _currentArtist;
        private string _currentCoverUrl;
        private long _currentAudioId;
        private long _currentOwnerId;
        private bool _isPlaying;
        private MediaPlayer _mediaPlayer;

        private const int ReconnectDelay = 3000;
        private readonly object _lock = new object();
        private bool _disposed;
        private DateTime _lastUpdate = DateTime.MinValue;
        private CancellationTokenSource _debounceCts;

        public static DiscordRichPresenceManager CurrentInstance { get; private set; }

        public DiscordRichPresenceManager()
        {
            CurrentInstance = this;
            CreateClient();
            InitializeClient();
        }

        public void RefreshPresence() => SchedulePresenceUpdate();

        private void CreateClient()
        {
            try
            {
                _client?.Dispose();
                _client = new DiscordRpcClient("1541908117380407346");

                _client.OnReady += (sender, e) =>
                {
                    System.Diagnostics.Debug.WriteLine($"[DiscordRPC] Connected to Discord as {e.User?.Username}");
                    ApplyPresence();
                };

                _client.OnError += (sender, e) =>
                {
                    System.Diagnostics.Debug.WriteLine($"[DiscordRPC] Error: {e.Message}");
                    AttemptReconnect();
                };

                _client.OnClose += (sender, e) =>
                {
                    System.Diagnostics.Debug.WriteLine("[DiscordRPC] Connection closed.");
                    AttemptReconnect();
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DiscordRPC] CreateClient error: {ex.Message}");
            }
        }

        private void InitializeClient()
        {
            try
            {
                if (_client != null && !_client.IsInitialized && !_client.IsDisposed)
                {
                    _client.Initialize();
                    System.Diagnostics.Debug.WriteLine("[DiscordRPC] Initialized successfully.");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DiscordRPC] Failed to initialize: {ex.Message}");
                AttemptReconnect();
            }
        }

        private void AttemptReconnect()
        {
            lock (_lock)
            {
                if (_disposed) return;

                _reconnectTimer?.Dispose();
                _reconnectTimer = new Timer(_ =>
                {
                    lock (_lock)
                    {
                        if (_disposed) return;
                        CreateClient();
                        InitializeClient();
                    }
                }, null, ReconnectDelay, Timeout.Infinite);
            }
        }

        /// <summary>
        /// Установка текущего трека (вызывается только при смене трека)
        /// </summary>
        public void SetTrack(ExtendedAudio track, MediaPlayer mediaPlayer)
        {
            try
            {
                lock (_lock)
                {
                    if (_disposed) return;

                    _mediaPlayer = mediaPlayer;
                    if (track?.audio == null)
                    {
                        ClearPresence();
                        return;
                    }

                    _currentTrack = track.audio.Title ?? "Неизвестный трек";
                    _currentArtist = track.audio.Artist ?? "Неизвестный исполнитель";
                    _currentAudioId = track.audio.Id;
                    _currentOwnerId = track.audio.OwnerId;

                    // Извлекаем обложку альбома
                    string coverUrl = null;
                    if (track.audio.Album?.Thumb != null)
                    {
                        var thumb = track.audio.Album.Thumb;
                        coverUrl = thumb.Photo600 ?? thumb.Photo1200 ?? thumb.Photo300 ?? thumb.Photo270 ?? thumb.Photo68;
                    }
                    else if (track.audio.Thumb != null)
                    {
                        var thumb = track.audio.Thumb;
                        coverUrl = thumb.Photo600 ?? thumb.Photo1200 ?? thumb.Photo300 ?? thumb.Photo270 ?? thumb.Photo68;
                    }
                    _currentCoverUrl = coverUrl;

                    var state = _mediaPlayer?.PlaybackSession?.PlaybackState ?? MediaPlaybackState.None;
                    _isPlaying = (state == MediaPlaybackState.Playing || state == MediaPlaybackState.Opening);
                }

                SchedulePresenceUpdate();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DiscordRPC] SetTrack error: {ex.Message}");
            }
        }

        /// <summary>
        /// Обновление состояния Play/Pause/Seek без спама
        /// </summary>
        public void UpdatePlaybackState(MediaPlaybackState state, TimeSpan position, TimeSpan duration)
        {
            try
            {
                lock (_lock)
                {
                    if (_disposed) return;
                    _isPlaying = (state == MediaPlaybackState.Playing || state == MediaPlaybackState.Opening);
                }

                SchedulePresenceUpdate();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DiscordRPC] UpdatePlaybackState error: {ex.Message}");
            }
        }

        private void SchedulePresenceUpdate()
        {
            _debounceCts?.Cancel();
            _debounceCts = new CancellationTokenSource();
            var token = _debounceCts.Token;

            // Защита от спама и rate-limit Discord (не чаще 1 раза в 1.5 сек)
            var elapsed = (DateTime.UtcNow - _lastUpdate).TotalMilliseconds;
            int delay = elapsed < 1500 ? (int)(1500 - elapsed) : 50;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay, token);
                    if (!token.IsCancellationRequested)
                    {
                        ApplyPresence();
                    }
                }
                catch (TaskCanceledException) { }
            }, token);
        }

        private void ApplyPresence()
        {
            try
            {
                lock (_lock)
                {
                    if (_disposed || _client == null || !_client.IsInitialized)
                        return;

                    if (string.IsNullOrEmpty(_currentTrack))
                    {
                        _client.ClearPresence();
                        return;
                    }

                    bool hideOnPause = (VK_UI3.DB.SettingsTable.GetSetting("discordHideOnPause", "0")?.settingValue ?? "0") == "1";
                    if (hideOnPause && !_isPlaying)
                    {
                        _client.ClearPresence();
                        return;
                    }

                    bool showCover = (VK_UI3.DB.SettingsTable.GetSetting("discordShowCover", "1")?.settingValue ?? "1") == "1";
                    bool showTimestamp = (VK_UI3.DB.SettingsTable.GetSetting("discordShowTimestamp", "1")?.settingValue ?? "1") == "1";
                    bool showButton = (VK_UI3.DB.SettingsTable.GetSetting("discordShowButton", "1")?.settingValue ?? "1") == "1";

                    string trackTitle = _currentTrack.Length > 128 ? _currentTrack.Substring(0, 125) + "..." : _currentTrack;
                    string artistName = _currentArtist.Length > 128 ? _currentArtist.Substring(0, 125) + "..." : _currentArtist;

                    Timestamps timestamps = null;
                    if (showTimestamp && _isPlaying && _mediaPlayer?.PlaybackSession != null)
                    {
                        var position = _mediaPlayer.PlaybackSession.Position;
                        var duration = _mediaPlayer.PlaybackSession.NaturalDuration;
                        if (duration > TimeSpan.Zero)
                        {
                            var now = DateTime.UtcNow;
                            timestamps = new Timestamps
                            {
                                Start = now.Subtract(position),
                                End = now.Add(duration.Subtract(position))
                            };
                        }
                    }

                    var presence = new RichPresence
                    {
                        Details = trackTitle,
                        State = _isPlaying ? artistName : $"⏸ {artistName}",
                        Type = ActivityType.Listening,
                        Timestamps = timestamps,
                        Assets = new Assets
                        {
                            LargeImageKey = showCover && !string.IsNullOrEmpty(_currentCoverUrl) ? _currentCoverUrl : "velox_logo",
                            LargeImageText = trackTitle,
                            SmallImageKey = _isPlaying ? "play" : "pause",
                            SmallImageText = _isPlaying ? "Воспроизводится" : "Пауза"
                        }
                    };

                    if (showButton && _currentOwnerId != 0 && _currentAudioId != 0)
                    {
                        presence.Buttons = new[]
                        {
                            new global::DiscordRPC.Button
                            {
                                Label = "Слушать в ВК",
                                Url = $"https://vk.com/audio{_currentOwnerId}_{_currentAudioId}"
                            }
                        };
                    }

                    _client.SetPresence(presence);
                    _lastUpdate = DateTime.UtcNow;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DiscordRPC] ApplyPresence error: {ex.Message}");
            }
        }

        public void ClearPresence()
        {
            try
            {
                lock (_lock)
                {
                    _currentTrack = null;
                    _currentArtist = null;
                    _currentCoverUrl = null;
                    if (_client != null && _client.IsInitialized)
                    {
                        _client.ClearPresence();
                    }
                }
            }
            catch { }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;

                _debounceCts?.Cancel();
                _reconnectTimer?.Dispose();
                _reconnectTimer = null;

                try
                {
                    if (_client != null && _client.IsInitialized)
                    {
                        _client.ClearPresence();
                    }
                }
                catch { }

                _client?.Dispose();
                _client = null;
                _mediaPlayer = null;
                if (CurrentInstance == this) CurrentInstance = null;
            }
        }
    }
}
