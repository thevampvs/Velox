using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MusicX.Core.Models;
using VK_UI3.Helpers.Animations;
using VK_UI3.Views.Controls;
using static VK_UI3.Views.Controls.BlockButtonView;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Controls.Blocks
{
    public sealed partial class ArtistBannerBlockControl : UserControl
    {
        public ArtistBannerBlockControl()
        {


            InitializeComponent();


            animationsChangeImage = new AnimationsChangeImage(ArtistBannerImage, this.DispatcherQueue, 400);

            this.DataContextChanged += (_, _) => BindBlock(DataContext as Block);
            this.Loading += ArtistBannerBlockControl_Loading;
            this.Loaded += (_, _) => BindBlock(DataContext as Block);
            this.Unloaded += ArtistBannerBlockControl_Unloaded;
        }

        private Block? _boundBlock;

        private void ArtistBannerBlockControl_Unloaded(object sender, RoutedEventArgs e)
        {
        }

        private void ArtistBannerBlockControl_Loading(FrameworkElement sender, object args)
        {
            BindBlock(DataContext as Block);
        }

        private void BindBlock(Block? block)
        {
            if (block == null || ReferenceEquals(_boundBlock, block))
                return;

            if (block.Artists == null || block.Artists.Count == 0)
                return;

            _boundBlock = block;
            ActionsGrid.Children.Clear();
            ActionsGrid.ColumnDefinitions.Clear();

            var artist = block.Artists[0];
            if (artist.Photo != null && artist.Photo.Count > 0)
            {
                var photoUrl = artist.Photo[System.Math.Min(2, artist.Photo.Count - 1)]?.Url;
                if (!string.IsNullOrEmpty(photoUrl))
                {
                    animationsChangeImage.ChangeImageWithAnimation(photoUrl);
                }
            }

            ArtistText.Text = artist.Name ?? string.Empty;

            if (block.Actions == null)
                return;

            for (var i = 0; i < block.Actions.Count; i++)
            {
                var action = block.Actions[i];

                var button = new BlockButtonView()
                {
                    Margin = new Thickness(0, 10, 15, 10),
                    DataContext = new BlockBTN(action, artist, block),
                    Height = 45,
                    blockBTN = new BlockBTN(action, artist, block)
                };


                if (button.DataContext is BlockBTN)
                {
                    button.Command = button.InvokeCommand;
                }

                ActionsGrid.ColumnDefinitions.Add(new());
                button.MinWidth = 170;
                button.SetValue(Grid.ColumnProperty, i);
                ActionsGrid.Children.Add(button);

                button.Refresh();

            }
        }


        AnimationsChangeImage animationsChangeImage = null;


        public static T? FindParent<T>(DependencyObject? startNode) where T : DependencyObject
        {
            DependencyObject? parent = VisualTreeHelper.GetParent(startNode);

            while (parent != null)
            {
                if (parent is T typedParent)
                {
                    return typedParent;
                }

                parent = VisualTreeHelper.GetParent(parent);
            }

            return null;
        }
    }
}
