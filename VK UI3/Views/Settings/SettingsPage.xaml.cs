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

            if (miniPlayerAlwaysOnTopToggle != null)
                miniPlayerAlwaysOnTopToggle.IsOn = (SettingsTable.GetSetting("miniPlayerAlwaysOnTop", "1")?.settingValue ?? "1") == "1";
            if (miniPlayerCoverBgToggle != null)
                miniPlayerCoverBgToggle.IsOn = (SettingsTable.GetSetting("miniPlayerCoverBg", "1")?.settingValue ?? "1") == "1";
            if (miniPlayerShowLyricsToggle != null)
                miniPlayerShowLyricsToggle.IsOn = (SettingsTable.GetSetting("miniPlayerShowLyrics", "1")?.settingValue ?? "1") == "1";
            if (miniPlayerAutoFadeToggle != null)
                miniPlayerAutoFadeToggle.IsOn = (SettingsTable.GetSetting("miniPlayerAutoFade", "0")?.settingValue ?? "0") == "1";

            if (discordShowCoverToggle != null)
                discordShowCoverToggle.IsOn = (SettingsTable.GetSetting("discordShowCover", "1")?.settingValue ?? "1") == "1";
            if (discordShowTimestampToggle != null)
                discordShowTimestampToggle.IsOn = (SettingsTable.GetSetting("discordShowTimestamp", "1")?.settingValue ?? "1") == "1";
            if (discordShowButtonToggle != null)
                discordShowButtonToggle.IsOn = (SettingsTable.GetSetting("discordShowButton", "1")?.settingValue ?? "1") == "1";
            if (discordHideOnPauseToggle != null)
                discordHideOnPauseToggle.IsOn = (SettingsTable.GetSetting("discordHideOnPause", "0")?.settingValue ?? "0") == "1";

            // Устанавливаем начальные значения текста
            UpdateMaxDownloadsText();
            UpdateMaxFilesText();
            UpdateMemoryTimeLiveText();

            // Загружаем историю изменений напрямую из CHANGELOG.md
            LoadChangelogFromFile();

            // Включаем обработку пользовательских действий
            _isLoaded = true;
        }

        private void LoadChangelogFromFile()
        {
            if (ChangelogContainer == null) return;
            ChangelogContainer.Children.Clear();

            string path = FindChangelogPath();
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
            {
                ChangelogContainer.Children.Add(new TextBlock
                {
                    Text = "Файл CHANGELOG.md не найден.",
                    Opacity = 0.7,
                    TextWrapping = TextWrapping.Wrap
                });
                return;
            }

            try
            {
                var lines = System.IO.File.ReadAllLines(path);
                StackPanel currentPanel = null;
                bool isFirstVersion = true;

                foreach (var rawLine in lines)
                {
                    string line = rawLine.TrimEnd();
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("# ") || line == "---")
                        continue;

                    if (line.StartsWith("## "))
                    {
                        string title = line.Substring(3).Trim()
                            .Replace("[", "")
                            .Replace("]", "");

                        currentPanel = new StackPanel { Spacing = 6 };
                        currentPanel.Children.Add(new TextBlock
                        {
                            Text = $"Версия {title}",
                            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                            FontSize = 15,
                            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources[
                                isFirstVersion ? "AccentTextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush"]
                        });
                        isFirstVersion = false;

                        var card = new Border
                        {
                            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorSecondaryBrush"],
                            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(8),
                            Padding = new Thickness(14),
                            Child = currentPanel
                        };
                        ChangelogContainer.Children.Add(card);
                        continue;
                    }

                    if (currentPanel == null) continue;

                    if (line.StartsWith("### "))
                    {
                        currentPanel.Children.Add(new TextBlock
                        {
                            Text = line.Substring(4).Trim(),
                            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                            FontSize = 13,
                            Margin = new Thickness(0, 4, 0, 0),
                            TextWrapping = TextWrapping.Wrap
                        });
                    }
                    else if (line.StartsWith("  - ") || line.StartsWith("\t- "))
                    {
                        string text = line.Trim().Substring(2).Replace("**", "").Replace("`", "");
                        currentPanel.Children.Add(new TextBlock
                        {
                            Text = "  ◦ " + text,
                            FontSize = 12,
                            Opacity = 0.88,
                            TextWrapping = TextWrapping.Wrap
                        });
                    }
                    else if (line.StartsWith("- "))
                    {
                        string text = line.Substring(2).Trim().Replace("**", "").Replace("`", "");
                        currentPanel.Children.Add(new TextBlock
                        {
                            Text = "• " + text,
                            TextWrapping = TextWrapping.Wrap
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                ChangelogContainer.Children.Add(new TextBlock
                {
                    Text = $"Не удалось загрузить историю изменений: {ex.Message}",
                    Opacity = 0.7,
                    TextWrapping = TextWrapping.Wrap
                });
            }
        }

        private static string FindChangelogPath()
        {
            string baseDir = AppContext.BaseDirectory;
            var direct = System.IO.Path.Combine(baseDir, "CHANGELOG.md");
            if (System.IO.File.Exists(direct)) return direct;

            var dir = new System.IO.DirectoryInfo(baseDir);
            for (int i = 0; i < 6 && dir != null; i++)
            {
                var candidate = System.IO.Path.Combine(dir.FullName, "CHANGELOG.md");
                if (System.IO.File.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            return null;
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

        private void MiniPlayerSetting_Toggled(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded) return;
            if (miniPlayerAlwaysOnTopToggle != null)
                SettingsTable.SetSetting("miniPlayerAlwaysOnTop", miniPlayerAlwaysOnTopToggle.IsOn ? "1" : "0");
            if (miniPlayerCoverBgToggle != null)
                SettingsTable.SetSetting("miniPlayerCoverBg", miniPlayerCoverBgToggle.IsOn ? "1" : "0");
            if (miniPlayerShowLyricsToggle != null)
                SettingsTable.SetSetting("miniPlayerShowLyrics", miniPlayerShowLyricsToggle.IsOn ? "1" : "0");
            if (miniPlayerAutoFadeToggle != null)
                SettingsTable.SetSetting("miniPlayerAutoFade", miniPlayerAutoFadeToggle.IsOn ? "1" : "0");

            MiniPlayerWindow.CurrentInstance?.ApplySettings();
        }

        private void DiscordRpcSetting_Toggled(object sender, RoutedEventArgs e)
        {
            if (!_isLoaded) return;
            if (discordShowCoverToggle != null)
                SettingsTable.SetSetting("discordShowCover", discordShowCoverToggle.IsOn ? "1" : "0");
            if (discordShowTimestampToggle != null)
                SettingsTable.SetSetting("discordShowTimestamp", discordShowTimestampToggle.IsOn ? "1" : "0");
            if (discordShowButtonToggle != null)
                SettingsTable.SetSetting("discordShowButton", discordShowButtonToggle.IsOn ? "1" : "0");
            if (discordHideOnPauseToggle != null)
                SettingsTable.SetSetting("discordHideOnPause", discordHideOnPauseToggle.IsOn ? "1" : "0");

            VK_UI3.DiscordRPC.DiscordRichPresenceManager.CurrentInstance?.RefreshPresence();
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