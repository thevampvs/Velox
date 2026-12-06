using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using System;
using VK_UI3.Services;

namespace VK_UI3.Views.Settings
{
    public sealed partial class UiCustomizationExpander : Expander
    {
        private bool _suppressEvents = true;

        public UiCustomizationExpander()
        {
            this.InitializeComponent();
            this.Loaded += UiCustomizationExpander_Loaded;
        }

        private void UiCustomizationExpander_Loaded(object sender, RoutedEventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                _suppressEvents = true;
                try
                {
                    string mode = DynamicAccentService.GetAccentMode();
                    AccentModeCombo.SelectedIndex = mode switch
                    {
                        "dynamic" => 1,
                        "custom" => 2,
                        _ => 0
                    };
                    UpdateModePanelsVisibility(mode);

                    int intensity = DynamicAccentService.GetDynamicIntensity();
                    DynamicIntensitySlider.Value = intensity;
                    DynamicIntensityValueText.Text = $"{intensity}%";

                    var customColor = DynamicAccentService.GetCustomAccentColor();
                    CustomColorPicker.Color = customColor;
                    CustomColorFlyoutBtn.BorderBrush = new SolidColorBrush(customColor);

                    AmbientGlowToggle.IsOn = DynamicAccentService.IsPlayerAmbientGlowEnabled();
                    CompactTrackListToggle.IsOn = DynamicAccentService.IsCompactTrackList();

                    string cornerStyle = DynamicAccentService.GetCornerRadiusStyle();
                    CornerStyleCombo.SelectedIndex = cornerStyle switch
                    {
                        "sharp" => 0,
                        "pill" => 2,
                        _ => 1
                    };

                    int opacity = DynamicAccentService.GetPlayerOpacity();
                    PlayerOpacitySlider.Value = opacity;
                    PlayerOpacityValueText.Text = $"{opacity}%";
                }
                finally
                {
                    _suppressEvents = false;
                }
            });
        }

        private void UpdateModePanelsVisibility(string mode)
        {
            DynamicIntensityPanel.Visibility = mode == "dynamic" ? Visibility.Visible : Visibility.Collapsed;
            CustomColorPanel.Visibility = mode == "custom" ? Visibility.Visible : Visibility.Collapsed;
        }

        private void AccentModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (AccentModeCombo.SelectedItem is ComboBoxItem item && item.Tag is string mode)
            {
                UpdateModePanelsVisibility(mode);
                DynamicAccentService.SetAccentMode(mode);
            }
        }

        private void DynamicIntensitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            DynamicIntensityValueText.Text = $"{val}%";
            DynamicAccentService.SetDynamicIntensity(val);
        }

        private void PresetColor_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string hex)
            {
                var color = DynamicAccentService.ParseHexColor(hex, DynamicAccentService.GetCustomAccentColor());
                _suppressEvents = true;
                CustomColorPicker.Color = color;
                _suppressEvents = false;
                CustomColorFlyoutBtn.BorderBrush = new SolidColorBrush(color);
                DynamicAccentService.SetCustomAccentColor(color);
            }
        }

        private void CustomColorPicker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
        {
            if (_suppressEvents) return;
            CustomColorFlyoutBtn.BorderBrush = new SolidColorBrush(args.NewColor);
            DynamicAccentService.SetCustomAccentColor(args.NewColor);
        }

        private void AmbientGlowToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            DynamicAccentService.SetPlayerAmbientGlow(AmbientGlowToggle.IsOn);
        }

        private void CompactTrackListToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            DynamicAccentService.SetCompactTrackList(CompactTrackListToggle.IsOn);
        }

        private void CornerStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (CornerStyleCombo.SelectedItem is ComboBoxItem item && item.Tag is string style)
            {
                DynamicAccentService.SetCornerRadiusStyle(style);
            }
        }

        private void PlayerOpacitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            PlayerOpacityValueText.Text = $"{val}%";
            DynamicAccentService.SetPlayerOpacity(val);
        }
    }
}
