using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.Services;
using Windows.Graphics;
using Windows.Media.Playback;
using WinRT.Interop;

namespace VK_UI3.Views
{
    public sealed partial class MiniPlayerWindow : Window
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_SHOWWINDOW = 0x0040;

        private const int WINDOW_WIDTH = 390;
        private const int WINDOW_HEIGHT = 104;

        private DispatcherTimer _progressTimer;
        private bool _isLiked = false;
        private bool _isPointerInside = false;
        private bool _autoFadeEnabled = false;
        private bool _showLyricsEnabled = true;
        private long _lastLyricTrackId = 0;
        private System.Collections.Generic.List<(TimeSpan time, string text)> _syncedLines = new();

        private bool _isDragging = false;
        private POINT _dragStartCursor;
        private PointInt32 _dragStartWindowPos;

        public static MiniPlayerWindow CurrentInstance { get; private set; }
        private bool _isClosed = false;

        public MiniPlayerWindow()
        {
            CurrentInstance = this;
            this.InitializeComponent();

            ConfigureWindow();
            SetupEvents();
            ApplySettings();
            UpdateTrackInfo();
        }

        private void ConfigureWindow()
        {
            this.ExtendsContentIntoTitleBar = true;

            var appWindow = this.AppWindow;
            appWindow.Title = "Velox Mini-Player";
            appWindow.TitleBar.ExtendsContentIntoTitleBar = true;
            appWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed;
            appWindow.TitleBar.BackgroundColor = Colors.Transparent;
            appWindow.TitleBar.InactiveBackgroundColor = Colors.Transparent;

            var presenter = appWindow.Presenter as OverlappedPresenter;
            if (presenter != null)
            {
                presenter.IsAlwaysOnTop = true;
                presenter.SetBorderAndTitleBar(false, false);
                presenter.IsResizable = false;
                presenter.IsMaximizable = false;
                presenter.IsMinimizable = false;
            }

            var hwnd = WindowNative.GetWindowHandle(this);
            double dpiScale = GetDpiForWindow(hwnd) / 96.0;
            if (dpiScale <= 0) dpiScale = 1.0;

            int physW = (int)Math.Round(WINDOW_WIDTH * dpiScale);
            int physH = (int)Math.Round(WINDOW_HEIGHT * dpiScale);

            // Размер мини-плеера с учётом DPI монитора, чтобы кнопки не обрезались
            appWindow.Resize(new SizeInt32(physW, physH));

            // Позиционируем в правый нижний угол экрана
            var windowId = Win32Interop.GetWindowIdFromWindow(hwnd);
            var displayArea = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
            if (displayArea != null)
            {
                var workArea = displayArea.WorkArea;
                int margin = (int)Math.Round(24 * dpiScale);
                int posX = workArea.X + workArea.Width - physW - margin;
                int posY = workArea.Y + workArea.Height - physH - margin;
                appWindow.Move(new PointInt32(posX, posY));
            }

            // Снимаем Win32-стили рамки (WS_BORDER | WS_DLGFRAME | WS_THICKFRAME), отключаем DWM-тень и режем углы
            try
            {
                const int GWL_STYLE = -16;
                const int WS_BORDER = 0x00800000;
                const int WS_DLGFRAME = 0x00400000;
                const int WS_THICKFRAME = 0x00040000;
                const uint SWP_FRAMECHANGED = 0x0020;

                int style = GetWindowLong(hwnd, GWL_STYLE);
                style &= ~(WS_BORDER | WS_DLGFRAME | WS_THICKFRAME);
                SetWindowLong(hwnd, GWL_STYLE, style);
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_FRAMECHANGED);

                int ncDisabled = 1; // DWMNCRP_DISABLED — убирает тень окна сзади
                DwmSetWindowAttribute(hwnd, 2 /* DWMWA_NCRENDERING_POLICY */, ref ncDisabled, sizeof(int));
                int darkMode = 1;
                DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref darkMode, sizeof(int));
                int noBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
                DwmSetWindowAttribute(hwnd, 34 /* DWMWA_BORDER_COLOR */, ref noBorder, sizeof(int));

                ApplyWindowRegion(hwnd, dpiScale);
            }
            catch { }

            RootBorder.SizeChanged += (_, _) =>
            {
                if (_isClosed) return;
                try
                {
                    double scale = RootBorder.XamlRoot?.RasterizationScale ?? (GetDpiForWindow(hwnd) / 96.0);
                    if (scale <= 0) scale = 1.0;
                    ApplyWindowRegion(hwnd, scale);
                }
                catch { }
            };

            // Гарантируем TopMost поверх любых полноэкранных игр, браузеров и Discord
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
        }

        private static void ApplyWindowRegion(IntPtr hwnd, double dpiScale)
        {
            if (GetWindowRect(hwnd, out RECT rect))
            {
                int w = rect.Right - rect.Left;
                int h = rect.Bottom - rect.Top;
                int r = (int)Math.Round(12 * 2 * dpiScale);
                // Отступ на 1px внутрь отсекает любые белые/неклиентские 1px границы окна Win32
                IntPtr hRgn = CreateRoundRectRgn(1, 1, w - 1, h - 1, r, r);
                if (hRgn != IntPtr.Zero)
                {
                    SetWindowRgn(hwnd, hRgn, true);
                }
            }
        }

        private void SetupEvents()
        {
            MediaPlayerService.AudioPlayedChangeEvent += MediaPlayerService_AudioPlayedChangeEvent;
            if (MediaPlayerService.MediaPlayer != null)
            {
                MediaPlayerService.MediaPlayer.CurrentStateChanged += MediaPlayer_CurrentStateChanged;
            }

            _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _progressTimer.Tick += ProgressTimer_Tick;
            _progressTimer.Start();

            DynamicAccentService.AccentColorChanged += DynamicAccentService_AccentColorChanged;
            DynamicAccentService.UiPreferencesChanged += DynamicAccentService_UiPreferencesChanged;
            ApplyDynamicAccentStyling();

            this.Closed += MiniPlayerWindow_Closed;
        }

        private void DynamicAccentService_AccentColorChanged(object sender, Windows.UI.Color color)
        {
            if (_isClosed) return;
            try { this.DispatcherQueue.TryEnqueue(() => { if (!_isClosed) ApplyDynamicAccentStyling(); }); } catch { }
        }

        private void DynamicAccentService_UiPreferencesChanged(object sender, EventArgs e)
        {
            if (_isClosed) return;
            try { this.DispatcherQueue.TryEnqueue(() => { if (!_isClosed) ApplyDynamicAccentStyling(); }); } catch { }
        }

        public void ApplySettings()
        {
            if (_isClosed) return;
            try
            {
                bool alwaysOnTop = (SettingsTable.GetSetting("miniPlayerAlwaysOnTop", "1")?.settingValue ?? "1") == "1";
                bool coverBg = (SettingsTable.GetSetting("miniPlayerCoverBg", "1")?.settingValue ?? "1") == "1";
                _showLyricsEnabled = (SettingsTable.GetSetting("miniPlayerShowLyrics", "1")?.settingValue ?? "1") == "1";
                _autoFadeEnabled = (SettingsTable.GetSetting("miniPlayerAutoFade", "0")?.settingValue ?? "0") == "1";

                var presenter = this.AppWindow.Presenter as OverlappedPresenter;
                if (presenter != null) presenter.IsAlwaysOnTop = alwaysOnTop;

                var hwnd = WindowNative.GetWindowHandle(this);
                if (hwnd != IntPtr.Zero)
                {
                    SetWindowPos(hwnd, alwaysOnTop ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                }

                if (BgCoverImg != null) BgCoverImg.Visibility = coverBg ? Visibility.Visible : Visibility.Collapsed;
                if (BgCoverScrim != null) BgCoverScrim.Visibility = coverBg ? Visibility.Visible : Visibility.Collapsed;

                ApplyDynamicAccentStyling();

                if (MiniLyricText != null)
                {
                    MiniLyricText.Visibility = _showLyricsEnabled && !string.IsNullOrWhiteSpace(MiniLyricText.Text)
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                }

                RootBorder.Opacity = (_autoFadeEnabled && !_isPointerInside) ? 0.55 : 1.0;
            }
            catch { }
        }

        private void RootBorder_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            _isPointerInside = true;
            if (_autoFadeEnabled) RootBorder.Opacity = 1.0;
        }

        private void RootBorder_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _isPointerInside = false;
            if (_autoFadeEnabled && !_isDragging) RootBorder.Opacity = 0.55;
        }

        private void ApplyDynamicAccentStyling()
        {
            if (_isClosed) return;
            try
            {
                var accent = DynamicAccentService.CurrentAccentColor;
                TrackProgress.Foreground = new SolidColorBrush(accent);
                bool coverBg = (SettingsTable.GetSetting("miniPlayerCoverBg", "1")?.settingValue ?? "1") == "1";
                RootBorder.BorderBrush = new SolidColorBrush(coverBg
                    ? Windows.UI.Color.FromArgb(90, accent.R, accent.G, accent.B)
                    : Windows.UI.Color.FromArgb(51, 255, 255, 255));
            }
            catch { }
        }

        private void MiniPlayerWindow_Closed(object sender, WindowEventArgs args)
        {
            _isClosed = true;
            if (CurrentInstance == this) CurrentInstance = null;
            DynamicAccentService.AccentColorChanged -= DynamicAccentService_AccentColorChanged;
            DynamicAccentService.UiPreferencesChanged -= DynamicAccentService_UiPreferencesChanged;
            MediaPlayerService.AudioPlayedChangeEvent -= MediaPlayerService_AudioPlayedChangeEvent;
            if (MediaPlayerService.MediaPlayer != null)
            {
                MediaPlayerService.MediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;
            }

            _progressTimer?.Stop();
            _progressTimer = null;
        }

        private void MediaPlayerService_AudioPlayedChangeEvent(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                UpdateTrackInfo();
            });
        }

        private void MediaPlayer_CurrentStateChanged(MediaPlayer sender, object args)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                UpdatePlayPauseButton();
            });
        }

        private void ProgressTimer_Tick(object sender, object e)
        {
            try
            {
                var session = MediaPlayerService.MediaPlayer?.PlaybackSession;
                if (session != null && session.NaturalDuration.TotalSeconds > 0)
                {
                    TrackProgress.Maximum = session.NaturalDuration.TotalSeconds;
                    TrackProgress.Value = session.Position.TotalSeconds;

                    if (_showLyricsEnabled && _syncedLines.Count > 0 && MiniLyricText != null)
                    {
                        var pos = session.Position;
                        string line = "";
                        for (int i = _syncedLines.Count - 1; i >= 0; i--)
                        {
                            if (_syncedLines[i].time <= pos)
                            {
                                line = _syncedLines[i].text;
                                break;
                            }
                        }
                        if (MiniLyricText.Text != line)
                        {
                            MiniLyricText.Text = line;
                            MiniLyricText.Visibility = string.IsNullOrWhiteSpace(line) ? Visibility.Collapsed : Visibility.Visible;
                        }
                    }
                }
            }
            catch { }
        }

        private async Task LoadMiniLyricsAsync(ExtendedAudio track)
        {
            try
            {
                long id = track?.audio?.Id ?? 0;
                if (id == _lastLyricTrackId) return;
                _lastLyricTrackId = id;
                _syncedLines.Clear();

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (MiniLyricText != null)
                    {
                        MiniLyricText.Text = "";
                        MiniLyricText.Visibility = Visibility.Collapsed;
                    }
                });

                if (track?.audio == null || !_showLyricsEnabled) return;

                var result = await LrcLibService.SearchLyricsAsync(track.audio);
                if (result == null || string.IsNullOrWhiteSpace(result.SyncedLyrics)) return;
                if (_isClosed || _lastLyricTrackId != id) return;

                var parsed = new System.Collections.Generic.List<(TimeSpan time, string text)>();
                var regex = new System.Text.RegularExpressions.Regex(@"\[(\d+):(\d+(?:\.\d+)?)\]\s*(.*)");
                foreach (var raw in result.SyncedLyrics.Split('\n'))
                {
                    var m = regex.Match(raw.Trim());
                    if (!m.Success) continue;
                    int mins = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                    double secs = double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                    string txt = m.Groups[3].Value.Trim();
                    if (!string.IsNullOrEmpty(txt))
                    {
                        parsed.Add((TimeSpan.FromSeconds(mins * 60 + secs), txt));
                    }
                }
                parsed.Sort((a, b) => a.time.CompareTo(b.time));
                _syncedLines = parsed;
            }
            catch { }
        }

        private void UpdateTrackInfo()
        {
            try
            {
                var track = MediaPlayerService.PlayingTrack ?? MediaPlayerService._trackDataThis;
                if (track?.audio == null)
                {
                    TitleText.Text = "Нет трека";
                    ArtistText.Text = "—";
                    CoverImg.Source = null;
                    if (BgCoverImg != null) BgCoverImg.Source = null;
                    if (MiniLyricText != null) { MiniLyricText.Text = ""; MiniLyricText.Visibility = Visibility.Collapsed; }
                    return;
                }

                TitleText.Text = track.audio.Title ?? "Unknown";
                ArtistText.Text = track.audio.Artist ?? "Unknown";

                string thumbUrl = track.audio.Album?.Thumb?.Photo300
                    ?? track.audio.Album?.Thumb?.Photo135
                    ?? track.audio.Thumb?.Photo300
                    ?? track.audio.Thumb?.Photo135;

                if (!string.IsNullOrEmpty(thumbUrl))
                {
                    var bmp = new BitmapImage(new Uri(thumbUrl));
                    CoverImg.Source = bmp;
                    if (BgCoverImg != null) BgCoverImg.Source = bmp;
                }
                else
                {
                    CoverImg.Source = null;
                    if (BgCoverImg != null) BgCoverImg.Source = null;
                }

                UpdatePlayPauseButton();
                _ = UpdateLikeStateAsync(track);
                _ = LoadMiniLyricsAsync(track);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MiniPlayer] UpdateTrackInfo error: {ex.Message}");
            }
        }

        private void UpdatePlayPauseButton()
        {
            bool isPlaying = MediaPlayerService.MediaPlayer?.CurrentState == MediaPlayerState.Playing;
            PlayPauseIcon.Glyph = isPlaying ? "\uE769" : "\uE768";
        }

        private async Task UpdateLikeStateAsync(ExtendedAudio track)
        {
            try
            {
                if (track?.audio == null) return;
                long myId = AccountsDB.activeAccount?.id ?? 0;
                _isLiked = track.IsLikedOverride ?? (myId != 0 && track.audio.OwnerId == myId);

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    LikeIcon.Glyph = _isLiked ? "\uEB52" : "\uEB51";
                    LikeIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
                    ToolTipService.SetToolTip(LikeBtn, _isLiked ? "Удалить из моей музыки" : "Добавить в мою музыку");
                });
            }
            catch { }
        }

        private async void LikeBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var track = MediaPlayerService.PlayingTrack ?? MediaPlayerService._trackDataThis;
                if (track?.audio == null) return;

                bool willBeLiked = !_isLiked;
                LikeBtn.IsEnabled = false;

                bool success = await TrackActionHelper.ToggleLikeAsync(track, willBeLiked);
                LikeBtn.IsEnabled = true;

                if (success)
                {
                    _isLiked = willBeLiked;
                    LikeIcon.Glyph = _isLiked ? "\uEB52" : "\uEB51";
                    LikeIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
                }
            }
            catch { }
        }

        private void PrevBtn_Click(object sender, RoutedEventArgs e)
        {
            MediaPlayerService.PlayPreviousTrack();
        }

        private void PlayPauseBtn_Click(object sender, RoutedEventArgs e)
        {
            if (MediaPlayerService.MediaPlayer == null) return;
            if (MediaPlayerService.MediaPlayer.CurrentState == MediaPlayerState.Playing)
            {
                MediaPlayerService.MediaPlayer.Pause();
            }
            else
            {
                MediaPlayerService.MediaPlayer.Play();
            }
        }

        private void NextBtn_Click(object sender, RoutedEventArgs e)
        {
            MediaPlayerService.PlayNextTrack();
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void RootBorder_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            // Перетаскивание виджета за любую область, кроме кнопок
            if (e.OriginalSource is DependencyObject dep && FindParent<Button>(dep) != null) return;

            var ptrPt = e.GetCurrentPoint(RootBorder);
            if (ptrPt.Properties.IsLeftButtonPressed)
            {
                _isDragging = true;
                GetCursorPos(out _dragStartCursor);
                _dragStartWindowPos = this.AppWindow.Position;
                RootBorder.CapturePointer(e.Pointer);
                e.Handled = true;
            }
        }

        private void RootBorder_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (_isDragging)
            {
                GetCursorPos(out POINT current);
                int dx = current.X - _dragStartCursor.X;
                int dy = current.Y - _dragStartCursor.Y;
                this.AppWindow.Move(new PointInt32(_dragStartWindowPos.X + dx, _dragStartWindowPos.Y + dy));
                e.Handled = true;
            }
        }

        private void RootBorder_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (_isDragging)
            {
                _isDragging = false;
                try { RootBorder.ReleasePointerCapture(e.Pointer); } catch { }
                e.Handled = true;
            }
        }

        private void RootBorder_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
        {
            _isDragging = false;
        }

        private static T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            var parent = VisualTreeHelper.GetParent(child);
            while (parent != null)
            {
                if (parent is T typed) return typed;
                parent = VisualTreeHelper.GetParent(parent);
            }
            return null;
        }
    }

    public static class MiniPlayerManager
    {
        private static MiniPlayerWindow _window;

        public static bool IsOpen => _window != null;

        public static void Toggle()
        {
            if (_window != null)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public static void Open()
        {
            if (MainWindow.mainWindow?.DispatcherQueue != null && !MainWindow.mainWindow.DispatcherQueue.HasThreadAccess)
            {
                MainWindow.mainWindow.DispatcherQueue.TryEnqueue(() => Open());
                return;
            }

            if (_window == null)
            {
                try
                {
                    _window = new MiniPlayerWindow();
                    _window.Closed += (s, e) => { _window = null; };
                    _window.Activate();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MiniPlayer] Open failed: {ex}");
                }
            }
            else
            {
                _window.Activate();
            }
        }

        public static void Close()
        {
            if (MainWindow.mainWindow?.DispatcherQueue != null && !MainWindow.mainWindow.DispatcherQueue.HasThreadAccess)
            {
                MainWindow.mainWindow.DispatcherQueue.TryEnqueue(() => Close());
                return;
            }

            if (_window != null)
            {
                try { _window.Close(); } catch { }
                _window = null;
            }
        }
    }
}
