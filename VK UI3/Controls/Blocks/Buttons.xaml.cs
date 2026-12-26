using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MusicX.Core.Models;
using VK_UI3.Views.Controls;
using static VK_UI3.Views.Controls.BlockButtonView;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Controls.Blocks
{

    public sealed partial class Buttons : UserControl
    {
        Block block { get { return DataContext as Block; } }
        public Buttons()
        {

            this.InitializeComponent();

            this.DataContextChanged += Buttons_DataContextChanged;
        }



        private void Buttons_DataContextChanged(Microsoft.UI.Xaml.FrameworkElement sender, Microsoft.UI.Xaml.DataContextChangedEventArgs args)
        {
            if (DataContext is not Block bloc || bloc.Actions == null) return;

            gridV.Items.Clear();

            string? layoutName = bloc.Layout?.Name;
            string? layoutStyle = bloc.Layout?.Style;

            foreach (var action in bloc.Actions)
            {
                UIElement buttonElement = null;

                // 1. Определяем тип кнопки по layout и стилю
                if (layoutName == "crop_slider")
                {
                    // Плитки жанров и настроений
                    buttonElement = new MixCropButton()
                    {
                        Margin = new Thickness(0, 10, 15, 10),
                        DataContext = action,
                        Button = action
                    };
                }
                else if (layoutName == "large_slider" && layoutStyle == "artist_mix")
                {
                    // Карточки миксов по артистам
                    buttonElement = new ArtistMixButton()
                    {
                        Margin = new Thickness(0, 10, 15, 10),
                        DataContext = action,
                        Button = action
                    };
                }
                else if (layoutName == "horizontal_buttons")
                {
                    bool isPrimary = gridV.Items.Count == 0;
                    var viewModel = new BlockBTN(action, parentBlock: block);
                    var button = new BlockButtonView()
                    {
                        Margin = new Thickness(0, 8, 10, 8),
                        Padding = new Thickness(18, 0, 18, 0),
                        DataContext = viewModel,
                        blockBTN = viewModel,
                        Height = 38,
                        MinWidth = 0,
                        Width = double.NaN,
                        CornerRadius = new CornerRadius(19),
                        Background = isPrimary
                            ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(245, 255, 255, 255))
                            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(32, 255, 255, 255)),
                        Foreground = isPrimary
                            ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 18, 18, 22))
                            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 255, 255)),
                        BorderBrush = isPrimary
                            ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0, 255, 255, 255))
                            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(48, 255, 255, 255)),
                        BorderThickness = new Thickness(isPrimary ? 0 : 1)
                    };

                    if (viewModel != null)
                    {
                        button.Command = button.InvokeCommand;
                    }

                    button.Refresh();
                    buttonElement = button;
                }

                if (buttonElement != null)
                {
                    gridV.Items.Add(buttonElement);
                }
            }
        }
    }
}
