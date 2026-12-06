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
            await VkTokenLoginDialog.ShowAsync(this.XamlRoot, token => vk.AuthWithTokenAsync(token));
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