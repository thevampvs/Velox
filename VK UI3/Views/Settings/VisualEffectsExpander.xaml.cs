using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using VK_UI3.Services;

namespace VK_UI3.Views.Settings
{
    public sealed partial class VisualEffectsExpander : Expander
    {
        private bool _suppressEvents = true;

        public VisualEffectsExpander()
        {
            this.InitializeComponent();
            this.Loaded += VisualEffectsExpander_Loaded;
        }

        private void VisualEffectsExpander_Loaded(object sender, RoutedEventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                _suppressEvents = true;
                try
                {
                    string ambientStyle = DynamicAccentService.GetMainAmbientStyle();
                    MainAmbientStyleCombo.SelectedIndex = ambientStyle switch
                    {
                        "off" => 0,
                        "aura" => 1,
                        "bass" => 3,
                        "wave" => 4,
                        _ => 2
                    };
                    MainAmbientIntensityPanel.Visibility = ambientStyle == "off" ? Visibility.Collapsed : Visibility.Visible;

                    int ambientInt = DynamicAccentService.GetMainAmbientIntensity();
                    MainAmbientIntensitySlider.Value = ambientInt;
                    MainAmbientIntensityText.Text = $"{ambientInt}%";

                    int ambientSize = DynamicAccentService.GetMainAmbientSize();
                    MainAmbientSizeSlider.Value = ambientSize;
                    MainAmbientSizeText.Text = $"{ambientSize}%";

                    int ambientSpeed = DynamicAccentService.GetMainAmbientSpeed();
                    MainAmbientSpeedSlider.Value = ambientSpeed;
                    MainAmbientSpeedText.Text = $"{ambientSpeed}%";

                    FullScreenAmbientToggle.IsOn = DynamicAccentService.IsFullScreenAmbientEnabled();

                    bool lgOn = DynamicAccentService.IsLiquidGlassEnabled();
                    LiquidGlassToggle.IsOn = lgOn;
                    LiquidGlassIntensityPanel.Visibility = lgOn ? Visibility.Visible : Visibility.Collapsed;
                    int lgInt = DynamicAccentService.GetLiquidGlassIntensity();
                    LiquidGlassIntensitySlider.Value = lgInt;
                    LiquidGlassIntensityText.Text = $"{lgInt}%";

                    bool parallaxOn = DynamicAccentService.IsFullScreenParallaxEnabled();
                    ParallaxToggle.IsOn = parallaxOn;
                    ParallaxStrengthPanel.Visibility = parallaxOn ? Visibility.Visible : Visibility.Collapsed;

                    int parallaxDeg = DynamicAccentService.GetFullScreenParallaxStrength();
                    ParallaxStrengthSlider.Value = parallaxDeg;
                    ParallaxStrengthText.Text = $"{parallaxDeg}°";

                    bool bassGlowOn = DynamicAccentService.IsFullScreenBassGlowEnabled();
                    BassGlowToggle.IsOn = bassGlowOn;
                    BassGlowIntensityPanel.Visibility = bassGlowOn ? Visibility.Visible : Visibility.Collapsed;

                    string coverBeat = DynamicAccentService.GetFullScreenCoverBeatStyle();
                    CoverBeatStyleCombo.SelectedIndex = coverBeat switch
                    {
                        "off" => 0,
                        "stretch" => 2,
                        "fluid10" => 3,
                        _ => 1
                    };

                    int bassGlowInt = DynamicAccentService.GetFullScreenBassGlowIntensity();
                    BassGlowIntensitySlider.Value = bassGlowInt;
                    BassGlowIntensityText.Text = $"{bassGlowInt}%";

                    string karaokeMode = DynamicAccentService.GetFullScreenKaraokeMode();
                    KaraokeModeCombo.SelectedIndex = karaokeMode switch
                    {
                        "word" => 1,
                        "line" => 2,
                        _ => 0
                    };

                    string karaokeColor = DynamicAccentService.GetFullScreenKaraokeColorMode();
                    KaraokeColorCombo.SelectedIndex = karaokeColor switch
                    {
                        "white" => 1,
                        "gold" => 2,
                        "cyan" => 3,
                        _ => 0
                    };
                }
                finally
                {
                    _suppressEvents = false;
                }
            });
        }

        private void MainAmbientStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (MainAmbientStyleCombo.SelectedItem is ComboBoxItem item && item.Tag is string style)
            {
                MainAmbientIntensityPanel.Visibility = style == "off" ? Visibility.Collapsed : Visibility.Visible;
                DynamicAccentService.SetMainAmbientStyle(style);
            }
        }

        private void MainAmbientIntensitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            MainAmbientIntensityText.Text = $"{val}%";
            DynamicAccentService.SetMainAmbientIntensity(val);
        }

        private void MainAmbientSizeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            MainAmbientSizeText.Text = $"{val}%";
            DynamicAccentService.SetMainAmbientSize(val);
        }

        private void MainAmbientSpeedSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            MainAmbientSpeedText.Text = $"{val}%";
            DynamicAccentService.SetMainAmbientSpeed(val);
        }

        private void FullScreenAmbientToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            DynamicAccentService.SetFullScreenAmbientEnabled(FullScreenAmbientToggle.IsOn);
        }

        private void LiquidGlassToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            bool on = LiquidGlassToggle.IsOn;
            LiquidGlassIntensityPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            DynamicAccentService.SetLiquidGlassEnabled(on);
        }

        private void LiquidGlassIntensitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            LiquidGlassIntensityText.Text = $"{val}%";
            DynamicAccentService.SetLiquidGlassIntensity(val);
        }

        private void ParallaxToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            bool on = ParallaxToggle.IsOn;
            ParallaxStrengthPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            DynamicAccentService.SetFullScreenParallaxEnabled(on);
        }

        private void ParallaxStrengthSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            ParallaxStrengthText.Text = $"{val}°";
            DynamicAccentService.SetFullScreenParallaxStrength(val);
        }

        private void CoverBeatStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (CoverBeatStyleCombo.SelectedItem is ComboBoxItem item && item.Tag is string style)
            {
                DynamicAccentService.SetFullScreenCoverBeatStyle(style);
                VK_UI3.Views.FullScreenView.fullScreenView?.ApplyVisualizerStyleUi();
            }
        }

        private void BassGlowToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            bool on = BassGlowToggle.IsOn;
            BassGlowIntensityPanel.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            DynamicAccentService.SetFullScreenBassGlowEnabled(on);
        }

        private void BassGlowIntensitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(e.NewValue);
            BassGlowIntensityText.Text = $"{val}%";
            DynamicAccentService.SetFullScreenBassGlowIntensity(val);
        }

        private void KaraokeModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (KaraokeModeCombo.SelectedItem is ComboBoxItem item && item.Tag is string mode)
            {
                DynamicAccentService.SetFullScreenKaraokeMode(mode);
            }
        }

        private void KaraokeColorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEvents) return;
            if (KaraokeColorCombo.SelectedItem is ComboBoxItem item && item.Tag is string colorMode)
            {
                DynamicAccentService.SetFullScreenKaraokeColorMode(colorMode);
            }
        }
    }
}
