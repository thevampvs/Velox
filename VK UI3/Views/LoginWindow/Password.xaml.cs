using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.VKs;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Views.LoginWindow
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public partial class Password : Page, NavigateArgsSender
    {
        internal VKAuth vk;

        public int CodeLength { get; set; }
        public string? Info { get; set; }

        public string FirstName { get; set; } = "Незнакомец";
        public string Photo200 { get; set; } = "null";
        public string Phone { get; set; } = "***********";



        Helpers.Animations.AnimationsChangeImage AnimationsChangeImage { get; set; }



        public TaskCompletionSource<string?> Submitted { get; private set; } = new();

        private bool _isSubmitting = false;

        public Password()
        {
            this.InitializeComponent();
            this.Loaded += Password_Loaded;
        }

        private void Password_Loaded(object sender, RoutedEventArgs e)
        {
            _isSubmitting = false;
            passText.Focus(FocusState.Pointer);
        }

        private async void BackButton(object sender, RoutedEventArgs e)
        {
            // _ = await InputTextDialogAsync("hello!", this.XamlRoot);
            AccountsDB.activeAccount = new AccountsDB.Accounts();
            this.Frame.Navigate(typeof(Login));
        }


        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            // Параметр передается как объект, поэтому его нужно привести к нужному типу
            var viewModel = e.Parameter as Password;

            if (viewModel != null)
            {


                CodeLength = (int)viewModel.CodeLength;
                Info = viewModel.Info;

                this.FirstName = viewModel.FirstName;
                this.Photo200 = viewModel.Photo200;
                this.Phone = viewModel.Phone;




                Submitted = viewModel.Submitted;

                this.vk = viewModel.vk;

                if (FirstName == "Незнакомец") NameT.Visibility = Visibility.Collapsed;
                if (Photo200 == "null") imagesName.Visibility = Visibility.Collapsed;
                else
                {
                    AnimationsChangeImage = new Helpers.Animations.AnimationsChangeImage(imagesName, this.DispatcherQueue);
                    AnimationsChangeImage.ChangeImageWithAnimation(Photo200);
                }
                if (Phone == "***********") phoneText.Visibility = Visibility.Collapsed;
            }

        }

        private void SubmitButton_Click(object sender, RoutedEventArgs e)
        {
            sumbit();
        }

        private async void TokenLoginFromPasswordButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new ModalsPages.CustomDialog
            {
                Title = "Вход по токену ВКонтакте",
                PrimaryButtonText = "Войти",
                CloseButtonText = "Отмена",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            var sp = new StackPanel { Spacing = 12, Width = 380 };

            var tipText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Opacity = 0.8,
                Text = "Вы можете войти напрямую по токену VK без ввода пароля и ожидания тайм-аутов. Нажмите кнопку ниже, чтобы открыть страницу авторизации в браузере, скопируйте ссылку из адресной строки и вставьте сюда:"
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
        await vk.AuthWithTokenAsync(captured);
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
                await vk.AuthWithTokenAsync(tokenBox.Text);
            }
        }

        private void ShowAnotherVerificationMethodsButton_Click(object sender, RoutedEventArgs e)
        {
            if (vk != null)
            {
                _ = vk.ShowAnotherVerificationMethodsAsync();
            }
        }

        private void passText_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {

                sumbit();
            }
        }

        private async void sumbit()
        {
            if (_isSubmitting) return;
            if (string.IsNullOrEmpty(passText.Password)) return;
            _isSubmitting = true;
            errorTextBlock.Visibility = Visibility.Collapsed;
            await vk.AuthAsync(passText.Password);
        }

        public void SendArgs(ArgSender argSender)
        {
            _isSubmitting = false;
            errorTextBlock.Text = argSender.ErrorText;
            errorTextBlock.Visibility = Visibility.Visible;
        }
    }
}