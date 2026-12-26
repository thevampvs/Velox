using KrotosNavigationFrame;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using MusicX.Core.Models;
using MusicX.Core.Services;
using MusicX.Services;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.Controllers;
using VK_UI3.DB;
using VK_UI3.DownloadTrack;
using VK_UI3.Helpers.Animations;
using VK_UI3.Services;
using VK_UI3.Views.ModalsPages;
using VK_UI3.Views.Notification;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using VkNet.Model.Attachments;
using static System.Collections.Specialized.BitVector32;
using static VK_UI3.DB.AccountsDB;
using static VK_UI3.Views.SectionView;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Views
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class MainView : Microsoft.UI.Xaml.Controls.Page, INotifyPropertyChanged
    {
        public static MainView mainView;
        public static string HomeSectionId = null;
        public static MusicX.Core.Models.Section? CachedExploreSection { get; set; }
        private static NavigateFrame frame;
        public NavigateFrame ContentFramePublic => ContentFrame;

        public MainView()
        {
            this.InitializeComponent();


            // FramePlayer.RenderTransform = trans;
            frame = ContentFrame;
            mainView = this;

            //OpenMyPage(SectionType.MyListAudio);

            this.Loaded += MainView_Loaded;
            this.Loading += MainView_Loading;

        }

        private void MainView_Loading(FrameworkElement sender, object args)
        {
            VK.EnsureAuthorized();
            NavWiv.IsPaneOpen = false;

            if (!new CheckFFmpeg().IsExist())
            {
                MainWindow.mainWindow.requstDownloadFFMpegAsync();
            }
        }

        public void updateAllWithReacreate()
        {
            TempPlayLists.TempPlayLists.updateNextRequest = true;
            if (ContentFrame.Children.Count != 0)
            {
                _ = CreateNavigation();
            }
            else
            {
                OpenMyPage(SectionType.MyListAudio);
            }
        }

        private void MainView_Unloaded(object sender, RoutedEventArgs e)
        {
            ContentFrame.Navigated -= ContentFrame_Navigated;
            NavWiv.BackRequested -= NavWiv_BackRequested;
            AccountsDB.ChanhgeActiveAccount -= ChangeAccount;
            this.KeyDown -= MainView_KeyDown;
    
            this.Unloaded -= MainView_Unloaded;





            MainWindow.mainWindow.onBackClicked -= back;

            DynamicAccentService.AccentColorChanged -= OnDynamicAccentChanged;
            DynamicAccentService.UiPreferencesChanged -= OnUiPreferencesChanged;
            HookAmbientRendering(false);

            CollapseAnimation.Completed -= CollapseAnimation_Completed;
            CollapseAnimationPlayingList.Completed -= CollapseAnimationPlayingList_Completed;


            this.Unloaded -= MainView_Unloaded;



            _ = CheckMemberVK();
        }

        private void MainView_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.F5)
            {
                MainWindow.onRefreshClickedvoid();
            }
            else if (e.Key == Windows.System.VirtualKey.F)
            {
                var ctrlDown = Microsoft.UI.Input.InputKeyboardSource
                    .GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
                    .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                if (ctrlDown)
                {
                    if (ContentFrame?.frameCurrent?.sectionType != SectionType.Search)
                    {
                        OpenSection("search", SectionType.Search);
                    }
                    showSearch();
                    Search?.FocusSearchBox();
                    e.Handled = true;
                }
            }
        }


        public void openGenerator(IVKGetAudio iVKGetAudio , string unicID, string genBy = "genBy")
        {
            var a = new CreatePlayList(iVKGetAudio, genBy, unicID);
            OpenGenerator(a);

        }
        public void openGenerator(AudioPlaylist playList, string unicID, string genBy = null)
        {
            var a = new CreatePlayList(playList, true, genBy, unicID);
            OpenGenerator(a);
        }
        private void OpenGenerator(CreatePlayList createPlayList)
        {

            ContentDialog dialog = new CustomDialog();

            dialog.XamlRoot = this.XamlRoot;
            dialog.Transitions = new TransitionCollection
                {
                new PopupThemeTransition()
                };

        

            dialog.Content = createPlayList;
            dialog.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
            EventHandler cancelPressedHandler = null;
            cancelPressedHandler = (s, e) =>
            {
                try
                {
                    if (dialog != null)
                        dialog.Hide();
                    dialog = null;
                }
                catch
                {

                }
                finally
                {
                    createPlayList.cancelPressed -= cancelPressedHandler;
                }
            };

            createPlayList.cancelPressed += cancelPressedHandler;


            dialog.ShowAsync();

        }


        private static DispatcherQueue dispatcherQueue = null;
        private void MainView_Loaded(object sender, RoutedEventArgs e)
        {

            NavWiv.IsPaneOpen = false;
            //OpenMyPage(SectionType.MyListAudio);
            ContentFrame.Navigated += ContentFrame_Navigated;

            NavWiv.BackRequested += NavWiv_BackRequested;

            MainWindow.mainWindow.onBackClicked += back;

            ListeningStatsService.Initialize();

            AccountsDB.ChanhgeActiveAccount += ChangeAccount;
            CollapseAnimation.Completed += CollapseAnimation_Completed;
            CollapseAnimationPlayingList.Completed += CollapseAnimationPlayingList_Completed;
            ;


            this.KeyDown += MainView_KeyDown;

            this.Unloaded += MainView_Unloaded;

            _ = CreateNavigation();
            dispatcherQueue = this.DispatcherQueue;

            MainWindow.mainWindow.MainWindow_showRefresh();

            _ = CheckMemberVK();
            ApplyTransparency();

            DynamicAccentService.Initialize(this.DispatcherQueue);

            DynamicAccentService.AccentColorChanged -= OnDynamicAccentChanged;
            DynamicAccentService.AccentColorChanged += OnDynamicAccentChanged;
            DynamicAccentService.UiPreferencesChanged -= OnUiPreferencesChanged;
            DynamicAccentService.UiPreferencesChanged += OnUiPreferencesChanged;
            MediaPlayerService.AudioPlayedChangeEvent -= OnMainQueueTrackOrListUpdated;
            MediaPlayerService.AudioPlayedChangeEvent += OnMainQueueTrackOrListUpdated;
            MediaPlayerService.oniVKUpdate -= OnMainQueueTrackOrListUpdated;
            MediaPlayerService.oniVKUpdate += OnMainQueueTrackOrListUpdated;
            IVKGetAudio.AnyQueueTracksBatchResolved -= OnMainAnyQueueTracksBatchResolved;
            IVKGetAudio.AnyQueueTracksBatchResolved += OnMainAnyQueueTracksBatchResolved;
            ApplyAmbientGlowStyle();
        }

        private string _ambientStyle = "blobs";
        private double _ambientIntensity = 0.55;
        private double _ambientSize = 1.30;
        private double _ambientSpeed = 1.20;
        private double _ambientPhase = 0;
        private bool _isAmbientRenderingHooked = false;
        private bool _isAmbientBassStarted = false;
        private readonly Stopwatch _ambientSw = new();
        private double _ambientLastSec = 0;
        private double _ambientBassLevel = 0;
        private readonly float[] _ambientSpectrum = new float[16];
        private Windows.UI.Color _ambientTargetColor = Windows.UI.Color.FromArgb(255, 99, 102, 241);
        private Windows.UI.Color _ambientCurrentColor = Windows.UI.Color.FromArgb(255, 99, 102, 241);
        private Windows.UI.Color _lastBrushedColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
        private double _lastBrushedIntensity = -1;
        private string _lastBrushedStyle = "";

        private void OnDynamicAccentChanged(object? sender, Windows.UI.Color color)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                _ambientTargetColor = color;
                UpdateAmbientBrushes(force: true);
            });
        }

        private void OnUiPreferencesChanged(object? sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(ApplyAmbientGlowStyle);
        }

        private void ApplyAmbientGlowStyle()
        {
            if (AmbientGlowContainer == null) return;
            _ambientStyle = DynamicAccentService.GetMainAmbientStyle();
            _ambientIntensity = DynamicAccentService.GetMainAmbientIntensity() / 100.0;
            _ambientSize = DynamicAccentService.GetMainAmbientSize() / 100.0;
            _ambientSpeed = DynamicAccentService.GetMainAmbientSpeed() / 100.0;
            _ambientTargetColor = DynamicAccentService.CurrentAccentColor;

            bool wantBass = _ambientStyle == "bass";
            if (wantBass && !_isAmbientBassStarted)
            {
                AudioVisualizerService.Start();
                _isAmbientBassStarted = true;
            }
            else if (!wantBass && _isAmbientBassStarted)
            {
                AudioVisualizerService.Stop();
                _isAmbientBassStarted = false;
            }

            if (_ambientStyle == "off")
            {
                AmbientGlowContainer.Visibility = Visibility.Collapsed;
                HookAmbientRendering(false);
                return;
            }

            AmbientGlowContainer.Visibility = Visibility.Visible;
            AmbientGlowContainer.Opacity = 1.0;
            bool isWave = _ambientStyle == "wave";
            if (AmbientWaveRect != null)
                AmbientWaveRect.Visibility = isWave ? Visibility.Visible : Visibility.Collapsed;
            if (AmbientBlob1 != null)
                AmbientBlob1.Visibility = isWave ? Visibility.Collapsed : Visibility.Visible;
            if (AmbientBlob2 != null)
                AmbientBlob2.Visibility = (!isWave && _ambientStyle != "aura") ? Visibility.Visible : Visibility.Collapsed;
            if (AmbientBlob3 != null)
                AmbientBlob3.Visibility = (!isWave && (_ambientStyle == "blobs" || _ambientStyle == "bass")) ? Visibility.Visible : Visibility.Collapsed;

            UpdateAmbientBrushes(force: true);
            HookAmbientRendering(true);
        }

        private void HookAmbientRendering(bool hook)
        {
            if (hook && !_isAmbientRenderingHooked)
            {
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering += Ambient_Rendering;
                _isAmbientRenderingHooked = true;
                if (!_ambientSw.IsRunning) _ambientSw.Start();
                _ambientLastSec = _ambientSw.Elapsed.TotalSeconds;
            }
            else if (!hook && _isAmbientRenderingHooked)
            {
                Microsoft.UI.Xaml.Media.CompositionTarget.Rendering -= Ambient_Rendering;
                _isAmbientRenderingHooked = false;
                if (_isAmbientBassStarted)
                {
                    AudioVisualizerService.Stop();
                    _isAmbientBassStarted = false;
                }
            }
        }

        private void UpdateAmbientBrushes(bool force = false)
        {
            if (AmbientGlowContainer == null || _ambientStyle == "off") return;

            var c = _ambientCurrentColor;
            if (!force &&
                Math.Abs(c.R - _lastBrushedColor.R) < 2 &&
                Math.Abs(c.G - _lastBrushedColor.G) < 2 &&
                Math.Abs(c.B - _lastBrushedColor.B) < 2 &&
                Math.Abs(_ambientIntensity - _lastBrushedIntensity) < 0.02 &&
                _ambientStyle == _lastBrushedStyle)
            {
                return;
            }

            _lastBrushedColor = c;
            _lastBrushedIntensity = _ambientIntensity;
            _lastBrushedStyle = _ambientStyle;

            var c2 = DynamicAccentService.ShiftHue(c, 0.12, 1.08, 0.02);
            var c3 = DynamicAccentService.ShiftHue(c, -0.12, 1.05, -0.02);

            byte a1 = (byte)Math.Clamp((int)(125 * _ambientIntensity), 8, 185);
            byte a2 = (byte)Math.Clamp((int)(105 * _ambientIntensity), 6, 160);
            byte a3 = (byte)Math.Clamp((int)(95 * _ambientIntensity), 5, 145);

            if (_ambientStyle == "wave" && AmbientWaveRect != null)
            {
                var waveBrush = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0),
                    EndPoint = new Windows.Foundation.Point(1, 1)
                };
                waveBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(a1 * 0.85), c.R, c.G, c.B), Offset = 0.0 });
                waveBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(a2, c2.R, c2.G, c2.B), Offset = 0.35 });
                waveBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(a3, c3.R, c3.G, c3.B), Offset = 0.70 });
                waveBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(a1 * 0.65), c.R, c.G, c.B), Offset = 1.0 });
                AmbientWaveRect.Fill = waveBrush;
                return;
            }

            if (AmbientBlob1 != null)
                AmbientBlob1.Fill = CreateRadialBlobBrush(c, a1);
            if (AmbientBlob2 != null)
                AmbientBlob2.Fill = CreateRadialBlobBrush(c2, a2);
            if (AmbientBlob3 != null)
                AmbientBlob3.Fill = CreateRadialBlobBrush(c3, a3);
        }

        private static RadialGradientBrush CreateRadialBlobBrush(Windows.UI.Color color, byte centerAlpha)
        {
            var brush = new RadialGradientBrush
            {
                Center = new Windows.Foundation.Point(0.5, 0.5),
                GradientOrigin = new Windows.Foundation.Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            // Мягкий 6-точечный спад без резких границ
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(centerAlpha, color.R, color.G, color.B), Offset = 0.0 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.72), color.R, color.G, color.B), Offset = 0.22 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.42), color.R, color.G, color.B), Offset = 0.46 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.18), color.R, color.G, color.B), Offset = 0.70 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb((byte)(centerAlpha * 0.05), color.R, color.G, color.B), Offset = 0.88 });
            brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, color.R, color.G, color.B), Offset = 1.0 });
            return brush;
        }

        private void Ambient_Rendering(object? sender, object e)
        {
            if (AmbientGlowContainer == null || _ambientStyle == "off") return;
            if (FullScreenView.fullScreenView?.Visibility == Visibility.Visible) return;

            double nowSec = _ambientSw.Elapsed.TotalSeconds;
            if (nowSec - _ambientLastSec < 0.032) return; // ~30 FPS для экономии ЦП
            double dt = Math.Clamp(nowSec - _ambientLastSec, 0.001, 0.08);
            _ambientLastSec = nowSec;
            _ambientPhase += dt * _ambientSpeed;
            double t = _ambientPhase;

            // Плавный переход цвета при смене трека
            double colorLerp = 1.0 - Math.Exp(-3.5 * dt);
            _ambientCurrentColor = Windows.UI.Color.FromArgb(
                255,
                (byte)Math.Clamp(Math.Round(_ambientCurrentColor.R + (_ambientTargetColor.R - _ambientCurrentColor.R) * colorLerp), 0, 255),
                (byte)Math.Clamp(Math.Round(_ambientCurrentColor.G + (_ambientTargetColor.G - _ambientCurrentColor.G) * colorLerp), 0, 255),
                (byte)Math.Clamp(Math.Round(_ambientCurrentColor.B + (_ambientTargetColor.B - _ambientCurrentColor.B) * colorLerp), 0, 255));
            UpdateAmbientBrushes();

            if (_ambientStyle == "aura")
            {
                // Спокойное единое дыхание по центру экрана
                double breath = _ambientSize * (1.15 + 0.12 * Math.Sin(t * 0.65));
                if (AmbientBlob1Transform != null)
                {
                    AmbientBlob1Transform.ScaleX = breath;
                    AmbientBlob1Transform.ScaleY = breath;
                    AmbientBlob1Transform.TranslateX = 28 * Math.Sin(t * 0.3);
                    AmbientBlob1Transform.TranslateY = 20 * Math.Cos(t * 0.35);
                }
            }
            else if (_ambientStyle == "blobs")
            {
                // Широкие плавающие орбиты по всему окну
                if (AmbientBlob1Transform != null)
                {
                    AmbientBlob1Transform.TranslateX = -220 + 260 * Math.Sin(t * 0.32);
                    AmbientBlob1Transform.TranslateY = -140 + 180 * Math.Cos(t * 0.25);
                    double s1 = _ambientSize * (1.0 + 0.12 * Math.Sin(t * 0.45));
                    AmbientBlob1Transform.ScaleX = s1;
                    AmbientBlob1Transform.ScaleY = s1;
                }
                if (AmbientBlob2Transform != null)
                {
                    AmbientBlob2Transform.TranslateX = 220 + 240 * Math.Cos(t * 0.28);
                    AmbientBlob2Transform.TranslateY = -80 + 200 * Math.Sin(t * 0.34);
                    double s2 = _ambientSize * (0.95 + 0.14 * Math.Cos(t * 0.39));
                    AmbientBlob2Transform.ScaleX = s2;
                    AmbientBlob2Transform.ScaleY = s2;
                }
                if (AmbientBlob3Transform != null)
                {
                    AmbientBlob3Transform.TranslateX = 250 * Math.Sin(t * 0.23 + 1.6);
                    AmbientBlob3Transform.TranslateY = 180 + 150 * Math.Cos(t * 0.29);
                    double s3 = _ambientSize * (1.05 + 0.11 * Math.Sin(t * 0.37 + 0.9));
                    AmbientBlob3Transform.ScaleX = s3;
                    AmbientBlob3Transform.ScaleY = s3;
                }
            }
            else if (_ambientStyle == "bass")
            {
                double bass = 0;
                bool isPlaying = MediaPlayerService.MediaPlayer?.PlaybackSession?.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Playing;
                if (isPlaying)
                {
                    if (!_isAmbientBassStarted)
                    {
                        AudioVisualizerService.Start();
                        _isAmbientBassStarted = true;
                    }
                    bass = AudioVisualizerService.GetBeatMetrics();
                }
                double attack = 1.0 - Math.Exp(-32.0 * dt);
                double release = 1.0 - Math.Exp(-9.5 * dt);
                _ambientBassLevel = bass > _ambientBassLevel
                    ? _ambientBassLevel + (bass - _ambientBassLevel) * attack
                    : _ambientBassLevel - (_ambientBassLevel - bass) * release;

                double pulse = Math.Clamp(_ambientBassLevel, 0, 1);
                AmbientGlowContainer.Opacity = Math.Clamp(0.28 + pulse * 0.72, 0.25, 1.0);

                if (AmbientBlob1Transform != null)
                {
                    double s1 = _ambientSize * (0.78 + pulse * 0.75);
                    AmbientBlob1Transform.ScaleX = s1;
                    AmbientBlob1Transform.ScaleY = s1;
                    AmbientBlob1Transform.TranslateX = -180 + 140 * Math.Sin(t * 0.38);
                    AmbientBlob1Transform.TranslateY = -100 + 90 * Math.Cos(t * 0.32);
                }
                if (AmbientBlob2Transform != null)
                {
                    double s2 = _ambientSize * (0.74 + pulse * 0.68);
                    AmbientBlob2Transform.ScaleX = s2;
                    AmbientBlob2Transform.ScaleY = s2;
                    AmbientBlob2Transform.TranslateX = 180 + 140 * Math.Cos(t * 0.33);
                    AmbientBlob2Transform.TranslateY = 80 * Math.Sin(t * 0.36);
                }
                if (AmbientBlob3Transform != null)
                {
                    double s3 = _ambientSize * (0.82 + pulse * 0.80);
                    AmbientBlob3Transform.ScaleX = s3;
                    AmbientBlob3Transform.ScaleY = s3;
                    AmbientBlob3Transform.TranslateY = 140;
                }
            }
            else if (_ambientStyle == "wave" && AmbientWaveTransform != null)
            {
                double ws = Math.Max(1.35, 1.25 * _ambientSize);
                AmbientWaveTransform.ScaleX = ws + 0.14 * Math.Sin(t * 0.45);
                AmbientWaveTransform.ScaleY = ws + 0.14 * Math.Cos(t * 0.52);
                AmbientWaveTransform.TranslateX = 140 * Math.Sin(t * 0.35);
                AmbientWaveTransform.TranslateY = 80 * Math.Cos(t * 0.28);
            }
        }

        public void UpdateWallpaper(Microsoft.UI.Xaml.Media.ImageSource image, double dimPercent)
        {
            var backdropSetting = DB.SettingsTable.GetSetting("backDrop");
            string mode = backdropSetting?.settingValue;
            bool isCustom = mode == "custom_image" || mode == "track_cover";

            if (isCustom && image != null)
            {
                MainViewWallpaperImage.Source = image;
                MainViewWallpaperDimRectangle.Opacity = Math.Clamp(dimPercent / 100.0, 0.0, 0.95);
                MainViewWallpaperContainer.Visibility = Visibility.Visible;

                try
                {
                    var anim = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
                    {
                        From = 0.4,
                        To = 1.0,
                        Duration = TimeSpan.FromMilliseconds(400),
                        EnableDependentAnimation = true
                    };
                    var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
                    Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(anim, MainViewWallpaperImage);
                    Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(anim, "Opacity");
                    sb.Children.Add(anim);
                    sb.Begin();
                }
                catch { }
            }
            else
            {
                MainViewWallpaperContainer.Visibility = Visibility.Collapsed;
                MainViewWallpaperImage.Source = null;
            }

            ApplyTransparency();
        }

        public void SetWallpaperDim(double dimPercent)
        {
            if (MainViewWallpaperDimRectangle != null)
            {
                MainViewWallpaperDimRectangle.Opacity = Math.Clamp(dimPercent / 100.0, 0.0, 0.95);
            }
        }

        public void ApplyTransparency()
        {
            try
            {
                MakeTreeTransparent(NavWiv);
            }
            catch { }
        }

        private static void MakeTreeTransparent(DependencyObject root)
        {
            if (root == null) return;

            // Никогда не лезем внутрь интерактивных элементов, кнопок и списков, чтобы не ломать клики, ховеры и визуальные эффекты
            if (root is NavigationViewItem ||
                root is NavigationViewItemBase ||
                root is Microsoft.UI.Xaml.Controls.Button ||
                root is ListViewItem ||
                root is ItemsControl ||
                root is ListView ||
                root is GridView)
            {
                return;
            }

            if (root is SplitView splitView)
            {
                splitView.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                splitView.PaneBackground = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            }

            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is NavigationViewItem ||
                    child is NavigationViewItemBase ||
                    child is Microsoft.UI.Xaml.Controls.Button ||
                    child is ListViewItem ||
                    child is ItemsControl ||
                    child is ListView ||
                    child is GridView)
                {
                    continue;
                }

                if (child is SplitView sv)
                {
                    sv.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                    sv.PaneBackground = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                }

                MakeTreeTransparent(child);
            }
        }

        private void CollapseAnimationPlayingList_Completed(object sender, object e)
        {
            if (SectionViewPageNowPlayingList.Opacity == 0)
                SectionViewPageNowPlayingList.Visibility = Visibility.Collapsed;
        }

        private async Task CheckMemberVK()
        {
            var member = await VK.api.Groups.IsMemberAsync(
                "228945184",
                DB.AccountsDB.activeAccount.id
            );
            if (member.Count == 0)
                return;

            if (member[0].Member)
                return;

            var setting = DB.SettingsTable.GetSetting("dateMemberCheck");
            if (setting != null && !string.IsNullOrEmpty(setting.settingValue))
            {
                if (DateTime.TryParse(setting.settingValue, out var lastCheckDate))
                {
                    
                    if (!((DateTime.Now.Date - lastCheckDate.Date).TotalDays >= 30))
                    {
                        return;
                    }
                }
            }
           
            DB.SettingsTable.SetSetting("dateMemberCheck", DateTime.Now.Date.ToString());
        }



        private void CollapseAnimation_Completed(object sender, object e)
        {
            if (LyricPage.Opacity == 0)
                LyricPage.Visibility = Visibility.Collapsed;
        }

        private async void back(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (ContentFrame.CanGoBack)
                    ContentFrame.GoBack();
            });
        }

        private void ChangeAccount(object sender, EventArgs e)
        {
            updateAllWithReacreate();
        }



        private void NavWiv_BackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
        {
            if (ContentFrame.CanGoBack)
            {
                ContentFrame.GoBack();
            }
        }

        private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
        {
            if (ContentFrame.CanGoBack && !navToAnotherPage)
            {
                MainWindow.mainWindow.backBTNShow();

            }
            else
            {
                MainWindow.mainWindow.backBTNHide();
            }

            if (ContentFrame.frameCurrent.sectionType == SectionType.Search)
            {
                MainView.mainView.showSearch();
            }
            else
            {
                MainView.mainView.hideSearch();
            }
            ApplyTransparency();
            navToAnotherPage = false;
        }

        protected void OnPropertyChanged(string propertyName)
        {
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                //   this.ImgUri = uri;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            });
        }



        public List<AnimatedNavMenuController> navMenuControllers = new();
        private CancellationTokenSource _cts = new CancellationTokenSource();
        //   private CancellationTokenSource cts = null;
        
        // Поле для хранения предзагруженных данных "Что слушают"
        private List<ListeningItem> _whatListeningData;

        private async Task CreateNavigation()
        {
            // Отменить предыдущую задачу, если она была запущена
            _cts.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;


            _ = Task.Run(async () =>
            {
                try
                {
                    this.DispatcherQueue.TryEnqueue(async () =>
                    {
                        // Удаляем существующую кнопку повторной попытки, если она есть
                        var existingRetryButton = NavWiv.MenuItems.OfType<NavigationViewItem>()
                        .FirstOrDefault(item => item.Tag?.ToString() == "retry_button");
                    });

                    ObservableCollection<NavSettings> navSettings = new ObservableCollection<NavSettings>();

                    this.DispatcherQueue.TryEnqueue(async () =>
                    {
                        NavWiv.SelectedItem = 0;
                        navigateInvoke();
                        ClearMenuItems();
                    });

                    var catalogs = await VK.vkService.GetAudioCatalogAsync();


                    token.ThrowIfCancellationRequested();

                    
                    var updatesSection = await VK.vkService.GetAudioCatalogAsync("https://vk.ru/audio?section=updates");

                    token.ThrowIfCancellationRequested();
                    if (updatesSection.Catalog?.Sections?.Count > 0)
                    {
                        var section = updatesSection.Catalog.Sections[0];
                        section.Title = "Подписки";
                        catalogs.Catalog.Sections.Insert(catalogs.Catalog.Sections.Count - 1, section);
                    }



                    var sectionsService = StaticService.Container.GetRequiredService<ICustomSectionsService>();
                    catalogs.Catalog.Sections.AddRange(await sectionsService.GetSectionsAsync().ToArrayAsync());

                    if (catalogs.Catalog?.Sections != null)
                    {
                        var mixMainSection = catalogs.Catalog.Sections.FirstOrDefault(s =>
                            !string.Equals(s.Title, "Моя музыка", StringComparison.OrdinalIgnoreCase) &&
                            (
                                string.Equals(s.Title, "Главная", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(s.Title, "Обзор", StringComparison.OrdinalIgnoreCase) ||
                                (!string.IsNullOrEmpty(s.Url) && (s.Url.Contains("explore") || s.Url.Contains("main") || s.Url.Contains("discover"))) ||
                                s.Id == "explore" || s.Id == "main" ||
                                (s.Blocks != null && s.Blocks.Any(b => b.DataType != null && b.DataType.Contains("mix")))
                            )
                        );

                        if (mixMainSection != null)
                        {
                            mixMainSection.Title = "Главная";
                            HomeSectionId = mixMainSection.Id;
                            CachedExploreSection = mixMainSection;
                            catalogs.Catalog.Sections.Remove(mixMainSection);
                            catalogs.Catalog.Sections.Insert(0, mixMainSection);
                        }
                        else
                        {
                            try
                            {
                                var exploreCatalog = await VK.vkService.GetAudioCatalogAsync("https://vk.ru/audio?section=explore");
                                var sec = PickTargetSection(exploreCatalog?.Catalog, "explore");
                                if (sec != null)
                                {
                                    sec.Title = "Главная";
                                    HomeSectionId = sec.Id;
                                    CachedExploreSection = sec;
                                    catalogs.Catalog.Sections.Insert(0, sec);
                                }
                            }
                            catch
                            {
                                try
                                {
                                    var mainCatalog = await VK.vkService.GetAudioCatalogAsync("https://vk.com/audio?section=explore");
                                    var sec = PickTargetSection(mainCatalog?.Catalog, "explore");
                                    if (sec != null)
                                    {
                                        sec.Title = "Главная";
                                        HomeSectionId = sec.Id;
                                        CachedExploreSection = sec;
                                        catalogs.Catalog.Sections.Insert(0, sec);
                                    }
                                }
                                catch { }
                            }
                        }
                    }

                    // Предзагружаем алгоритмические плейлисты для мгновенного открытия вкладки «Музыка»
                    _ = MixPage.PreloadAlgorithmicPlaylistsAsync();

                    var icons = GetIcons();

                    token.ThrowIfCancellationRequested();

                    foreach (var section in catalogs.Catalog.Sections)
                    {
                        var navSet = CreateNavSettings(section, icons);
                        if (navSet != null && !navSettings.Any(s => string.Equals(s.MyMusicItem, navSet.MyMusicItem, StringComparison.OrdinalIgnoreCase)))
                        {
                            navSettings.Add(navSet);
                        }
                    }

                    if (!navSettings.Any(s => s.MyMusicItem.Equals("Главная", StringComparison.OrdinalIgnoreCase)))
                    {
                        navSettings.Insert(0, new NavSettings
                        {
                            Icon = "\uE10F",
                            MyMusicItem = "Главная",
                            section = new MusicX.Core.Models.Section { Title = "Главная", Id = HomeSectionId ?? "explore" }
                        });
                    }

                    if (!navSettings.Any(s => s.MyMusicItem.Equals("Музыка", StringComparison.OrdinalIgnoreCase)))
                    {
                        int insertIndex = navSettings.Count > 0 ? 1 : 0;
                        navSettings.Insert(insertIndex, new NavSettings
                        {
                            Icon = "\uE189",
                            MyMusicItem = "Музыка",
                            section = new MusicX.Core.Models.Section { Title = "Музыка", Id = "mix" }
                        });
                    }

                    // Загружаем данные "Что слушают" в фоне
                    try
                    {
                        var whatListeningService = StaticService.Container.GetRequiredService<IWhatListeningService>();
                        _whatListeningData = await whatListeningService.GetWhatListeningAsync();
                    }
                    catch
                    {
                        // Если загрузка не удалась — просто не добавляем кнопку
                        _whatListeningData = null;
                    }

                    int index = 0;
                    this.DispatcherQueue.TryEnqueue(async () =>
                    {
                        index = NavWiv.MenuItems.IndexOf(NavWiv.MenuItems.OfType<NavigationViewItemHeader>().First());
                    });

                    token.ThrowIfCancellationRequested();

                    this.DispatcherQueue.TryEnqueue(async () =>
                    {
                        foreach (var setting in navSettings)
                        {
                            token.ThrowIfCancellationRequested();

                            var navViewItem = new AnimatedNavMenuController
                            {
                                navSettings = setting,
                                Content = setting.MyMusicItem,
                                Icon = new FontIcon { Glyph = setting.Icon }
                            };
                            NavWiv.MenuItems.Insert(index, navViewItem);
                            navMenuControllers.Add(navViewItem);
                            index++;

                        }

                        // Добавляем "Что слушают" после "Для вас", только если данные загрузились
                        if (_whatListeningData != null && _whatListeningData.Count > 0)
                        {
                            var whatListeningSet = new NavSettings()
                            {
                                Icon = "\uE783",
                                MyMusicItem = "Что слушают",
                                section = null
                            };

                            var navViewItem = new AnimatedNavMenuController
                            {
                                navSettings = whatListeningSet,
                                Content = whatListeningSet.MyMusicItem,
                                Icon = new FontIcon { Glyph = whatListeningSet.Icon }
                            };

                            // Находим индекс элемента "Музыка друзей" и вставляем после него
                            int insertIndex = -1;
                            for (int i = 0; i < NavWiv.MenuItems.Count; i++)
                            {
                                if (NavWiv.MenuItems[i] is NavigationViewItem item &&
                                    item.Content?.ToString().Equals("Музыка друзей", StringComparison.OrdinalIgnoreCase) == true)
                                {
                                    insertIndex = i + 1;
                                    break;
                                }
                            }

                            if (insertIndex >= 0)
                            {
                                NavWiv.MenuItems.Insert(insertIndex, navViewItem);
                            }
                            else
                            {
                                NavWiv.MenuItems.Add(navViewItem);
                            }
                            navMenuControllers.Add(navViewItem);
                        }
                    });


                }
                catch (OperationCanceledException)
                {
                    
                }
                catch (Exception e)
                {
                    this.DispatcherQueue.TryEnqueue(async () =>
                    {
                        AddRetryButton();
                    });
                }


            }, token);
        }

        // Метод для добавления кнопки повторной попытки
        private void AddRetryButton()
        {
            // Удаляем существующую кнопку повторной попытки, если она есть
            var existingRetryButton = NavWiv.MenuItems.OfType<NavigationViewItem>()
                .FirstOrDefault(item => item.Tag?.ToString() == "retry_button");

            if (existingRetryButton != null)
            {
                NavWiv.MenuItems.Remove(existingRetryButton);
            }

            // Создаем новую кнопку "Запросить повторно"
            var navSet =  new NavSettings() { Icon = "\uE149", MyMusicItem = "Запросить повторно", section = null };

            int index = 0;
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                index = NavWiv.MenuItems.IndexOf(NavWiv.MenuItems.OfType<NavigationViewItemHeader>().First());
            });

            this.DispatcherQueue.TryEnqueue(async () =>
            {
                    var navViewItem = new AnimatedNavMenuController
                    {
                        navSettings = navSet,
                        Content = navSet.MyMusicItem,
                        Icon = new FontIcon { Glyph = navSet.Icon }
                    };
                    NavWiv.MenuItems.Insert(index, navViewItem);
                    navMenuControllers.Add(navViewItem);
                    index++;
            });

        }


        private void ClearMenuItems()
        {
            foreach (var item in navMenuControllers)
            {

                item.deleted += OnItemDeleted;


                item.delete();
            }
            navMenuControllers.Clear();
        }


        private void OnItemDeleted(object sender, EventArgs e)
        {
            // Отписываемся от события
            ((AnimatedNavMenuController)sender).deleted -= OnItemDeleted;
            NavWiv.MenuItems.Remove(sender);
        }

        private List<string> GetIcons()
        {
            try
            {
                return new List<string>
                {
                    "\uE142", // MusicInfo
                    "\uE189", // Audio
                    "\uE102", // Play
                    "\uE103", // Pause
                    "\uE101", // Stop
                    "\uE100", // Forward
                    "\uE106", // Back
                    "\uE108", // Previous
                    "\uE107", // Next
                    "\uE767", // Volume
                    "\uE74F", // Mute
                    "\uE10C", // More
                    "\uE158", // Pictures
                    "\uE707", // Map
                    "\uE787", // CalendarDay
                    "\uE141", // Bookmarks
                };
            }
            catch (Exception e)
            {
                return null;
            }
        }


        internal static MusicX.Core.Models.Section? PickTargetSection(MusicX.Core.Models.Catalog? catalog, string urlHint)
        {
            if (catalog?.Sections == null || catalog.Sections.Count == 0)
                return null;

            if (!string.IsNullOrEmpty(catalog.DefaultSection))
            {
                var byDefault = catalog.Sections.FirstOrDefault(s =>
                    string.Equals(s.Id, catalog.DefaultSection, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(s.Title?.Trim(), "Моя музыка", StringComparison.OrdinalIgnoreCase));
                if (byDefault != null) return byDefault;
            }

            var byHint = catalog.Sections.FirstOrDefault(s =>
                !string.Equals(s.Title?.Trim(), "Моя музыка", StringComparison.OrdinalIgnoreCase) &&
                (!string.IsNullOrEmpty(s.Url) && s.Url.Contains(urlHint, StringComparison.OrdinalIgnoreCase)));
            if (byHint != null) return byHint;

            return catalog.Sections.FirstOrDefault(s =>
                !string.Equals(s.Title?.Trim(), "Моя музыка", StringComparison.OrdinalIgnoreCase));
        }

        private NavSettings? CreateNavSettings(MusicX.Core.Models.Section section, List<string> icons)
        {
            if (string.IsNullOrWhiteSpace(section?.Title))
                return null;

            string icon;
            var normalizedTitle = section.Title.Replace('\u00A0', ' ').Trim().ToLowerInvariant();

            switch (normalizedTitle)
            {
                case "главная":
                    icon = "\uE10F"; // Home
                    break;
                case "моя музыка":
                case "для вас":
                    return null;
                case "музыка":
                case "vk микс":
                case "микс":
                    icon = "\uE189"; // Audio
                    section.Title = "Музыка";
                    break;
                case "обзор":
                    icon = "\uE10F"; // Home
                    section.Title = "Главная";
                    break;
                case "подкасты":
                    icon = "\uE1D6"; // Microphone
                    break;
                case "подписки":
                    icon = "\uE734"; // Favorite
                    break;
                case "каталоги":
                    icon = "\uE1D3"; // Library
                    break;
                case "поиск":
                    icon = "\uE11A"; // Find
                    break;
                case "книги и шоу":
                case "радио":
                case "детям":
                    return null;
                default:
                    if (icons != null && icons.Count > 0)
                    {
                        icon = icons[0];
                        icons.RemoveAt(0);
                    }
                    else
                    {
                        icon = "\uE142";
                    }
                    break;
            }

            return new NavSettings() { Icon = icon, MyMusicItem = section.Title, section = section };
        }



        public async void RemoveNavItems()
        {
            var separator = NavWiv.MenuItems.OfType<NavigationViewItemSeparator>().First();
            var header = NavWiv.MenuItems.OfType<NavigationViewItemHeader>().First();

            int startIndex = NavWiv.MenuItems.IndexOf(separator);
            int endIndex = NavWiv.MenuItems.IndexOf(header);

            for (int i = endIndex; i > startIndex; i--)
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    NavWiv.MenuItems.RemoveAt(i);
                });
            }
        }





        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            //OpenMyPage(SectionType.MyListAudio);
            // Проверьте, является ли переданный параметр типом NavigationInfo
            if (e.Parameter is NavigationInfo navigationInfo)
            {
                // Используйте navigationInfo здесь
                // ((MainWindow) navigationInfo.SourcePageType).GoLogin();
                MainWindow.mainWindow = (MainWindow)navigationInfo.SourcePageType;
            }

        }





        private void ListViewItem_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
          //  NavWiv.IsPaneOpen = false;

        }

        // Объект TranslateTransform, который будет использоваться для анимации
        TranslateTransform trans = new TranslateTransform();

        // Storyboard, который будет использоваться для управления анимацией
        Storyboard sb = new Storyboard();

        public event PropertyChangedEventHandler PropertyChanged;




        bool navToAnotherPage = false;
  

        private static void CloseFullScreenIfOpen()
        {
            try
            {
                var fs = FullScreenView.fullScreenView;
                if (fs == null) return;
                if (fs.DispatcherQueue != null && !fs.DispatcherQueue.HasThreadAccess)
                {
                    fs.DispatcherQueue.TryEnqueue(() =>
                    {
                        if (fs.Visibility == Visibility.Visible)
                            fs.Hide();
                    });
                }
                else if (fs.Visibility == Visibility.Visible)
                {
                    fs.Hide();
                }
            }
            catch { }
        }

        public static void OpenMyPage(SectionType sectionType)
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }

            var sectionView = new WaitParameters();
            sectionView.sectionType = sectionType;
            frame.Navigate(typeof(WaitView), sectionView, new DrillInNavigationTransitionInfo());
        }

        public static void OpenMixPage()
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }
            mainView.hideSearch();
            frame.Navigate(typeof(MixPage), null, new DrillInNavigationTransitionInfo());
        }


        public static void OpenPlayListLists(long? id = null, OpenedPlayList openedPlayList = OpenedPlayList.all)
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }

            var sectionView = new WaitParameters();
            if (id == null)
                id = activeAccount.id;
            sectionView.sectionType = SectionType.UserPlayListList;
            sectionView.SectionID = id.ToString();
            sectionView.openedPlayList = openedPlayList;
            frame.Navigate(typeof(WaitView), sectionView, new DrillInNavigationTransitionInfo());
        }
        public static void OpenIVkAudio(IVKGetAudio iVKGetAudio)
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }


            var waitParameters = new WaitParameters();
            waitParameters.sectionType = SectionType.CustomIVKGetAudio;
            waitParameters.iVKGetAudio = iVKGetAudio;
            frame.Navigate(typeof(WaitView), waitParameters, new DrillInNavigationTransitionInfo());
        }

        public static void OpenPlayList(AudioPlaylist playlist)
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }


            var waitParameters = new WaitParameters();
            waitParameters.sectionType = SectionType.PlayList;
            waitParameters.Playlist = playlist;
            frame.Navigate(typeof(WaitView), waitParameters, new DrillInNavigationTransitionInfo());
        }

        public static void OpenPlayList(IVKGetAudio iVKGetAudio)
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }


            var sectionView = new WaitParameters();
                sectionView.sectionType = SectionType.PlayList;
                sectionView.iVKGetAudio = iVKGetAudio;
                frame.Navigate(typeof(WaitView), sectionView, new DrillInNavigationTransitionInfo());
        }

        public static void OpenPlayList(long AlbumID, long AlbumOwnerID, string? AlbumAccessKey = null)
        {
            CloseFullScreenIfOpen();
            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }


            var sectionView = new WaitParameters();
            sectionView.sectionType = SectionType.PlayList;
            MusicX.Core.Models.Playlist playlist = new MusicX.Core.Models.Playlist();
            playlist.Id = AlbumID;
            playlist.OwnerId = AlbumOwnerID;
            if (!(AlbumAccessKey is null))
                playlist.AccessKey = AlbumAccessKey;
            PlayListVK playListVK = new PlayListVK(playlist, dispatcherQueue);
            sectionView.iVKGetAudio = playListVK;
            frame.Navigate(typeof(WaitView), sectionView, new DrillInNavigationTransitionInfo());
        }

        public static void OpenSection(string sectionID, SectionType sectionType = SectionType.None, MusicX.Core.Models.Section? preloadedSection = null)
        {
            CloseFullScreenIfOpen();

            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }

            var sectionView = new WaitParameters();
            sectionView.SectionID = sectionID;
            sectionView.section = preloadedSection;
            if (sectionView.SectionID != "search")
            {
                sectionView.sectionType = sectionType;
            }
            else
            {
                sectionView.sectionType = SectionType.Search;
            }
            frame.Navigate(typeof(WaitView), sectionView, new DrillInNavigationTransitionInfo());
        }

        public static void OpenSearchSection(string searchString)
        {
            CloseFullScreenIfOpen();

            if (!mainView.PlayNowPanelListCLosed)
            {
                mainView.TogglePlayNowPanel();
            }

            var sectionView = new WaitParameters();
            sectionView.searchText = searchString;
            sectionView.SectionID = "search";
        
            sectionView.sectionType = SectionType.Search;
 
            frame.Navigate(typeof(WaitView), sectionView, new DrillInNavigationTransitionInfo());
        }


        public void SearchSetText(string Text)
        {
            Search.searchtext = Text;
        }

        public void showSearch() 
        {
            Search.Show();
        }

        public void hideSearch()
        {
            Search.Hide();
        }

        private void NavWiv_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            navigateInvoke();
        }

        bool lyrClosed = true;

        public bool PlayNowPanelListCLosed { get; set; } = true;

        public void ToggleLyricsPanel()
        {

            if (!PlayNowPanelListCLosed)
            {
                TogglePlayNowPanel(); 
            }

            if (lyrClosed)
            {
                ExpandLyricsPanel();
            }
            else
            {
                CollapseLyricsPanel();
            }
            lyrClosed = !lyrClosed;


        }
       


        public async void CollapseLyricsPanel()
        {
            ExpandAnimation.Pause();
            CollapseAnimation.Begin();
            LyricPage.Disable();

        }

        public async void ExpandLyricsPanel()
        {
            LyricPage.Visibility = Visibility.Visible;
            CollapseAnimation.Pause();
            ExpandAnimation.Begin();
            LyricPage.Enable();
            _ = LyricPage.LoadLyricsAsync();
        }


        public void TogglePlayNowPanel()
        {

            if (!lyrClosed)
            {
                ToggleLyricsPanel();
            }

            if (PlayNowPanelListCLosed)
            {
                ExpandePlayNowPanel();
            }
            else
            {
                CollapseePlayNowPanel();
            }
            PlayNowPanelListCLosed = !PlayNowPanelListCLosed;

        }

        private void CollapseePlayNowPanel()
        {
            ExpandAnimationPlayingList.Pause();
            CollapseAnimationPlayingList.Begin();

            //    LyricPage.Disable();

        }

        private const int QueueDisplayLimit = IVKGetAudio.ShuffleRollingWindowSize;
        private int _mainQueueVersion = 0;
        private List<MainQueueItem> _currentMainQueueItems = new();

        private sealed class MainQueueItem : System.ComponentModel.INotifyPropertyChanged
        {
            public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

            public long RealIndex { get; init; }
            public int ManualQueueIndex { get; init; } = -1;
            public Visibility ManualActionsVisibility => ManualQueueIndex >= 0 ? Visibility.Visible : Visibility.Collapsed;
            public VK_UI3.Helpers.ExtendedAudio Track { get; set; }
            public bool IsPlaceholder { get; set; }
            public bool IsCurrent { get; init; }
            public string IndexDisplay { get; init; } = "";
            public Microsoft.UI.Xaml.Media.Brush RowBackground { get; init; }
            public Microsoft.UI.Xaml.Media.Brush HoverRowBackground { get; init; }
            public Microsoft.UI.Xaml.Media.Brush RowBorderBrush { get; init; }
            public Microsoft.UI.Xaml.Media.Brush TitleBrush { get; init; }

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

            private ImageSource _coverImage;
            public ImageSource CoverImage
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

            public void ApplyResolvedTrack(VK_UI3.Helpers.ExtendedAudio ext)
            {
                Track = ext;
                IsPlaceholder = false;
                bool isUnavailable = VK_UI3.Services.MediaPlayerService.IsTrackUnavailable(ext);
                Title = ext.audio?.Title ?? "Без названия";
                string artist = ext.audio?.Artist ?? "";
                Artist = isUnavailable
                    ? (string.IsNullOrEmpty(artist) ? "недоступен" : $"{artist} • недоступен")
                    : artist;
                CoverImage = CreateMainQueueCover(ext.audio);
                RowOpacity = isUnavailable ? 0.42 : 1.0;
            }
        }

        private void OnMainAnyQueueTracksBatchResolved(object sender, (IVKGetAudio Source, IReadOnlyDictionary<long, VK_UI3.Helpers.ExtendedAudio> Tracks) args)
        {
            if (PlayNowPanelListCLosed || args.Source != VK_UI3.Services.MediaPlayerService.iVKGetAudio) return;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (PlayNowPanelListCLosed || _currentMainQueueItems.Count == 0) return;
                foreach (var item in _currentMainQueueItems)
                {
                    if (item.IsPlaceholder && args.Tracks.TryGetValue(item.RealIndex, out var resolved) && resolved != null)
                    {
                        item.ApplyResolvedTrack(resolved);
                    }
                }
            });
        }

        private void OnMainQueueTrackOrListUpdated(object sender, EventArgs e)
        {
            if (PlayNowPanelListCLosed) return;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (!PlayNowPanelListCLosed && VK_UI3.Services.MediaPlayerService.iVKGetAudio != null)
                {
                    NavigatePlayNowQueue(VK_UI3.Services.MediaPlayerService.iVKGetAudio);
                }
            });
        }

        private void CloseNowPlayingQueue_Click(object sender, RoutedEventArgs e)
        {
            if (!PlayNowPanelListCLosed)
            {
                TogglePlayNowPanel();
            }
        }

        private static Border FindMainQueueOverlayByTag(DependencyObject root, string tag)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is Border b && Equals(b.Tag, tag))
                    return b;
                var nested = FindMainQueueOverlayByTag(child, tag);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        private static void AnimateMainQueueRowHover(Border rowBorder, bool hovered, bool isCurrent, Microsoft.UI.Xaml.Media.Brush targetBg)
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

            var overlay = FindMainQueueOverlayByTag(rowBorder, "PlayOverlay");
            if (overlay != null)
            {
                if (hovered && overlay.Child is FontIcon icon)
                {
                    bool isPlayingCurrent = isCurrent &&
                        VK_UI3.Services.MediaPlayerService.MediaPlayer?.PlaybackSession?.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Playing;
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

        private void MainQueueItem_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border border && border.DataContext is MainQueueItem item)
            {
                AnimateMainQueueRowHover(border, true, item.IsCurrent, item.HoverRowBackground);
            }
        }

        private void MainQueueItem_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is Border border && border.DataContext is MainQueueItem item)
            {
                AnimateMainQueueRowHover(border, false, item.IsCurrent, item.RowBackground);
            }
        }

        private void ClearManualQueueBtn_Click(object sender, RoutedEventArgs e)
        {
            VK_UI3.Services.MediaPlayerService.ClearManualQueue();
            if (!PlayNowPanelListCLosed) NavigatePlayNowQueue(VK_UI3.Services.MediaPlayerService.iVKGetAudio);
        }

        private void MainQueueMoveUp_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MainQueueItem item && item.ManualQueueIndex > 0)
            {
                VK_UI3.Services.MediaPlayerService.MoveManualQueueItem(item.ManualQueueIndex, item.ManualQueueIndex - 1);
                if (!PlayNowPanelListCLosed) NavigatePlayNowQueue(VK_UI3.Services.MediaPlayerService.iVKGetAudio);
            }
        }

        private void MainQueueMoveDown_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MainQueueItem item && item.ManualQueueIndex >= 0)
            {
                VK_UI3.Services.MediaPlayerService.MoveManualQueueItem(item.ManualQueueIndex, item.ManualQueueIndex + 1);
                if (!PlayNowPanelListCLosed) NavigatePlayNowQueue(VK_UI3.Services.MediaPlayerService.iVKGetAudio);
            }
        }

        private void MainQueueRemove_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is MainQueueItem item && item.ManualQueueIndex >= 0)
            {
                VK_UI3.Services.MediaPlayerService.RemoveFromManualQueue(item.ManualQueueIndex);
                if (!PlayNowPanelListCLosed) NavigatePlayNowQueue(VK_UI3.Services.MediaPlayerService.iVKGetAudio);
            }
        }

        private void MainQueueItem_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (e.OriginalSource is DependencyObject src && FindQueueAncestorButton(src) != null)
                return;
            if ((sender as FrameworkElement)?.DataContext is MainQueueItem item)
            {
                if (item.IsCurrent && VK_UI3.Services.MediaPlayerService.MediaPlayer != null)
                {
                    var mp = VK_UI3.Services.MediaPlayerService.MediaPlayer;
                    if (mp.PlaybackSession?.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Playing)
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

        private static ImageSource CreateMainQueueCover(VkNet.Model.Attachments.Audio audio)
        {
            var thumb = audio?.Album?.Thumb ?? audio?.Thumb;
            string cover = thumb?.Photo270
                ?? thumb?.Photo300
                ?? thumb?.Photo600
                ?? thumb?.Photo135
                ?? thumb?.Photo68
                ?? thumb?.Photo34;

            if (!string.IsNullOrEmpty(cover) && Uri.TryCreate(cover, UriKind.Absolute, out var uri))
            {
                return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(uri) { DecodePixelWidth = 84 };
            }
            return null;
        }

        private static Microsoft.UI.Xaml.Controls.Button FindQueueAncestorButton(DependencyObject obj)
        {
            while (obj != null)
            {
                if (obj is Microsoft.UI.Xaml.Controls.Button b) return b;
                obj = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(obj);
            }
            return null;
        }

        private void RenderMainQueueSlots(IVKGetAudio src, List<IVKGetAudio.QueueSlot> slots)
        {
            if (MainQueueList == null) return;

            var accent = DynamicAccentService.CurrentAccentColor;
            var items = new List<MainQueueItem>(slots.Count);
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

                items.Add(new MainQueueItem
                {
                    RealIndex = slot.RealIndex,
                    Track = ext,
                    IsPlaceholder = isPlaceholder,
                    IsCurrent = isCurrent,
                    Title = audio?.Title ?? "Загрузка трека...",
                    Artist = artistText,
                    CoverImage = audio != null ? CreateMainQueueCover(audio) : null,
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
                        items.Add(new MainQueueItem
                        {
                            RealIndex = -1,
                            ManualQueueIndex = m,
                            Track = mExt,
                            IsPlaceholder = false,
                            IsCurrent = false,
                            Title = mAudio.Title ?? "Трек",
                            Artist = mAudio.Artist ?? "",
                            CoverImage = CreateMainQueueCover(mAudio),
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

            _currentMainQueueItems = items;
            MainQueueList.ItemsSource = items;
            if (ClearManualQueueBtn != null)
            {
                ClearManualQueueBtn.Visibility = VK_UI3.Services.MediaPlayerService.GetManualQueueSnapshot().Count > 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
            if (MainQueuePlaylistName != null)
            {
                MainQueuePlaylistName.Text = !string.IsNullOrWhiteSpace(src?.name) ? src.name : "Текущая очередь";
            }
            if (MainQueueSubtitle != null)
            {
                string mode = SettingsTable.GetSetting("playNext")?.settingValue ?? "RepeatAll";
                string modeLabel = mode == "Shuffle" ? "перемешано" : (mode == "RepeatOne" ? "повтор трека" : "по порядку");
                int upcomingCount = Math.Max(0, items.Count - 1 - currentOffset);
                MainQueueSubtitle.Text = upcomingCount > 0
                    ? $"Далее: {upcomingCount} ({modeLabel})"
                    : $"Текущий трек ({modeLabel})";
            }
        }

        private void NavigatePlayNowQueue(IVKGetAudio src)
        {
            if (src == null) return;
            System.Threading.Interlocked.Increment(ref _mainQueueVersion);

            // 1. Мгновенный рендер окна из 40 слотов (0 мс: готовые треки + скелетоны)
            var slots = src.GetQueueWindowSlots(QueueDisplayLimit);
            if (slots.Count == 0 && VK_UI3.Services.MediaPlayerService.PlayingTrack?.audio != null)
            {
                slots.Add(new IVKGetAudio.QueueSlot
                {
                    RealIndex = VK_UI3.Services.MediaPlayerService.PlayingTrack.NumberInList ?? 0,
                    RelativeOffset = 0,
                    Track = VK_UI3.Services.MediaPlayerService.PlayingTrack
                });
            }
            RenderMainQueueSlots(src, slots);

            // 2. Пакетная догрузка недостающих слотов пачками по 20 через execute (обновит строки на месте)
            if (slots.Any(s => s.Track == null))
            {
                _ = src.EnsureUpcomingBufferAsync(QueueDisplayLimit, forceFullWindow: true);
            }
        }

        private void ExpandePlayNowPanel()
        {
            SectionViewPageNowPlayingList.Visibility = Visibility.Visible;
            CollapseAnimationPlayingList.Pause();

            ExpandAnimationPlayingList.Begin();

            if (VK_UI3.Services.MediaPlayerService.iVKGetAudio != null)
            {
                NavigatePlayNowQueue(VK_UI3.Services.MediaPlayerService.iVKGetAudio);
            }
        }

        internal void setNewPlayingList(IVKGetAudio value)
        {
            if (PlayNowPanelListCLosed)
                return;
            if (value != null)
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (PlayNowPanelListCLosed) return;
                    var src = VK_UI3.Services.MediaPlayerService.iVKGetAudio ?? value;
                    NavigatePlayNowQueue(src);
                });
            }
        }

        private void navigateInvoke()
        {
            var invokedItem = NavWiv.SelectedItem as NavigationViewItem;

            if (invokedItem == null)
            {
                NavWiv.SelectedItem = NavWiv.MenuItems[0];
                invokedItem = NavWiv.SelectedItem as NavigationViewItem;
            }

            if (invokedItem != null && invokedItem.Content != null)
            {

                navToAnotherPage = true;
                switch (invokedItem.Content.ToString().ToLower())
                {
                    case "моя музыка":

                        OpenMyPage(SectionType.MyListAudio);

                        break;

                    case "мои плейлисты":
                        OpenPlayListLists(openedPlayList: OpenedPlayList.UserPlayList);
                        break;

                    case "для вас":
                        OpenPlayList(-21, AccountsDB.activeAccount.id);
                        break;

                    case "плейлисты":
                        OpenPlayListLists(openedPlayList: OpenedPlayList.UserAlbums);
                        break;

                    case "главная":
                        if (!string.IsNullOrEmpty(HomeSectionId))
                        {
                            var preloadedHome = TempPlayLists.TempPlayLists.updateNextRequest ? null : CachedExploreSection;
                            OpenSection(HomeSectionId, SectionType.None, preloadedHome);
                        }
                        break;

                    case "музыка":
                    case "vk микс":
                    case "микс":
                        OpenMixPage();
                        break;

                    case "параметры":
                        mainView.hideSearch();
                        frame.Navigate(typeof(Settings.SettingsPage), null, new DrillInNavigationTransitionInfo());
                        break;

                    case "музыка друзей":
                        OpenMyPage(SectionType.LoadFriends);
                        break;

                    case "вложения":
                        OpenMyPage(SectionType.ConversDialogs);
                        break;
                    case "запросить повторно":
                        CreateNavigation();
                        return;
                        break;


                    case "что слушают":
                        frame.Navigate(typeof(WhatListeningPage), _whatListeningData, new DrillInNavigationTransitionInfo());
                        break;

                    case "статистика":
                        frame.Navigate(typeof(StatisticsPage), null, new DrillInNavigationTransitionInfo());
                        break;

                    case "подборки и кеш":
                        frame.Navigate(typeof(SmartLibraryPage), null, new DrillInNavigationTransitionInfo());
                        break;

                    default:
                        var Item = NavWiv.SelectedItem as NavMenuController;
                        if (Item == null)
                            return;

                        var itemTitle = Item.navSettings?.MyMusicItem?.Trim().ToLower();
                        var sectionTitle = Item.navSettings?.section?.Title?.Trim().ToLower();
                        if (itemTitle == "музыка" || itemTitle == "vk микс" || itemTitle == "микс" ||
                            sectionTitle == "музыка" || sectionTitle == "vk микс" || sectionTitle == "микс")
                        {
                            OpenMixPage();
                            break;
                        }

                        OpenSection(Item.navSettings.section.Id);
                        break;


                }


                ContentFrame.ClearBackStack();
                MainWindow.mainWindow.backBTNHide();

            }
            else
            {




            }
        }

    }



    public class NavigationInfo
    {
        public Object SourcePageType { get; set; }
        // Добавьте здесь другие свойства, если это необходимо

    }
}
