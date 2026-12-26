using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media;
using MusicX.Core.Models;
using System;
using VK_UI3.Controllers;
using VK_UI3.Helpers.Animations;
using VK_UI3.Views.ModalsPages;
using VK_UI3.VKs.IVK;
using Windows.UI;
using MvvmHelpers.Commands;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using WinRT.Interop;
using MusicX.Core.Models.Mix;
using Windows.Media.Playback;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Controls.Blocks
{
    public sealed partial class MixControl : UserControl
    {

        // Массив цветов
        Color[] colors = new Color[]
        {
            Colors.Red,
            Colors.Green,
            Colors.Blue,
            Colors.Yellow,
            Colors.Purple,
            Colors.Orange,
            Colors.Pink,
            Colors.Cyan,
            Colors.Magenta,
            Colors.Lime,
            Colors.Gold,
            Colors.Teal,
            Colors.Salmon,

        };
        public MixControl()
        {
            this.InitializeComponent();

            this.Loading += MixControl_Loading;
            this.Loaded += MixControl_Loaded;
            this.Unloaded += MixControl_Unloaded;
            this.DataContextChanged += MixControl_DataContextChanged;
            ChoosenControl.onChangeSelected += ChoosenControl_onChangeSelected;
            upTextBoxAnim = new AnimationsChangeText(upTextBox, this.DispatcherQueue);
            DownTextBoxAnim = new AnimationsChangeText(downTextBox, this.DispatcherQueue);

        }

        AnimationsChangeText upTextBoxAnim;
        AnimationsChangeText DownTextBoxAnim;
        private ImmutableDictionary<string, ImmutableArray<string>>? _options;
        private void ChoosenControl_onChangeSelected(object sender, EventArgs e)
        {
            if (ChoosenControl.choosen == 0)
            {
                _= settingBTN.ShowButton();

                DownTextBoxAnim.ChangeTextWithAnimation("Музыкальные рекомендации для вас");
                upTextBoxAnim.ChangeTextWithAnimation("Слушать VK Микс");
            }
            else
            {
               
               _= settingBTN.HideButton();
               DownTextBoxAnim.ChangeTextWithAnimation("Любимые треки из вашей коллекции");
               upTextBoxAnim.ChangeTextWithAnimation("Слушать мои треки");

            }
            UpdatePlayPauseState();
        }

        private void MixControl_Loaded(object sender, RoutedEventArgs e)
        {
            AnimateGradientStops();
            Services.MediaPlayerService.oniVKUpdate += AudioPlayer_oniVKUpdate;
            Services.MediaPlayerService.AudioPlayedChangeEvent += MediaPlayerService_AudioPlayedChangeEvent;
            if (Services.MediaPlayerService.MediaPlayer != null)
            {
                Services.MediaPlayerService.MediaPlayer.CurrentStateChanged += MediaPlayer_CurrentStateChanged;
            }
            UpdatePlayPauseState();
        }

        private void MediaPlayer_CurrentStateChanged(MediaPlayer sender, object args)
        {
            UpdatePlayPauseState();
        }

        private void MediaPlayerService_AudioPlayedChangeEvent(object sender, EventArgs e)
        {
            UpdatePlayPauseState();
        }

        private Storyboard? _orbStoryboard;

        private void AnimateGradientStops()
        {
            try
            {
                _orbStoryboard?.Stop();
                var sb = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };

                void AddDrift(DependencyObject target, string prop, double to, double seconds)
                {
                    var anim = new DoubleAnimation
                    {
                        To = to,
                        Duration = new Duration(TimeSpan.FromSeconds(seconds)),
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    };
                    Storyboard.SetTarget(anim, target);
                    Storyboard.SetTargetProperty(anim, prop);
                    sb.Children.Add(anim);
                }

                if (Orb1Transform != null)
                {
                    AddDrift(Orb1Transform, "TranslateX", 52, 7);
                    AddDrift(Orb1Transform, "TranslateY", -12, 6);
                    AddDrift(Orb1Transform, "ScaleX", 1.08, 8);
                    AddDrift(Orb1Transform, "ScaleY", 1.08, 8);
                }
                if (Orb2Transform != null)
                {
                    AddDrift(Orb2Transform, "TranslateX", -46, 8);
                    AddDrift(Orb2Transform, "TranslateY", -11, 6.5);
                    AddDrift(Orb2Transform, "ScaleX", 0.94, 7.5);
                    AddDrift(Orb2Transform, "ScaleY", 0.94, 7.5);
                }
                if (Orb3Transform != null)
                {
                    AddDrift(Orb3Transform, "TranslateX", 48, 7.5);
                    AddDrift(Orb3Transform, "TranslateY", 12, 9);
                    AddDrift(Orb3Transform, "ScaleX", 1.07, 6.5);
                    AddDrift(Orb3Transform, "ScaleY", 1.07, 6.5);
                }
                if (Orb4Transform != null)
                {
                    AddDrift(Orb4Transform, "TranslateX", -56, 6.5);
                    AddDrift(Orb4Transform, "TranslateY", -10, 8.5);
                    AddDrift(Orb4Transform, "ScaleX", 0.95, 7);
                    AddDrift(Orb4Transform, "ScaleY", 0.95, 7);
                }

                _orbStoryboard = sb;
                _orbStoryboard.Begin();
            }
            catch { }
        }


        private void MixControl_Unloaded(object sender, RoutedEventArgs e)
        {
            try { _orbStoryboard?.Stop(); } catch { }
            _orbStoryboard = null;
            this.Loading -= MixControl_Loading;
            this.Loaded -= MixControl_Loaded;
            this.Unloaded -= MixControl_Unloaded;
            this.DataContextChanged -= MixControl_DataContextChanged;
            Services.MediaPlayerService.oniVKUpdate -= AudioPlayer_oniVKUpdate;
            Services.MediaPlayerService.AudioPlayedChangeEvent -= MediaPlayerService_AudioPlayedChangeEvent;
            if (Services.MediaPlayerService.MediaPlayer != null)
            {
                Services.MediaPlayerService.MediaPlayer.CurrentStateChanged -= MediaPlayer_CurrentStateChanged;
            }
            ChoosenControl.onChangeSelected -= ChoosenControl_onChangeSelected;
            /*
          
             */

        }


        private void MixControl_DataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
        {
            var a = args.NewValue;

            if (DataContext is not Block block)
            {
                return;
            }

            this.block = block;
            //   block.s
            startPalki();
        }
        Block block;

        Random random = new Random();
        private void MixControl_Loading(FrameworkElement sender, object args)
        {
            /*
            foreach (var child in columns.Children)
            {
                if (child is Palka palka)
                {
                    // Установка цвета фона для каждого элемента palka
                    int colorIndex = random.Next(colors.Length);
                    palka.Background = new SolidColorBrush(colors[colorIndex]);
                }
            }
            */
            Services.MediaPlayerService.oniVKUpdate += AudioPlayer_oniVKUpdate;

        }

        private void AudioPlayer_oniVKUpdate(object sender, EventArgs e)
        {
            startPalki();
            UpdatePlayPauseState();
        }

        private string GetCurrentMixId()
        {
            if (ChoosenControl.choosen != 0)
            {
                return (block?.Audio_Stream_Mixes_Ids != null && block.Audio_Stream_Mixes_Ids.Count > 1)
                    ? block.Audio_Stream_Mixes_Ids[1]
                    : "my_music";
            }
            else
            {
                if (block?.Audio_Stream_Mixes_Ids != null && block.Audio_Stream_Mixes_Ids.Count > 0)
                {
                    return block.Audio_Stream_Mixes_Ids[0];
                }
                return "common";
            }
        }

        private bool IsThisMixActive()
        {
            if (VK_UI3.Services.MediaPlayerService.iVKGetAudio is MixAudio mixAudio)
            {
                var targetId = GetCurrentMixId();
                if (string.Equals(mixAudio.data?.Id, targetId, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (targetId == "common" && mixAudio.data?.Id != "my_music")
                    return true;
            }
            return false;
        }

        private bool IsThisMixPlaying()
        {
            if (!IsThisMixActive()) return false;
            var mp = VK_UI3.Services.MediaPlayerService.MediaPlayer;
            if (mp == null) return false;
            return mp.PlaybackSession?.PlaybackState == MediaPlaybackState.Playing ||
                   mp.CurrentState == MediaPlayerState.Playing;
        }

        private void UpdatePlayPauseState()
        {
            this.DispatcherQueue?.TryEnqueue(() =>
            {
                if (playPauseIcon == null) return;
                if (IsThisMixPlaying())
                {
                    playPauseIcon.Glyph = "\uE769"; // Pause
                    playPauseIcon.Margin = new Thickness(0);
                    if (_orbStoryboard != null) _orbStoryboard.SpeedRatio = 2.0;
                    if (OrbsLayer != null) OrbsLayer.Opacity = 1.0;
                }
                else
                {
                    playPauseIcon.Glyph = "\uE768"; // Play
                    playPauseIcon.Margin = new Thickness(2.5, 0, 0, 0);
                    if (_orbStoryboard != null) _orbStoryboard.SpeedRatio = 0.75;
                    if (OrbsLayer != null) OrbsLayer.Opacity = 0.72;
                }
            });
        }

        private void startPalki()
        {
            if (block == null) return;
            if (block.Audio_Stream_Mixes_Ids == null || block.Audio_Stream_Mixes_Ids.Count == 0) return;
            if (VK_UI3.Services.MediaPlayerService.iVKGetAudio != null && VK_UI3.Services.MediaPlayerService.iVKGetAudio is MixAudio mixAudio
            && mixAudio.data.Id == block.Audio_Stream_Mixes_Ids[0]
            )
            {
                /*
                this.DispatcherQueue.TryEnqueue(() =>
                {

                    foreach (var child in columns.Children)
                    {
                        if (child is Palka palka)
                        {
                            palka.StartAnimation();
                        }
                    }
                });
                */
            }
            else
            {
                /*
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    foreach (var child in columns.Children)
                    {
                        if (child is Palka palka)
                        {
                            palka.StopAnimation();
                        }
                    }
                });
                */
            }
        }



      

        private void UserControl_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {

        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            if (IsThisMixActive())
            {
                _ = VK_UI3.Services.MediaPlayerService.TogglePlayPause();
                UpdatePlayPauseState();
                return;
            }

            var mixID = GetCurrentMixId();
         
            new MixAudio(
                   new MixOptions(mixID, Options: _options)
                , this.DispatcherQueue);
        }

        private async void settingBTN_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ContentDialog dialog = new CustomDialog();

                    dialog.Transitions = new TransitionCollection
                 {
                     new PopupThemeTransition()
                 };

                // XamlRoot must be set in the case of a ContentDialog running in a Desktop app
                dialog.XamlRoot = this.XamlRoot;

                var mixID = "common";
                if (ChoosenControl.choosen != 0)
                {
                    mixID = "my_music";
                }

                var a = new SettingMix();
                await a.LoadSettings(mixID);
                dialog.Content = a;
                dialog.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);

                a.ApplyCommand = new AsyncCommand(async () =>
                {
                    SetOptions(a.mixCategories);
                    dialog.Hide();

                    new MixAudio(
                      new MixOptions(mixID, Options: _options)
                   , this.DispatcherQueue);
                    a.ResetCommand = null;
                    a.ApplyCommand = null;
                });


                a.ResetCommand = new AsyncCommand(async () =>
                {
                    _options = null;
                    dialog.Hide();

                    new MixAudio(
                      new MixOptions(mixID, Options: _options)
                   , this.DispatcherQueue);
                    a.ResetCommand = null;
                    a.ApplyCommand = null;
                });


               
                dialog.ShowAsync();
            }
            catch (Exception xe) { }

        }
        private void SetOptions(IEnumerable<MixCategory> categories)
        {
            var builder = ImmutableDictionary<string, ImmutableArray<string>>.Empty.ToBuilder();

            foreach (var category in categories)
            {
                foreach (var option in category.Options.Where(b => b.Selected))
                {
                    builder[category.Id] = builder.TryGetValue(category.Id, out var value)
                        ? value.Add(option.Id)
                        : [option.Id];
                }
            }

            _options = builder.Count == 0 ? null : builder.ToImmutable();
        }
    }
}
