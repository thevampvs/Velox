using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using StatSlyLib.Models;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Views.ModalsPages;
using VK_UI3.VKs;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.System;
using static VK_UI3.DB.AccountsDB;
using Image = Microsoft.UI.Xaml.Controls.Image;



// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Views.LoginWindow
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class Login : Page, NavigateArgsSender
    {
        public Login()
        {
            this.InitializeComponent();



            //BackBTN.IsEnabled = this.Frame.CanGoBack;
            this.Loaded += Login_Loaded;


        }
        Helpers.Animations.AnimationsChangeImage animationsChangeImage { get; set; }
        private bool _isLoggingIn = false;
        
        private void Login_Loaded(object sender, RoutedEventArgs e)
        {
            _isLoggingIn = false;
            if (LoginBtn != null) LoginBtn.IsEnabled = true;
            var accounts = AccountsDB.GetAllAccounts();
            if (accounts.Count < 0 || !Frame.CanGoBack) BackBTN.Visibility = Visibility.Collapsed;
            // BackBTN.IsEnabled = this.Frame.CanGoBack;
            LoginTextBox.Focus(FocusState.Pointer);
            MainWindow.mainWindow.MainWindow_hideRefresh();
        }

        private void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            StartLogin();
        }

        private async void TokenLoginButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new CustomDialog
            {
                Title = "Вход по токену ВКонтакте",
                PrimaryButtonText = "Войти",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            var sp = new StackPanel { Spacing = 12, Width = 400 };

            var tipText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Opacity = 0.8,
                Text = "Вы можете войти напрямую по токену VK без ввода пароля и ожидания тайм-аутов. Нажмите кнопку ниже, чтобы открыть страницу авторизации в браузере, скопируйте адрес из адресной строки и вставьте сюда:"
            };

            var openBrowserBtn = new Button
            {
                Content = "1. Получить токен в браузере",
                HorizontalAlignment = HorizontalAlignment.Stretch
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
            var openInAppBtn = new Button
{
    Content = "Войти через окно ВКонтакте (автоматически)",
    Style = Application.Current.Resources["AccentButtonStyle"] as Style,
    HorizontalAlignment = HorizontalAlignment.Stretch
};
openInAppBtn.Click += async (s, args) =>
{
    dialog.Hide();
    var captured = await VkOAuthDialog.ShowAsync(this.XamlRoot);
    if (!string.IsNullOrEmpty(captured))
    {
        await new VKAuth(this).AuthWithTokenAsync(captured);
    }
};
sp.Children.Add(openInAppBtn);
sp.Children.Add(openBrowserBtn);
            sp.Children.Add(inputLabel);
            sp.Children.Add(tokenBox);

            dialog.Content = sp;

            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(tokenBox.Text))
            {
                await new VKAuth(this).AuthWithTokenAsync(tokenBox.Text);
            }
        }

        private async void StartLogin()
        {
            if (_isLoggingIn) return;
            if (string.IsNullOrWhiteSpace(LoginTextBox.Text)) return;

            _isLoggingIn = true;
            if (LoginBtn != null) LoginBtn.IsEnabled = false;
            errorTextBlock.Visibility = Visibility.Collapsed;

            try
            {
                var UserUniqID = DB.SettingsTable.GetSetting("UserUniqID");

                EventParams eventParams = new EventParams("userID", UserUniqID.settingValue);

                var packageVersion = Assembly.GetExecutingAssembly().GetName().Version;
                var version = $"{packageVersion.Major}.{packageVersion.Minor}.{packageVersion.Build}.{packageVersion.Revision}";
                var listParams = new List<EventParams>
                {
                        eventParams,
                        new EventParams("Accounts Count", AccountsDB.GetAllAccounts().Count),
                        new EventParams("versionAPP", version),
                };

                Event @event = new Event("Enter Login VK", DateTime.Now, eventParams: listParams);
                _ = new VKMStatSly().SendEvent(@event);
            }
            catch { }

            Frame.Navigate(typeof(waitPage), this, new DrillInNavigationTransitionInfo());
            try
            {
                await new VKAuth(this).LoginAsync(LoginTextBox.Text);
            }
            catch (Exception ex)
            {
                _isLoggingIn = false;
                if (LoginBtn != null) LoginBtn.IsEnabled = true;
                if (Frame.CanGoBack) Frame.GoBack();
                errorTextBlock.Text = $"Ошибка авторизации ВК ({ex.Message}). Попробуйте «Войти по токену».";
                errorTextBlock.Visibility = Visibility.Visible;
            }
        }

        public Task<string> InputTextDialogAsyncCapthca(Uri imageUrl)
        {

            var tcs = new TaskCompletionSource<string>();

            this.DispatcherQueue.TryEnqueue(() =>
            {


                TextBox inputTextBox = new TextBox();
                Image captchaImage = new Image();
                BitmapImage bitmapImage = new BitmapImage(imageUrl);

                captchaImage.Source = bitmapImage;

                if (inputTextBox != null)
                {

                    ContentDialog _currentDialog = new CustomDialog();

                    _currentDialog.Transitions = new TransitionCollection
                        {
                            new PopupThemeTransition()
                        };



                    inputTextBox.AcceptsReturn = false;
                    inputTextBox.Height = 32;
                    inputTextBox.KeyDown += (sender, e) =>
                    {
                        if (e.Key == VirtualKey.Enter)
                        {
                            tcs.SetResult(inputTextBox.Text);
                            _currentDialog.Hide();
                        }
                    };

                    StackPanel panel = new StackPanel();
                    panel.Children.Add(captchaImage);
                    panel.Children.Add(inputTextBox);

                    if (_currentDialog != null)
                    {
                        _currentDialog.XamlRoot = this.XamlRoot;
                        _currentDialog.Content = panel;
                        _currentDialog.Title = "Введите капчу";
                        _currentDialog.IsSecondaryButtonEnabled = true;
                        _currentDialog.PrimaryButtonText = "Подтвердить";
                        _currentDialog.SecondaryButtonText = "Отмена";

                        _currentDialog.ShowAsync().Completed += (info, status) =>
                        {
                            if (status == AsyncStatus.Completed && info.GetResults() == ContentDialogResult.Primary)
                            {
                                tcs.SetResult(inputTextBox.Text);
                            }
                            else
                            {
                                tcs.SetResult(string.Empty);
                            }
                        };
                    }
                }
            });

            return tcs.Task;
        }



        public async Task<string> InputTextDialogAsync(string descr)
        {
            string result = "";

            TextBox inputTextBox = new TextBox();

            inputTextBox.AcceptsReturn = false;
            inputTextBox.Height = 32;
            // Добавьте обработчик событий KeyDown
            ContentDialog dialog = new CustomDialog();

            dialog.Transitions = new TransitionCollection
            {
                new PopupThemeTransition()
            };




            inputTextBox.KeyDown += (sender, e) =>
            {
                if (e.Key == VirtualKey.Enter)
                {
                    // Выполните действие, которое вы хотите выполнить при нажатии Enter
                    result = inputTextBox.Text;
                    if (dialog != null)
                        dialog.Hide();
                }
            };



            dialog.XamlRoot = XamlRoot; // Associate with the correct XamlRoot
            dialog.Content = inputTextBox;
            dialog.Title = descr;
            dialog.IsSecondaryButtonEnabled = true;
            dialog.PrimaryButtonText = "Подтвердить";
            dialog.SecondaryButtonText = "Отмена";

           

            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                result = inputTextBox.Text;

            return result;
        }







         public async Task<string> DialogMessageShow(string Message)
 {
     string result = "";

     ContentDialog dialog = new CustomDialog();

     dialog.Transitions = new TransitionCollection
     {
         new PopupThemeTransition()
     };


     this.DispatcherQueue.TryEnqueue(async () =>
     {
         if (dialog != null)
         {
             dialog.XamlRoot = this.XamlRoot; 

             TextBlock textBlock = new TextBlock() { TextWrapping = TextWrapping.Wrap, Text = Message };

             Grid grid = new Grid() { Padding = new Thickness(20) };
             grid.Children.Add(textBlock);
             

             dialog.Margin = new Thickness(20);
             
             dialog.Content = grid;

             dialog.PrimaryButtonText = "Ок";

             dialog.ShowAsync();
         }
     });
     return result;
 }






        private async void BackButton(object sender, RoutedEventArgs e)
        {
            // _ = await InputTextDialogAsync("hello!", this.XamlRoot);
            activeAccount = GetActiveAccount();
            if (activeAccount == null)
            {
                var actacc = AccountsDB.GetAllAccounts();
                actacc[0].Active = true;
                actacc[0].Update();
            }
            this.Frame.Navigate(typeof(MainView));
        }

        private void LoginTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                StartLogin();
            }
        }

        public void SendArgs(ArgSender argSender)
        {
            _isLoggingIn = false;
            if (LoginBtn != null) LoginBtn.IsEnabled = true;
            errorTextBlock.Text = argSender.ErrorText;
            errorTextBlock.Visibility = Visibility.Visible;
        }
    }
}
 