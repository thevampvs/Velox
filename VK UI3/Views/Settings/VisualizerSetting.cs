using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using VK_UI3.DB;
using Microsoft.UI.Xaml.Automation;

namespace VK_UI3.Views.Settings
{
    public sealed class VisualizerSetting : StackPanel
    {
        private CheckBox _enableCheckBox;
        private StackPanel _colorPanel;
        private ComboBox _colorComboBox;
        private StackPanel _stylePanel;
        private ComboBox _styleComboBox;
        private bool _isLoaded = false;

        public VisualizerSetting()
        {
            try
            {
                this.Spacing = 8;
                this.Orientation = Orientation.Vertical;

                _enableCheckBox = new CheckBox
                {
                    Content = "Аудио-визуализатор спектрограммы"
                };

                if (Application.Current.Resources.TryGetValue("DefaultCheckBoxStyle", out object style))
                {
                    _enableCheckBox.Style = style as Style;
                }

                AutomationProperties.SetName(_enableCheckBox, "Аудио-визуализатор спектрограммы");
                AutomationProperties.SetHelpText(_enableCheckBox, "Включает или выключает неоновую анимацию частот звука в полноэкранном режиме с поддержкой высокой герцовки монитора.");

                _enableCheckBox.Checked += EnableCheckBox_Checked;
                _enableCheckBox.Unchecked += EnableCheckBox_Unchecked;

                this.Children.Add(_enableCheckBox);

                _colorPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Margin = new Thickness(32, 0, 0, 0)
                };

                var colorLabel = new TextBlock
                {
                    Text = "Цвет визуализатора:",
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0.8
                };

                _colorComboBox = new ComboBox
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    MinWidth = 240
                };
                _colorComboBox.Items.Add("Серебристо-белый (по умолчанию)");
                _colorComboBox.Items.Add("Под цвет обложки трека");
                _colorComboBox.SelectionChanged += ColorComboBox_SelectionChanged;

                _colorPanel.Children.Add(colorLabel);
                _colorPanel.Children.Add(_colorComboBox);

                this.Children.Add(_colorPanel);

                _stylePanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 12,
                    Margin = new Thickness(32, 0, 0, 0)
                };

                var styleLabel = new TextBlock
                {
                    Text = "Стиль визуализатора:",
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0.8
                };

                _styleComboBox = new ComboBox
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    MinWidth = 240
                };
                _styleComboBox.Items.Add("Столбики (по умолчанию)");
                _styleComboBox.Items.Add("Зеркальная волна");
                _styleComboBox.Items.Add("Пульс обложки");
                _styleComboBox.SelectionChanged += StyleComboBox_SelectionChanged;

                _stylePanel.Children.Add(styleLabel);
                _stylePanel.Children.Add(_styleComboBox);

                this.Children.Add(_stylePanel);

                this.Loaded += VisualizerSetting_Loaded;
            }
            catch { }
        }

        private void VisualizerSetting_Loaded(object sender, RoutedEventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                var setting = SettingsTable.GetSetting("visualizer_enabled");
                bool isEnabled = setting == null || setting.settingValue != "0";
                _enableCheckBox.IsChecked = isEnabled;
                _colorPanel.Visibility = isEnabled ? Visibility.Visible : Visibility.Collapsed;
                _stylePanel.Visibility = isEnabled ? Visibility.Visible : Visibility.Collapsed;

                var colorSetting = SettingsTable.GetSetting("visualizer_color_mode")?.settingValue ?? "0";
                _colorComboBox.SelectedIndex = colorSetting == "1" ? 1 : 0;

                if (int.TryParse(SettingsTable.GetSetting("fullScreenVisualizerStyle", "0")?.settingValue, out int styleIdx) &&
                    styleIdx >= 0 && styleIdx <= 2)
                {
                    _styleComboBox.SelectedIndex = styleIdx;
                }
                else
                {
                    _styleComboBox.SelectedIndex = 0;
                }

                _isLoaded = true;
            });
        }

        private void EnableCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            SettingsTable.SetSetting("visualizer_enabled", "0");
            _colorPanel.Visibility = Visibility.Collapsed;
            _stylePanel.Visibility = Visibility.Collapsed;
            FullScreenView.fullScreenView?.UpdateVisualizerVisibility();
            FullScreenView.fullScreenView?.ApplyVisualizerStyleUi();
        }

        private void EnableCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            SettingsTable.SetSetting("visualizer_enabled", "1");
            _colorPanel.Visibility = Visibility.Visible;
            _stylePanel.Visibility = Visibility.Visible;
            FullScreenView.fullScreenView?.UpdateVisualizerVisibility();
            FullScreenView.fullScreenView?.ApplyVisualizerStyleUi();
        }

        private void ColorComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isLoaded || _colorComboBox == null || _colorComboBox.SelectedIndex < 0) return;

            SettingsTable.SetSetting("visualizer_color_mode", _colorComboBox.SelectedIndex.ToString());
            FullScreenView.fullScreenView?.UpdateVisualizerColors();
        }

        private void StyleComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isLoaded || _styleComboBox == null || _styleComboBox.SelectedIndex < 0) return;

            SettingsTable.SetSetting("fullScreenVisualizerStyle", _styleComboBox.SelectedIndex.ToString());
            FullScreenView.fullScreenView?.ApplyVisualizerStyleUi();
        }
    }
}
