using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

            var webView = new WebView2
            {
                Width = 420,
                Height = 520,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var container = new Grid
            {
                Width = 420,
                Height = 520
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
}
