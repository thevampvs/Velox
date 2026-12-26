using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using VK_UI3.Controllers;
using VK_UI3.Converters;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.Helpers.Animations;
using VK_UI3.Views;
using VkNet.Model.Attachments;
using Windows.UI.Core;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using static VK_UI3.Helpers.ExtendedAudio;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Controls
{
    public sealed partial class TrackControl : UserControl, INotifyPropertyChanged
    {

        public TrackControl()
        {
            this.InitializeComponent();

     
            Loaded += TrackControl_Loaded;
            Unloaded += TrackControl_Unloaded;



            this.Loading += TrackControl_Loading;
            this.DataContextChanged += TrackControl_DataContextChanged;
            Services.DynamicAccentService.UiPreferencesChanged += OnUiPreferencesChanged;
            if (changeImage == null)
                changeImage = new AnimationsChangeImage(ImageThumb, DispatcherQueue, 64);
            changeIconPlayBTN = new AnimationsChangeIcon(PlayBTN);
        }

        private void OnUiPreferencesChanged(object sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(ApplyTrackLayoutPreferences);
        }

        private void ApplyTrackLayoutPreferences()
        {
            try
            {
                bool compact = Services.DynamicAccentService.IsCompactTrackList();
                int corner = Services.DynamicAccentService.GetCornerRadiusPixels();

                if (Card != null) Card.CornerRadius = new CornerRadius(Math.Min(corner, 10));
                if (SelectedGrid != null) SelectedGrid.CornerRadius = new CornerRadius(Math.Min(corner, 10));

                if (ThumbBox != null)
                {
                    double size = compact ? 34 : 45;
                    ThumbBox.Width = size;
                    ThumbBox.Height = size;
                }
                if (ThumbMarginGrid != null)
                {
                    ThumbMarginGrid.Margin = compact ? new Thickness(8, 3.5, 6, 3.5) : new Thickness(8, 6.5, 6, 6);
                }
                if (Title != null)
                {
                    Title.FontSize = compact ? 14 : 16;
                }
            }
            catch { }
        }

        private void TrackControl_Unloaded(object sender, RoutedEventArgs e)
        {
            addedHandler = false;
            isPointerOver = false;
            entered = false;
            modifierCheckTimer?.Stop();
            Services.DynamicAccentService.UiPreferencesChanged -= OnUiPreferencesChanged;
            if (Services.MediaPlayerService.MediaPlayer != null)
            {
                Services.MediaPlayerService.MediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;
            }
            if (dataTrack != null)
            {
                Services.MediaPlayerService.AudioPlayedChangeEvent -= UserAudio_AudioPlayedChangeEvent;
            }
        }
        string? berImageLink = "";

        private void TrackControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            if ((DataContext as ExtendedAudio) != null)
            {
                if (dataTrack != null)
                {
                    dataTrack.trackSelectChanged -= trackSelectChanged;
                }
               
               // if (dataTrack != null)
                  //  dataTrack.iVKGetAudio.AudioPlayedChangeEvent -= UserAudio_AudioPlayedChangeEvent;

                var track = (DataContext as ExtendedAudio).audio;
                if (track == null)
                    return;



                dataTrack = (DataContext as ExtendedAudio);
                dataTrack.trackSelectChanged += trackSelectChanged;

                var thumb = dataTrack.audio.Album?.Thumb ?? dataTrack.audio.Thumb;
                string? newLink = null;
                if (thumb != null)
                {
                    newLink = thumb.Photo300
                           ?? thumb.Photo270
                           ?? thumb.Photo600
                           ?? thumb.Photo1200
                           ?? thumb.Photo68
                           ?? thumb.Photo34;
                }

                if (berImageLink != newLink)
                {
                    ImageThumb.Opacity = 0;
                }
                berImageLink = newLink;
                updateUI();

                FlyOutControl.dataTrack = DataContext as ExtendedAudio;
            }
        }

        private void trackSelectChanged(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if ((e as SelectedChange).selected)
                {
                    FadeOutStoryboardSelectedGrid.Pause();
                    FadeInStoryboardSelectedGrid.Begin();
                }
                else
                {
                    FadeInStoryboardSelectedGrid.Pause();
                    FadeOutStoryboardSelectedGrid.Begin();
                }
  


            });
           
        }

        private void updateUI()
        {
       
            bool isOwner = dataTrack.audio.OwnerId == AccountsDB.activeAccount.id;
            if (dataTrack.audio.Url == null)
            {
                this.Opacity = 0.3; 
            }
            else
            {
                this.Opacity = 1;
            }

            if (FlacBadge != null)
            {
                FlacBadge.Visibility = (dataTrack?.audio?.HasFlac == true) ? Visibility.Visible : Visibility.Collapsed;
            }

            if (ExplicitBadge != null)
            {
                ExplicitBadge.Visibility = (dataTrack?.audio?.IsExplicit == true) ? Visibility.Visible : Visibility.Collapsed;
            }

            if (CachedBadge != null)
            {
                bool isCached = Services.TrackCacheManager.IsTrackCached(dataTrack?.audio?.OwnerId ?? 0, dataTrack?.audio?.Id ?? 0);
                CachedBadge.Visibility = isCached ? Visibility.Visible : Visibility.Collapsed;
            }

            ApplyTrackLayoutPreferences();

            if (dataTrack.iVKGetAudio.AudioIsSelect(dataTrack))
            {
                SelectedGrid.Opacity = 0.3;
            }
            else
            {
                SelectedGrid.Opacity = 0;
            }

            if (!(dataTrack.audio.AudioChartInfo is null))
            {
                switch (dataTrack.audio.AudioChartInfo.State)
                {
                    case ChartState.Crown:
                        this.chartState.Text = "👑";
                        break;
                    case ChartState.New_Release:
                        this.chartState.Text = "🆕";
                        break;
                  
                    case ChartState.Moved_up:
                        this.chartState.Text = "👆";
                        break;
                    case ChartState.Moved_down:
                        this.chartState.Text = "👇";
                        break;
                    default:
                        this.chartState.Text = "";
                        break;
                }

            }
            else
            {
                this.chartState.Text = "";
            }



            Title.Text = dataTrack.audio.Title;
            if (string.IsNullOrEmpty(dataTrack.audio.Subtitle))
            {
                colDefs.Width = new GridLength(0);
            }
            else
            {
                colDefs.Width = new GridLength(0.8, GridUnitType.Star);
            }
            Subtitle.Text = dataTrack.audio.Subtitle;
            Artists.Text = dataTrack.audio.Artist;



            if (!string.IsNullOrEmpty(berImageLink))
            {
                DefaultTrackIcon.Visibility = Visibility.Collapsed;
                ImageThumbGrid.Opacity = 1;

                changeImage.ChangeImageWithAnimation(
                    berImageLink, true
                 );
            }
            else
            {
                ImageThumbGrid.Opacity = 0;
                if (dataTrack.audio.Url == null)
                {
                    DefaultTrackIcon.Visibility = Visibility.Collapsed;
                }
                else
                {
                    DefaultTrackIcon.Visibility = Visibility.Visible;
                }
            }



            if ((dataTrack.audio.MainArtists == null) || (!dataTrack.audio.MainArtists.Any()))
            {
                Artists.Text = dataTrack.audio.Artist;
            }
            else
            {

            }
            // Преобразование секунд в строку времени
            string timeString = SecondsToTimeString(dataTrack.audio.Duration);
            Time.Text = timeString;

            try
            {
                Symbol symbol = dataTrack.PlayThis ? Symbol.Pause : Symbol.Play;
                ChangeSymbolIcon(symbol);
                HandleAnimation(dataTrack.PlayThis);
            }
            catch (Exception ex)
            {

            }

            if (dataTrack != null && !addedHandler)
            {
                Services.MediaPlayerService.AudioPlayedChangeEvent += UserAudio_AudioPlayedChangeEvent;
                addedHandler = true;
            }
        }


        public static string SecondsToTimeString(double totalSeconds)
        {
            var time = TimeSpan.FromSeconds(totalSeconds);

            if (time.TotalHours >= 1)
                return time.ToString(@"hh\:mm\:ss");
            else
                return time.ToString(@"mm\:ss");
        }

        protected void OnPropertyChanged(string propertyName)
        {
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            });
        }

        public event PropertyChangedEventHandler PropertyChanged;




        private void TrackControl_Loading(FrameworkElement sender, object args)
        {


        }

        ExtendedAudio dataTrack = null;
        bool addedHandler = false;


        AnimationsChangeImage changeImage = null;
        private void TrackControl_Loaded(object sender, RoutedEventArgs e)
        {
            Services.DynamicAccentService.UiPreferencesChanged -= OnUiPreferencesChanged;
            Services.DynamicAccentService.UiPreferencesChanged += OnUiPreferencesChanged;
            if (Services.MediaPlayerService.MediaPlayer != null)
            {
                Services.MediaPlayerService.MediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;
                Services.MediaPlayerService.MediaPlayer.CurrentStateChanged += MediaPlayer_CurrentStateChanged;
            }
            if (dataTrack != null)
            {
                UpdateEqPlaybackState(dataTrack.PlayThis);
            }
        }

        private void MediaPlayer_CurrentStateChanged(Windows.Media.Playback.MediaPlayer sender, object args)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (dataTrack != null)
                {
                    UpdateEqPlaybackState(dataTrack.PlayThis);
                }
            });
        }

        private void UpdateEqPlaybackState(bool isThisTrack)
        {
            if (PlayingEqOverlay == null) return;
            if (!isThisTrack)
            {
                EqStoryboard?.Stop();
                PlayingEqOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            PlayingEqOverlay.Visibility = Visibility.Visible;
            bool isPlaying = Services.MediaPlayerService.MediaPlayer?.PlaybackSession?.PlaybackState
                == Windows.Media.Playback.MediaPlaybackState.Playing;

            if (isPlaying)
            {
                EqStoryboard?.Begin();
            }
            else
            {
                EqStoryboard?.Stop();
                if (EqScale1 != null) EqScale1.ScaleY = 0.25;
                if (EqScale2 != null) EqScale2.ScaleY = 0.25;
                if (EqScale3 != null) EqScale3.ScaleY = 0.25;
                if (EqScale4 != null) EqScale4.ScaleY = 0.25;
            }
        }
       
        private void UserAudio_AudioPlayedChangeEvent(object sender, EventArgs e)
        {
            try
            {
                var currentTrack = sender as ExtendedAudio;
                if (currentTrack == null || currentTrack.audio == null || dataTrack == null || dataTrack.audio == null)
                    return;

                bool a = false;
                if (dataTrack.audio.Id != 0 && currentTrack.audio.Id != 0)
                {
                    a = dataTrack.audio.Id == currentTrack.audio.Id && dataTrack.audio.OwnerId == currentTrack.audio.OwnerId;
                }
                else if (!string.IsNullOrEmpty(dataTrack.audio.AccessKey) && !string.IsNullOrEmpty(currentTrack.audio.AccessKey))
                {
                    a = dataTrack.audio.AccessKey == currentTrack.audio.AccessKey;
                }

                Symbol symbol =  a ? Symbol.Pause : Symbol.Play;
                this.DispatcherQueue.TryEnqueue(async() =>
                {
                    ChangeSymbolIcon(symbol);
                    HandleAnimation(a);
                });
            }
            catch (Exception ex)
            {
            }
        }


        private void ChangeSymbolIcon(Symbol symbol)
        {
            if (GridPlayIcon.Opacity != 0)
            {
                changeIconPlayBTN.ChangeSymbolIconWithAnimation(symbol);
            }
            else
            {
                PlayBTN.Symbol = symbol;
            }
        }

        private void HandleAnimation(bool playThis)
        {
            UpdateEqPlaybackState(playThis);

            if (entered)
            {
                if (playThis && PlayingEqOverlay != null)
                {
                    FadeInEqStoryboard?.Pause();
                    FadeOutEqStoryboard?.Begin();
                }
                FadeOutAnimationGridPlayIcon.Pause();
                FadeInAnimationGridPlayIcon.Begin();
            }
            else
            {
                if (GridPlayIcon.Opacity > 0.01)
                {
                    FadeInAnimationGridPlayIcon.Pause();
                    FadeOutAnimationGridPlayIcon.Begin();
                }
                if (playThis && PlayingEqOverlay != null && PlayingEqOverlay.Opacity < 0.99)
                {
                    FadeOutEqStoryboard?.Pause();
                    FadeInEqStoryboard?.Begin();
                }
            }
        }

      
        AnimationsChangeIcon changeIconPlayBTN = null;
        bool entered = false;
        bool isPointerOver = false; // Новый флаг для отслеживания наведения
        DispatcherTimer modifierCheckTimer;
        bool lastModifierState = false;

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VK_CONTROL = 0x11;
        private const int VK_SHIFT = 0x10;

        private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush _idleCardBrush = new(Windows.UI.Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
        private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush _hoverCardBrush = new(Windows.UI.Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));

        private void SetCardHoverBrush(bool hovered)
        {
            if (Card == null) return;
            Card.Background = hovered ? _hoverCardBrush : _idleCardBrush;

            if (HoverQuickActions != null)
                HoverQuickActions.Opacity = hovered ? 1.0 : 0.0;

            if (hovered)
            {
                CardHoverOutStoryboard?.Pause();
                CardHoverInStoryboard?.Begin();
            }
            else
            {
                CardHoverInStoryboard?.Pause();
                CardHoverOutStoryboard?.Begin();
            }
        }

        private void QuickPlayNext_Click(object sender, RoutedEventArgs e)
        {
            if (dataTrack != null)
            {
                VK_UI3.Services.MediaPlayerService.EnqueuePlayNext(dataTrack);
            }
        }

        private void QuickMenu_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && FlyOutControl != null)
            {
                FlyOutControl.ShowAt(fe);
            }
        }

        private static bool IsInsideButton(DependencyObject obj)
        {
            while (obj != null)
            {
                if (obj is Microsoft.UI.Xaml.Controls.Button) return true;
                obj = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(obj);
            }
            return false;
        }

        private void UCcontrol_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (dataTrack == null) return;
            if (dataTrack.audio.Url == null) return;
            entered = true;
            isPointerOver = true;
            SetCardHoverBrush(true);

            // Запуск таймера для проверки клавиш
            if (modifierCheckTimer == null)
            {
                modifierCheckTimer = new DispatcherTimer();
                modifierCheckTimer.Interval = TimeSpan.FromMilliseconds(50);
                modifierCheckTimer.Tick += ModifierCheckTimer_Tick;
            }
            lastModifierState = false;
            modifierCheckTimer.Start();

            Symbol symbol = dataTrack.PlayThis ? Symbol.Pause : Symbol.Play;
            if (GridPlayIcon.Opacity != 0)
            {
                changeIconPlayBTN.ChangeSymbolIconWithAnimation(symbol);
            }
            else
            {
                PlayBTN.Symbol = symbol;
            }

            FadeOutAnimationGridPlayIcon.Pause();
            FadeInAnimationGridPlayIcon.Begin();

            if (dataTrack.PlayThis && PlayingEqOverlay != null)
            {
                FadeInEqStoryboard?.Pause();
                FadeOutEqStoryboard?.Begin();
            }
        }

        private void UCcontrol_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            entered = false;
            isPointerOver = false;
            SetCardHoverBrush(false);
            // Остановка таймера
            modifierCheckTimer?.Stop();
            // Снять подсветку
            FadeInStoryboardBorderSelectedGrid.Pause();
            FadeOutStoryboardBorderSelectedGrid.Begin();

            FadeInAnimationGridPlayIcon.Pause();
            FadeOutAnimationGridPlayIcon.Begin();

            var a = DataContext as ExtendedAudio;
            if (a != null && a.PlayThis && PlayingEqOverlay != null)
            {
                FadeOutEqStoryboard?.Pause();
                FadeInEqStoryboard?.Begin();
            }
        }

        private void ModifierCheckTimer_Tick(object sender, object e)
        {
            if (!isPointerOver)
                return;
            bool ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
            bool shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
            bool modifierPressed = ctrl || shift;
            if (modifierPressed && !lastModifierState)
            {
                FadeOutStoryboardBorderSelectedGrid.Pause();
                FadeInStoryboardBorderSelectedGrid.Begin();
            }
            else if (!modifierPressed && lastModifierState)
            {
                FadeInStoryboardBorderSelectedGrid.Pause();
                FadeOutStoryboardBorderSelectedGrid.Begin();
            }
            lastModifierState = modifierPressed;
        }

        // Удаляем старые обработчики клавиатуры
        // private void CoreWindow_KeyDown ...
        // private void CoreWindow_KeyUp ...
        private void UCcontrol_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (e.OriginalSource is DependencyObject src && IsInsideButton(src))
                return;

            // Проверяем состояние клавиш модификаторов
            var isCtrlPressed = InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
                                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            var isShiftPressed = InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift)
                                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);


            if (isCtrlPressed || isShiftPressed)
            {
                dataTrack.iVKGetAudio.changeSelect(dataTrack, isShiftPressed);
                return;
            }

            if (dataTrack.PlayThis && VK_UI3.Services.MediaPlayerService.MediaPlayer.CurrentState != Windows.Media.Playback.MediaPlayerState.Paused)
            {
                VK_UI3.Services.MediaPlayerService.MediaPlayer.Pause();
                return;
            }

            dataTrack.iVKGetAudio.playTrack(dataTrack.NumberInList);


        }

    }
}