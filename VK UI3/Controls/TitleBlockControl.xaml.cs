using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MusicX.Core.Models;
using System;
using VK_UI3.Views;

namespace VK_UI3.Controls
{
    public partial class TitleBlockControl : UserControl
    {
        private Block? _boundBlock;

        public TitleBlockControl()
        {
            InitializeComponent();

            this.DataContextChanged += (_, _) => BindBlock(DataContext as Block);
            this.Loading += TitleBlockControl_Loading;
            this.Loaded += (_, _) => BindBlock(DataContext as Block);
            this.Unloaded += TitleBlockControl_Unloaded;
            AnimationsChangeImage = new Helpers.Animations.AnimationsChangeImage(Shapka, this.DispatcherQueue, 64);
        }

        Helpers.Animations.AnimationsChangeImage AnimationsChangeImage;

        private void TitleBlockControl_Unloaded(object sender, RoutedEventArgs e)
        {
            Buttons.SelectionChanged -= ButtonsComboBox_SelectionChanged;
        }

        private void TitleBlockControl_Loading(FrameworkElement sender, object args)
        {
            BindBlock(DataContext as Block);
        }

        private void BindBlock(Block? block)
        {
            if (block == null || ReferenceEquals(_boundBlock, block))
                return;

            _boundBlock = block;
            isProgrammingChange = true;
            Buttons.SelectionChanged -= ButtonsComboBox_SelectionChanged;
            Buttons.Items.Clear();

            Title.Opacity = 1.0;
            Title.FontSize = 24;
            Title.Text = string.Empty;
            Subtitle.Visibility = Visibility.Collapsed;
            Shapka.Visibility = Visibility.Collapsed;
            BadgeHeader.Visibility = Visibility.Collapsed;
            ButtonsGrid.Visibility = Visibility.Collapsed;
            MoreFontIcon.Visibility = Visibility.Collapsed;
            BackgrD.Opacity = 0.55;
            GridTransform.TranslateX = 0;
            GridTransform.ScaleX = 1;
            GridTransform.ScaleY = 1;

            if (block.Layout?.Name == "header_compact")
            {
                Title.Opacity = 0.55;
                Title.FontSize = 15;
            }

            Title.Text = block.Layout?.Title ?? string.Empty;

            if (block.Layout?.TopTitle is not null || block.Layout?.Subtitle is not null)
            {
                Subtitle.Text = block.Layout.TopTitle?.Text ?? block.Layout.Subtitle ?? string.Empty;
                Subtitle.Visibility = Visibility.Visible;
            }

            if (block.Layout?.TopTitle?.Icon is not null)
            {
                AnimationsChangeImage.ChangeImageWithAnimation(block.Layout.TopTitle.Icon);
                Shapka.Visibility = Visibility.Visible;
            }

            if (block.Badge != null)
            {
                BadgeHeader.Text = block.Badge.Text ?? string.Empty;
                BadgeHeader.Visibility = Visibility.Visible;
            }

            if (block.Buttons != null && block.Buttons.Count > 0) // ios
            {
                var options = block.Buttons[0].Options;
                if (options != null && options.Count > 0)
                {
                    ButtonsGrid.Visibility = Visibility.Visible;
                    Buttons.Visibility = Visibility.Visible;
                    MoreFontIcon.Visibility = Visibility.Collapsed;

                    foreach (var option in options)
                    {
                        Buttons.Items.Add(new TextBlock { Text = option.Text });
                        if (option.Text == block.Buttons[0].Title)
                            Buttons.SelectedIndex = Buttons.Items.Count - 1;
                    }

                    if (Buttons.SelectedIndex < 0 && Buttons.Items.Count > 0)
                        Buttons.SelectedIndex = 0;

                    Buttons.SelectionChanged += ButtonsComboBox_SelectionChanged;
                    isProgrammingChange = false;
                    return;
                }
                else
                {
                    MoreFontIcon.Visibility = Visibility.Visible;
                    BackgrD.Opacity = 0.55;
                    return;
                }
            }

            if (block.Actions != null && block.Actions.Count > 0)
            {
                var options = block.Actions[0].Options;
                if (options != null && options.Count > 0) // android
                {
                    ButtonsGrid.Visibility = Visibility.Visible;
                    Buttons.Visibility = Visibility.Visible;
                    MoreFontIcon.Visibility = Visibility.Collapsed;

                    foreach (var option in options)
                    {
                        Buttons.Items.Add(new TextBlock { Text = option.Text });
                        if (option.Text == block.Actions[0].Title)
                            Buttons.SelectedIndex = Buttons.Items.Count - 1;
                    }

                    if (Buttons.SelectedIndex < 0 && Buttons.Items.Count > 0)
                        Buttons.SelectedIndex = 0;

                    Buttons.SelectionChanged += ButtonsComboBox_SelectionChanged;
                    isProgrammingChange = false;
                    return;
                }
                else
                {
                    MoreFontIcon.Visibility = Visibility.Visible;
                    BackgrD.Opacity = 0.55;
                    return;
                }
            }
        }

        bool isProgrammingChange = true;
        private async void ButtonsComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isProgrammingChange) return;
            if (DataContext is not Block block)
                return;
            try
            {
                var comboBox = sender as ComboBox;
                if (comboBox == null || comboBox.SelectedIndex < 0)
                    return;

                var current = comboBox.SelectedIndex;

                OptionButton? option = null;
                if (block.Buttons != null && block.Buttons.Count > 0 && block.Buttons[0].Options != null && current < block.Buttons[0].Options.Count)
                {
                    option = block.Buttons[0].Options[current];
                }
                else if (block.Actions != null && block.Actions.Count > 0 && block.Actions[0].Options != null && current < block.Actions[0].Options.Count)
                {
                    option = block.Actions[0].Options[current];
                }

                if (option != null && !string.IsNullOrEmpty(option.ReplacementId))
                {
                    SectionView.openedSectionView?.ReplaceBlocks(option.ReplacementId);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TitleBlockControl SelectionChanged error: {ex.Message}");
            }
        }

        private static string? GetTargetSectionId(Block block)
        {
            if (block.Actions != null && block.Actions.Count > 0 && !string.IsNullOrEmpty(block.Actions[0].SectionId))
                return block.Actions[0].SectionId;
            if (block.Buttons != null && block.Buttons.Count > 0 && !string.IsNullOrEmpty(block.Buttons[0].SectionId))
                return block.Buttons[0].SectionId;
            return null;
        }

        private void Grid_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (DataContext is not Block block)
                return;
            try
            {
                var sectionId = GetTargetSectionId(block);
                if (!string.IsNullOrEmpty(sectionId))
                {
                    MainView.OpenSection(sectionId);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TitleBlockControl PointerPressed error: {ex.Message}");
            }
        }

        private void Grid_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (DataContext is not Block block)
                return;
            if (string.IsNullOrEmpty(GetTargetSectionId(block))) return;

            MoveLeftStoryboard.Pause();
            MoveRightStoryboard.Begin();
        }

        private void Grid_PointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            if (DataContext is not Block block)
                return;
            if (string.IsNullOrEmpty(GetTargetSectionId(block))) return;
            MoveRightStoryboard.Pause();
            MoveLeftStoryboard.Begin();
        }
    }
}
