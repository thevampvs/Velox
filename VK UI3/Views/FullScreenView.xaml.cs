using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using MusicX.Core.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace VK_UI3.Views
{
    public sealed partial class FullScreenView : UserControl
    {
        // [ FIELDS ]
        private DispatcherTimer _timer;
        private readonly GeniusService _geniusService;
        private readonly HttpClient _lyricsHttpClient;

        private List<LyricLineData> _lyricsLinesData = new();
        private int _currentLyricsLineIndex = -1;
        private bool _hasTimedLyrics;
        private bool _isUserScrollingManually = false;
        private DispatcherTimer _scrollResumeTimer;

        private static readonly SolidColorBrush _sungWordBrush = new SolidColorBrush(Microsoft.UI.Colors.White);
        private static readonly SolidColorBrush _upcomingWordBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(135, 255, 255, 255));
        private static readonly SolidColorBrush _pastLineBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(90, 255, 255, 255));
        private static readonly SolidColorBrush _futureLineBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(135, 255, 255, 255));

        private bool _isUpdatingPositionProgrammatically = false;
        private bool _isUserDraggingSlider = false;

        private static readonly HttpClient _httpClient = new HttpClient(new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            MaxConnectionsPerServer = 10,
            ConnectTimeout = TimeSpan.FromSeconds(15)
        })
        {
            Timeout = TimeSpan.FromMinutes(2),
            DefaultRequestHeaders =
            {
                { "User-Agent", "VK-Music/1.0" }
            }
        };

        // [ PROPERTIES ]
        public MediaPlayer MediaPlayer
        {
            get => VK_UI3.Services.MediaPlayerService.MediaPlayer;
            set => VK_UI3.Services.MediaPlayerService.MediaPlayer = value;
        }

        public static IVKGetAudio iVKGetAudio
        {
            get => VK_UI3.Services.MediaPlayerService.iVKGetAudio;
            set
            {
                VK_UI3.Services.MediaPlayerService.iVKGetAudio = value;
                MainView.mainView?.setNewPlayingList(value);
                VK_UI3.Controllers.AudioPlayer.NotifyoniVKUpdate();
            }
        }

        public static FullScreenView fullScreenView { get; private set; }

        // [ INITIALIZATION ]
        public FullScreenView()
        {
            fullScreenView = this;
            this.InitializeComponent();

            try
            {
                _geniusService = App._host.Services.GetRequiredService<GeniusService>();
            }
            catch { }

            _lyricsHttpClient = new HttpClient();

            PositionSlider.Loaded += (s, e) => HookSliderThumb();
            PositionSlider.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((s, e) =>
            {
                _isUserDraggingSlider = true;
            }), true);
            PositionSlider.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((s, e) =>
            {
                _isUserDraggingSlider = false;
                if (MediaPlayer?.PlaybackSession != null)
                {
                    MediaPlayer.PlaybackSession.Position = TimeSpan.FromSeconds(PositionSlider.Value);
                }
            }), true);

            VK_UI3.Services.MediaPlayerService.AudioPlayedChangeEvent += OnTrackChanged;
            if (VK_UI3.Services.MediaPlayerService.MediaPlayer != null)
            {
                VK_UI3.Services.MediaPlayerService.MediaPlayer.CurrentStateChanged += OnPlaybackStateChanged;
            }

            this.KeyDown += OnKeyDownHandler;
            this.SizeChanged += (_, _) => UpdateResponsiveLayout();
            VK_UI3.Services.MediaPlayerService.oniVKUpdate += OnQueueUpdated;
            IVKGetAudio.AnyQueueTracksBatchResolved += OnAnyQueueTracksBatchResolved;
            SetupBlurEffect();

            _scrollResumeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
            _scrollResumeTimer.Tick += (s, e) =>
            {
                _scrollResumeTimer.Stop();
                _isUserScrollingManually = false;
                if (_currentLyricsLineIndex >= 0 && _hasTimedLyrics)
                {
                    ScrollToActiveLine(_currentLyricsLineIndex, animated: true);
                }
            };

            if (LyricsScrollViewer != null)
            {
                LyricsScrollViewer.ViewChanged += (s, e) =>
                {
                    if (e.IsIntermediate)
                    {
                        _isUserScrollingManually = true;
                        _scrollResumeTimer.Stop();
                        _scrollResumeTimer.Start();
                    }
                };
                LyricsScrollViewer.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler((s, e) =>
                {
                    _isUserScrollingManually = true;
                    _scrollResumeTimer.Stop();
                    _scrollResumeTimer.Start();
                }), true);
            }
        }

        private bool _isRenderingHooked = false;

        private void HookRendering(bool hook)
        {
            if (hook && !_isRenderingHooked)
            {
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += FullScreen_Rendering;
                _isRenderingHooked = true;
                VK_UI3.Services.AudioVisualizerService.Start();
            }
            else if (!hook && _isRenderingHooked)
            {
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= FullScreen_Rendering;
                _isRenderingHooked = false;
                VK_UI3.Services.AudioVisualizerService.Stop();
            }
        }

        private bool _isShowingFullScreen = false;
        private Storyboard? _fullScreenVisibilitySb;
        private Storyboard? _coverSlideSb;
        private string? _lastCoverUri;

        public void Show()
        {
            _isShowingFullScreen = true;
            _fullScreenVisibilitySb?.Stop();
            this.Visibility = Visibility.Visible;

            if (MainWindow.mainWindow != null)
            {
                MainWindow.mainWindow.SetTitleBar(TopBarGrid);
            }

            // Сразу скрываем старый текст от прошлого трека
            HideLyrics();
            _currentLyricsLineIndex = -1;

            var playing = VK_UI3.Services.MediaPlayerService.PlayingTrack;
            if (playing?.audio != null)
            {
                TrackName.Text = playing.audio.Title ?? "";
                ArtistName.Text = playing.audio.Artist ?? "";
                if (FlacBadge != null)
                {
                    FlacBadge.Visibility = (playing.audio.HasFlac) ? Visibility.Visible : Visibility.Collapsed;
                }
                PositionSlider.Maximum = playing.audio.Duration;
                PositionSlider.Value = MediaPlayer?.PlaybackSession?.Position.TotalSeconds ?? 0;
                if (CurrentTimeText != null)
                    CurrentTimeText.Text = FormatFsTime(MediaPlayer?.PlaybackSession?.Position ?? TimeSpan.Zero);
                if (TotalTimeText != null)
                    TotalTimeText.Text = FormatFsTime(TimeSpan.FromSeconds(Math.Max(0, playing.audio.Duration)));
            }

            InitializeVisualizer();
            ApplyVisualizerStyleUi();
            UpdateRepeatIcon();
            _ = UpdateLikeStateAsync();
            ApplyRightPanelMode(animated: false);
            ApplyNextTrackCardLiquidGlass();
            if (_rightPanelMode == RightPanelMode.Queue)
                _ = RefreshFullScreenQueueAsync();

            HookRendering(true);
            _ = SetDataAsync();
            UpdatePlayPauseIcon();

            if (FullScreenRootGrid != null && FullScreenTransform != null)
            {
                FullScreenRootGrid.Opacity = 0;
                FullScreenTransform.TranslateY = 64;
                FullScreenTransform.ScaleX = 0.93;
                FullScreenTransform.ScaleY = 0.93;

                var sb = new Storyboard();
                var dur = TimeSpan.FromMilliseconds(340);
                var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };

                var moveY = new DoubleAnimation { From = 64, To = 0, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(moveY, FullScreenTransform);
                Storyboard.SetTargetProperty(moveY, "TranslateY");
                sb.Children.Add(moveY);

                var sx = new DoubleAnimation { From = 0.93, To = 1.0, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(sx, FullScreenTransform);
                Storyboard.SetTargetProperty(sx, "ScaleX");
                sb.Children.Add(sx);

                var sy = new DoubleAnimation { From = 0.93, To = 1.0, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(sy, FullScreenTransform);
                Storyboard.SetTargetProperty(sy, "ScaleY");
                sb.Children.Add(sy);

                var op = new DoubleAnimation { From = 0, To = 1.0, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                Storyboard.SetTarget(op, FullScreenRootGrid);
                Storyboard.SetTargetProperty(op, "Opacity");
                sb.Children.Add(op);

                _fullScreenVisibilitySb = sb;
                sb.Begin();
            }

            this.Focus(FocusState.Programmatic);
        }

        public void Hide()
        {
            _isShowingFullScreen = false;
            _fullScreenVisibilitySb?.Stop();
            HookRendering(false);

            if (MainWindow.mainWindow != null)
            {
                MainWindow.mainWindow.RestoreTitleBar();
            }

            if (FullScreenRootGrid != null && FullScreenTransform != null)
            {
                FullScreenRootGrid.Opacity = 1.0;
                FullScreenTransform.TranslateY = 0;
                FullScreenTransform.ScaleX = 1.0;
                FullScreenTransform.ScaleY = 1.0;

                var sb = new Storyboard();
                var dur = TimeSpan.FromMilliseconds(340);
                var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseIn };

                var moveY = new DoubleAnimation { From = 0, To = 64, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(moveY, FullScreenTransform);
                Storyboard.SetTargetProperty(moveY, "TranslateY");
                sb.Children.Add(moveY);

                var sx = new DoubleAnimation { From = 1.0, To = 0.93, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(sx, FullScreenTransform);
                Storyboard.SetTargetProperty(sx, "ScaleX");
                sb.Children.Add(sx);

                var sy = new DoubleAnimation { From = 1.0, To = 0.93, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(sy, FullScreenTransform);
                Storyboard.SetTargetProperty(sy, "ScaleY");
                sb.Children.Add(sy);

                var op = new DoubleAnimation
                {
                    BeginTime = TimeSpan.FromMilliseconds(80),
                    From = 1.0,
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(260),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                Storyboard.SetTarget(op, FullScreenRootGrid);
                Storyboard.SetTargetProperty(op, "Opacity");
                sb.Children.Add(op);

                sb.Completed += (_, _) =>
                {
                    if (!_isShowingFullScreen)
                    {
                        this.Visibility = Visibility.Collapsed;
                    }
                };

                _fullScreenVisibilitySb = sb;
                sb.Begin();
            }
            else
            {
                this.Visibility = Visibility.Collapsed;
            }
        }

        // [ METHODS ]
        private void SetupBlurEffect()
        {
            try
            {
                var acrylicBrush = new AcrylicBrush
                {
                    TintColor = Colors.Black,
                    TintOpacity = 0.95,
                    FallbackColor = Colors.Black
                };

                if (BackgroundImage.Parent is Panel parentPanel)
                {
                    var blurOverlay = new Border
                    {
                        Background = acrylicBrush,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        VerticalAlignment = VerticalAlignment.Stretch
                    };
                    
                    int bgIndex = parentPanel.Children.IndexOf(BackgroundImage);
                    if (bgIndex >= 0)
                    {
                        parentPanel.Children.Insert(bgIndex + 1, blurOverlay);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Error in SetupBlurEffect: {ex.Message}");
            }
        }

        public async Task<ExtendedAudio> GetTrackDataAsync()
        {
            try
            {
                return VK_UI3.Services.MediaPlayerService.PlayingTrack ?? await _TrackDataThisGet();
            }
            catch
            {
                return null;
            }
        }

        public async Task<string> GetThumbnailAsync()
        {
            try
            {
                var trackData = await GetTrackDataAsync();
                if (trackData?.audio == null) return null;

                if (trackData.audio.Album?.Thumb != null)
                {
                    var albumThumb = trackData.audio.Album.Thumb;
                    string photoUrl = albumThumb.Photo1200 
                                   ?? albumThumb.Photo600 
                                   ?? albumThumb.Photo300 
                                   ?? albumThumb.Photo270 
                                   ?? albumThumb.Photo68 
                                   ?? albumThumb.Photo34;

                    if (!string.IsNullOrEmpty(photoUrl))
                        return photoUrl;
                }

                if (trackData.audio.Thumb != null)
                {
                    var audioThumb = trackData.audio.Thumb;
                    string photoUrl = audioThumb.Photo1200 
                                   ?? audioThumb.Photo600 
                                   ?? audioThumb.Photo300 
                                   ?? audioThumb.Photo270 
                                   ?? audioThumb.Photo68 
                                   ?? audioThumb.Photo34;

                    if (!string.IsNullOrEmpty(photoUrl))
                        return photoUrl;
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private void OnTrackChanged(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                if (this.Visibility != Visibility.Visible) return;
                await SetDataAsync();
            });
        }

        private void OnKeyDownHandler(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Escape)
            {
                Hide();
                e.Handled = true;
            }
        }

        public Grid TopBarDragArea => TopWindowDragStrip ?? TopBarGrid;

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }

        private void MiniPlayerButton_Click(object sender, RoutedEventArgs e)
        {
            MiniPlayerManager.Open();
            Hide();
        }

        private void PrevButton_Click(object sender, RoutedEventArgs e)
        {
            VK_UI3.Services.MediaPlayerService.PlayPreviousTrack();
        }

        private void AnimateTransform(CompositeTransform? transform, double targetScale, double targetTranslateY, int durationMs)
        {
            if (transform == null) return;
            var dur = TimeSpan.FromMilliseconds(durationMs);
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };
            var sb = new Storyboard();

            var sx = new DoubleAnimation { To = targetScale, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(sx, transform);
            Storyboard.SetTargetProperty(sx, "ScaleX");
            sb.Children.Add(sx);

            var sy = new DoubleAnimation { To = targetScale, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(sy, transform);
            Storyboard.SetTargetProperty(sy, "ScaleY");
            sb.Children.Add(sy);

            var ty = new DoubleAnimation { To = targetTranslateY, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(ty, transform);
            Storyboard.SetTargetProperty(ty, "TranslateY");
            sb.Children.Add(ty);

            sb.Begin();
        }

        private void NextTrackCard_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            AnimateTransform(NextTrackCardTransform, 1.035, -3, 180);
        }

        private void NextTrackCard_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            AnimateTransform(NextTrackCardTransform, 1.0, 0, 200);
        }

        private void NextTrackCard_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            AnimateTransform(NextTrackCardTransform, 0.97, -1, 80);
        }

        private void NextTrackCard_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            AnimateTransform(NextTrackCardTransform, 1.035, -3, 140);
        }

        private void TransportBtn_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.RenderTransform is CompositeTransform ct)
                AnimateTransform(ct, 1.12, 0, 160);
        }

        private void TransportBtn_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.RenderTransform is CompositeTransform ct)
                AnimateTransform(ct, 1.0, 0, 180);
        }

        private void NextTrackCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            VK_UI3.Services.MediaPlayerService.PlayNextTrack();
        }

        private void SeekToLyricIndex(int index)
        {
            if (MediaPlayer?.PlaybackSession == null || _lyricsLinesData == null) return;
            if (index >= 0 && index < _lyricsLinesData.Count)
            {
                var targetMs = _lyricsLinesData[index].StartMs;
                MediaPlayer.PlaybackSession.Position = TimeSpan.FromMilliseconds(targetMs);
                _currentLyricsLineIndex = index;
                ScrollToActiveLine(index, animated: true);
                UpdateActiveLineWords(_lyricsLinesData[index], targetMs);
            }
        }

        private void HookSliderThumb()
        {
            var thumb = FindChild<Thumb>(PositionSlider);
            if (thumb != null)
            {
                thumb.DragStarted -= PositionSlider_DragStarted;
                thumb.DragStarted += PositionSlider_DragStarted;
                thumb.DragCompleted -= PositionSlider_DragCompleted;
                thumb.DragCompleted += PositionSlider_DragCompleted;
            }
        }

        private void PositionSlider_DragStarted(object sender, DragStartedEventArgs e)
        {
            _isUserDraggingSlider = true;
        }

        private void PositionSlider_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _isUserDraggingSlider = false;
            if (MediaPlayer?.PlaybackSession != null)
            {
                MediaPlayer.PlaybackSession.Position = TimeSpan.FromSeconds(PositionSlider.Value);
            }
        }

        private T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild)
                    return typedChild;
                var childOfChild = FindChild<T>(child);
                if (childOfChild != null)
                    return childOfChild;
            }
            return null;
        }

        private void PositionSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_isUpdatingPositionProgrammatically || MediaPlayer?.PlaybackSession == null) return;

            if (!_isUserDraggingSlider)
            {
                MediaPlayer.PlaybackSession.Position = TimeSpan.FromSeconds(e.NewValue);
            }
        }

        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            if (MediaPlayer == null) return;

            switch (MediaPlayer.CurrentState)
            {
                case MediaPlayerState.Playing:
                    MediaPlayer.Pause();
                    break;
                case MediaPlayerState.Paused:
                    MediaPlayer.Play();
                    break;
            }
        }

        private void NextButton_Click(object sender, RoutedEventArgs e)
        {
            VK_UI3.Services.MediaPlayerService.PlayNextTrack();
        }

        private void OnPlaybackStateChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            this.DispatcherQueue.TryEnqueue(() => UpdatePlayPauseIcon());
        }

        private void UpdatePlayPauseIcon()
        {
            if (MediaPlayer == null) return;

            string glyph = (MediaPlayer.CurrentState == MediaPlayerState.Playing) ? "\uE769" : "\uE768";
            if (PlayPauseIcon != null) PlayPauseIcon.Glyph = glyph;
            if (CoverPlayPauseIcon != null) CoverPlayPauseIcon.Glyph = glyph;
        }

        #region Cover Hover & Controls
        private void CoverRootGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (CoverHoverOverlay == null) return;
            AnimateOverlayOpacity(1.0);
        }

        private void CoverRootGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (CoverRootGrid == null || !VK_UI3.Services.DynamicAccentService.IsFullScreenParallaxEnabled())
            {
                _targetTiltX = 0;
                _targetTiltY = 0;
                return;
            }

            var pt = e.GetCurrentPoint(CoverRootGrid).Position;
            double w = Math.Max(1.0, CoverRootGrid.ActualWidth);
            double h = Math.Max(1.0, CoverRootGrid.ActualHeight);
            double nx = Math.Clamp((pt.X / w - 0.5) * 2.0, -1.0, 1.0);
            double ny = Math.Clamp((pt.Y / h - 0.5) * 2.0, -1.0, 1.0);
            double maxDeg = VK_UI3.Services.DynamicAccentService.GetFullScreenParallaxStrength();

            _targetTiltY = -nx * maxDeg;
            _targetTiltX = ny * maxDeg;
        }

        private void CoverRootGrid_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            _targetTiltX = 0;
            _targetTiltY = 0;
            if (CoverHoverOverlay == null) return;
            AnimateOverlayOpacity(0.0);
        }

        private void AnimateOverlayOpacity(double targetOpacity)
        {
            try
            {
                var anim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
                {
                    To = targetOpacity,
                    Duration = TimeSpan.FromMilliseconds(200),
                    EnableDependentAnimation = true
                };
                var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(anim, CoverHoverOverlay);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(anim, "Opacity");
                sb.Children.Add(anim);
                sb.Begin();
            }
            catch
            {
                CoverHoverOverlay.Opacity = targetOpacity;
            }
        }

        private enum RightPanelMode { None, Lyrics, Queue }
        private RightPanelMode _rightPanelMode = RightPanelMode.Lyrics;
        private double _currentCoverSize = 500.0;
        private Storyboard? _rightPanelSb;
        private bool _hasLyricsContent = false;
        private int _queueRefreshVersion = 0;
        private List<FullScreenQueueItem> _currentQueueItems = new();

        private sealed class FullScreenQueueItem : System.ComponentModel.INotifyPropertyChanged
        {
            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

            public long RealIndex { get; init; }
            public int ManualQueueIndex { get; init; } = -1;
            public Visibility ManualActionsVisibility => ManualQueueIndex >= 0 ? Visibility.Visible : Visibility.Collapsed;
            public ExtendedAudio? Track { get; set; }
            public bool IsPlaceholder { get; set; }
            public bool IsCurrent { get; init; }
            public string IndexDisplay { get; init; } = "";
            public Brush RowBackground { get; init; } = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            public Brush HoverRowBackground { get; init; } = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            public Brush RowBorderBrush { get; init; } = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            public Brush TitleBrush { get; init; } = new SolidColorBrush(Microsoft.UI.Colors.White);

            private string _title = "";
            public string Title
            {
                get => _title;
                set { _title = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Title))); }
            }

            private string _artist = "";
            public string Artist
            {
                get => _artist;
                set { _artist = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Artist))); }
            }

            private ImageSource? _coverImage;
            public ImageSource? CoverImage
            {
                get => _coverImage;
                set { _coverImage = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CoverImage))); }
            }

            private double _rowOpacity = 1.0;
            public double RowOpacity
            {
                get => _rowOpacity;
                set { _rowOpacity = value; PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(RowOpacity))); }
            }

            public void ApplyResolvedTrack(ExtendedAudio ext)
            {
                Track = ext;
                IsPlaceholder = false;
                bool isUnavailable = VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(ext);
                Title = ext.audio?.Title ?? "Без названия";
                string artist = ext.audio?.Artist ?? "";
                Artist = isUnavailable
                    ? (string.IsNullOrEmpty(artist) ? "недоступен" : $"{artist} • недоступен")
                    : artist;
                CoverImage = CreateQueueCoverImage(ext.audio);
                RowOpacity = isUnavailable ? 0.42 : 1.0;
            }
        }

        private void OnAnyQueueTracksBatchResolved(object? sender, (IVKGetAudio Source, IReadOnlyDictionary<long, ExtendedAudio> Tracks) args)
        {
            if (args.Source != VK_UI3.Services.MediaPlayerService.iVKGetAudio) return;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (this.Visibility != Visibility.Visible || _rightPanelMode != RightPanelMode.Queue) return;
                if (_currentQueueItems.Count == 0) return;

                foreach (var item in _currentQueueItems)
                {
                    if (item.IsPlaceholder && args.Tracks.TryGetValue(item.RealIndex, out var resolved) && resolved != null)
                    {
                        item.ApplyResolvedTrack(resolved);
                    }
                }
            });
        }

        private void OnQueueUpdated(object? sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (this.Visibility != Visibility.Visible) return;
                SetNextTrackData();
                if (_rightPanelMode == RightPanelMode.Queue)
                    _ = RefreshFullScreenQueueAsync();
            });
        }

        private void CoverQueueBtn_Click(object sender, RoutedEventArgs e)
        {
            _rightPanelMode = _rightPanelMode == RightPanelMode.Queue ? RightPanelMode.None : RightPanelMode.Queue;
            ApplyRightPanelMode(animated: true);
        }

        private void CoverRepeatBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var cur = SettingsTable.GetSetting("playNext")?.settingValue ?? "RepeatAll";
                string nextMode = cur switch
                {
                    "RepeatOne" => "RepeatAll",
                    "RepeatAll" => "Shuffle",
                    "Shuffle" => "RepeatOne",
                    _ => "RepeatOne"
                };
                SettingsTable.SetSetting("playNext", nextMode);

                var iVK = VK_UI3.Services.MediaPlayerService.iVKGetAudio;
                if (nextMode == "Shuffle")
                    iVK?.setShuffle();
                else
                    iVK?.UnShuffleList();

                UpdateRepeatIcon();
                SetNextTrackData();
                if (_rightPanelMode == RightPanelMode.Queue)
                    _ = RefreshFullScreenQueueAsync();
            }
            catch { }
        }

        private void UpdateRepeatIcon()
        {
            if (CoverRepeatIcon == null) return;
            var mode = SettingsTable.GetSetting("playNext")?.settingValue ?? "RepeatAll";
            CoverRepeatIcon.Glyph = mode switch
            {
                "RepeatOne" => "\uE8ED",
                "Shuffle" => "\uE8B1",
                _ => "\uE8EE"
            };
        }

        private void CoverLyricsBtn_Click(object sender, RoutedEventArgs e)
        {
            _rightPanelMode = _rightPanelMode == RightPanelMode.Lyrics ? RightPanelMode.None : RightPanelMode.Lyrics;
            ApplyRightPanelMode(animated: true);
        }

        private void SyncLyricsSubVisibility()
        {
            if (_rightPanelMode == RightPanelMode.Queue)
            {
                if (FullScreenQueuePanel != null) FullScreenQueuePanel.Visibility = Visibility.Visible;
                if (LyricsPlaceholder != null) LyricsPlaceholder.Visibility = Visibility.Collapsed;
                if (LyricsScrollViewer != null) LyricsScrollViewer.Visibility = Visibility.Collapsed;
            }
            else
            {
                if (FullScreenQueuePanel != null) FullScreenQueuePanel.Visibility = Visibility.Collapsed;
                if (LyricsPlaceholder != null) LyricsPlaceholder.Visibility = _hasLyricsContent ? Visibility.Collapsed : Visibility.Visible;
                if (LyricsScrollViewer != null) LyricsScrollViewer.Visibility = _hasLyricsContent ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void UpdateOverlayToggleButton(Button? btn, FontIcon? icon, bool active)
        {
            if (btn == null) return;
            btn.Background = new SolidColorBrush(active
                ? Windows.UI.Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF)
                : Windows.UI.Color.FromArgb(0x66, 0x00, 0x00, 0x00));
            if (icon != null)
            {
                icon.Foreground = new SolidColorBrush(active ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White);
            }
        }

        private Storyboard? _playerShiftSb;

        private void AnimatePlayerCenterShift(Action applyLayoutChange, bool animated = true)
        {
            if (PlayerStackPanel == null || PlayerStackTranslate == null || FullScreenRootGrid == null)
            {
                applyLayoutChange();
                return;
            }

            _playerShiftSb?.Stop();
            _playerShiftSb = null;

            double currentShift = PlayerStackTranslate.X;
            PlayerStackTranslate.X = 0;

            var ptBefore = animated
                ? PlayerStackPanel.TransformToVisual(FullScreenRootGrid).TransformPoint(new Windows.Foundation.Point(0, 0))
                : default;

            applyLayoutChange();

            if (!animated)
            {
                PlayerStackTranslate.X = 0;
                return;
            }

            FullScreenRootGrid.UpdateLayout();
            var ptAfter = PlayerStackPanel.TransformToVisual(FullScreenRootGrid).TransformPoint(new Windows.Foundation.Point(0, 0));
            double deltaX = (ptBefore.X + currentShift) - ptAfter.X;

            if (Math.Abs(deltaX) < 1.0)
            {
                PlayerStackTranslate.X = 0;
                return;
            }

            PlayerStackTranslate.X = deltaX;
            var shiftSb = new Storyboard();
            var anim = new DoubleAnimation
            {
                From = deltaX,
                To = 0,
                Duration = TimeSpan.FromMilliseconds(260),
                EasingFunction = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(anim, PlayerStackTranslate);
            Storyboard.SetTargetProperty(anim, "X");
            shiftSb.Children.Add(anim);
            shiftSb.Completed += (_, _) =>
            {
                if (_playerShiftSb == shiftSb)
                {
                    PlayerStackTranslate.X = 0;
                }
            };
            _playerShiftSb = shiftSb;
            shiftSb.Begin();
        }

        private void ApplyRightPanelMode(bool animated)
        {
            if (LyricsControlView == null || PlayerLeftCol == null || PlayerRightCol == null || PlayerStackPanel == null)
                return;

            double curOpacity = LyricsControlView.Opacity;
            double curX = RightPanelTransform?.TranslateX ?? 0;
            _rightPanelSb?.Stop();
            _rightPanelSb = null;

            UpdateOverlayToggleButton(CoverLyricsBtn, CoverLyricsIcon, _rightPanelMode == RightPanelMode.Lyrics);
            UpdateOverlayToggleButton(CoverQueueBtn, CoverQueueIcon, _rightPanelMode == RightPanelMode.Queue);

            if (_rightPanelMode == RightPanelMode.None)
            {
                if (!animated || LyricsControlView.Visibility != Visibility.Visible)
                {
                    AnimatePlayerCenterShift(() =>
                    {
                        LyricsControlView.Visibility = Visibility.Collapsed;
                        LyricsControlView.Opacity = 0;
                        if (RightPanelTransform != null) RightPanelTransform.TranslateX = 40;
                        PlayerRightCol.Width = new GridLength(0);
                        PlayerLeftCol.Width = new GridLength(1, GridUnitType.Star);
                        PlayerStackPanel.HorizontalAlignment = HorizontalAlignment.Center;
                        UpdateResponsiveLayout();
                    }, animated: false);
                    return;
                }

                double startOpacity = curOpacity > 0.05 ? curOpacity : 1.0;
                LyricsControlView.Opacity = startOpacity;
                if (RightPanelTransform != null) RightPanelTransform.TranslateX = curX;

                var closeSb = new Storyboard();
                var dur = TimeSpan.FromMilliseconds(200);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

                var opOut = new DoubleAnimation { From = startOpacity, To = 0, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(opOut, LyricsControlView);
                Storyboard.SetTargetProperty(opOut, "Opacity");
                closeSb.Children.Add(opOut);

                if (RightPanelTransform != null)
                {
                    var slideOut = new DoubleAnimation { From = curX, To = 44, Duration = dur, EasingFunction = ease };
                    Storyboard.SetTarget(slideOut, RightPanelTransform);
                    Storyboard.SetTargetProperty(slideOut, "TranslateX");
                    closeSb.Children.Add(slideOut);
                }

                closeSb.Completed += (_, _) =>
                {
                    if (_rightPanelMode != RightPanelMode.None) return;
                    AnimatePlayerCenterShift(() =>
                    {
                        LyricsControlView.Visibility = Visibility.Collapsed;
                        LyricsControlView.Opacity = 0;
                        if (RightPanelTransform != null) RightPanelTransform.TranslateX = 44;
                        PlayerRightCol.Width = new GridLength(0);
                        PlayerLeftCol.Width = new GridLength(1, GridUnitType.Star);
                        PlayerStackPanel.HorizontalAlignment = HorizontalAlignment.Center;
                        UpdateResponsiveLayout();
                    }, animated: true);
                };

                _rightPanelSb = closeSb;
                closeSb.Begin();
                return;
            }

            bool wasHidden = LyricsControlView.Visibility != Visibility.Visible;
            AnimatePlayerCenterShift(() =>
            {
                PlayerLeftCol.Width = new GridLength(1, GridUnitType.Auto);
                PlayerRightCol.Width = new GridLength(1, GridUnitType.Star);
                PlayerStackPanel.HorizontalAlignment = HorizontalAlignment.Left;
                LyricsControlView.Visibility = Visibility.Visible;

                SyncLyricsSubVisibility();
                if (_rightPanelMode == RightPanelMode.Queue)
                    _ = RefreshFullScreenQueueAsync();

                UpdateResponsiveLayout();
            }, animated: animated && wasHidden);

            if (!animated)
            {
                LyricsControlView.Opacity = 1;
                if (RightPanelTransform != null) RightPanelTransform.TranslateX = 0;
                return;
            }

            double fromX = wasHidden ? 44.0 : 28.0;
            LyricsControlView.Opacity = 1;
            if (RightPanelTransform != null) RightPanelTransform.TranslateX = 0;

            var openSb = new Storyboard();
            var openDur = TimeSpan.FromMilliseconds(wasHidden ? 310 : 240);
            var openEase = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };

            var opIn = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(wasHidden ? 240 : 200), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Storyboard.SetTarget(opIn, LyricsControlView);
            Storyboard.SetTargetProperty(opIn, "Opacity");
            openSb.Children.Add(opIn);

            if (RightPanelTransform != null)
            {
                var slideIn = new DoubleAnimation { From = fromX, To = 0, Duration = openDur, EasingFunction = openEase };
                Storyboard.SetTarget(slideIn, RightPanelTransform);
                Storyboard.SetTargetProperty(slideIn, "TranslateX");
                openSb.Children.Add(slideIn);
            }

            _rightPanelSb = openSb;
            openSb.Begin();
        }

        private static ImageSource? CreateQueueCoverImage(VkNet.Model.Attachments.Audio audio)
        {
            var thumb = audio?.Album?.Thumb ?? audio?.Thumb;
            string? cover = thumb?.Photo270
                ?? thumb?.Photo300
                ?? thumb?.Photo600
                ?? thumb?.Photo135
                ?? thumb?.Photo68
                ?? thumb?.Photo34;

            if (!string.IsNullOrEmpty(cover) && Uri.TryCreate(cover, UriKind.Absolute, out var uri))
            {
                return new BitmapImage(uri) { DecodePixelWidth = 88 };
            }
            return null;
        }

        private void RenderFullScreenQueueSlots(List<IVKGetAudio.QueueSlot> slots)
        {
            var accent = _currentCoverAccentColor;
            var items = new List<FullScreenQueueItem>(slots.Count);
            int currentOffset = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var ext = slot.Track;
                var audio = ext?.audio;
                bool isPlaceholder = audio == null;
                bool isUnavailable = !isPlaceholder && VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(ext);
                bool isCurrent = slot.RelativeOffset == 0;
                if (isCurrent) currentOffset = i;
                bool isPast = slot.RelativeOffset < 0;

                string artistText = audio?.Artist ?? $"Трек #{slot.RealIndex + 1}";
                if (isUnavailable)
                {
                    artistText = string.IsNullOrEmpty(artistText) ? "недоступен" : $"{artistText} • недоступен";
                }

                items.Add(new FullScreenQueueItem
                {
                    RealIndex = slot.RealIndex,
                    Track = ext,
                    IsPlaceholder = isPlaceholder,
                    IsCurrent = isCurrent,
                    Title = audio?.Title ?? "Загрузка трека...",
                    Artist = artistText,
                    CoverImage = audio != null ? CreateQueueCoverImage(audio) : null,
                    RowOpacity = isPlaceholder ? 0.58 : (isUnavailable ? 0.42 : 1.0),
                    IndexDisplay = isCurrent ? "Сейчас" : (slot.RelativeOffset > 0 ? $"+{slot.RelativeOffset}" : $"{slot.RelativeOffset}"),
                    RowBackground = new SolidColorBrush(isCurrent
                        ? Windows.UI.Color.FromArgb(0x2E, accent.R, accent.G, accent.B)
                        : Windows.UI.Color.FromArgb(isPast ? (byte)0x08 : (byte)0x12, 0xFF, 0xFF, 0xFF)),
                    HoverRowBackground = new SolidColorBrush(isCurrent
                        ? Windows.UI.Color.FromArgb(0x4A, (byte)(accent.R * 0.68), (byte)(accent.G * 0.68), (byte)(accent.B * 0.68))
                        : Windows.UI.Color.FromArgb(0x36, 0x00, 0x00, 0x00)),
                    RowBorderBrush = new SolidColorBrush(isCurrent
                        ? Windows.UI.Color.FromArgb(0x88, accent.R, accent.G, accent.B)
                        : Windows.UI.Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                    TitleBrush = new SolidColorBrush(isCurrent
                        ? Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF)
                        : Windows.UI.Color.FromArgb(isPast ? (byte)0x90 : (byte)0xE8, 0xFF, 0xFF, 0xFF))
                });

                if (isCurrent)
                {
                    var manualSnap = VK_UI3.Services.MediaPlayerService.GetManualQueueSnapshot();
                    for (int m = 0; m < manualSnap.Count; m++)
                    {
                        var mExt = manualSnap[m];
                        var mAudio = mExt?.audio;
                        if (mAudio == null) continue;
                        items.Add(new FullScreenQueueItem
                        {
                            RealIndex = -1,
                            ManualQueueIndex = m,
                            Track = mExt,
                            IsPlaceholder = false,
                            IsCurrent = false,
                            Title = mAudio.Title ?? "Трек",
                            Artist = mAudio.Artist ?? "",
                            CoverImage = CreateQueueCoverImage(mAudio),
                            RowOpacity = 1.0,
                            IndexDisplay = m == 0 ? "Следующий" : $"Очередь #{m + 1}",
                            RowBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(0x1E, accent.R, accent.G, accent.B)),
                            HoverRowBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(0x38, accent.R, accent.G, accent.B)),
                            RowBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0x55, accent.R, accent.G, accent.B)),
                            TitleBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF))
                        });
                    }
                }
            }

            _currentQueueItems = items;
            FullScreenQueueList.ItemsSource = items;
            if (FullScreenQueueSubtitle != null)
            {
                string mode = SettingsTable.GetSetting("playNext")?.settingValue ?? "RepeatAll";
                string modeLabel = mode == "Shuffle" ? "перемешано" : (mode == "RepeatOne" ? "повтор трека" : "по порядку");
                int totalUpcoming = Math.Max(0, items.Count - 1 - currentOffset);
                FullScreenQueueSubtitle.Text = totalUpcoming > 0
                    ? $"Далее: {totalUpcoming} ({modeLabel})"
                    : $"Текущий трек ({modeLabel})";
            }
        }

        private async Task RefreshFullScreenQueueAsync()
        {
            if (FullScreenQueueList == null) return;
            Interlocked.Increment(ref _queueRefreshVersion);

            var iVK = VK_UI3.Services.MediaPlayerService.iVKGetAudio;
            if (iVK == null)
            {
                _currentQueueItems.Clear();
                FullScreenQueueList.ItemsSource = null;
                if (FullScreenQueueSubtitle != null) FullScreenQueueSubtitle.Text = "Очередь пуста";
                return;
            }

            try
            {
                // 1. Мгновенный рендер окна из 40 слотов (0 мс: готовые треки + скелетоны)
                var slots = iVK.GetQueueWindowSlots(IVKGetAudio.ShuffleRollingWindowSize);
                if (slots.Count == 0 && VK_UI3.Services.MediaPlayerService.PlayingTrack?.audio != null)
                {
                    slots.Add(new IVKGetAudio.QueueSlot
                    {
                        RealIndex = VK_UI3.Services.MediaPlayerService.PlayingTrack.NumberInList ?? 0,
                        RelativeOffset = 0,
                        Track = VK_UI3.Services.MediaPlayerService.PlayingTrack
                    });
                }

                RenderFullScreenQueueSlots(slots);

                // 2. Пакетная догрузка недостающих слотов пачками по 20 через execute (обновит строки на месте)
                if (slots.Any(s => s.Track == null))
                {
                    await iVK.EnsureUpcomingBufferAsync(IVKGetAudio.ShuffleRollingWindowSize, forceFullWindow: true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Queue load error: {ex.Message}");
            }
        }

        private static Border? FindQueueOverlayByTag(DependencyObject root, string tag)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is Border b && Equals(b.Tag, tag))
                    return b;
                var nested = FindQueueOverlayByTag(child, tag);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        private static void AnimateQueueRowHover(Border rowBorder, bool hovered, bool isCurrent, Brush targetBg)
        {
            rowBorder.Background = targetBg;

            if (rowBorder.RenderTransform is TranslateTransform tt)
            {
                var sb = new Storyboard();
                var anim = new DoubleAnimation
                {
                    To = hovered ? 5.0 : 0.0,
                    Duration = TimeSpan.FromMilliseconds(160),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                Storyboard.SetTarget(anim, tt);
                Storyboard.SetTargetProperty(anim, "X");
                sb.Children.Add(anim);
                sb.Begin();
            }

            var overlay = FindQueueOverlayByTag(rowBorder, "PlayOverlay");
            if (overlay != null)
            {
                if (hovered && overlay.Child is FontIcon icon)
                {
                    bool isPlayingCurrent = isCurrent &&
                        VK_UI3.Services.MediaPlayerService.MediaPlayer?.PlaybackSession?.PlaybackState == MediaPlaybackState.Playing;
                    icon.Glyph = isPlayingCurrent ? "\uE769" : "\uE768";
                }
                var sb = new Storyboard();
                var anim = new DoubleAnimation
                {
                    To = hovered ? 0.85 : 0.0,
                    Duration = TimeSpan.FromMilliseconds(160),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                Storyboard.SetTarget(anim, overlay);
                Storyboard.SetTargetProperty(anim, "Opacity");
                sb.Children.Add(anim);
                sb.Begin();
            }
        }

        private void FullScreenQueueItem_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border border && border.DataContext is FullScreenQueueItem item)
            {
                AnimateQueueRowHover(border, true, item.IsCurrent, item.HoverRowBackground);
            }
        }

        private void FullScreenQueueItem_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border border && border.DataContext is FullScreenQueueItem item)
            {
                AnimateQueueRowHover(border, false, item.IsCurrent, item.RowBackground);
            }
        }

        private void FsQueueMoveUp_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FullScreenQueueItem item && item.ManualQueueIndex > 0)
            {
                VK_UI3.Services.MediaPlayerService.MoveManualQueueItem(item.ManualQueueIndex, item.ManualQueueIndex - 1);
                _ = RefreshFullScreenQueueAsync();
            }
        }

        private void FsQueueMoveDown_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FullScreenQueueItem item && item.ManualQueueIndex >= 0)
            {
                VK_UI3.Services.MediaPlayerService.MoveManualQueueItem(item.ManualQueueIndex, item.ManualQueueIndex + 1);
                _ = RefreshFullScreenQueueAsync();
            }
        }

        private void FsQueueRemove_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FullScreenQueueItem item && item.ManualQueueIndex >= 0)
            {
                VK_UI3.Services.MediaPlayerService.RemoveFromManualQueue(item.ManualQueueIndex);
                _ = RefreshFullScreenQueueAsync();
            }
        }

        private static Button? FindFsQueueAncestorButton(DependencyObject obj)
        {
            while (obj != null)
            {
                if (obj is Button b) return b;
                obj = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(obj);
            }
            return null;
        }

        private void FullScreenQueueItem_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (e.OriginalSource is DependencyObject src && FindFsQueueAncestorButton(src) != null)
                return;
            if ((sender as FrameworkElement)?.DataContext is FullScreenQueueItem item)
            {
                if (item.IsCurrent && VK_UI3.Services.MediaPlayerService.MediaPlayer != null)
                {
                    var mp = VK_UI3.Services.MediaPlayerService.MediaPlayer;
                    if (mp.PlaybackSession?.PlaybackState == MediaPlaybackState.Playing)
                        mp.Pause();
                    else
                        mp.Play();
                    return;
                }

                if (item.ManualQueueIndex >= 0)
                {
                    _ = VK_UI3.Services.MediaPlayerService.PlayManualQueueItemAsync(item.ManualQueueIndex);
                    return;
                }

                if (item.Track != null)
                    VK_UI3.Services.MediaPlayerService.iVKGetAudio?.PlayFromQueueTrack(item.Track);
                else if (item.RealIndex >= 0)
                    VK_UI3.Services.MediaPlayerService.iVKGetAudio?.PlayFromQueueRealIndex(item.RealIndex);
            }
        }

        private void ApplyNextTrackCardLiquidGlass()
        {
            if (NextTrackCard == null) return;
            if (VK_UI3.Services.DynamicAccentService.IsLiquidGlassEnabled())
            {
                double intensity = VK_UI3.Services.DynamicAccentService.GetLiquidGlassIntensity() / 100.0;
                byte bgAlpha = (byte)Math.Clamp((int)(42 + 46 * intensity), 28, 110);
                byte rimAlpha = (byte)Math.Clamp((int)(55 + 75 * intensity), 35, 145);
                NextTrackCard.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(bgAlpha, 28, 30, 36));
                NextTrackCard.BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(rimAlpha, 255, 255, 255));
            }
            else
            {
                NextTrackCard.ClearValue(Border.BackgroundProperty);
                NextTrackCard.ClearValue(Border.BorderBrushProperty);
            }
        }

        private void UpdateResponsiveLayout()
        {
            if (CoverRootGrid == null) return;

            double w = ActualWidth > 10 ? ActualWidth : (MainWindow.mainWindow?.Bounds.Width ?? 1280);
            double h = ActualHeight > 10 ? ActualHeight : (MainWindow.mainWindow?.Bounds.Height ?? 800);
            if (w <= 10) w = 1280;
            if (h <= 10) h = 800;

            bool panelOpen = _rightPanelMode != RightPanelMode.None;
            double maxByHeight = h - 305.0;
            double maxByWidth = panelOpen ? (w - 120.0) * 0.42 : (w - 110.0) * 0.62;
            double coverSize = Math.Round(Math.Clamp(Math.Min(maxByHeight, maxByWidth), 210.0, 500.0));
            _currentCoverSize = coverSize;

            CoverRootGrid.Width = coverSize;
            CoverRootGrid.Height = coverSize;

            if (CoverShadowBorder != null)
            {
                CoverShadowBorder.Width = Math.Max(100, coverSize - 4);
                CoverShadowBorder.Height = Math.Max(100, coverSize - 4);
            }
            if (CoverImageBorder != null)
            {
                CoverImageBorder.Width = coverSize;
                CoverImageBorder.Height = coverSize;
            }
            if (CoverSlideClipGrid != null)
            {
                CoverSlideClipGrid.Width = coverSize;
                CoverSlideClipGrid.Height = coverSize;
            }
            if (CoverSlideClipRect != null)
            {
                CoverSlideClipRect.Rect = new Windows.Foundation.Rect(0, 0, coverSize, coverSize);
            }
            if (CoverImage != null)
            {
                CoverImage.Width = coverSize + 2;
                CoverImage.Height = coverSize + 2;
            }
            if (CoverImageOld != null)
            {
                CoverImageOld.Width = coverSize + 2;
                CoverImageOld.Height = coverSize + 2;
            }
            if (CoverPulseRing != null)
            {
                CoverPulseRing.Width = coverSize + 6;
                CoverPulseRing.Height = coverSize + 6;
            }
            if (CoverBassGlowBorder != null)
            {
                CoverBassGlowBorder.Width = coverSize + 28;
                CoverBassGlowBorder.Height = coverSize + 28;
            }
            if (CoverHoverOverlay != null)
            {
                double overlayScale = coverSize / 500.0;
                CoverHoverOverlay.Width = 500;
                CoverHoverOverlay.Height = 500;
                CoverHoverOverlay.HorizontalAlignment = HorizontalAlignment.Left;
                CoverHoverOverlay.VerticalAlignment = VerticalAlignment.Top;
                CoverHoverOverlay.RenderTransformOrigin = new Windows.Foundation.Point(0, 0);
                CoverHoverOverlay.RenderTransform = new ScaleTransform { ScaleX = overlayScale, ScaleY = overlayScale };
            }

            double scale = coverSize / 500.0;
            if (PlayerStackPanel != null)
            {
                PlayerStackPanel.Width = coverSize;
                PlayerStackPanel.Spacing = coverSize < 340 ? 8 : (coverSize < 420 ? 11 : 14);
            }
            if (TrackNameScroll != null)
                TrackNameScroll.MaxWidth = Math.Max(130, coverSize - 56);
            if (ArtistNameScroll != null)
                ArtistNameScroll.MaxWidth = coverSize;
            if (TrackName != null)
                TrackName.FontSize = Math.Round(Math.Clamp(32.0 * Math.Pow(scale, 0.52), 18, 32));
            if (ArtistName != null)
                ArtistName.FontSize = Math.Round(Math.Clamp(22.0 * Math.Pow(scale, 0.52), 13, 22));
            if (VisualizerCanvas != null)
            {
                VisualizerCanvas.Width = coverSize;
                VisualizerCanvas.MaxWidth = coverSize;
                LayoutVisualizerBars(coverSize);
            }
        }

        private void LayoutVisualizerBars(double containerWidth)
        {
            if (!_isVisualizerInitialized) return;
            double barWidth = Math.Max(3.2, 9.0 * (containerWidth / 500.0));
            double spacing = Math.Max(1.4, 4.0 * (containerWidth / 500.0));
            double totalWidth = VISUALIZER_BAR_COUNT * barWidth + (VISUALIZER_BAR_COUNT - 1) * spacing;
            double startX = Math.Max(0, (containerWidth - totalWidth) / 2.0);
            for (int i = 0; i < VISUALIZER_BAR_COUNT; i++)
            {
                var rect = _visualizerBars[i];
                if (rect == null) continue;
                rect.Width = barWidth;
                Canvas.SetLeft(rect, startX + i * (barWidth + spacing));
            }
        }

        private VK_UI3.Controls.AudioControlFlyOut _trackFlyout = null;
        private async void CoverMoreBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_trackFlyout == null)
                {
                    _trackFlyout = new VK_UI3.Controls.AudioControlFlyOut { IsPlayerBar = true };
                }
                var track = await GetTrackDataAsync();
                if (track != null)
                {
                    _trackFlyout.dataTrack = track;
                    _trackFlyout.ShowAt(CoverMoreBtn, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions
                    {
                        Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.TopEdgeAlignedLeft
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] CoverMoreBtn error: {ex.Message}");
            }
        }

        private bool _isCurrentTrackLiked = false;

        private async void CoverLikeBtn_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var track = await GetTrackDataAsync();
                if (track?.audio == null) return;

                long myId = DB.AccountsDB.activeAccount?.id ?? 0;
                bool isCurrentlyLiked = track.IsLikedOverride ?? (myId != 0 && track.audio.OwnerId == myId);
                bool willBeLiked = !isCurrentlyLiked;

                // Блокируем кнопку пока ждём ответ
                if (CoverLikeBtn != null) CoverLikeBtn.IsEnabled = false;

                // В фоновом потоке выполняем запрос к VK API, UI меняем ТОЛЬКО после ответа
                _ = Task.Run(async () =>
                {
                    bool success = await TrackActionHelper.ToggleLikeAsync(track, willBeLiked);
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        if (CoverLikeBtn != null) CoverLikeBtn.IsEnabled = true;

                        bool nowLiked = track.IsLikedOverride ?? (myId != 0 && track.audio.OwnerId == myId);
                        _isCurrentTrackLiked = nowLiked;

                        if (CoverLikeIcon != null)
                        {
                            CoverLikeIcon.Glyph = nowLiked ? "\uEB52" : "\uEB51";
                            CoverLikeIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
                        }
                        ToolTipService.SetToolTip(CoverLikeBtn, nowLiked ? "Удалить из моей музыки" : "Добавить в мою музыку");
                    });
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Like error: {ex.Message}");
            }
        }

        private async Task UpdateLikeStateAsync()
        {
            try
            {
                var track = await GetTrackDataAsync();
                if (track?.audio == null || CoverLikeIcon == null) return;

                long myId = DB.AccountsDB.activeAccount?.id ?? 0;
                _isCurrentTrackLiked = track.IsLikedOverride ?? (myId != 0 && track.audio.OwnerId == myId);

                CoverLikeIcon.Glyph = _isCurrentTrackLiked ? "\uEB52" : "\uEB51";
                CoverLikeIcon.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
                ToolTipService.SetToolTip(CoverLikeBtn, _isCurrentTrackLiked ? "Удалить из моей музыки" : "Добавить в мою музыку");
            }
            catch { }
        }
        #endregion

        #region Audio Visualizer
        private const int VISUALIZER_BAR_COUNT = 36;
        private readonly Microsoft.UI.Xaml.Shapes.Rectangle[] _visualizerBars = new Microsoft.UI.Xaml.Shapes.Rectangle[VISUALIZER_BAR_COUNT];
        private readonly double[] _barHeights = new double[VISUALIZER_BAR_COUNT];
        private readonly double[] _targetHeights = new double[VISUALIZER_BAR_COUNT];
        private readonly float[] _spectrumData = new float[VISUALIZER_BAR_COUNT];
        private bool _isVisualizerInitialized = false;
        private Windows.UI.Color _currentCoverAccentColor = Windows.UI.Color.FromArgb(230, 235, 235, 235);

        private void InitializeVisualizer()
        {
            if (_isVisualizerInitialized || VisualizerCanvas == null) return;

            VisualizerCanvas.Children.Clear();
            double barWidth = 9.0;
            double spacing = 4.0;
            double totalWidth = VISUALIZER_BAR_COUNT * barWidth + (VISUALIZER_BAR_COUNT - 1) * spacing;
            double startX = Math.Max(0, (500.0 - totalWidth) / 2.0);

            for (int i = 0; i < VISUALIZER_BAR_COUNT; i++)
            {
                var rect = new Microsoft.UI.Xaml.Shapes.Rectangle
                {
                    Width = barWidth,
                    Height = 3,
                    RadiusX = 3,
                    RadiusY = 3,
                    Fill = GetVisualizerBarBrush(i),
                    IsHitTestVisible = false
                };

                Canvas.SetLeft(rect, startX + i * (barWidth + spacing));
                Canvas.SetTop(rect, 61);
                VisualizerCanvas.Children.Add(rect);
                _visualizerBars[i] = rect;
                _barHeights[i] = 3;
                _targetHeights[i] = 3;
            }

            _isVisualizerInitialized = true;
            UpdateVisualizerVisibility();
        }

        public Brush GetVisualizerBarBrush(int i)
        {
            var colorMode = SettingsTable.GetSetting("visualizer_color_mode")?.settingValue ?? "0";
            if (colorMode == "1")
            {
                byte alpha = (byte)(170 + Math.Min(80, i * 2));
                return new SolidColorBrush(Windows.UI.Color.FromArgb(alpha, _currentCoverAccentColor.R, _currentCoverAccentColor.G, _currentCoverAccentColor.B));
            }
            else
            {
                byte alpha = (byte)(160 + Math.Min(70, i * 2));
                return new SolidColorBrush(Windows.UI.Color.FromArgb(alpha, 235, 235, 235));
            }
        }

        public void UpdateVisualizerColors()
        {
            if (!_isVisualizerInitialized || VisualizerCanvas == null) return;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                for (int i = 0; i < VISUALIZER_BAR_COUNT; i++)
                {
                    if (_visualizerBars[i] != null)
                    {
                        _visualizerBars[i].Fill = GetVisualizerBarBrush(i);
                    }
                }
            });
        }

        public void UpdateVisualizerVisibility()
        {
            if (VisualizerCanvas == null) return;
            var setting = SettingsTable.GetSetting("visualizer_enabled")?.settingValue ?? "1";
            VisualizerCanvas.Visibility = setting == "1" ? Visibility.Visible : Visibility.Collapsed;
        }

        private int _visualizerStyle = 0; // 0 = Столбики, 1 = Волна, 2 = Пульс обложки
        private double _pulseLevel = 0;
        private readonly System.Diagnostics.Stopwatch _vizStopwatch = new();
        private double _lastVizTimeSec = 0;
        private SolidColorBrush? _cachedPulseRingBrush;
        private RadialGradientBrush? _cachedBassGlowBrush;
        private Windows.UI.Color _cachedPulseRingColor;
        private double _targetTiltX = 0;
        private double _targetTiltY = 0;
        private double _currentTiltX = 0;
        private double _currentTiltY = 0;
        private double _fsAmbientPhase = 0;
        private double _fsAmbientBass = 0;
        private Windows.UI.Color _fsLastAmbientColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
        private double _fsLastAmbientIntensity = -1;
        private string _fsLastAmbientStyle = "";

        public void ApplyVisualizerStyleUi()
        {
            if (int.TryParse(SettingsTable.GetSetting("fullScreenVisualizerStyle", "0")?.settingValue, out int savedStyle))
            {
                _visualizerStyle = Math.Clamp(savedStyle, 0, 1);
            }

            bool isVizEnabled = (SettingsTable.GetSetting("visualizer_enabled", "1")?.settingValue ?? "1") != "0";
            if (VisualizerCanvas != null)
            {
                VisualizerCanvas.Visibility = isVizEnabled ? Visibility.Visible : Visibility.Collapsed;
            }
            string coverBeatStyle = VK_UI3.Services.DynamicAccentService.GetFullScreenCoverBeatStyle();
            bool bassGlowEnabled = VK_UI3.Services.DynamicAccentService.IsFullScreenBassGlowEnabled();
            if (CoverPulseRing != null && !bassGlowEnabled && coverBeatStyle == "off")
            {
                CoverPulseRing.Opacity = 0;
                if (CoverBassGlowBorder != null) CoverBassGlowBorder.Opacity = 0;
                if (CoverPulseScale != null)
                {
                    CoverPulseScale.ScaleX = 1.0;
                    CoverPulseScale.ScaleY = 1.0;
                }
            }
        }

        private static RadialGradientBrush CreateFsRadialBlobBrush(Windows.UI.Color color, byte centerAlpha)
        {
            var brush = new RadialGradientBrush
            {
                Center = new Windows.Foundation.Point(0.5, 0.5),
                GradientOrigin = new Windows.Foundation.Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(centerAlpha, color.R, color.G, color.B), Offset = 0.0 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.72), color.R, color.G, color.B), Offset = 0.22 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.42), color.R, color.G, color.B), Offset = 0.46 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.18), color.R, color.G, color.B), Offset = 0.70 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.05), color.R, color.G, color.B), Offset = 0.88 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, color.R, color.G, color.B), Offset = 1.0 });
            return brush;
        }

        private static string FormatFsTime(TimeSpan t)
        {
            if (t.TotalSeconds < 0) t = TimeSpan.Zero;
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        private readonly float[] _tenBandFlux = new float[VK_UI3.Services.AudioVisualizerService.EQ_BANDS];
        private static readonly double[] _bandDirX = CreateBandDirections(true);
        private static readonly double[] _bandDirY = CreateBandDirections(false);
        private double _fluidX, _fluidY, _fluidVelX, _fluidVelY;
        private double _lastVizFrameSec = 0;

        private static double[] CreateBandDirections(bool isX)
        {
            var arr = new double[VK_UI3.Services.AudioVisualizerService.EQ_BANDS];
            for (int i = 0; i < arr.Length; i++)
            {
                double angle = i * (2.0 * Math.PI / arr.Length);
                arr[i] = isX ? Math.Cos(angle) : Math.Sin(angle);
            }
            return arr;
        }

        private void ResetCoverFluidTransform()
        {
            _fluidX = 0;
            _fluidY = 0;
            _fluidVelX = 0;
            _fluidVelY = 0;
            if (CoverPulseScale != null)
            {
                CoverPulseScale.ScaleX = 1.0;
                CoverPulseScale.ScaleY = 1.0;
                CoverPulseScale.SkewX = 0.0;
                CoverPulseScale.SkewY = 0.0;
                CoverPulseScale.TranslateX = 0.0;
                CoverPulseScale.TranslateY = 0.0;
            }
        }

        private void UpdateFullScreenAmbientFrame(double dt, string style, bool isPlaying, float beatKick = 0f)
        {
            if (FsAmbientGlowContainer == null) return;
            if (style == "off")
            {
                if (FsAmbientGlowContainer.Visibility != Visibility.Collapsed)
                    FsAmbientGlowContainer.Visibility = Visibility.Collapsed;
                return;
            }

            if (FsAmbientGlowContainer.Visibility != Visibility.Visible)
                FsAmbientGlowContainer.Visibility = Visibility.Visible;

            double intensity = VK_UI3.Services.DynamicAccentService.GetMainAmbientIntensity() / 100.0;
            double sizeScale = VK_UI3.Services.DynamicAccentService.GetMainAmbientSize() / 100.0;
            double speedScale = VK_UI3.Services.DynamicAccentService.GetMainAmbientSpeed() / 100.0;

            bool isWave = style == "wave";
            if (FsAmbientWaveRect != null)
                FsAmbientWaveRect.Visibility = isWave ? Visibility.Visible : Visibility.Collapsed;
            if (FsAmbientBlob1 != null)
                FsAmbientBlob1.Visibility = isWave ? Visibility.Collapsed : Visibility.Visible;
            if (FsAmbientBlob2 != null)
                FsAmbientBlob2.Visibility = (!isWave && style != "aura") ? Visibility.Visible : Visibility.Collapsed;
            if (FsAmbientBlob3 != null)
                FsAmbientBlob3.Visibility = (!isWave && (style == "blobs" || style == "bass")) ? Visibility.Visible : Visibility.Collapsed;

            var c = _currentCoverAccentColor;
            if (Math.Abs(c.R - _fsLastAmbientColor.R) >= 2 ||
                Math.Abs(c.G - _fsLastAmbientColor.G) >= 2 ||
                Math.Abs(c.B - _fsLastAmbientColor.B) >= 2 ||
                Math.Abs(intensity - _fsLastAmbientIntensity) >= 0.02 ||
                style != _fsLastAmbientStyle)
            {
                _fsLastAmbientColor = c;
                _fsLastAmbientIntensity = intensity;
                _fsLastAmbientStyle = style;

                var c2 = VK_UI3.Services.DynamicAccentService.ShiftHue(c, 0.12, 1.08, 0.02);
                var c3 = VK_UI3.Services.DynamicAccentService.ShiftHue(c, -0.12, 1.05, -0.02);
                byte a1 = (byte)Math.Clamp((int)(120 * intensity), 8, 180);
                byte a2 = (byte)Math.Clamp((int)(100 * intensity), 6, 155);
                byte a3 = (byte)Math.Clamp((int)(90 * intensity), 5, 140);

                if (isWave && FsAmbientWaveRect != null)
                {
                    var wb = new LinearGradientBrush
                    {
                        StartPoint = new Windows.Foundation.Point(0, 0),
                        EndPoint = new Windows.Foundation.Point(1, 1)
                    };
                    wb.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(a1 * 0.85), c.R, c.G, c.B), Offset = 0.0 });
                    wb.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(a2, c2.R, c2.G, c2.B), Offset = 0.35 });
                    wb.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(a3, c3.R, c3.G, c3.B), Offset = 0.70 });
                    wb.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(a1 * 0.65), c.R, c.G, c.B), Offset = 1.0 });
                    FsAmbientWaveRect.Fill = wb;
                }
                else
                {
                    if (FsAmbientBlob1 != null) FsAmbientBlob1.Fill = CreateFsRadialBlobBrush(c, a1);
                    if (FsAmbientBlob2 != null) FsAmbientBlob2.Fill = CreateFsRadialBlobBrush(c2, a2);
                    if (FsAmbientBlob3 != null) FsAmbientBlob3.Fill = CreateFsRadialBlobBrush(c3, a3);
                }
            }

            _fsAmbientPhase += dt * speedScale;
            double t = _fsAmbientPhase;

            if (style == "aura")
            {
                FsAmbientGlowContainer.Opacity = 1.0;
                double breath = sizeScale * (1.15 + 0.12 * Math.Sin(t * 0.65));
                if (FsAmbientBlob1Transform != null)
                {
                    FsAmbientBlob1Transform.ScaleX = breath;
                    FsAmbientBlob1Transform.ScaleY = breath;
                    FsAmbientBlob1Transform.TranslateX = 28 * Math.Sin(t * 0.3);
                    FsAmbientBlob1Transform.TranslateY = 20 * Math.Cos(t * 0.35);
                }
            }
            else if (style == "blobs")
            {
                FsAmbientGlowContainer.Opacity = 1.0;
                if (FsAmbientBlob1Transform != null)
                {
                    FsAmbientBlob1Transform.TranslateX = -220 + 260 * Math.Sin(t * 0.32);
                    FsAmbientBlob1Transform.TranslateY = -140 + 180 * Math.Cos(t * 0.25);
                    double s1 = sizeScale * (1.0 + 0.12 * Math.Sin(t * 0.45));
                    FsAmbientBlob1Transform.ScaleX = s1;
                    FsAmbientBlob1Transform.ScaleY = s1;
                }
                if (FsAmbientBlob2Transform != null)
                {
                    FsAmbientBlob2Transform.TranslateX = 220 + 240 * Math.Cos(t * 0.28);
                    FsAmbientBlob2Transform.TranslateY = -80 + 200 * Math.Sin(t * 0.34);
                    double s2 = sizeScale * (0.95 + 0.14 * Math.Cos(t * 0.39));
                    FsAmbientBlob2Transform.ScaleX = s2;
                    FsAmbientBlob2Transform.ScaleY = s2;
                }
                if (FsAmbientBlob3Transform != null)
                {
                    FsAmbientBlob3Transform.TranslateX = 250 * Math.Sin(t * 0.23 + 1.6);
                    FsAmbientBlob3Transform.TranslateY = 180 + 150 * Math.Cos(t * 0.29);
                    double s3 = sizeScale * (1.05 + 0.11 * Math.Sin(t * 0.37 + 0.9));
                    FsAmbientBlob3Transform.ScaleX = s3;
                    FsAmbientBlob3Transform.ScaleY = s3;
                }
            }
            else if (style == "bass")
            {
                double bass = isPlaying ? Math.Clamp(beatKick, 0f, 1f) : 0;
                double attack = 1.0 - Math.Exp(-32.0 * dt);
                double release = 1.0 - Math.Exp(-9.5 * dt);
                _fsAmbientBass = bass > _fsAmbientBass
                    ? _fsAmbientBass + (bass - _fsAmbientBass) * attack
                    : _fsAmbientBass - (_fsAmbientBass - bass) * release;
                double pulse = Math.Clamp(_fsAmbientBass, 0, 1);
                FsAmbientGlowContainer.Opacity = Math.Clamp(0.28 + pulse * 0.72, 0.25, 1.0);

                if (FsAmbientBlob1Transform != null)
                {
                    double s1 = sizeScale * (0.78 + pulse * 0.75);
                    FsAmbientBlob1Transform.ScaleX = s1;
                    FsAmbientBlob1Transform.ScaleY = s1;
                    FsAmbientBlob1Transform.TranslateX = -180 + 140 * Math.Sin(t * 0.38);
                }
                if (FsAmbientBlob2Transform != null)
                {
                    double s2 = sizeScale * (0.74 + pulse * 0.68);
                    FsAmbientBlob2Transform.ScaleX = s2;
                    FsAmbientBlob2Transform.ScaleY = s2;
                    FsAmbientBlob2Transform.TranslateX = 180 + 140 * Math.Cos(t * 0.33);
                }
                if (FsAmbientBlob3Transform != null)
                {
                    double s3 = sizeScale * (0.82 + pulse * 0.80);
                    FsAmbientBlob3Transform.ScaleX = s3;
                    FsAmbientBlob3Transform.ScaleY = s3;
                }
            }
            else if (style == "wave" && FsAmbientWaveTransform != null)
            {
                FsAmbientGlowContainer.Opacity = 1.0;
                double ws = Math.Max(1.35, 1.25 * sizeScale);
                FsAmbientWaveTransform.ScaleX = ws + 0.14 * Math.Sin(t * 0.45);
                FsAmbientWaveTransform.ScaleY = ws + 0.14 * Math.Cos(t * 0.52);
                FsAmbientWaveTransform.TranslateX = 140 * Math.Sin(t * 0.35);
                FsAmbientWaveTransform.TranslateY = 80 * Math.Cos(t * 0.28);
            }
        }

        private void UpdateVisualizerFrame()
        {
            if (!_vizStopwatch.IsRunning)
            {
                _vizStopwatch.Start();
                _lastVizTimeSec = 0;
                _lastVizFrameSec = 0;
            }
            double nowSec = _vizStopwatch.Elapsed.TotalSeconds;
            if (nowSec - _lastVizFrameSec < 0.0155) return; // ~60 FPS кап для экономии ЦП
            double dt = Math.Clamp(nowSec - _lastVizTimeSec, 0.001, 0.1);
            _lastVizTimeSec = nowSec;
            _lastVizFrameSec = nowSec;
            double frames60 = dt * 60.0;

            if (!_isVisualizerInitialized || VisualizerCanvas == null)
                return;

            bool isVizEnabled = (SettingsTable.GetSetting("visualizer_enabled", "1")?.settingValue ?? "1") != "0";
            bool bassGlowEnabled = VK_UI3.Services.DynamicAccentService.IsFullScreenBassGlowEnabled();
            string coverBeatStyle = VK_UI3.Services.DynamicAccentService.GetFullScreenCoverBeatStyle();
            bool fsAmbientEnabled = VK_UI3.Services.DynamicAccentService.IsFullScreenAmbientEnabled();
            string fsAmbientStyle = fsAmbientEnabled ? VK_UI3.Services.DynamicAccentService.GetMainAmbientStyle() : "off";
            bool isPlaying = MediaPlayer?.PlaybackSession?.PlaybackState == MediaPlaybackState.Playing;

            float beatKick = 0f;
            bool hasCoverBeat = coverBeatStyle != "off";
            if (isPlaying && (isVizEnabled || bassGlowEnabled || hasCoverBeat || fsAmbientStyle == "bass"))
            {
                beatKick = VK_UI3.Services.AudioVisualizerService.GetBeatMetrics(_tenBandFlux);
                if (isVizEnabled)
                {
                    VK_UI3.Services.AudioVisualizerService.GetSpectrum(_spectrumData);
                }
            }
            else if (!isPlaying)
            {
                Array.Clear(_tenBandFlux, 0, _tenBandFlux.Length);
            }

            UpdateFullScreenAmbientFrame(dt, fsAmbientStyle, isPlaying, beatKick);

            double fluidTiltX = 0;
            double fluidTiltY = 0;

            if (bassGlowEnabled || hasCoverBeat)
            {
                double bass = isPlaying ? Math.Clamp(beatKick, 0f, 1f) : 0;
                double pulseAttack = 1.0 - Math.Pow(1.0 - 0.65, frames60);
                double pulseRelease = 1.0 - Math.Pow(1.0 - 0.18, frames60);
                _pulseLevel = bass > _pulseLevel
                    ? _pulseLevel + (bass - _pulseLevel) * pulseAttack
                    : _pulseLevel - (_pulseLevel - bass) * pulseRelease;

                double glowIntensity = VK_UI3.Services.DynamicAccentService.GetFullScreenBassGlowIntensity() / 100.0;
                double clampedPulse = Math.Clamp(_pulseLevel, 0, 1);

                if (CoverPulseScale != null)
                {
                    if (coverBeatStyle == "fluid10")
                    {
                        double targetX = 0;
                        double targetY = 0;
                        if (isPlaying)
                        {
                            for (int i = 0; i < VK_UI3.Services.AudioVisualizerService.EQ_BANDS; i++)
                            {
                                double w = i <= 2 ? 1.25 : (i >= 7 ? 1.15 : 1.0);
                                double v = _tenBandFlux[i] * w;
                                targetX += _bandDirX[i] * v;
                                targetY += _bandDirY[i] * v;
                            }
                            targetX = Math.Clamp(targetX * 0.85, -1.2, 1.2);
                            targetY = Math.Clamp(targetY * 0.85, -1.2, 1.2);
                        }

                        // Пружинно-вязкая физика для плавного «жидкого» отклика в стороны 10 полос
                        const double stiffness = 140.0;
                        const double damping = 14.0;
                        double ax = (targetX - _fluidX) * stiffness - _fluidVelX * damping;
                        double ay = (targetY - _fluidY) * stiffness - _fluidVelY * damping;
                        _fluidVelX += ax * dt;
                        _fluidVelY += ay * dt;
                        _fluidX = Math.Clamp(_fluidX + _fluidVelX * dt, -1.2, 1.2);
                        _fluidY = Math.Clamp(_fluidY + _fluidVelY * dt, -1.2, 1.2);

                        CoverPulseScale.TranslateX = _fluidX * 15.0 * glowIntensity;
                        CoverPulseScale.TranslateY = _fluidY * 13.0 * glowIntensity;
                        CoverPulseScale.SkewX = _fluidX * 4.2 * glowIntensity;
                        CoverPulseScale.SkewY = _fluidY * 3.6 * glowIntensity;
                        CoverPulseScale.ScaleX = 1.0 + Math.Abs(_fluidX) * 0.06 * glowIntensity + clampedPulse * 0.025 * glowIntensity;
                        CoverPulseScale.ScaleY = 1.0 + Math.Abs(_fluidY) * 0.06 * glowIntensity - Math.Abs(_fluidX) * 0.022 * glowIntensity + clampedPulse * 0.015 * glowIntensity;

                        fluidTiltY = _fluidX * 5.0 * glowIntensity;
                        fluidTiltX = -_fluidY * 5.0 * glowIntensity;
                    }
                    else if (coverBeatStyle == "stretch")
                    {
                        _fluidX = 0; _fluidY = 0; _fluidVelX = 0; _fluidVelY = 0;
                        CoverPulseScale.SkewX = 0;
                        CoverPulseScale.SkewY = 0;
                        CoverPulseScale.TranslateX = 0;
                        CoverPulseScale.TranslateY = 0;
                        // Жидкое вытягивание обложки в бока под бит
                        double stretch = clampedPulse * (0.068 * glowIntensity);
                        double sway = Math.Sin(_fsAmbientPhase * 2.4) * 0.25 + 0.75;
                        CoverPulseScale.ScaleX = 1.0 + stretch * sway;
                        CoverPulseScale.ScaleY = 1.0 - stretch * 0.42;
                    }
                    else if (coverBeatStyle == "pulse")
                    {
                        _fluidX = 0; _fluidY = 0; _fluidVelX = 0; _fluidVelY = 0;
                        CoverPulseScale.SkewX = 0;
                        CoverPulseScale.SkewY = 0;
                        CoverPulseScale.TranslateX = 0;
                        CoverPulseScale.TranslateY = 0;
                        double s = 1.0 + clampedPulse * (0.032 * glowIntensity);
                        CoverPulseScale.ScaleX = s;
                        CoverPulseScale.ScaleY = s;
                    }
                    else
                    {
                        ResetCoverFluidTransform();
                    }
                }

                if (_cachedPulseRingBrush == null || _cachedPulseRingColor != _currentCoverAccentColor)
                {
                    _cachedPulseRingColor = _currentCoverAccentColor;
                    _cachedPulseRingBrush = new SolidColorBrush(_currentCoverAccentColor);
                    var gb = new RadialGradientBrush
                    {
                        Center = new Windows.Foundation.Point(0.5, 0.5),
                        GradientOrigin = new Windows.Foundation.Point(0.5, 0.5),
                        RadiusX = 0.5,
                        RadiusY = 0.5
                    };
                    gb.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(165, _currentCoverAccentColor.R, _currentCoverAccentColor.G, _currentCoverAccentColor.B), Offset = 0.72 });
                    gb.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, _currentCoverAccentColor.R, _currentCoverAccentColor.G, _currentCoverAccentColor.B), Offset = 1.0 });
                    _cachedBassGlowBrush = gb;
                }

                bool showRing = bassGlowEnabled || hasCoverBeat;
                if (CoverPulseRing != null)
                {
                    CoverPulseRing.BorderBrush = _cachedPulseRingBrush;
                    CoverPulseRing.Opacity = showRing ? Math.Clamp(clampedPulse * 1.45 * glowIntensity, 0, 0.95) : 0;
                }
                if (CoverBassGlowBorder != null)
                {
                    CoverBassGlowBorder.Background = _cachedBassGlowBrush;
                    CoverBassGlowBorder.Opacity = showRing ? Math.Clamp(clampedPulse * 1.15 * glowIntensity, 0, 0.90) : 0;
                }
            }
            else
            {
                if (CoverPulseRing != null) CoverPulseRing.Opacity = 0;
                if (CoverBassGlowBorder != null) CoverBassGlowBorder.Opacity = 0;
                ResetCoverFluidTransform();
            }

            // Плавный 3D-параллакс обложки за курсором + лёгкий наклон от fluid10
            if (CoverParallaxProjection != null)
            {
                if (!VK_UI3.Services.DynamicAccentService.IsFullScreenParallaxEnabled())
                {
                    _targetTiltX = 0;
                    _targetTiltY = 0;
                }
                double tiltFactor = 1.0 - Math.Exp(-14.0 * dt);
                _currentTiltX += (_targetTiltX - _currentTiltX) * tiltFactor;
                _currentTiltY += (_targetTiltY - _currentTiltY) * tiltFactor;
                CoverParallaxProjection.RotationX = _currentTiltX + fluidTiltX;
                CoverParallaxProjection.RotationY = _currentTiltY + fluidTiltY;
            }

            if (!isVizEnabled) return;

            if (VisualizerCanvas.Visibility != Visibility.Visible)
                return;

            double barAttack = 1.0 - Math.Pow(1.0 - 0.60, frames60);
            double barRelease = 1.0 - Math.Pow(1.0 - 0.18, frames60);

            for (int i = 0; i < VISUALIZER_BAR_COUNT; i++)
            {
                double target = 3.0;
                if (isPlaying)
                {
                    float bandValue = _spectrumData[i];
                    target = 3.0 + bandValue * 55.0; // 3.0 to 58.0 px
                }

                if (target > _barHeights[i])
                {
                    _barHeights[i] += (target - _barHeights[i]) * barAttack;
                }
                else
                {
                    _barHeights[i] -= (_barHeights[i] - target) * barRelease;
                }

                double h = Math.Clamp(_barHeights[i], 3.0, 58.0);

                var bar = _visualizerBars[i];
                if (bar != null)
                {
                    bar.Height = h;
                    if (_visualizerStyle == 1)
                    {
                        // Зеркальная волна от центра
                        bar.RadiusX = 4.5;
                        bar.RadiusY = 4.5;
                        Canvas.SetTop(bar, (64.0 - h) / 2.0);
                    }
                    else
                    {
                        bar.RadiusX = 2;
                        bar.RadiusY = 2;
                        Canvas.SetTop(bar, 64.0 - h);
                    }
                }
            }
        }
        #endregion

        private void AnimateCoverImage(string uri)
        {
            try
            {
                if (string.IsNullOrEmpty(uri))
                {
                    _coverSlideSb?.Stop();
                    CoverImage.Source = null;
                    if (CoverImageOld != null)
                    {
                        CoverImageOld.Source = null;
                        CoverImageOld.Visibility = Visibility.Collapsed;
                    }
                    BackgroundImage.Source = null;
                    CoverNote.Visibility = Visibility.Visible;
                    _lastCoverUri = null;
                    return;
                }

                CoverNote.Visibility = Visibility.Collapsed;

                if (uri == _lastCoverUri && CoverImage.Source != null)
                    return;

                _lastCoverUri = uri;

                var bitmapImage = new BitmapImage(new Uri(uri));
                BackgroundImage.Source = bitmapImage;

                var fadeInBg = new DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    Duration = TimeSpan.FromMilliseconds(450),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                Storyboard.SetTarget(fadeInBg, BackgroundImage);
                Storyboard.SetTargetProperty(fadeInBg, "Opacity");

                var bgSb = new Storyboard();
                bgSb.Children.Add(fadeInBg);
                bgSb.Begin();

                if (CoverImage.Source == null || CoverImageOld == null || CoverImageOldTranslate == null || CoverImageTranslate == null)
                {
                    CoverImage.Source = bitmapImage;
                    if (CoverImageTranslate != null) CoverImageTranslate.X = 0;
                    if (CoverImageOld != null) CoverImageOld.Visibility = Visibility.Collapsed;

                    var fadeIn = new DoubleAnimation
                    {
                        From = 0.0,
                        To = 1.0,
                        Duration = TimeSpan.FromMilliseconds(360),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(fadeIn, CoverImage);
                    Storyboard.SetTargetProperty(fadeIn, "Opacity");
                    var sbInit = new Storyboard();
                    sbInit.Children.Add(fadeIn);
                    sbInit.Begin();
                    return;
                }

                _coverSlideSb?.Stop();
                CoverImageOld.Source = CoverImage.Source;
                CoverImageOld.Opacity = 1.0;
                CoverImageOld.Visibility = Visibility.Visible;
                CoverImage.Source = bitmapImage;
                CoverImage.Opacity = 1.0;
                double slideSize = Math.Max(200, _currentCoverSize);
                CoverImageOldTranslate.X = 0;
                CoverImageTranslate.X = slideSize;

                var slideSb = new Storyboard();
                var dur = TimeSpan.FromMilliseconds(340);
                var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };

                var outAnim = new DoubleAnimation { From = 0, To = -slideSize, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(outAnim, CoverImageOldTranslate);
                Storyboard.SetTargetProperty(outAnim, "X");
                slideSb.Children.Add(outAnim);

                var inAnim = new DoubleAnimation { From = slideSize, To = 0, Duration = dur, EasingFunction = ease };
                Storyboard.SetTarget(inAnim, CoverImageTranslate);
                Storyboard.SetTargetProperty(inAnim, "X");
                slideSb.Children.Add(inAnim);

                slideSb.Completed += (_, _) =>
                {
                    if (CoverImageOld != null)
                    {
                        CoverImageOld.Visibility = Visibility.Collapsed;
                    }
                };

                _coverSlideSb = slideSb;
                slideSb.Begin();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Error in AnimateCoverImage: {ex.Message}");
                CoverImage.Source = null;
                BackgroundImage.Source = null;
                CoverNote.Visibility = Visibility.Visible;
            }
        }

        private async Task SetDataAsync()
        {
            try
            {
                var track = await GetTrackDataAsync();
                if (track?.audio == null)
                {
                    System.Diagnostics.Debug.WriteLine("[FullScreenView] CurrentTrack is null");
                    return;
                }

                _isUpdatingPositionProgrammatically = true;
                try
                {
                    PositionSlider.Maximum = track.audio.Duration;
                    PositionSlider.Value = MediaPlayer?.PlaybackSession?.Position.TotalSeconds ?? 0;
                    if (CurrentTimeText != null)
                        CurrentTimeText.Text = FormatFsTime(MediaPlayer?.PlaybackSession?.Position ?? TimeSpan.Zero);
                    if (TotalTimeText != null)
                        TotalTimeText.Text = FormatFsTime(TimeSpan.FromSeconds(Math.Max(0, track.audio.Duration)));
                }
                finally
                {
                    _isUpdatingPositionProgrammatically = false;
                }

                var thumb = await GetThumbnailAsync();
                AnimateCoverImage(thumb);
                _ = ExtractCoverAccentColorAsync(thumb);

                SetNextTrackData();

                TrackName.Text = track.audio.Title ?? "Unknown";
                ArtistName.Text = track.audio.Artist ?? "Unknown";
                if (FlacBadge != null)
                {
                    FlacBadge.Visibility = (track.audio.HasFlac) ? Visibility.Visible : Visibility.Collapsed;
                }

                UpdateRepeatIcon();
                _ = UpdateLikeStateAsync();

                if (_rightPanelMode == RightPanelMode.Queue)
                    _ = RefreshFullScreenQueueAsync();

                _ = LoadLyrics();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Error in SetDataAsync: {ex.Message}");
            }
        }

        private async Task ExtractCoverAccentColorAsync(string thumbUri)
        {
            try
            {
                if (string.IsNullOrEmpty(thumbUri))
                {
                    _currentCoverAccentColor = Windows.UI.Color.FromArgb(230, 235, 235, 235);
                    UpdateVisualizerColors();
                    return;
                }

                byte[] bytes = null;
                if (thumbUri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    bytes = await _lyricsHttpClient.GetByteArrayAsync(thumbUri);
                }
                else if (System.IO.File.Exists(thumbUri))
                {
                    bytes = await System.IO.File.ReadAllBytesAsync(thumbUri);
                }

                if (bytes != null && bytes.Length > 0)
                {
                    using var ms = new System.IO.MemoryStream(bytes);
                    using var bmp = new System.Drawing.Bitmap(ms);

                    long r = 0, g = 0, b = 0;
                    int step = Math.Max(1, bmp.Width / 10);
                    int count = 0;

                    for (int x = 0; x < bmp.Width; x += step)
                    {
                        for (int y = 0; y < bmp.Height; y += step)
                        {
                            var p = bmp.GetPixel(x, y);
                            int brightness = (p.R + p.G + p.B) / 3;
                            if (brightness > 35 && brightness < 225)
                            {
                                r += p.R;
                                g += p.G;
                                b += p.B;
                                count++;
                            }
                        }
                    }

                    if (count > 0)
                    {
                        byte avgR = (byte)Math.Clamp(r / count + 20, 0, 255);
                        byte avgG = (byte)Math.Clamp(g / count + 20, 0, 255);
                        byte avgB = (byte)Math.Clamp(b / count + 20, 0, 255);
                        _currentCoverAccentColor = Windows.UI.Color.FromArgb(230, avgR, avgG, avgB);
                    }
                }
            }
            catch
            {
                _currentCoverAccentColor = Windows.UI.Color.FromArgb(230, 235, 235, 235);
            }

            UpdateVisualizerColors();
        }

        private async void SetNextTrackData()
        {
            try
            {
                var playNext = SettingsTable.GetSetting("playNext")?.settingValue ?? "RepeatAll";
                ExtendedAudio nextTrack = null;

                if (playNext == "RepeatOne")
                {
                    // Если включен режим повтора одного трека, далее будет этот же самый трек!
                    nextTrack = VK_UI3.Services.MediaPlayerService.PlayingTrack ?? VK_UI3.Services.MediaPlayerService._trackDataThis;
                }
                else
                {
                    var manualNext = VK_UI3.Services.MediaPlayerService.PeekManualQueue();
                    if (manualNext != null && !VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(manualNext))
                    {
                        nextTrack = manualNext;
                    }
                }

                var iVK = VK_UI3.Services.MediaPlayerService.iVKGetAudio;

                if (nextTrack == null && iVK != null)
                {
                    if (iVK.shuffle && (iVK.shuffleList == null || iVK.shuffleList.Count == 0) && iVK.listAudio.Count > 0)
                    {
                        iVK.FillAndShuffleList();
                    }

                    long total = iVK.shuffle && iVK.shuffleList != null && iVK.shuffleList.Count > 0
                        ? iVK.shuffleList.Count
                        : (iVK.countTracks.HasValue && iVK.countTracks.Value > 0 ? iVK.countTracks.Value : iVK.listAudio.Count);

                    int steps = (int)Math.Min(10, Math.Max(1, total));
                    var capturedIvK = iVK;

                    for (int step = 1; step <= steps; step++)
                    {
                        long logicalIdx = total > 0
                            ? ((iVK.currentTrack ?? 0) + step) % total
                            : (iVK.currentTrack ?? 0) + step;

                        long realIdx = (iVK.shuffle && iVK.shuffleList != null && logicalIdx < iVK.shuffleList.Count)
                            ? iVK.shuffleList[(int)logicalIdx]
                            : logicalIdx;

                        ExtendedAudio? candidate = null;
                        if (realIdx >= 0 && realIdx < iVK.listAudio.Count)
                        {
                            candidate = iVK.listAudio[(int)realIdx];
                        }
                        else if (realIdx >= 0)
                        {
                            candidate = await capturedIvK.GetTrackPlayAsync(realIdx, prinud: step <= 3, allowFullLoad: false);
                            if (VK_UI3.Services.MediaPlayerService.iVKGetAudio != capturedIvK)
                                return;
                        }

                        if (candidate != null && !VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(candidate))
                        {
                            nextTrack = candidate;
                            break;
                        }
                    }
                }

                if (nextTrack == null && iVK != null)
                {
                    var upcoming = await iVK.GetUpcomingQueueAsync(10);
                    nextTrack = upcoming.Skip(1).FirstOrDefault(t => !VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(t));
                }

                if (nextTrack == null && !VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(VK_UI3.Services.MediaPlayerService._nextTrack))
                {
                    nextTrack = VK_UI3.Services.MediaPlayerService._nextTrack;
                }

                if (nextTrack == null)
                {
                    NextTrackName.Text = "Нет следующего трека";
                    NextTrackArtist.Text = "";
                    NextTrackCover.Source = null;
                    NextTrackNote.Visibility = Visibility.Visible;
                    return;
                }

                string coverUrl = null;
                var albumThumb = nextTrack.audio?.Album?.Thumb;
                if (albumThumb != null)
                {
                    coverUrl = albumThumb.Photo68 ?? albumThumb.Photo34;
                }

                if (coverUrl == null && nextTrack.audio?.Thumb != null)
                {
                    coverUrl = nextTrack.audio.Thumb.Photo68 ?? nextTrack.audio.Thumb.Photo34;
                }

                if (coverUrl != null)
                {
                    NextTrackCover.Source = new BitmapImage(new Uri(coverUrl));
                    NextTrackNote.Visibility = Visibility.Collapsed;
                }
                else
                {
                    NextTrackCover.Source = null;
                    NextTrackNote.Visibility = Visibility.Visible;
                }

                NextTrackName.Text = nextTrack.audio?.Title ?? "Unknown";
                NextTrackArtist.Text = nextTrack.audio?.Artist ?? "Unknown";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Error in SetNextTrackData: {ex.Message}");
            }
        }

        private CancellationTokenSource _lyricsCts;
        private long _currentLyricsAudioId = 0;

        private async Task LoadLyrics()
        {
            _lyricsCts?.Cancel();
            _lyricsCts = new CancellationTokenSource();
            var token = _lyricsCts.Token;

            try
            {
                var isLyricsEnabled = DB.SettingsTable.GetSetting("fullScreenLyricsEnabled", "1");
                if (isLyricsEnabled != null && isLyricsEnabled.settingValue == "0")
                {
                    HideLyrics();
                    System.Diagnostics.Debug.WriteLine("[FullScreenView] Lyrics hidden by setting");
                    return;
                }

                var track = await GetTrackDataAsync();
                if (track?.audio == null)
                {
                    HideLyrics();
                    return;
                }

                var audioTrack = track.audio;
                long targetId = audioTrack.Id;
                _currentLyricsAudioId = targetId;

                // Автоматический поиск: сначала LRCLib (с синхронизированными таймингами), затем VK, затем Genius
                bool success = await TryLoadLrcLibLyrics(audioTrack, token);
                if (token.IsCancellationRequested || _currentLyricsAudioId != targetId) return;

                if (!success)
                {
                    success = await TryLoadVkLyrics(audioTrack, token);
                    if (token.IsCancellationRequested || _currentLyricsAudioId != targetId) return;
                }

                if (!success)
                {
                    success = await TryLoadGeniusLyrics(audioTrack, token);
                    if (token.IsCancellationRequested || _currentLyricsAudioId != targetId) return;
                }

                if (!success)
                {
                    HideLyrics();
                    System.Diagnostics.Debug.WriteLine("[FullScreenView] No lyrics found from any source");
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Error in LoadLyrics: {ex.Message}");
                HideLyrics();
            }
        }

        private async Task<bool> TryLoadVkLyrics(VkNet.Model.Attachments.Audio audioTrack, CancellationToken token = default)
        {
            try
            {
                if (audioTrack.LyricsId == null)
                    return false;

                var vk = new VK().getVKAPI();
                if (vk == null) return false;

                var lyrics = await vk.Audio.GetLyricsAsync((long)audioTrack.LyricsId);
                if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(lyrics?.Text))
                    return false;

                // Если в тексте VK есть таймкоды LRC
                if (lyrics.Text.Contains("[00:") || lyrics.Text.Contains("[01:") || lyrics.Text.Contains("[02:"))
                {
                    var parsed = ParseLrcLyrics(lyrics.Text);
                    if (parsed.Count > 0)
                    {
                        _hasTimedLyrics = true;
                        ShowLyrics(parsed);
                        return true;
                    }
                }

                var lines = lyrics.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim())
                    .Where(l => !string.IsNullOrEmpty(l))
                    .ToList();

                if (lines.Count == 0)
                    return false;

                ShowPlainLyrics(lines);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private async Task<bool> TryLoadGeniusLyrics(VkNet.Model.Attachments.Audio audioTrack, CancellationToken token = default)
        {
            try
            {
                if (_geniusService == null) return false;

                var rawArtist = audioTrack.MainArtists?.FirstOrDefault()?.Name ?? audioTrack.Artist ?? "";
                var cleanArtist = CleanArtistName(rawArtist);
                var cleanTitle = CleanTrackTitle(audioTrack.Title ?? "");

                var results = await _geniusService.SearchAsync($"{cleanTitle} {cleanArtist}");
                if (token.IsCancellationRequested) return false;

                var hit = results?.FirstOrDefault();
                if (hit?.Result == null)
                    return false;

                var song = await _geniusService.GetSongAsync(hit.Result.Id);
                if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(song?.Lyrics?.Plain))
                    return false;

                var rawLines = song.Lyrics.Plain.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                var cleanLines = new List<string>();

                foreach (var line in rawLines)
                {
                    var trimmed = line.Trim();
                    if (string.IsNullOrEmpty(trimmed)) continue;

                    // Убираем служебные заголовки Genius вроде [Текст песни «...»] и Embed
                    if (trimmed.StartsWith("[Текст песни", StringComparison.OrdinalIgnoreCase)) continue;
                    if (trimmed.StartsWith("[Song Lyrics", StringComparison.OrdinalIgnoreCase)) continue;
                    if (trimmed.EndsWith("Embed", StringComparison.OrdinalIgnoreCase) && trimmed.Length < 16) continue;
                    if (trimmed.Equals("You might also like", StringComparison.OrdinalIgnoreCase)) continue;

                    cleanLines.Add(trimmed);
                }

                if (cleanLines.Count == 0)
                    return false;

                ShowPlainLyrics(cleanLines);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private async Task<bool> TryLoadLrcLibLyrics(VkNet.Model.Attachments.Audio audioTrack, CancellationToken token = default)
        {
            try
            {
                var result = await VK_UI3.Services.LrcLibService.SearchLyricsAsync(audioTrack, token);
                if (result == null || token.IsCancellationRequested)
                    return false;

                // Если есть синхронизированный LRC — используем его для динамической подсветки
                if (!string.IsNullOrEmpty(result.SyncedLyrics))
                {
                    var parsed = ParseLrcLyrics(result.SyncedLyrics);
                    if (parsed.Count > 0)
                    {
                        _hasTimedLyrics = true;
                        ShowLyrics(parsed);
                        return true;
                    }
                }

                // Иначе показываем plainLyrics без фиктивных таймингов
                if (!string.IsNullOrEmpty(result.PlainLyrics))
                {
                    var lines = result.PlainLyrics.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                        .Select(l => l.Trim())
                        .Where(l => !string.IsNullOrEmpty(l))
                        .ToList();

                    if (lines.Count > 0)
                    {
                        ShowPlainLyrics(lines);
                        return true;
                    }
                }

                return false;
            }
            catch
            {
                return false;
            }
        }

        private async Task<LrcLibResult> QueryLrcLibAsync(string queryString, CancellationToken token)
        {
            try
            {
                var url = $"https://lrclib.net/api/search?{queryString}";
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
                cts.CancelAfter(4000);

                var response = await _lyricsHttpClient.GetAsync(url, cts.Token);
                if (!response.IsSuccessStatusCode)
                    return null;

                var json = await response.Content.ReadAsStringAsync();
                var results = JsonSerializer.Deserialize<List<LrcLibResult>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (results == null || results.Count == 0)
                    return null;

                var synced = results.FirstOrDefault(r => !string.IsNullOrEmpty(r.SyncedLyrics));
                return synced ?? results.FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private static string CleanArtistName(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist)) return "";
            var parts = artist.Split(new[] { ',', '/', '&' }, StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0] : artist;
            int featIdx = first.IndexOf(" feat", StringComparison.OrdinalIgnoreCase);
            if (featIdx > 0) first = first.Substring(0, featIdx);
            int ftIdx = first.IndexOf(" ft.", StringComparison.OrdinalIgnoreCase);
            if (ftIdx > 0) first = first.Substring(0, ftIdx);
            return first.Trim();
        }

        private static string CleanTrackTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            return title.Trim();
        }

        private List<LyricLineData> ParseLrcLyrics(string lrc)
        {
            var rawLines = new List<(int ms, string text)>();
            if (string.IsNullOrEmpty(lrc)) return new();

            var lines = lrc.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("[")) continue;

                int closeBracket = trimmed.IndexOf(']');
                if (closeBracket <= 1) continue;

                var timeStr = trimmed.Substring(1, closeBracket - 1);
                var text = trimmed.Substring(closeBracket + 1).Trim();

                if (TryParseLrcTime(timeStr, out int ms))
                {
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        rawLines.Add((ms, text));
                    }
                }
            }

            rawLines = rawLines.OrderBy(r => r.ms).ToList();
            var result = new List<LyricLineData>();

            for (int i = 0; i < rawLines.Count; i++)
            {
                var (startMs, text) = rawLines[i];
                int nextStartMs = (i + 1 < rawLines.Count) ? rawLines[i + 1].ms : startMs + 4500;

                var lineData = new LyricLineData
                {
                    Index = i,
                    StartMs = startMs,
                    EndMs = nextStartMs,
                    FullText = text
                };

                if (text.Contains("<") && text.Contains(">"))
                {
                    lineData.Words = ParseEnhancedWords(text, startMs, nextStartMs);
                }
                else
                {
                    lineData.Words = GenerateEstimatedWords(text, startMs, nextStartMs);
                }

                result.Add(lineData);
            }

            return result;
        }

        private List<LyricWord> GenerateEstimatedWords(string text, int startMs, int nextStartMs)
        {
            var words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new List<LyricWord>();
            if (words.Length == 0) return result;

            int totalGap = Math.Max(500, nextStartMs - startMs);
            int estPerWord = 380;
            int estTotalSinging = Math.Max(1200, words.Length * estPerWord);

            int singingDuration;
            if (totalGap > estTotalSinging + 600)
            {
                singingDuration = estTotalSinging;
            }
            else
            {
                singingDuration = Math.Max(500, totalGap - 120);
            }

            int totalWeight = 0;
            int[] weights = new int[words.Length];
            for (int i = 0; i < words.Length; i++)
            {
                int cleanLen = words[i].Count(char.IsLetterOrDigit);
                weights[i] = Math.Max(2, cleanLen);
                totalWeight += weights[i];
            }

            int currentMs = startMs;
            for (int i = 0; i < words.Length; i++)
            {
                int wordDuration = (int)((double)weights[i] / totalWeight * singingDuration);
                if (wordDuration < 120) wordDuration = 120;

                int wordEnd = (i == words.Length - 1)
                    ? startMs + singingDuration
                    : currentMs + wordDuration;

                result.Add(new LyricWord
                {
                    Text = words[i],
                    StartMs = currentMs,
                    EndMs = wordEnd
                });

                currentMs = wordEnd;
            }

            return result;
        }

        private List<LyricWord> ParseEnhancedWords(string text, int startMs, int nextStartMs)
        {
            var regex = new System.Text.RegularExpressions.Regex(@"<(\d+:\d+(?:\.\d+)?)>\s*([^<]+)");
            var matches = regex.Matches(text);

            if (matches.Count == 0)
            {
                var cleanText = System.Text.RegularExpressions.Regex.Replace(text, @"<[^>]+>", " ").Trim();
                return GenerateEstimatedWords(cleanText, startMs, nextStartMs);
            }

            var result = new List<LyricWord>();
            for (int i = 0; i < matches.Count; i++)
            {
                var timeStr = matches[i].Groups[1].Value;
                var wordText = matches[i].Groups[2].Value.Trim();

                if (TryParseLrcTime(timeStr, out int wordStart))
                {
                    int wordEnd = (i + 1 < matches.Count && TryParseLrcTime(matches[i + 1].Groups[1].Value, out int nextWStart))
                        ? nextWStart
                        : wordStart + Math.Max(250, wordText.Length * 70);

                    result.Add(new LyricWord
                    {
                        Text = wordText,
                        StartMs = wordStart,
                        EndMs = wordEnd
                    });
                }
            }

            return result.Count > 0 ? result : GenerateEstimatedWords(text, startMs, nextStartMs);
        }

        private bool TryParseLrcTime(string timeStr, out int milliseconds)
        {
            milliseconds = 0;
            try
            {
                var parts = timeStr.Split(':');
                if (parts.Length != 2)
                    return false;

                if (!int.TryParse(parts[0], out int minutes))
                    return false;

                var secParts = parts[1].Split('.');
                if (!int.TryParse(secParts[0], out int seconds))
                    return false;

                int fraction = 0;
                if (secParts.Length > 1)
                {
                    var fracStr = secParts[1].PadRight(3, '0').Substring(0, 3);
                    int.TryParse(fracStr, out fraction);
                }

                milliseconds = minutes * 60000 + seconds * 1000 + fraction;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void ShowLyrics(List<LyricLineData> linesData)
        {
            _hasTimedLyrics = true;
            _lyricsLinesData = linesData;
            _currentLyricsLineIndex = -1;

            if (LyricsStackPanel != null)
            {
                LyricsStackPanel.Children.Clear();

                foreach (var lineData in linesData)
                {
                    var container = new Border
                    {
                        Tag = lineData,
                        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        Padding = new Thickness(14, 8, 14, 8),
                        CornerRadius = new CornerRadius(10),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Opacity = 0.52,
                        RenderTransformOrigin = new Windows.Foundation.Point(0, 0.5)
                    };

                    var scale = new ScaleTransform { ScaleX = 1.0, ScaleY = 1.0 };
                    container.RenderTransform = scale;
                    lineData.ContainerElement = container;
                    lineData.ScaleTransform = scale;

                    var textBlock = new TextBlock
                    {
                        TextWrapping = TextWrapping.WrapWholeWords,
                        FontSize = 26,
                        LineHeight = 38,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        IsHitTestVisible = false
                    };
                    lineData.TextBlockElement = textBlock;

                    foreach (var word in lineData.Words)
                    {
                        var run = new Microsoft.UI.Xaml.Documents.Run
                        {
                            Text = word.Text + " ",
                            Foreground = _futureLineBrush
                        };
                        word.RunElement = run;
                        textBlock.Inlines.Add(run);
                    }

                    container.Child = textBlock;
                    container.PointerEntered += LyricLine_PointerEntered;
                    container.PointerExited += LyricLine_PointerExited;
                    container.Tapped += LyricLine_Tapped;

                    LyricsStackPanel.Children.Add(container);
                }
            }

            _hasLyricsContent = true;
            SyncLyricsSubVisibility();
            LyricsScrollViewer.ChangeView(null, 0, null, true);
        }

        private void ShowPlainLyrics(List<string> lines)
        {
            _hasTimedLyrics = false;
            _lyricsLinesData = new List<LyricLineData>();
            _currentLyricsLineIndex = -1;

            if (LyricsStackPanel != null)
            {
                LyricsStackPanel.Children.Clear();

                for (int i = 0; i < lines.Count; i++)
                {
                    var lineText = lines[i];
                    var container = new Border
                    {
                        Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
                        Padding = new Thickness(14, 8, 14, 8),
                        CornerRadius = new CornerRadius(10),
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    };

                    var textBlock = new TextBlock
                    {
                        Text = lineText,
                        TextWrapping = TextWrapping.WrapWholeWords,
                        FontSize = 22,
                        Opacity = 0.88,
                        Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
                        HorizontalAlignment = HorizontalAlignment.Left
                    };

                    container.Child = textBlock;
                    LyricsStackPanel.Children.Add(container);
                }
            }

            _hasLyricsContent = true;
            SyncLyricsSubVisibility();
            LyricsScrollViewer.ChangeView(null, 0, null, true);
        }

        private void HideLyrics()
        {
            _hasLyricsContent = false;
            SyncLyricsSubVisibility();
            _hasTimedLyrics = false;
            _lyricsLinesData?.Clear();
            _currentLyricsLineIndex = -1;
            if (LyricsStackPanel != null)
            {
                LyricsStackPanel.Children.Clear();
            }
        }

        private void FullScreen_Rendering(object sender, object e)
        {
            try
            {
                if (this.Visibility != Visibility.Visible) return;

                // Обновляем визуализатор с герцовкой экрана
                UpdateVisualizerFrame();

                if (MediaPlayer?.PlaybackSession == null) return;
                if (MediaPlayer.PlaybackSession.PlaybackState != Windows.Media.Playback.MediaPlaybackState.Playing) return;

                // 1. Движение слайдера с герцовкой экрана
                if (!_isUserDraggingSlider)
                {
                    _isUpdatingPositionProgrammatically = true;
                    try
                    {
                        PositionSlider.Value = MediaPlayer.PlaybackSession.Position.TotalSeconds;
                        if (CurrentTimeText != null)
                            CurrentTimeText.Text = FormatFsTime(MediaPlayer.PlaybackSession.Position);
                    }
                    finally
                    {
                        _isUpdatingPositionProgrammatically = false;
                    }
                }

                // 2. Караоке-синхронизация текста по словам
                if (_hasTimedLyrics && _lyricsLinesData != null && _lyricsLinesData.Count > 0)
                {
                    // Точный таймкод воспроизведения без задержек
                    int posMs = (int)MediaPlayer.PlaybackSession.Position.TotalMilliseconds;

                    int activeIdx = -1;
                    for (int i = 0; i < _lyricsLinesData.Count; i++)
                    {
                        if (posMs >= _lyricsLinesData[i].StartMs)
                        {
                            activeIdx = i;
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (activeIdx != _currentLyricsLineIndex)
                    {
                        int prevIdx = _currentLyricsLineIndex;
                        _currentLyricsLineIndex = activeIdx;

                        UpdateLineTransition(prevIdx, activeIdx);

                        if (activeIdx >= 0 && !_isUserScrollingManually)
                        {
                            ScrollToActiveLine(activeIdx, animated: true);
                        }
                    }

                    if (_currentLyricsLineIndex >= 0 && _currentLyricsLineIndex < _lyricsLinesData.Count)
                    {
                        UpdateActiveLineWords(_lyricsLinesData[_currentLyricsLineIndex], posMs);
                    }
                }
            }
            catch { }
        }

        private void UpdateActiveLineWords(LyricLineData line, int posMs)
        {
            if (line == null) return;

            string karaokeMode = VK_UI3.Services.DynamicAccentService.GetFullScreenKaraokeMode();
            var activeColor = GetActiveLyricColor();

            if (karaokeMode == "sweep" && line.TextBlockElement != null)
            {
                double progress = 1.0;
                if (line.Words != null && line.Words.Count > 0)
                {
                    int firstStart = line.Words[0].StartMs;
                    int lastEnd = line.Words[line.Words.Count - 1].EndMs;
                    if (lastEnd > firstStart)
                    {
                        // Точная интерполяция по словам внутри строки
                        double wordProgress = 0.0;
                        int n = line.Words.Count;
                        if (posMs <= firstStart)
                        {
                            wordProgress = 0.0;
                        }
                        else if (posMs >= lastEnd)
                        {
                            wordProgress = 1.0;
                        }
                        else
                        {
                            for (int i = 0; i < n; i++)
                            {
                                var w = line.Words[i];
                                if (posMs < w.StartMs)
                                {
                                    wordProgress = i / (double)n;
                                    break;
                                }
                                if (posMs <= w.EndMs)
                                {
                                    double frac = (posMs - w.StartMs) / (double)Math.Max(1, w.EndMs - w.StartMs);
                                    wordProgress = (i + frac) / n;
                                    break;
                                }
                                wordProgress = (i + 1) / (double)n;
                            }
                        }
                        progress = Math.Clamp(wordProgress, 0.0, 1.0);
                    }
                    else
                    {
                        progress = Math.Clamp((posMs - line.StartMs) / (double)Math.Max(200, line.EndMs - line.StartMs), 0.0, 1.0);
                    }

                    foreach (var w in line.Words)
                    {
                        if (w.RunElement != null)
                        {
                            w.RunElement.ClearValue(Microsoft.UI.Xaml.Documents.TextElement.ForegroundProperty);
                            w.RunElement.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                        }
                    }
                }
                else
                {
                    progress = Math.Clamp((posMs - line.StartMs) / (double)Math.Max(200, line.EndMs - line.StartMs), 0.0, 1.0);
                }

                double edge = 0.04;
                double stop1 = Math.Clamp(progress - edge, 0.0, 1.0);
                double stop2 = Math.Clamp(progress + edge, 0.0, 1.0);

                var sweepBrush = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0.5),
                    EndPoint = new Windows.Foundation.Point(1, 0.5)
                };
                sweepBrush.GradientStops.Add(new GradientStop { Color = activeColor, Offset = 0.0 });
                sweepBrush.GradientStops.Add(new GradientStop { Color = activeColor, Offset = stop1 });
                sweepBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(145, 255, 255, 255), Offset = stop2 });
                sweepBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(145, 255, 255, 255), Offset = 1.0 });

                line.TextBlockElement.Foreground = sweepBrush;
                return;
            }

            if (line.Words == null || line.Words.Count == 0) return;

            var activeWordBrush = new SolidColorBrush(activeColor);

            if (karaokeMode == "line")
            {
                foreach (var w in line.Words)
                {
                    if (w.RunElement != null)
                    {
                        w.RunElement.Foreground = activeWordBrush;
                        w.RunElement.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                    }
                }
                return;
            }

            for (int i = 0; i < line.Words.Count; i++)
            {
                var word = line.Words[i];
                if (word.RunElement == null) continue;

                if (posMs >= word.EndMs)
                {
                    if (word.RunElement.Foreground != _sungWordBrush)
                    {
                        word.RunElement.Foreground = _sungWordBrush;
                        word.RunElement.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    }
                }
                else if (posMs >= word.StartMs && posMs < word.EndMs)
                {
                    if (word.RunElement.Foreground != activeWordBrush)
                    {
                        word.RunElement.Foreground = activeWordBrush;
                        word.RunElement.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                    }
                }
                else
                {
                    if (word.RunElement.Foreground != _upcomingWordBrush)
                    {
                        word.RunElement.Foreground = _upcomingWordBrush;
                        word.RunElement.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
                    }
                }
            }
        }

        private void UpdateLineTransition(int prevIdx, int activeIdx)
        {
            if (_lyricsLinesData == null) return;

            if (prevIdx >= 0 && prevIdx < _lyricsLinesData.Count)
            {
                var prev = _lyricsLinesData[prevIdx];
                if (prev.ContainerElement != null)
                {
                    prev.ContainerElement.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                    AnimateLyricLine(prev.ContainerElement, prev.ScaleTransform, targetOpacity: 0.38, targetScale: 1.0);

                    if (prev.TextBlockElement != null)
                    {
                        prev.TextBlockElement.Foreground = _sungWordBrush;
                    }
                    foreach (var w in prev.Words)
                    {
                        if (w.RunElement != null)
                        {
                            w.RunElement.Foreground = _sungWordBrush;
                            w.RunElement.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
                        }
                    }
                }
            }

            if (activeIdx >= 0 && activeIdx < _lyricsLinesData.Count)
            {
                var curr = _lyricsLinesData[activeIdx];
                if (curr.ContainerElement != null)
                {
                    curr.ContainerElement.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(20, 255, 255, 255));
                    AnimateLyricLine(curr.ContainerElement, curr.ScaleTransform, targetOpacity: 1.0, targetScale: 1.06);
                }
            }
        }

        private void AnimateLyricLine(Border border, ScaleTransform scale, double targetOpacity, double targetScale)
        {
            if (border == null || scale == null) return;

            var duration = TimeSpan.FromMilliseconds(220);

            var opacityAnim = new DoubleAnimation
            {
                To = targetOpacity,
                Duration = duration,
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(opacityAnim, border);
            Storyboard.SetTargetProperty(opacityAnim, "Opacity");

            var scaleXAnim = new DoubleAnimation
            {
                To = targetScale,
                Duration = duration,
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(scaleXAnim, scale);
            Storyboard.SetTargetProperty(scaleXAnim, "ScaleX");

            var scaleYAnim = new DoubleAnimation
            {
                To = targetScale,
                Duration = duration,
                EnableDependentAnimation = true
            };
            Storyboard.SetTarget(scaleYAnim, scale);
            Storyboard.SetTargetProperty(scaleYAnim, "ScaleY");

            var sb = new Storyboard();
            sb.Children.Add(opacityAnim);
            sb.Children.Add(scaleXAnim);
            sb.Children.Add(scaleYAnim);
            sb.Begin();
        }

        private void ScrollToActiveLine(int index, bool animated = true)
        {
            if (LyricsScrollViewer == null || _lyricsLinesData == null || index < 0 || index >= _lyricsLinesData.Count)
                return;

            var line = _lyricsLinesData[index];
            if (line.ContainerElement == null || LyricsStackPanel == null)
                return;

            try
            {
                var transform = line.ContainerElement.TransformToVisual(LyricsStackPanel);
                var point = transform.TransformPoint(new Windows.Foundation.Point(0, 0));
                double lineTop = point.Y;
                double lineHeight = line.ContainerElement.ActualHeight;
                if (lineHeight <= 0) lineHeight = 44.0;

                double viewportHeight = LyricsScrollViewer.ViewportHeight;
                if (viewportHeight <= 0) viewportHeight = LyricsScrollViewer.ActualHeight;
                if (viewportHeight <= 0) viewportHeight = 600.0;

                double targetY = lineTop - (viewportHeight * 0.35) + (lineHeight / 2.0);
                if (targetY < 0) targetY = 0;

                double extentHeight = LyricsScrollViewer.ExtentHeight;
                if (extentHeight <= 0) extentHeight = LyricsStackPanel.ActualHeight;
                double maxScroll = Math.Max(0, extentHeight - viewportHeight);
                if (targetY > maxScroll) targetY = maxScroll;

                LyricsScrollViewer.ChangeView(null, targetY, null, !animated);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[FullScreenView] Scroll error: {ex.Message}");
            }
        }

        private Windows.UI.Color GetActiveLyricColor()
        {
            string colorMode = VK_UI3.Services.DynamicAccentService.GetFullScreenKaraokeColorMode();
            switch (colorMode)
            {
                case "white":
                    return Windows.UI.Color.FromArgb(255, 255, 255, 255);
                case "gold":
                    return Windows.UI.Color.FromArgb(255, 255, 214, 92);
                case "cyan":
                    return Windows.UI.Color.FromArgb(255, 56, 224, 255);
                default:
                    int brightness = (_currentCoverAccentColor.R * 299 + _currentCoverAccentColor.G * 587 + _currentCoverAccentColor.B * 114) / 1000;
                    if (brightness > 60 && brightness < 240)
                    {
                        return Windows.UI.Color.FromArgb(255, _currentCoverAccentColor.R, _currentCoverAccentColor.G, _currentCoverAccentColor.B);
                    }
                    return Windows.UI.Color.FromArgb(255, 56, 189, 248);
            }
        }

        private Brush GetActiveWordBrush() => new SolidColorBrush(GetActiveLyricColor());

        private void LyricLine_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border b && b.Tag is LyricLineData data)
            {
                if (data.Index != _currentLyricsLineIndex)
                {
                    b.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 255, 255, 255));
                    b.Opacity = 0.85;
                }
            }
        }

        private void LyricLine_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border b && b.Tag is LyricLineData data)
            {
                if (data.Index != _currentLyricsLineIndex)
                {
                    b.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                    b.Opacity = (data.Index < _currentLyricsLineIndex) ? 0.38 : 0.52;
                }
            }
        }

        private void LyricLine_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is Border b && b.Tag is LyricLineData data)
            {
                SeekToLyricIndex(data.Index);
            }
        }

        public class LyricWord
        {
            public string Text { get; set; }
            public int StartMs { get; set; }
            public int EndMs { get; set; }
            public Microsoft.UI.Xaml.Documents.Run RunElement { get; set; }
        }

        public class LyricLineData
        {
            public int Index { get; set; }
            public int StartMs { get; set; }
            public int EndMs { get; set; }
            public string FullText { get; set; }
            public List<LyricWord> Words { get; set; } = new();
            public Border ContainerElement { get; set; }
            public TextBlock TextBlockElement { get; set; }
            public ScaleTransform ScaleTransform { get; set; }
        }

        public static async Task<ExtendedAudio> _TrackDataThisGet(bool forced = false)
        {
            if (!forced && VK_UI3.Services.MediaPlayerService.PlayingTrack != null)
            {
                return VK_UI3.Services.MediaPlayerService.PlayingTrack;
            }
            if (iVKGetAudio != null && iVKGetAudio.countTracks != 0)
            {
                return await iVKGetAudio.GetTrackPlay(forced);
            }
            return VK_UI3.Services.MediaPlayerService.PlayingTrack ?? VK_UI3.Services.MediaPlayerService._trackDataThis;
        }

        private class LyricLineItem
        {
            public string Text { get; set; }
            public int Index { get; set; }
        }

        private class LrcLibResult
        {
            public string PlainLyrics { get; set; }
            public string SyncedLyrics { get; set; }
        }
    }

    public class SliderSecondsTooltipConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, string language)
        {
            if (value is double d)
            {
                return d.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (value is float f)
            {
                return f.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (value is long l)
            {
                return l.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (value is int i)
            {
                return i.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            }
            return value?.ToString() ?? "0.0";
        }

        public object ConvertBack(object value, Type targetType, object parameter, string language)
        {
            throw new NotImplementedException();
        }
    }
}