using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MusicX.Core.Services;
using MusicX.Services;
using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using VK_UI3.ViewModels.Controls;
using VK_UI3.Views;

namespace VK_UI3.Controls
{
    public sealed partial class ListenTogetherControl : UserControl
    {
        public ListenTogetherControlViewModel ViewModel { get; }

        public ListenTogetherControl()
        {
            this.InitializeComponent();
            ViewModel = StaticService.Container.GetRequiredService<ListenTogetherControlViewModel>();
            this.DataContext = ViewModel;

            ViewModel.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(ListenTogetherControlViewModel.IsConnected))
                {
                    UpdateVisibility();
                }
            };

            ViewModel.Service.ReactionReceived += async (emoji) =>
            {
                MainWindow.mainWindow?.ShowFloatingReaction(emoji);
                await Task.CompletedTask;
            };

            ViewModel.Service.QueueUpdated += async (queue) =>
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (queue != null && queue.Count > 0)
                    {
                        SharedQueueItems.ItemsSource = queue.ConvertAll(t => $"{t.MainArtists?.FirstOrDefault()?.Name ?? ""} — {t.Title}");
                        SharedQueuePanel.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        SharedQueueItems.ItemsSource = null;
                        SharedQueuePanel.Visibility = Visibility.Collapsed;
                    }
                });
                await Task.CompletedTask;
            };

            UpdateVisibility();
        }

        private async void ReactionBtn_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string emoji)
            {
                await ViewModel.Service.SendReactionAsync(emoji);
            }
        }

        private async void AllowGuestQueueToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (ViewModel?.IsSessionHost == true)
            {
                await ViewModel.Service.SetAllowGuestQueueAsync(AllowGuestQueueToggle.IsOn);
            }
        }

        private void UpdateVisibility()
        {
            ConnectedPanel.Visibility = ViewModel.IsConnected ? Visibility.Visible : Visibility.Collapsed;
            DisconnectedPanel.Visibility = ViewModel.IsConnected ? Visibility.Collapsed : Visibility.Visible;
        }

        public static Visibility InvertVisibility(bool value)
        {
            return value ? Visibility.Collapsed : Visibility.Visible;
        }

        public static string GetStopButtonText(bool isSessionHost)
        {
            return isSessionHost ? "Завершить сессию" : "Отключиться";
        }

        private async void StartSessionButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var shareCode = await ViewModel.StartSessionAsync();
                ShowNotification($"Сессия создана!\nКод: {shareCode} (в буфере)", false);

                // Копируем ID сессии в буфер обмена
                try
                {
                    var dataPackage = new Windows.ApplicationModel.DataTransfer.DataPackage();
                    dataPackage.SetText(shareCode);
                    Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dataPackage);
                }
                catch { }
            }
            catch (Exception ex)
            {
                ShowNotification(ex.Message, true);
            }
        }

        private async void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            var rawInput = SessionIdBox.Text?.Trim();
            if (string.IsNullOrEmpty(rawInput))
            {
                ShowNotification("Введите код сессии или IP", true);
                return;
            }

            try
            {
                await ViewModel.ConnectToSessionAsync(rawInput);
                ShowNotification("Подключено к сессии!", false);
            }
            catch (ArgumentException)
            {
                ShowNotification("Введите код сессии или IP", true);
            }
            catch (Exception ex)
            {
                ShowNotification(ex.Message, true);
            }
        }

        private async void StopButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await ViewModel.StopAsync();
                ShowNotification("Сессия завершена", false);
            }
            catch (Exception)
            {
                ShowNotification("Ошибка при отключении", true);
            }
        }

        private async void OpenLinkButton_Click(object sender, RoutedEventArgs e)
        {
            var shareCode = ViewModel.Service.SessionId;
            var ip = VK_UI3.Services.ListenTogetherHostManager.GetPreferredIpAddress();
            if (!string.IsNullOrEmpty(shareCode) && !shareCode.Contains(':'))
            {
                shareCode = $"{ip}:{shareCode}";
            }

            ShowNotification($"Код: {shareCode} (в буфере)", false);

            try
            {
                var dataPackage = new Windows.ApplicationModel.DataTransfer.DataPackage();
                dataPackage.SetText(shareCode);
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dataPackage);
            }
            catch { }
        }

        private async Task ShowErrorDialogAsync(string title, Exception ex)
        {
            // Собираем технические детали
            var detailsBuilder = new StringBuilder();
            detailsBuilder.AppendLine($"Тип исключения: {ex.GetType().FullName}");

            if (ex is System.Net.Http.HttpRequestException httpEx)
            {
                detailsBuilder.AppendLine($"HTTP статус: {httpEx.StatusCode}");
            }

            detailsBuilder.AppendLine($"Сообщение: {ex.Message}");
            detailsBuilder.AppendLine();

            // Inner exception
            if (ex.InnerException != null)
            {
                detailsBuilder.AppendLine("Внутреннее исключение:");
                detailsBuilder.AppendLine($"  Тип: {ex.InnerException.GetType().FullName}");
                detailsBuilder.AppendLine($"  Сообщение: {ex.InnerException.Message}");
                detailsBuilder.AppendLine();
            }

            detailsBuilder.AppendLine("Stack Trace:");
            detailsBuilder.AppendLine(ex.StackTrace ?? "N/A");

            // Информация о сервере
            detailsBuilder.AppendLine();
            detailsBuilder.AppendLine("Информация о подключении:");
            try
            {
                var connectionService = StaticService.Container.GetService<BackendConnectionService>();
                if (connectionService != null)
                {
                    detailsBuilder.AppendLine($"Сервер: {connectionService.GetType().Name}");
                }
            }
            catch { }

            var errorDialog = new ListenTogetherErrorWindow(title, detailsBuilder.ToString());
            errorDialog.XamlRoot = this.XamlRoot;

            // Закрываем Flyout перед показом диалога
            var flyoutParent = this.Parent;
            while (flyoutParent != null && flyoutParent is not FlyoutPresenter)
            {
                flyoutParent = (flyoutParent as FrameworkElement)?.Parent;
            }

            if (flyoutParent is FlyoutPresenter flyoutPresenter)
            {
                var flyout = flyoutPresenter.Parent as Flyout;
                flyout?.Hide();
            }

            await errorDialog.ShowAsync();
        }

        private async void ShowNotification(string message, bool isError = false)
        {
            NotificationText.Text = message;
            NotificationBorder.Visibility = Visibility.Visible;
            if (isError)
            {
                NotificationBorder.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(235, 180, 30, 30));
                NotificationBorder.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(160, 255, 120, 120));
                NotificationIcon.Glyph = "\uE783"; // Warning icon
            }
            else
            {
                NotificationBorder.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(235, 20, 110, 50));
                NotificationBorder.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(160, 90, 230, 140));
                NotificationIcon.Glyph = "\uE73E"; // Checkmark icon
            }

            // Автоскрытие через 4 секунды
            await Task.Delay(4000);
            NotificationBorder.Visibility = Visibility.Collapsed;
        }
    }
}