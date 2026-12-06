using Microsoft.UI.Xaml;
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Services.Player;

namespace VK_UI3.Services
{
    public enum SleepTimerAction
    {
        PausePlayback = 0,
        CloseApp = 1,
        SleepPC = 2
    }

    public static class SleepTimerService
    {
        [DllImport("Powrprof.dll", SetLastError = true)]
        private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

        private static Timer? _tickerTimer;
        private static readonly object _lock = new object();
        private static bool _isFadingOut = false;

        public static bool IsActive { get; private set; } = false;
        public static bool StopAtEndOfTrack { get; private set; } = false;
        public static DateTime? TargetTime { get; private set; } = null;
        public static TimeSpan RemainingTime { get; private set; } = TimeSpan.Zero;
        public static SleepTimerAction Action { get; set; } = SleepTimerAction.PausePlayback;
        public static bool FadeOut { get; set; } = true;

        public static event Action? TimerStarted;
        public static event Action<TimeSpan>? TimerTicked;
        public static event Action? TimerCancelled;
        public static event Action? TimerFinished;

        static SleepTimerService()
        {
            LoadSettings();
        }

        private static void LoadSettings()
        {
            try
            {
                var actionSetting = SettingsTable.GetSetting("sleepTimer_Action", "0");
                if (int.TryParse(actionSetting?.settingValue, out int act) && Enum.IsDefined(typeof(SleepTimerAction), act))
                {
                    Action = (SleepTimerAction)act;
                }

                var fadeSetting = SettingsTable.GetSetting("sleepTimer_FadeOut", "True");
                if (bool.TryParse(fadeSetting?.settingValue, out bool fade))
                {
                    FadeOut = fade;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SleepTimer] LoadSettings error: {ex.Message}");
            }
        }

        public static void SaveSettings()
        {
            try
            {
                SettingsTable.SetSetting("sleepTimer_Action", ((int)Action).ToString());
                SettingsTable.SetSetting("sleepTimer_FadeOut", FadeOut.ToString());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SleepTimer] SaveSettings error: {ex.Message}");
            }
        }

        public static void StartTimer(TimeSpan duration, SleepTimerAction action, bool fadeOut)
        {
            lock (_lock)
            {
                Action = action;
                FadeOut = fadeOut;
                SaveSettings();

                StopAtEndOfTrack = false;
                TargetTime = DateTime.Now.Add(duration);
                RemainingTime = duration;
                IsActive = true;
                _isFadingOut = false;

                MediaPlayerService.ResetFadeMultiplier();

                _tickerTimer?.Dispose();
                _tickerTimer = new Timer(OnTick, null, 1000, 1000);
            }

            TimerStarted?.Invoke();
        }

        public static void StartTimerAtEndOfTrack(SleepTimerAction action, bool fadeOut)
        {
            lock (_lock)
            {
                Action = action;
                FadeOut = fadeOut;
                SaveSettings();

                StopAtEndOfTrack = true;
                TargetTime = null;
                IsActive = true;
                _isFadingOut = false;

                UpdateRemainingForCurrentTrack();
                MediaPlayerService.ResetFadeMultiplier();

                _tickerTimer?.Dispose();
                _tickerTimer = new Timer(OnTick, null, 1000, 1000);
            }

            TimerStarted?.Invoke();
        }

        public static void AddMinutes(int minutes)
        {
            lock (_lock)
            {
                if (!IsActive) return;

                if (StopAtEndOfTrack)
                {
                    // Переключаем из режима конца трека в режим минут
                    StopAtEndOfTrack = false;
                    TargetTime = DateTime.Now.AddMinutes(minutes);
                    RemainingTime = TimeSpan.FromMinutes(minutes);
                }
                else if (TargetTime.HasValue)
                {
                    TargetTime = TargetTime.Value.AddMinutes(minutes);
                    RemainingTime = TargetTime.Value - DateTime.Now;
                    if (RemainingTime < TimeSpan.Zero) RemainingTime = TimeSpan.Zero;
                }

                _isFadingOut = false;
                MediaPlayerService.ResetFadeMultiplier();
            }

            TimerTicked?.Invoke(RemainingTime);
        }

        public static void CancelTimer()
        {
            lock (_lock)
            {
                if (!IsActive) return;

                IsActive = false;
                StopAtEndOfTrack = false;
                TargetTime = null;
                RemainingTime = TimeSpan.Zero;
                _isFadingOut = false;

                _tickerTimer?.Dispose();
                _tickerTimer = null;

                MediaPlayerService.ResetFadeMultiplier();
            }

            TimerCancelled?.Invoke();
        }

        public static void TriggerEndOfTrack()
        {
            lock (_lock)
            {
                if (!IsActive) return;

                IsActive = false;
                StopAtEndOfTrack = false;
                TargetTime = null;
                RemainingTime = TimeSpan.Zero;
                _isFadingOut = false;

                _tickerTimer?.Dispose();
                _tickerTimer = null;
            }

            ExecuteAction();
            TimerFinished?.Invoke();
        }

        private static void OnTick(object? state)
        {
            try
            {
                bool triggerFinished = false;
                TimeSpan currentRemaining = TimeSpan.Zero;

                lock (_lock)
                {
                    if (!IsActive) return;

                    if (StopAtEndOfTrack)
                    {
                        UpdateRemainingForCurrentTrack();
                        currentRemaining = RemainingTime;

                        // Если до конца трека осталось <= 7 сек и включено затухание
                        if (FadeOut && currentRemaining.TotalSeconds <= 7 && currentRemaining.TotalSeconds > 0)
                        {
                            _isFadingOut = true;
                            double factor = Math.Clamp(currentRemaining.TotalSeconds / 7.0, 0.05, 1.0);
                            MediaPlayerService.FadeMultiplier = factor;
                        }
                    }
                    else if (TargetTime.HasValue)
                    {
                        var remaining = TargetTime.Value - DateTime.Now;
                        if (remaining <= TimeSpan.Zero)
                        {
                            RemainingTime = TimeSpan.Zero;
                            IsActive = false;
                            TargetTime = null;
                            _tickerTimer?.Dispose();
                            _tickerTimer = null;
                            triggerFinished = true;
                        }
                        else
                        {
                            RemainingTime = remaining;
                            currentRemaining = remaining;

                            // Плавное затухание в последние 15 секунд
                            if (FadeOut && remaining.TotalSeconds <= 15)
                            {
                                _isFadingOut = true;
                                double factor = Math.Clamp(remaining.TotalSeconds / 15.0, 0.05, 1.0);
                                MediaPlayerService.FadeMultiplier = factor;
                            }
                        }
                    }
                }

                if (triggerFinished)
                {
                    ExecuteAction();
                    TimerFinished?.Invoke();
                }
                else
                {
                    TimerTicked?.Invoke(currentRemaining);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SleepTimer] OnTick error: {ex.Message}");
            }
        }

        private static void UpdateRemainingForCurrentTrack()
        {
            try
            {
                var session = MediaPlayerService.MediaPlayer?.PlaybackSession;
                if (session != null && session.NaturalDuration > TimeSpan.Zero)
                {
                    var rem = session.NaturalDuration - session.Position;
                    RemainingTime = rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
                }
                else
                {
                    RemainingTime = TimeSpan.Zero;
                }
            }
            catch
            {
                RemainingTime = TimeSpan.Zero;
            }
        }

        private static void ExecuteAction()
        {
            try
            {
                var act = Action;

                // Сначала всегда останавливаем воспроизведение
                try
                {
                    MediaPlayerService.MediaPlayer?.Pause();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[SleepTimer] Pause error: {ex.Message}");
                }

                // Восстанавливаем множитель звука с небольшой задержкой, чтобы при следующем включении звук не был на 0
                _ = Task.Run(async () =>
                {
                    await Task.Delay(1500);
                    MediaPlayerService.ResetFadeMultiplier();
                });

                switch (act)
                {
                    case SleepTimerAction.PausePlayback:
                        // Уже поставлено на паузу
                        break;

                    case SleepTimerAction.CloseApp:
                        MainWindow.mainWindow?.DispatcherQueue?.TryEnqueue(() =>
                        {
                            try
                            {
                                Application.Current.Exit();
                            }
                            catch
                            {
                                Environment.Exit(0);
                            }
                        });
                        break;

                    case SleepTimerAction.SleepPC:
                        _ = Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay(1000);
                                SetSuspendState(false, true, false);
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"[SleepTimer] Sleep PC error: {ex.Message}");
                            }
                        });
                        break;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SleepTimer] ExecuteAction error: {ex.Message}");
            }
        }

        public static string FormatRemainingTime(TimeSpan time)
        {
            if (time.TotalHours >= 1)
            {
                return $"{(int)time.TotalHours}:{time.Minutes:D2}:{time.Seconds:D2}";
            }
            return $"{time.Minutes:D2}:{time.Seconds:D2}";
        }
    }
}
