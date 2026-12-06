using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using System;
using VK_UI3.DB;
using VK_UI3.Views;

namespace VK_UI3.Views.Settings
{
    public sealed partial class SettingsPage : Page
    {
        private bool _isLoaded = false;

        public SettingsPage()
        {
            this.InitializeComponent();
            this.Loaded += SettingsPage_Loaded;
        }

        private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
        {
            // Отключаем обработчики на время инициализации, чтобы не перезаписывать настройки в БД
            _isLoaded = false;

            // Подписываемся на изменения значений слайдеров для обновления текста
            maxDownloads.ValueChanged += MaxDownloads_ValueChanged;
            maxFiles.ValueChanged += MaxFiles_ValueChanged;
            memoryTimeLive.ValueChanged += MemoryTimeLive_ValueChanged;

            var flac = SettingsTable.GetSetting("preferFlacAudio");
            preferFlacToggle.IsChecked = flac == null || flac.settingValue != "0";

            bool isDev = VK_UI3.Services.AudioTrackInfoService.IsDeveloperMode();
            developerModeToggle.IsOn = isDev;
            DevToolsPanel.Visibility = isDev ? Visibility.Visible : Visibility.Collapsed;

            // Устанавливаем начальные значения текста
            UpdateMaxDownloadsText();
            UpdateMaxFilesText();
            UpdateMemoryTimeLiveText();

            // Включаем обработку пользовательских действий
            _isLoaded = true;
        }

        private void MaxDownloads_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            UpdateMaxDownloadsText();
        }

        private void MaxFiles_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            UpdateMaxFilesText();
        }

        private void MemoryTimeLive_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            UpdateMemoryTimeLiveText();
        }

        private void UpdateMaxDownloadsText()
        {
            if (maxDownloadsValue != null)
                maxDownloadsValue.Text = ((int)maxDownloads.Value).ToString();
        }

        private void UpdateMaxFilesText()
        {
            if (maxFilesValue != null)
                maxFilesValue.Text = ((int)maxFiles.Value).ToString();
        }

        private void UpdateMemoryTimeLiveText()
        {
            if (memoryTimeLiveValue != null)
                memoryTimeLiveValue.Text = ((int)memoryTimeLive.Value).ToString();
        }

        private void PreferFlacToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded) return;
            bool isChecked = preferFlacToggle.IsChecked == true;
            SettingsTable.SetSetting("preferFlacAudio", isChecked ? "1" : "0");
            VkNet.Model.Attachments.Audio.PreferFlac = isChecked;
        }

        private async void ViewLogsButton_Click(object sender, RoutedEventArgs e)
        {
            var logViewer = new LogViewerWindow();
            logViewer.XamlRoot = this.XamlRoot;
            await logViewer.ShowAsync();
        }

        private void DeveloperModeToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded) return;
            bool enabled = developerModeToggle.IsOn;
            VK_UI3.Services.AudioTrackInfoService.SetDeveloperMode(enabled);
            DevToolsPanel.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SeedDevStatsButton_Click(object sender, RoutedEventArgs e)
        {
            int count = VK_UI3.Services.ListeningStatsService.SeedDevTestSmartStats();
            SeedDevStatsStatus.Text = count > 0
                ? $"Тестовые записи обновлены ({count} шт., основная статистика сохранена). Откройте «Умные подборки» в меню."
                : "Не удалось сгенерировать тестовые записи.";
            SeedDevStatsStatus.Visibility = Visibility.Visible;
        }
    }
}