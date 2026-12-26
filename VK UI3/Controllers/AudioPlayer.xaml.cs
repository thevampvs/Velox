using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.ComponentModel;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.DiscordRPC;
using VK_UI3.Helpers.Animations;
using VK_UI3.Views;
using VK_UI3.VKs.IVK;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;
using VK_UI3.Views.ModalsPages;
using Windows.Foundation;
using VK_UI3.Services;
using VK_UI3.Services.Player;
using MusicX.Services;
using MusicX.Services.Player.Sources;
using VK_UI3.Helpers;

namespace VK_UI3.Controllers
{
    /// <summary>
    /// Audio player control for handling music playback
    /// </summary>
    public sealed partial class AudioPlayer : Page, INotifyPropertyChanged
    {
        #region Fields

        private DiscordRichPresenceManager discordRichPresenceManager = new DiscordRichPresenceManager();
        private static WeakEventManager TrackDataThisChanged = new WeakEventManager();
        private ListenTogetherStats _listenTogetherStats;
        private bool _isPlayerVisible = false;
        private Storyboard? _playerAppearSb;
        private Storyboard? _coverSlideSb;
        private ImageCacheManager? _coverCacheManager;
        private string? _lastCoverUrl;
        private bool _isSliderReturning = false;
        private long _lastRenderTicks = 0;

        // Animation fields
        private AnimationsChangeFontIcon changeIconPlayBTN = null;
        private AnimationsChangeFontIcon animateFontIcon = null;
        private AnimationsChangeImage changeImage = null;
        private AnimationsChangeText changeText = null;
        private AnimationsChangeText changeText2 = null;
        private AnimationsChangeFontIcon statusAnimate = null;

        // Player state fields
        private long _trackPositionMs;
        private long _trackDurationMs;
        private long _sliderPositionMs;
        private bool isManualChange = false;
        private double actualHeight = 0;
        private bool enablinUI = false;

        // Marquee animation fields
        private bool isPointerOver = false;
        private bool isTitleAnimating = false;
        private bool isArtistAnimating = false;
        private double titleMarqueeOffset = 0;
        private double artistMarqueeOffset = 0;

        #endregion

        #region Properties

        public MediaPlayer MediaPlayer
        {
            get { return VK_UI3.Services.MediaPlayerService.MediaPlayer; }
            set { VK_UI3.Services.MediaPlayerService.MediaPlayer = value; }
        }

        public static IVKGetAudio iVKGetAudio
        {
            get { return VK_UI3.Services.MediaPlayerService.iVKGetAudio; }
            set
            {
                VK_UI3.Services.MediaPlayerService.iVKGetAudio = value;
                MainView.mainView.setNewPlayingList(value);
                NotifyoniVKUpdate();
            }
        }

        public static AudioEqualizer Equalizer
        {
            get { return VK_UI3.Services.MediaPlayerService.Equalizer; }
            set
            {
                VK_UI3.Services.MediaPlayerService.Equalizer = value;
            }
        }

        public ExtendedAudio TrackDataThis => VK_UI3.Services.MediaPlayerService.PlayingTrack ?? _TrackDataThisGet().Result;

        public string Thumbnail
        {
            get
            {
                var trackData = VK_UI3.Services.MediaPlayerService.PlayingTrack ?? TrackDataThis;
                var thumb = trackData?.audio?.Album?.Thumb ?? trackData?.audio?.Thumb;
                if (thumb == null) return "null";

                return thumb.Photo600
                     ?? thumb.Photo300
                     ?? thumb.Photo270
                     ?? thumb.Photo1200
                     ?? thumb.Photo68
                     ?? thumb.Photo34
                     ?? "null";
            }
        }

        public long TrackPositionMs
        {
            get { return _trackPositionMs; }
            set
            {
                if (_trackPositionMs != value)
                {
                    _trackPositionMs = value;
                    OnPropertyChanged(nameof(TrackPositionMs));
                }
            }
        }

        public long TrackDurationMs
        {
            get { return _trackDurationMs; }
            set
            {
                if (_trackDurationMs != value)
                {
                    _trackDurationMs = value;
                    OnPropertyChanged(nameof(TrackDurationMs));
                }
            }
        }

        public int TrackPosition
        {
            get { return (int)(_trackPositionMs / 1000); }
            set { TrackPositionMs = value * 1000; }
        }

        public long SliderPositionMs
        {
            get => _sliderPositionMs;
            set
            {
                if (_sliderPositionMs != value)
                {
                    _sliderPositionMs = value;
                    OnPropertyChanged(nameof(SliderPositionMs));
                }
            }
        }

        public double simpleAudioBind
        {
            get => VK_UI3.Services.MediaPlayerService.MediaPlayer?.Volume * 100 ?? 100;
            set
            {
                var volume = value / 100;
                SettingsTable.SetSetting("Volume", volume.ToString());
                VK_UI3.Services.MediaPlayerService.Volume = volume;
                UpdateVolumeIcon();
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        #endregion

        #region Constructor and Initialization

        public AudioPlayer()
        {
            this.InitializeComponent();
            InitializeEvents();
            InitializeAnimations();
            InitializeSettings();
            InitializeListenTogether();
            InitializeDynamicUi();
        }

        private void InitializeDynamicUi()
        {
            DynamicAccentService.AccentColorChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyDynamicUi);
            DynamicAccentService.UiPreferencesChanged += (_, _) => DispatcherQueue.TryEnqueue(ApplyDynamicUi);
            ApplyDynamicUi();
        }

        private async void AudioDeviceFlyout_Opening(object sender, object e)
        {
            if (AudioDeviceFlyout == null) return;
            AudioDeviceFlyout.Items.Clear();

            string currentId = MediaPlayerService.GetSavedAudioOutputDeviceId();

            var defaultItem = new ToggleMenuFlyoutItem
            {
                Text = "По умолчанию (Windows)",
                IsChecked = string.IsNullOrWhiteSpace(currentId)
            };
            defaultItem.Click += async (_, _) =>
            {
                await MediaPlayerService.SetAudioOutputDeviceAsync("");
            };
            AudioDeviceFlyout.Items.Add(defaultItem);
            AudioDeviceFlyout.Items.Add(new MenuFlyoutSeparator());

            try
            {
                var selector = Windows.Media.Devices.MediaDevice.GetAudioRenderSelector();
                var devices = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector);
                foreach (var dev in devices)
                {
                    if (!dev.IsEnabled) continue;
                    string devId = dev.Id;
                    var item = new ToggleMenuFlyoutItem
                    {
                        Text = dev.Name,
                        IsChecked = string.Equals(currentId, devId, StringComparison.OrdinalIgnoreCase)
                    };
                    item.Click += async (_, _) =>
                    {
                        await MediaPlayerService.SetAudioOutputDeviceAsync(devId);
                    };
                    AudioDeviceFlyout.Items.Add(item);
                }
            }
            catch (Exception ex)
            {
                AudioDeviceFlyout.Items.Add(new MenuFlyoutItem
                {
                    Text = $"Ошибка: {ex.Message}",
                    IsEnabled = false
                });
            }
        }

        private void ApplyDynamicUi()
        {
            try
            {
                var accent = DynamicAccentService.CurrentAccentColor;
                string mode = DynamicAccentService.GetAccentMode();
                double opacity = DynamicAccentService.GetPlayerOpacity() / 100.0;
                int corner = DynamicAccentService.GetCornerRadiusPixels();

                int effectiveCorner = Math.Max(6, corner);

                Brush? panelBg;
                Brush panelBorder;
                if (DynamicAccentService.IsPlayerAmbientGlowEnabled() && mode != "system")
                {
                    panelBg = new SolidColorBrush(Windows.UI.Color.FromArgb(52, accent.R, accent.G, accent.B));
                    panelBorder = new SolidColorBrush(Windows.UI.Color.FromArgb(95, accent.R, accent.G, accent.B));
                }
                else
                {
                    panelBg = Application.Current.Resources.TryGetValue("AcrylicInAppFillColorBaseBrush", out var br) && br is Brush b
                        ? b
                        : new SolidColorBrush(Windows.UI.Color.FromArgb(215, 22, 22, 22));
                    panelBorder = new SolidColorBrush(Windows.UI.Color.FromArgb(36, 255, 255, 255));
                }

                if (PlayerBackgroundBorder != null)
                {
                    PlayerBackgroundBorder.Opacity = opacity;
                    PlayerBackgroundBorder.CornerRadius = new CornerRadius(effectiveCorner);
                    PlayerBackgroundBorder.Background = panelBg;
                    PlayerBackgroundBorder.BorderBrush = panelBorder;
                }

                if (SliderTrackBackgroundBorder != null)
                {
                    SliderTrackBackgroundBorder.Opacity = opacity;
                    SliderTrackBackgroundBorder.CornerRadius = new CornerRadius(effectiveCorner);
                    SliderTrackBackgroundBorder.Background = panelBg;
                    SliderTrackBackgroundBorder.BorderBrush = panelBorder;
                }

                if (SliderTrack != null)
                {
                    SliderTrack.CornerRadius = new CornerRadius(effectiveCorner);
                }

                ApplyLiquidGlass(effectiveCorner);

                if (ProgressClipBorder != null)
                {
                    ProgressClipBorder.CornerRadius = new CornerRadius(effectiveCorner);
                }

                if (RedRectangle != null)
                {
                    RedRectangle.CornerRadius = new CornerRadius(2);
                    if (mode != "system")
                    {
                        var progBrush = new LinearGradientBrush
                        {
                            StartPoint = new Windows.Foundation.Point(0, 0),
                            EndPoint = new Windows.Foundation.Point(1, 0)
                        };
                        progBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(190, accent.R, accent.G, accent.B), Offset = 0.0 });
                        progBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, (byte)Math.Min(255, accent.R + 40), (byte)Math.Min(255, accent.G + 40), (byte)Math.Min(255, accent.B + 40)), Offset = 1.0 });
                        RedRectangle.Background = progBrush;
                    }
                    else if (Application.Current.Resources.TryGetValue("AccentAAFillColorDefaultBrush", out var defBrushObj) && defBrushObj is Brush defBrush)
                    {
                        RedRectangle.Background = defBrush;
                    }
                }
            }
            catch { }
        }

        private void InitializeListenTogether()
        {
            try
            {
                _listenTogetherStats = StaticService.Container.GetRequiredService<ListenTogetherStats>();
                _listenTogetherStats.Subscribe();
            }
            catch
            {
                // ListenTogetherService может быть недоступен
            }
        }

        /// <summary>
        /// Обновляет видимость плеера в зависимости от наличия трека
        /// </summary>
        private void UpdatePlayerVisibility()
        {
            var hasTrack = VK_UI3.Services.MediaPlayerService.PlayingTrack?.audio != null;
            if (hasTrack)
            {
                if (!_isPlayerVisible)
                {
                    _isPlayerVisible = true;
                    this.Visibility = Visibility.Visible;

                    if (RootGrid != null && PlayerIslandTransform != null)
                    {
                        _playerAppearSb?.Stop();
                        RootGrid.Opacity = 0;
                        PlayerIslandTransform.TranslateY = 76;
                        PlayerIslandTransform.ScaleX = 0.92;
                        PlayerIslandTransform.ScaleY = 0.92;

                        var sb = new Storyboard();
                        var translateEase = new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut };
                        var scaleEase = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };

                        var moveY = new DoubleAnimation { From = 76, To = 0, Duration = TimeSpan.FromMilliseconds(380), EasingFunction = translateEase };
                        Storyboard.SetTarget(moveY, PlayerIslandTransform);
                        Storyboard.SetTargetProperty(moveY, "TranslateY");
                        sb.Children.Add(moveY);

                        var sx = new DoubleAnimation { From = 0.92, To = 1.0, Duration = TimeSpan.FromMilliseconds(340), EasingFunction = scaleEase };
                        Storyboard.SetTarget(sx, PlayerIslandTransform);
                        Storyboard.SetTargetProperty(sx, "ScaleX");
                        sb.Children.Add(sx);

                        var sy = new DoubleAnimation { From = 0.92, To = 1.0, Duration = TimeSpan.FromMilliseconds(340), EasingFunction = scaleEase };
                        Storyboard.SetTarget(sy, PlayerIslandTransform);
                        Storyboard.SetTargetProperty(sy, "ScaleY");
                        sb.Children.Add(sy);

                        var op = new DoubleAnimation { From = 0, To = 1.0, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                        Storyboard.SetTarget(op, RootGrid);
                        Storyboard.SetTargetProperty(op, "Opacity");
                        sb.Children.Add(op);

                        _playerAppearSb = sb;
                        sb.Begin();
                    }
                }
            }
            else
            {
                if (_isPlayerVisible)
                {
                    _isPlayerVisible = false;
                    _playerAppearSb?.Stop();
                    this.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void InitializeEvents()
        {
            this.SizeChanged += RootGrid_SizeChanged;
            if (RootGrid != null)
                RootGrid.SizeChanged += RootGrid_SizeChanged;

            this.Loaded += AudioPlayer_Loaded;
            VK_UI3.Services.MediaPlayerService.oniVKUpdate += AudioPlayer_oniVKUpdate;
            VK_UI3.Services.MediaPlayerService.AudioPlayedChangeEvent += AudioPlayer_AudioPlayedChange;
            VK_UI3.Services.MediaPlayerService.VolumeChanged += MediaPlayerService_VolumeChanged;
            VK_UI3.Services.MediaPlayerService.PositionChanged += MediaPlayerService_PositionChanged;
            VK_UI3.Services.MediaPlayerService.MediaPlayer.CurrentStateChanged += MediaPlayer_CurrentStateChanged;
            TrackDataThisChanged.AddHandler(AudioPlayer_PropertyChanged);

            SleepTimerService.TimerStarted += SleepTimer_StateChanged;
            SleepTimerService.TimerCancelled += SleepTimer_StateChanged;
            SleepTimerService.TimerFinished += SleepTimer_StateChanged;
            SleepTimerService.TimerTicked += SleepTimer_Ticked;
        }

        private void InitializeAnimations()
        {
            animateFontIcon = new AnimationsChangeFontIcon(this.repeatBTNIcon, this.DispatcherQueue);
            changeIconPlayBTN = new AnimationsChangeFontIcon(this.PlayBTN, this.DispatcherQueue);
            changeImage = new AnimationsChangeImage(this.ImageThumb, DispatcherQueue, 128);
            _coverCacheManager = new ImageCacheManager("photosCache", DispatcherQueue);
            changeText = new AnimationsChangeText(ArtistTextBlock, this.DispatcherQueue);
            changeText2 = new AnimationsChangeText(TitleTextBlock, this.DispatcherQueue);
            UpdatePlayPauseButtonState();
        }

        private void InitializeSettings()
        {
            var volumeSetting = SettingsTable.GetSetting("Volume");
            if (volumeSetting != null)
            {
                VK_UI3.Services.MediaPlayerService.Volume = double.Parse(volumeSetting.settingValue);
            }

            var savedEq = EqualizerControl.LoadSavedEqualizer();
            if (savedEq != null)
            {
                Equalizer = savedEq;
            }

            UpdateVolumeIcon();
            setStatusIcon();
        }

        #endregion

        #region Event Handlers

        #region UI Events

        private void AudioPlayer_Loaded(object sender, RoutedEventArgs e)
        {
            if (FlyOutControl != null)
                FlyOutControl.IsPlayerBar = true;
            actualHeight = pageRa.ActualHeight;
            if (iVKGetAudio == null)
            {
                DisableAllChildren(this);
            }

            HookVolumeSliderThumb();
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= AudioPlayer_Rendering;
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += AudioPlayer_Rendering;
            UpdateSleepTimerUI();
        }

        private void AudioPlayer_Unloaded(object sender, RoutedEventArgs e)
        {
            Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= AudioPlayer_Rendering;

            VK_UI3.Services.MediaPlayerService.AudioPlayedChangeEvent -= AudioPlayer_AudioPlayedChange;
            VK_UI3.Services.MediaPlayerService.VolumeChanged -= MediaPlayerService_VolumeChanged;
            VK_UI3.Services.MediaPlayerService.PositionChanged -= MediaPlayerService_PositionChanged;
            VK_UI3.Services.MediaPlayerService.MediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;

            SleepTimerService.TimerStarted -= SleepTimer_StateChanged;
            SleepTimerService.TimerCancelled -= SleepTimer_StateChanged;
            SleepTimerService.TimerFinished -= SleepTimer_StateChanged;
            SleepTimerService.TimerTicked -= SleepTimer_Ticked;

            if (_listenTogetherStats != null)
            {
                _listenTogetherStats.Unsubscribe();
            }
        }

        private void AudioPlayer_oniVKUpdate(object sender, EventArgs e)
        {
            DisableAllChildren(this, true);
            setButtonPlayNext();
        }

        private void SleepTimer_StateChanged()
        {
            UpdateSleepTimerUI();
        }

        private void SleepTimer_Ticked(TimeSpan remaining)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (sleepTimerToolTip == null || !SleepTimerService.IsActive) return;
                var text = SleepTimerService.StopAtEndOfTrack ? "в конце трека" : SleepTimerService.FormatRemainingTime(remaining);
                sleepTimerToolTip.Content = $"Таймер сна ({text})";
            });
        }

        private void UpdateSleepTimerUI()
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (sleepTimerBadge == null) return;
                if (SleepTimerService.IsActive)
                {
                    sleepTimerBadge.Visibility = Visibility.Visible;
                    if (Application.Current.Resources.TryGetValue("AccentAAFillColorDefaultBrush", out var brushObj) && brushObj is Microsoft.UI.Xaml.Media.Brush accentBrush)
                    {
                        sleepTimerIcon.Foreground = accentBrush;
                    }
                    var text = SleepTimerService.StopAtEndOfTrack ? "в конце трека" : SleepTimerService.FormatRemainingTime(SleepTimerService.RemainingTime);
                    sleepTimerToolTip.Content = $"Таймер сна ({text})";
                }
                else
                {
                    sleepTimerBadge.Visibility = Visibility.Collapsed;
                    sleepTimerIcon.ClearValue(FontIcon.ForegroundProperty);
                    sleepTimerToolTip.Content = "Таймер сна";
                }
            });
        }

        private void AudioPlayer_AudioPlayedChange(object sender, EventArgs e)
        {
            var track = (sender as ExtendedAudio) ?? VK_UI3.Services.MediaPlayerService.PlayingTrack;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                UpdateTrackInfoDisplay();
                UpdateDiscordState(track);
                UpdatePlayerVisibility();
            });
        }

        private void MediaPlayerService_VolumeChanged(object sender, VK_UI3.Services.Player.VolumeChangedEventArgs e)
        {
            OnPropertyChanged(nameof(simpleAudioBind));
            UpdateVolumeIcon();
        }

        private void UpdateVolumeIcon()
        {
            if (VolumeIcon == null)
                return;

            var volume = VK_UI3.Services.MediaPlayerService.MediaPlayer?.Volume ?? 0.0;
            var volumePercent = volume * 100;

            if (volume <= 0)
            {
                VolumeIcon.Glyph = "\uEA85";
                return;
            }

            if (volumePercent < 15)
            {
                VolumeIcon.Glyph = "\uE993";
                return;
            }

            if (volumePercent < 30)
            {
                VolumeIcon.Glyph = "\uE994";
                return;
            }

            VolumeIcon.Glyph = "\uE767";
        }

        private long _lastReportedSecond = -1;
        private double _lastRenderedProgressWidth = -1;

        private void AudioPlayer_Rendering(object sender, object e)
        {
            try
            {
                long nowTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                double dt = _lastRenderTicks > 0
                    ? Math.Clamp((nowTicks - _lastRenderTicks) / (double)System.Diagnostics.Stopwatch.Frequency, 0.004, 0.05)
                    : 0.016;
                _lastRenderTicks = nowTicks;

                var player = VK_UI3.Services.MediaPlayerService.MediaPlayer;
                if (player?.PlaybackSession == null) return;

                var pos = player.PlaybackSession.Position;
                long posMs = (long)pos.TotalMilliseconds;

                // Плавный возврат ползунка к текущей позиции после отведения курсора
                if (_isSliderReturning && !isManualChange)
                {
                    long diff = posMs - SliderPositionMs;
                    if (Math.Abs(diff) <= 120)
                    {
                        SliderPositionMs = posMs;
                        _isSliderReturning = false;
                    }
                    else
                    {
                        double factor = 1.0 - Math.Exp(-18.0 * dt);
                        SliderPositionMs = SliderPositionMs + (long)Math.Round(diff * factor);
                    }
                }

                if (player.PlaybackSession.PlaybackState != Windows.Media.Playback.MediaPlaybackState.Playing) return;

                // 1. Плавное обновление полосы прогресса с частотой экрана без лишних layout-перерасчетов при микрошагах
                if (TrackDurationMs > 0 && RootGrid != null && RootGrid.ActualWidth > 0)
                {
                    double progress = Math.Clamp(pos.TotalMilliseconds / (double)TrackDurationMs, 0.0, 1.0);
                    double newWidth = RootGrid.ActualWidth * progress;
                    if (Math.Abs(newWidth - _lastRenderedProgressWidth) >= 0.2)
                    {
                        _lastRenderedProgressWidth = newWidth;
                        RedRectangle.Width = newWidth;
                    }
                }

                // 2. Плавное обновление позиции слайдера трека
                if (!isManualChange && !_isSliderReturning)
                {
                    SliderPositionMs = posMs;
                }

                // 3. Текстовое отображение времени меняем раз в секунду, чтобы не нагружать UI
                long currentSec = posMs / 1000;
                if (currentSec != _lastReportedSecond)
                {
                    _lastReportedSecond = currentSec;
                    _trackPositionMs = posMs;
                    OnPropertyChanged(nameof(TrackPositionMs));
                }
            }
            catch { }
        }

        private void HookVolumeSliderThumb()
        {
            if (VolumeSlider == null) return;
            var thumb = FindChild<Microsoft.UI.Xaml.Controls.Primitives.Thumb>(VolumeSlider);
            if (thumb != null)
            {
                thumb.DragStarted -= VolumeSlider_DragStarted;
                thumb.DragStarted += VolumeSlider_DragStarted;
                thumb.DragCompleted -= VolumeSlider_DragCompleted;
                thumb.DragCompleted += VolumeSlider_DragCompleted;
            }
        }

        private void VolumeSlider_DragStarted(object sender, Microsoft.UI.Xaml.Controls.Primitives.DragStartedEventArgs e)
        {
            isManualChange = true;
            _isSliderReturning = false;
        }

        private void VolumeSlider_DragCompleted(object sender, Microsoft.UI.Xaml.Controls.Primitives.DragCompletedEventArgs e)
        {
            isManualChange = false;
            _isSliderReturning = false;
            if (VK_UI3.Services.MediaPlayerService.MediaPlayer?.PlaybackSession != null)
            {
                VK_UI3.Services.MediaPlayerService.MediaPlayer.PlaybackSession.Position = TimeSpan.FromMilliseconds(SliderPositionMs);
                var session = VK_UI3.Services.MediaPlayerService.MediaPlayer.PlaybackSession;
                discordRichPresenceManager.UpdatePlaybackState(session.PlaybackState, session.Position, session.NaturalDuration);
            }
        }

        private T FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent == null) return null;
            for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is T typedChild)
                    return typedChild;
                var childOfChild = FindChild<T>(child);
                if (childOfChild != null)
                    return childOfChild;
            }
            return null;
        }

        private void MediaPlayerService_PositionChanged(object sender, TimeSpan e)
        {
            TrackPositionMs = (long)e.TotalMilliseconds;
            if (!isManualChange && !_isSliderReturning)
            {
                SliderPositionMs = TrackPositionMs;
            }

            // Обновляем RedRectangle — эффект заполнения плеера (через диспетчер UI)
            this.DispatcherQueue.TryEnqueue(() =>
            {
                UpdateProgressFill();
            });
        }

        private void UpdateProgressFill()
        {
            if (TrackDurationMs > 0 && RootGrid != null)
            {
                var progress = Math.Clamp((double)TrackPositionMs / TrackDurationMs, 0.0, 1.0);
                var width = RootGrid.ActualWidth * progress;
                if (Math.Abs(width - _lastRenderedProgressWidth) >= 0.2)
                {
                    _lastRenderedProgressWidth = width;
                    RedRectangle.Width = width;
                }
            }
        }

        private void AudioPlayer_PropertyChanged(object sender, EventArgs e)
        {
            OnPropertyChanged(nameof(TrackDataThis));
        }

        private void RootGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                sliderTrackGridUP.Width = RootGrid.ActualWidth;
            });
        }

        #endregion

        #region Button Click Handlers

        private void Button_Play_Tapped(object sender, TappedRoutedEventArgs e)
        {
            TogglePlayPause();
        }

        private void PreviousBTN_Tapped(object sender, TappedRoutedEventArgs e)
        {
            VK_UI3.Services.MediaPlayerService.HandlePreviousTrack();
        }

        private void NextBTN_Tapped(object sender, TappedRoutedEventArgs e)
        {
            PlayNextTrack();
        }

        private void goToPlayList_BTN(object sender, TappedRoutedEventArgs e)
        {
            MainView.mainView.TogglePlayNowPanel();
        }

        private void repeatBTN_Tapped(object sender, TappedRoutedEventArgs e)
        {
            CycleRepeatMode();
        }

        private void TranslatetoStatus_Tapped(object sender, TappedRoutedEventArgs e)
        {
            ToggleShareStatus();
        }

        private void trackDoingBTN_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (VK_UI3.Services.MediaPlayerService.PlayingTrack == null) return;

            var button = sender as Button;
            if (button == null)
                return;

            FlyOutControl.ShowAt(button, new FlyoutShowOptions
            {
                Placement = FlyoutPlacementMode.LeftEdgeAlignedTop,
                Position = new Point(-228, -2)
            });
        }

        private void OpenFullScreen_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (CoverFullScreenButton != null)
            {
                AnimateCoverButton(false);
            }

            MainWindow.mainWindow?.ShowFullScreenPlayer();
        }

        private void CoverGrid_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            AnimateCoverButton(true);
        }

        private void CoverGrid_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            AnimateCoverButton(false);
        }

        private void AnimateCoverButton(bool show)
        {
            if (CoverFullScreenButton == null)
                return;

            if (show)
            {
                if (CoverFullScreenButton.Opacity > 0.05)
                    return;

                CoverFullScreenButton.Visibility = Visibility.Visible;
                CoverFullScreenButton.IsHitTestVisible = true;
            }
            else
            {
                if (CoverFullScreenButton.Opacity < 0.05)
                    return;

                CoverFullScreenButton.IsHitTestVisible = false;
            }

            var toOpacity = show ? 0.88 : 0.0;
            var animation = new DoubleAnimation
            {
                To = toOpacity,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            Storyboard.SetTarget(animation, CoverFullScreenButton);
            Storyboard.SetTargetProperty(animation, "Opacity");

            var storyboard = new Storyboard();
            storyboard.Children.Add(animation);

            if (!show)
            {
                storyboard.Completed += (_, __) =>
                {
                    if (CoverFullScreenButton != null)
                    {
                        CoverFullScreenButton.Visibility = Visibility.Collapsed;
                        CoverFullScreenButton.Opacity = 0;
                    }
                };
            }

            storyboard.Begin();
        }

        private void ListenTogether_Tapped(object sender, TappedRoutedEventArgs e)
        {
        	// Обработчик больше не используется — открытие через Flyout в XAML
        }

        private void Grid_Tapped(object sender, TappedRoutedEventArgs e)
        {
            VK_UI3.Services.MediaPlayerService.NotifyonClickonTrack();
        }

        private void openLirycBTN_Tapped(object sender, TappedRoutedEventArgs e)
        {
            MainView.mainView.ToggleLyricsPanel();
        }

        private static DateTime _lastEqInvoke = DateTime.MinValue;

        private void OpenEqalizer_Click(object sender, RoutedEventArgs e)
        {
            InvokeEqualizerDialog();
        }

        private void OpenEqalizer_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
        {
            e.Handled = true;
            InvokeEqualizerDialog();
        }

        private void InvokeEqualizerDialog()
        {
            if ((DateTime.UtcNow - _lastEqInvoke).TotalMilliseconds < 500)
                return;
            _lastEqInvoke = DateTime.UtcNow;

            ShowEqualizerDialog();
        }

        private async void ShowEqualizerDialog()
        {
            try
            {
                var xamlRoot = this.XamlRoot 
                    ?? MainWindow.mainWindow?.Content?.XamlRoot 
                    ?? Views.MainView.mainView?.XamlRoot;

                if (xamlRoot == null)
                {
                    try { System.IO.File.AppendAllText("eq_error.log", $"[{DateTime.Now}] xamlRoot is null\r\n"); } catch { }
                    return;
                }

                var dialog = new CustomDialog();
                dialog.XamlRoot = xamlRoot;
                dialog.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                dialog.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
                dialog.BorderThickness = new Thickness(0);
                dialog.Padding = new Thickness(0);
                dialog.Resources["ContentDialogMaxWidth"] = double.PositiveInfinity;
                dialog.Resources["ContentDialogMaxHeight"] = double.PositiveInfinity;

                var eqPage = new EqualizerControlPage();
                eqPage.CloseRequested += (s, args) =>
                {
                    try { dialog.Hide(); } catch { }
                };
                dialog.Content = eqPage;
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                try { System.IO.File.AppendAllText("eq_error.log", $"[{DateTime.Now}] Error showing equalizer dialog: {ex}\r\n"); } catch { }
                System.Diagnostics.Debug.WriteLine($"[Equalizer] Dialog error: {ex}");
            }
        }

        private void OpenMiniPlayer_Click(object sender, RoutedEventArgs e)
        {
            MiniPlayerManager.Toggle();
        }

        #endregion

        #region Slider Events

        private void VolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (isManualChange)
            {
                SliderPositionMs = (long)e.NewValue;
                VK_UI3.Services.MediaPlayerService.MediaPlayer.PlaybackSession.Position = TimeSpan.FromMilliseconds(e.NewValue);
            }
        }

        private void VolumeSlider_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            isManualChange = false;
            _isSliderReturning = true;
        }

        private void VolumeSlider_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            isManualChange = true;
            _isSliderReturning = false;
        }

        private void VolumeSlider_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            isManualChange = false;
            _isSliderReturning = true;
        }

        private void SoundSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            // Handle sound slider value changes if needed
        }

        private void SoundSlider_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            // Handle sound slider pointer entered event if needed
        }

        private void SoundSlider_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            // Handle sound slider pointer exited event if needed
        }

        #endregion

        #region Marquee Animation Events

        private void TitleTextBlock_Loaded(object sender, RoutedEventArgs e)
        {
            TitleTranslate.X = 0;
        }

        private void ArtistTextBlock_Loaded(object sender, RoutedEventArgs e)
        {
            ArtistTranslate.X = 0;
        }

        private void ApplyLiquidGlass(int effectiveCorner, Windows.Foundation.Point? spotlightPos = null)
        {
            if (LiquidGlassOverlay == null && SliderLiquidGlassOverlay == null) return;
            bool enabled = DynamicAccentService.IsLiquidGlassEnabled();
            if (!enabled)
            {
                if (LiquidGlassOverlay != null) LiquidGlassOverlay.Visibility = Visibility.Collapsed;
                if (SliderLiquidGlassOverlay != null) SliderLiquidGlassOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            double k = DynamicAccentService.GetLiquidGlassIntensity() / 100.0;
            var accent = DynamicAccentService.CurrentAccentColor;
            bool useAccentTint = DynamicAccentService.GetAccentMode() != "system";
            var tint = useAccentTint
                ? DynamicAccentService.BlendWithWhite(accent, 0.42)
                : Windows.UI.Color.FromArgb(255, 255, 255, 255);
            var deepTint = useAccentTint
                ? accent
                : Windows.UI.Color.FromArgb(255, 255, 255, 255);

            byte topRim = (byte)Math.Clamp((int)(135 * k), 22, 185);
            byte midRim = (byte)Math.Clamp((int)(28 * k), 6, 65);
            byte botRim = (byte)Math.Clamp((int)(64 * k), 12, 105);

            var rimBrush = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(0, 1)
            };
            rimBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(topRim, tint.R, tint.G, tint.B), Offset = 0.0 });
            rimBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(midRim, deepTint.R, deepTint.G, deepTint.B), Offset = 0.45 });
            rimBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(botRim, tint.R, tint.G, tint.B), Offset = 1.0 });

            Brush surfaceSheen;
            if (spotlightPos.HasValue)
            {
                var rad = new RadialGradientBrush
                {
                    Center = spotlightPos.Value,
                    GradientOrigin = spotlightPos.Value,
                    RadiusX = 0.38,
                    RadiusY = 1.2
                };
                rad.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)Math.Clamp((int)(88 * k), 16, 135), tint.R, tint.G, tint.B), Offset = 0.0 });
                rad.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)Math.Clamp((int)(34 * k), 6, 58), deepTint.R, deepTint.G, deepTint.B), Offset = 0.52 });
                rad.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, deepTint.R, deepTint.G, deepTint.B), Offset = 1.0 });
                surfaceSheen = rad;
            }
            else
            {
                var lin = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0),
                    EndPoint = new Windows.Foundation.Point(0, 1)
                };
                lin.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)Math.Clamp((int)(46 * k), 8, 82), tint.R, tint.G, tint.B), Offset = 0.0 });
                lin.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)Math.Clamp((int)(10 * k), 2, 22), deepTint.R, deepTint.G, deepTint.B), Offset = 0.50 });
                lin.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)Math.Clamp((int)(20 * k), 4, 38), tint.R, tint.G, tint.B), Offset = 1.0 });
                surfaceSheen = lin;
            }

            if (LiquidGlassOverlay != null)
            {
                LiquidGlassOverlay.Visibility = Visibility.Visible;
                LiquidGlassOverlay.CornerRadius = new CornerRadius(effectiveCorner);
                LiquidGlassOverlay.BorderBrush = rimBrush;
                LiquidGlassOverlay.Background = surfaceSheen;
            }

            if (SliderLiquidGlassOverlay != null && !spotlightPos.HasValue)
            {
                SliderLiquidGlassOverlay.Visibility = Visibility.Visible;
                SliderLiquidGlassOverlay.CornerRadius = new CornerRadius(effectiveCorner);
                SliderLiquidGlassOverlay.BorderBrush = rimBrush;
                SliderLiquidGlassOverlay.Background = surfaceSheen;
            }
        }

        private async void Page_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            isPointerOver = true;
            var storyboard = (Storyboard)this.Resources["SliderTrackMoveUp"];
            storyboard.Begin();
            _ = StartTitleMarqueeIfNeeded();
            _ = StartArtistMarqueeIfNeeded();
        }

        private void Page_PointerMoved(object sender, PointerRoutedEventArgs e)
        {
            if (RootGrid == null || !DynamicAccentService.IsLiquidGlassEnabled()) return;
            var pt = e.GetCurrentPoint(RootGrid).Position;
            double w = Math.Max(1.0, RootGrid.ActualWidth);
            double h = Math.Max(1.0, RootGrid.ActualHeight);
            var norm = new Windows.Foundation.Point(Math.Clamp(pt.X / w, 0.0, 1.0), Math.Clamp(pt.Y / h, 0.0, 1.0));
            int effectiveCorner = Math.Max(6, DynamicAccentService.GetCornerRadiusPixels());
            ApplyLiquidGlass(effectiveCorner, norm);
        }

        private void Page_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            isPointerOver = false;
            if (DynamicAccentService.IsLiquidGlassEnabled())
            {
                int effectiveCorner = Math.Max(6, DynamicAccentService.GetCornerRadiusPixels());
                ApplyLiquidGlass(effectiveCorner, null);
            }
            if (isManualChange)
            {
                isManualChange = false;
                _isSliderReturning = true;
            }
            var storyboard = (Storyboard)this.Resources["SliderTrackMoveDown"];
            storyboard.Begin();
            ReverseTitleMarquee();
            ReverseArtistMarquee();
        }

        private void TitleClipGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            TitleClipGrid.Clip = new RectangleGeometry
            {
                Rect = new Rect(0, 0, TitleClipGrid.ActualWidth, TitleClipGrid.ActualHeight)
            };
        }

        private void ArtistClipGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            ArtistClipGrid.Clip = new RectangleGeometry
            {
                Rect = new Rect(0, 0, ArtistClipGrid.ActualWidth, ArtistClipGrid.ActualHeight)
            };
        }

        #endregion

        #endregion

        #region Public Methods

        public static void NotifyoniVKUpdate()
        {
            VK_UI3.Services.MediaPlayerService.NotifyoniVKUpdate();
        }

        public static void NotifyonClickonTrack()
        {
            VK_UI3.Services.MediaPlayerService.NotifyonClickonTrack();
        }

        internal static void PlayNextTrack()
        {
            VK_UI3.Services.MediaPlayerService.PlayNextTrack();
        }


        internal static async void PlayList(IVKGetAudio userAudio)
        {
            VK_UI3.Services.MediaPlayerService.PlayList(userAudio);
        }

        #endregion

        #region Private Methods

        #region UI Helper Methods

        private void TogglePlayPause()
        {
            switch (VK_UI3.Services.MediaPlayerService.MediaPlayer.CurrentState)
            {
                case MediaPlayerState.Playing:
                    VK_UI3.Services.MediaPlayerService.MediaPlayer.Pause();
                    break;
                case MediaPlayerState.Paused:
                    VK_UI3.Services.MediaPlayerService.MediaPlayer.Play();
                    break;
            }

            UpdatePlayPauseButtonState();
        }

        private void UpdatePlayPauseButtonState()
        {
            if (changeIconPlayBTN == null)
                return;

            var currentState = VK_UI3.Services.MediaPlayerService.MediaPlayer?.CurrentState;
            switch (currentState)
            {
                case MediaPlayerState.Playing:
                    changeIconPlayBTN.ChangeFontIconWithAnimation("\uE769");
                    break;
                case MediaPlayerState.Paused:
                case MediaPlayerState.Closed:
                    changeIconPlayBTN.ChangeFontIconWithAnimation("\uE768");
                    break;
                default:
                    changeIconPlayBTN.ChangeFontIconWithAnimation("\uE768");
                    break;
            }
        }

        private async void AnimateCoverSlide(string? thumbnailUrl)
        {
            if (ImageThumb == null || ImageThumbTranslate == null || ImageThumbOld == null || ImageThumbOldTranslate == null)
                return;

            if (string.IsNullOrEmpty(thumbnailUrl) || thumbnailUrl == "null")
            {
                _coverSlideSb?.Stop();
                ImageThumb.Source = null;
                ImageThumbOld.Source = null;
                ImageThumbOld.Visibility = Visibility.Collapsed;
                ImageThumbTranslate.X = 0;
                ImageThumbOldTranslate.X = 0;
                _lastCoverUrl = null;
                return;
            }

            if (thumbnailUrl == _lastCoverUrl && ImageThumb.Source != null)
                return;

            _lastCoverUrl = thumbnailUrl;

            ImageSource? newImg = null;
            if (Uri.TryCreate(thumbnailUrl, UriKind.Absolute, out var uri))
            {
                if (_coverCacheManager != null && !uri.IsFile)
                {
                    try
                    {
                        newImg = await _coverCacheManager.GetCachedImageAsync(uri, false, 128);
                    }
                    catch { }
                }
                if (newImg == null)
                {
                    try
                    {
                        var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage { DecodePixelWidth = 128 };
                        bmp.UriSource = uri;
                        newImg = bmp;
                    }
                    catch
                    {
                        return;
                    }
                }
            }

            if (newImg == null || thumbnailUrl != _lastCoverUrl)
                return;

            if (ImageThumb.Source == null)
            {
                ImageThumb.Source = newImg;
                ImageThumbTranslate.X = 0;
                ImageThumbOld.Visibility = Visibility.Collapsed;
                return;
            }

            _coverSlideSb?.Stop();
            ImageThumbOld.Source = ImageThumb.Source;
            ImageThumbOld.Visibility = Visibility.Visible;
            ImageThumb.Source = newImg;
            ImageThumbOldTranslate.X = 0;
            ImageThumbTranslate.X = 60;

            var sb = new Storyboard();
            var dur = TimeSpan.FromMilliseconds(320);
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };

            var outAnim = new DoubleAnimation { From = 0, To = -60, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(outAnim, ImageThumbOldTranslate);
            Storyboard.SetTargetProperty(outAnim, "X");
            sb.Children.Add(outAnim);

            var inAnim = new DoubleAnimation { From = 60, To = 0, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(inAnim, ImageThumbTranslate);
            Storyboard.SetTargetProperty(inAnim, "X");
            sb.Children.Add(inAnim);

            sb.Completed += (_, _) =>
            {
                if (ImageThumbOld != null)
                {
                    ImageThumbOld.Visibility = Visibility.Collapsed;
                }
            };

            _coverSlideSb = sb;
            sb.Begin();
        }

        private void UpdateTrackInfoDisplay()
        {
            var currentTrack = VK_UI3.Services.MediaPlayerService.PlayingTrack ?? TrackDataThis;
            TrackDurationMs = (long)(currentTrack?.audio?.Duration * 1000 ?? 0);
            OnPropertyChanged(nameof(TrackPosition));
            OnPropertyChanged(nameof(TrackDataThis));

            AnimateCoverSlide(Thumbnail);
            changeText.ChangeTextWithAnimation(currentTrack?.audio?.Artist ?? string.Empty);
            changeText2.ChangeTextWithAnimation(currentTrack?.audio?.Title ?? string.Empty);

            if (FlacBadge != null)
            {
                FlacBadge.Visibility = (currentTrack?.audio?.HasFlac == true) ? Visibility.Visible : Visibility.Collapsed;
            }

            FlyOutControl.dataTrack = currentTrack;

            // Сбрасываем прогресс заполнения при смене трека (через диспетчер UI)
            this.DispatcherQueue.TryEnqueue(() =>
            {
                _lastRenderedProgressWidth = 0;
                RedRectangle.Width = 0;
            });
        }

        private void HandleTrackPlayedHighlighting()
        {
            var highlightSetting = SettingsTable.GetSetting("HighlightPlayedTracks");
            if (highlightSetting != null && highlightSetting.settingValue.Equals("1") && VK_UI3.Services.MediaPlayerService.PlayingTrack != null)
            {
                VK_UI3.Services.MediaPlayerService.PlayingTrack.iVKGetAudio?.SelectAudio(VK_UI3.Services.MediaPlayerService.PlayingTrack);
            }
        }

        private void CycleRepeatMode()
        {
            try
            {
                var currentSetting = SettingsTable.GetSetting("playNext").settingValue;
                string newSetting = currentSetting switch
                {
                    "RepeatOne" => "RepeatAll",
                    "RepeatAll" => "Shuffle",
                    "Shuffle" => "RepeatOne",
                    _ => "RepeatOne"
                };

                SettingsTable.SetSetting("playNext", newSetting);
                setButtonPlayNext();
            }
            catch { }
        }

        private void ToggleShareStatus()
        {
            var share = SettingsTable.GetSetting("shareFriend");
            if (share.settingValue == "false")
            {
                SettingsTable.SetSetting("shareFriend", "true");
                iVKGetAudio?.shareToVK();
            }
            else
            {
                SettingsTable.SetSetting("shareFriend", "false");
            }
            setStatusIcon();
        }

        private void setButtonPlayNext()
        {
            try
            {
                if (SettingsTable.GetSetting("playNext") == null)
                {
                    SettingsTable.SetSetting("playNext", "RepeatAll");
                }

                switch (SettingsTable.GetSetting("playNext").settingValue)
                {
                    case "RepeatOne":
                        animateFontIcon.ChangeFontIconWithAnimation("\uE8ED");
                        iVKGetAudio?.UnShuffleList();
                        break;
                    case "Shuffle":
                        animateFontIcon.ChangeFontIconWithAnimation("\uE8B1");
                        iVKGetAudio?.setShuffle();
                        break;
                    case "RepeatAll":
                        animateFontIcon.ChangeFontIconWithAnimation("\uE8EE");
                        iVKGetAudio?.UnShuffleList();
                        break;
                }
            }
            catch { }
        }

        public void setStatusIcon()
        {
            var share = SettingsTable.GetSetting("shareFriend");
            if (share == null)
            {
                share = new SettingsTable
                {
                    settingName = "shareFriend",
                    settingValue = "false"
                };
                DatabaseHandler.getConnect().Insert(share);
            }

            if (statusAnimate == null)
                return;

            if (bool.Parse(share.settingValue))
            {
                statusAnimate.ChangeFontIconWithAnimation("\uE701");
            }
            else
            {
                statusAnimate.ChangeFontIconWithAnimation("\uEB5E");
            }
        }

        private void UpdateDiscordState(ExtendedAudio track = null)
        {
            var setting = DB.SettingsTable.GetSetting("DisableDiscordIntegration");
            if (setting != null && setting.settingValue.Equals("1"))
            {
                discordRichPresenceManager.ClearPresence();
                return;
            }

            var currentTrack = track ?? VK_UI3.Services.MediaPlayerService.PlayingTrack ?? VK_UI3.Services.MediaPlayerService._trackDataThis;
            if (currentTrack == null)
            {
                try { currentTrack = TrackDataThis; } catch { }
            }

            discordRichPresenceManager.SetTrack(currentTrack, VK_UI3.Services.MediaPlayerService.MediaPlayer);
        }

        private void DisableAllChildren(DependencyObject parent, bool enable = false)
        {
            if (enable == enablinUI) return;
            enablinUI = enable;

            this.DispatcherQueue.TryEnqueue(async () =>
            {
                var count = VisualTreeHelper.GetChildrenCount(parent);
                for (int i = 0; i < count; i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    if (child is Control control)
                    {
                        control.IsEnabled = enable;
                    }
                    DisableAllChildren(child, enable);
                }
            });
        }

        #endregion

        #region Animation Methods

        private async Task AnimateTranslate(TranslateTransform transform, double to, double durationSeconds)
        {
            var storyboard = new Storyboard();
            var animation = new DoubleAnimation
            {
                To = to,
                Duration = TimeSpan.FromSeconds(durationSeconds),
                EnableDependentAnimation = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };

            Storyboard.SetTarget(animation, transform);
            Storyboard.SetTargetProperty(animation, "X");
            storyboard.Children.Add(animation);
            storyboard.Begin();
            await Task.Delay((int)(durationSeconds * 1000));
        }

        private async Task StartTitleMarqueeIfNeeded()
        {
            if (isTitleAnimating) return;
            isTitleAnimating = true;

            await Task.Delay(100);
            var outerGrid = (FrameworkElement)TitleClipGrid.Parent;
            double containerWidth = outerGrid.ActualWidth;
            double textWidth = TitleTextBlock.ActualWidth;

            if (textWidth > containerWidth && isPointerOver)
            {
                titleMarqueeOffset = containerWidth - textWidth - 15;
                while (isPointerOver)
                {
                    await AnimateTranslate(TitleTranslate, titleMarqueeOffset, 3);
                    await AnimateTranslate(TitleTranslate, 0, 1);
                    await Task.Delay(2000);
                }
            }
            isTitleAnimating = false;
        }

        private async Task StartArtistMarqueeIfNeeded()
        {
            if (isArtistAnimating) return;
            isArtistAnimating = true;

            await Task.Delay(100);
            var outerGrid = (FrameworkElement)ArtistClipGrid.Parent;
            double containerWidth = outerGrid.ActualWidth;
            double textWidth = ArtistTextBlock.ActualWidth;

            if (textWidth > containerWidth && isPointerOver)
            {
                artistMarqueeOffset = containerWidth - textWidth - 15;
                while (isPointerOver)
                {
                    await AnimateTranslate(ArtistTranslate, artistMarqueeOffset, 3);
                    await AnimateTranslate(ArtistTranslate, 0, 1);
                    await Task.Delay(2000);
                }
            }
            isArtistAnimating = false;
        }

        private void ReverseTitleMarquee()
        {
            _ = AnimateTranslate(TitleTranslate, 0, 1);
        }

        private void ReverseArtistMarquee()
        {
            _ = AnimateTranslate(ArtistTranslate, 0, 1);
        }

        #endregion

        #region Data Access Methods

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

        #endregion

        #endregion

        #region Property Change Notification

        protected void OnPropertyChanged(string propertyName)
        {
            try
            {
                this.DispatcherQueue.TryEnqueue(async () =>
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
                });
            }
            catch { }
        }

        #endregion

        #region MediaPlayer Event Handlers

        private void MediaPlayer_CurrentStateChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                UpdatePlayPauseButtonState();
                if (sender?.PlaybackSession != null)
                {
                    discordRichPresenceManager.UpdatePlaybackState(
                        sender.PlaybackSession.PlaybackState,
                        sender.PlaybackSession.Position,
                        sender.PlaybackSession.NaturalDuration);
                }
            });
        }

        #endregion
    }
}