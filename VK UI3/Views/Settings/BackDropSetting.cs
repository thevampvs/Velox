using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using VK_UI3.DB;
using Microsoft.UI.Xaml.Automation;

namespace VK_UI3.Views.Settings
{
    public sealed class BackDropSetting : ComboBox
    {
        private bool _suppressSelectionChanged = false;
        private bool _isInitialized = false;

        public BackDropSetting()
        {
            try
            {
                this.Items.Add("null");
                this.Items.Add("Mica (Base)");
                this.Items.Add("Mica (BaseAlt)");
                this.Items.Add("Акрил (Default)");
                this.Items.Add("Прозрачный");
                this.Items.Add("Своя картинка");
                this.Items.Add("Обложка текущего трека");

                if (Application.Current.Resources.TryGetValue("DefaultComboBoxStyle", out object style))
                    this.Style = style as Style;

                AutomationProperties.SetName(this, "Стиль фона");
                AutomationProperties.SetHelpText(this, "Выбирает стиль фонового оформления окна");

                this.Loaded += BackDropSetting_Loaded;
                this.SelectionChanged += BackDropSetting_SelectionChanged;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BackDropSetting] Init error: {ex.Message}");
            }
        }

        private void BackDropSetting_Loaded(object sender, RoutedEventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                SyncWithSetting();
            });
        }

        private void SyncWithSetting()
        {
            _suppressSelectionChanged = true;
            try
            {
                var set = SettingsTable.GetSetting("backDrop");
                string val = set?.settingValue ?? "acrylic_default";

                int index = val switch
                {
                    "null" => 0,
                    "mica_base" => 1,
                    "mica_basealt" => 2,
                    "acrylic_default" => 3,
                    "transparent" => 4,
                    "custom_image" => 5,
                    "track_cover" => 6,
                    _ => 3
                };

                if (index >= 0 && index < this.Items.Count && this.SelectedIndex != index)
                {
                    this.SelectedIndex = index;
                }
                _isInitialized = true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BackDropSetting] Sync error: {ex.Message}");
            }
            finally
            {
                _suppressSelectionChanged = false;
            }
        }

        private void BackDropSetting_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressSelectionChanged || !_isInitialized || this.SelectedIndex < 0) return;

            try
            {
                string key = this.SelectedIndex switch
                {
                    0 => "null",
                    1 => "mica_base",
                    2 => "mica_basealt",
                    3 => "acrylic_default",
                    4 => "transparent",
                    5 => "custom_image",
                    6 => "track_cover",
                    _ => "acrylic_default"
                };

                SettingsTable.SetSetting("backDrop", key);
                System.Diagnostics.Debug.WriteLine($"[BackDropSetting] Saved backDrop: {key}");

                // Применяем фон окна
                MainWindow.updateMica?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[BackDropSetting] SelectionChanged error: {ex.Message}");
            }
        }
    }
}
