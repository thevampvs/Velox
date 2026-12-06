using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace VK_UI3.Views.LoginWindow
{
    public static class VkOAuthDialog
    {
        public static async Task<string?> ShowAsync(XamlRoot xamlRoot)
        {
            string? capturedUrl = null;
            bool isClosing = false;

            var dialog = new ModalsPages.CustomDialog
            {
                Title = "Вход через ВКонтакте",
                CloseButtonText = "Отмена",
                XamlRoot = xamlRoot
            };
            dialog.Resources["ContentDialogMaxWidth"] = 720d;
            dialog.Resources["ContentDialogPadding"] = new Thickness(24, 20, 24, 20);

            var webView = new WebView2
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };

            var container = new Grid
            {
                Width = 480,
                Height = 560,
                CornerRadius = new CornerRadius(8)
            };
            var loadingRing = new ProgressRing
            {
                IsActive = true,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            container.Children.Add(webView);
            container.Children.Add(loadingRing);

            void TryCaptureUrl(string? url)
            {
                if (isClosing || string.IsNullOrEmpty(url)) return;
                if (url.Contains("access_token=", StringComparison.OrdinalIgnoreCase))
                {
                    isClosing = true;
                    capturedUrl = url;
                    dialog.DispatcherQueue.TryEnqueue(() =>
                    {
                        try { dialog.Hide(); } catch { }
                    });
                }
            }

            async Task CheckLocationHrefAsync()
            {
                if (isClosing || webView.CoreWebView2 == null) return;
                try
                {
                    TryCaptureUrl(webView.CoreWebView2.Source);
                    if (isClosing) return;

                    string rawJson = await webView.CoreWebView2.ExecuteScriptAsync("window.location.href");
                    string? href = JsonSerializer.Deserialize<string>(rawJson);
                    TryCaptureUrl(href);
                }
                catch { }
            }

            webView.NavigationStarting += (s, args) =>
            {
                TryCaptureUrl(args.Uri);
                if (isClosing) args.Cancel = true;
            };

            webView.NavigationCompleted += async (s, args) =>
            {
                loadingRing.IsActive = false;
                loadingRing.Visibility = Visibility.Collapsed;
                await CheckLocationHrefAsync();
            };

            dialog.Content = container;

            _ = Task.Run(async () =>
            {
                await Task.Delay(50);
                dialog.DispatcherQueue.TryEnqueue(async () =>
                {
                    try
                    {
                        await webView.EnsureCoreWebView2Async();
                        if (webView.CoreWebView2 != null)
                        {
                            webView.CoreWebView2.SourceChanged += async (_, _) => await CheckLocationHrefAsync();
                            webView.CoreWebView2.HistoryChanged += async (_, _) => await CheckLocationHrefAsync();
                        }
                        webView.Source = new Uri("https://oauth.vk.com/authorize?client_id=6767438&scope=1073737727&redirect_uri=https://oauth.vk.com/blank.html&display=page&response_type=token&revoke=1");
                    }
                    catch { }
                });
            });

            await dialog.ShowAsync();
            try { webView.Close(); } catch { }

            return capturedUrl;
        }
    }

    public static class VkTokenLoginDialog
    {
        public static async Task ShowAsync(XamlRoot xamlRoot, Func<string, Task> authWithTokenAsync)
        {
            var dialog = new ModalsPages.CustomDialog
            {
                Title = "Вход по токену ВКонтакте",
                PrimaryButtonText = "Войти",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = xamlRoot
            };
            dialog.Resources["ContentDialogMaxWidth"] = 720d;
            dialog.Resources["ContentDialogPadding"] = new Thickness(24, 20, 24, 20);

            var sp = new StackPanel { Spacing = 12, Width = 460 };

            var tipText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Opacity = 0.85,
                Text = "Вы можете войти напрямую по токену VK без ввода пароля и ожидания тайм-аутов. Выберите автоматический вход через окно ВКонтакте или получите токен вручную в браузере:"
            };

            var openInAppBtn = new Button
            {
                Content = "Войти через окно ВКонтакте (автоматически)",
                Style = Application.Current.Resources["AccentButtonStyle"] as Style,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 36
            };
            openInAppBtn.Click += async (s, args) =>
            {
                dialog.Hide();
                var captured = await VkOAuthDialog.ShowAsync(xamlRoot);
                if (!string.IsNullOrEmpty(captured))
                {
                    await authWithTokenAsync(captured);
                }
            };

            var orDivider = new Grid
            {
                Margin = new Thickness(0, 4, 0, 2),
                ColumnSpacing = 12
            };
            orDivider.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            orDivider.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            orDivider.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var dividerBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(45, 255, 255, 255));
            var leftLine = new Border { Height = 1, Background = dividerBrush, VerticalAlignment = VerticalAlignment.Center };
            var orText = new TextBlock
            {
                Text = "или",
                FontSize = 12,
                Opacity = 0.6,
                VerticalAlignment = VerticalAlignment.Center
            };
            var rightLine = new Border { Height = 1, Background = dividerBrush, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(leftLine, 0);
            Grid.SetColumn(orText, 1);
            Grid.SetColumn(rightLine, 2);
            orDivider.Children.Add(leftLine);
            orDivider.Children.Add(orText);
            orDivider.Children.Add(rightLine);

            var openBrowserBtn = new Button
            {
                Content = "1. Получить токен в браузере",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 34
            };
            openBrowserBtn.Click += async (s, args) =>
            {
                var oauthUrl = "https://oauth.vk.com/authorize?client_id=6767438&scope=1073737727&redirect_uri=https://oauth.vk.com/blank.html&display=page&response_type=token&revoke=1";
                await Windows.System.Launcher.LaunchUriAsync(new Uri(oauthUrl));
            };

            var inputLabel = new TextBlock
            {
                Text = "2. Вставьте ссылку или access_token:",
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            };

            var tokenBox = new TextBox
            {
                PlaceholderText = "https://oauth.vk.com/blank.html#access_token=... или vk1.a...",
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            sp.Children.Add(tipText);
            sp.Children.Add(openInAppBtn);
            sp.Children.Add(orDivider);
            sp.Children.Add(openBrowserBtn);
            sp.Children.Add(inputLabel);
            sp.Children.Add(tokenBox);

            dialog.Content = sp;

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(tokenBox.Text))
            {
                await authWithTokenAsync(tokenBox.Text);
            }
        }
    }
}
