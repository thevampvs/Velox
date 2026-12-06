using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MusicX.Core.Models;
using System;
using System.Collections.ObjectModel;
using System.Threading;
using VK_UI3.VKs;

namespace VK_UI3.Controls.Blocks
{
    public sealed partial class ListLinks : UserControl, IBlockAdder
    {
        ObservableCollection<Link> links = new();

        public static readonly DependencyProperty SetColorThemeProperty =
            DependencyProperty.Register("SetColorTheme", typeof(bool), typeof(ListLinks), new PropertyMetadata(false));

        public bool SetColorTheme
        {
            get { return (bool)GetValue(SetColorThemeProperty); }
            set { SetValue(SetColorThemeProperty, value); }
        }

        public ListLinks()
        {
            this.InitializeComponent();

            this.DataContextChanged += (_, _) => BindBlock(DataContext as Block);
            this.Loading += ListPlaylists_Loading;
            this.Loaded += ListPlaylists_Loaded;
            this.Unloaded += ListPlaylists_Unloaded;
        }

        private void ListPlaylists_Loaded(object sender, RoutedEventArgs e)
        {
            BindBlock(DataContext as Block);

            if (localBlock?.Layout?.Name == "categories_list" && myControl?.scrollVi != null)
            {
                myControl.scrollVi.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                myControl.scrollVi.HorizontalScrollMode = ScrollMode.Disabled;
                myControl.scrollVi.IsScrollInertiaEnabled = false;
                myControl.scrollVi.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                myControl.scrollVi.VerticalScrollMode = ScrollMode.Disabled;
            }

            if (localBlock != null && localBlock.Layout?.Name != "list" && localBlock.Layout?.Name != "categories_list" && myControl != null)
            {
                myControl.loadMore = load;
            }

            if (myControl != null && myControl.CheckIfAllContentIsVisible())
                load();
        }

        private void ListPlaylists_Unloaded(object sender, RoutedEventArgs e)
        {
            if (myControl != null)
                myControl.loadMore = null;
        }

        private SemaphoreSlim semaphore = new SemaphoreSlim(1, 1);
        public bool itsAll
        {
            get
            {
                if (localBlock == null) return true;
                return localBlock.NextFrom == null;
            }
        }

        private async void load()
        {
            await semaphore.WaitAsync();
            try
            {
                if (localBlock?.NextFrom == null) return;
                var a = await VK.vkService.GetSectionAsync(localBlock.Id, localBlock.NextFrom);
                if (a?.Section == null) return;
                localBlock.NextFrom = a.Section.NextFrom;
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (a.Links != null)
                    {
                        foreach (var item in a.Links)
                        {
                            links.Add(item);
                        }

                        if (myControl != null && myControl.CheckIfAllContentIsVisible())
                            load();
                    }
                });
            }
            finally
            {
                semaphore.Release();
            }
        }

        Block localBlock;
        private void BindBlock(Block? block)
        {
            try
            {
                if (block == null || ReferenceEquals(localBlock, block))
                    return;

                links.Clear();
                localBlock = block;
                switch (localBlock.Layout?.Name)
                {
                    case "list":
                        myControl.disableLoadMode = true;
                        myControl.ItemTemplate = myControl.Resources["defaultTemplate"] as DataTemplate;
                        break;
                    case "categories_list":
                        myControl.disableLoadMode = false;
                        myControl.ItemTemplate = myControl.Resources["compactTemplate"] as DataTemplate;
                        break;
                    default:
                        myControl.loadMore = load;
                        myControl.ItemTemplate = myControl.Resources["defaultTemplate"] as DataTemplate;
                        myControl.ItemsPanelTemplate = (ItemsPanelTemplate)myControl.Resources["default"];
                        myControl.disableLoadMode = false;
                        break;
                }

                if (block.Links != null)
                {
                    foreach (var item in block.Links)
                    {
                        links.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ListLinks BindBlock error: {ex.Message}");
            }
        }

        private void ListPlaylists_Loading(FrameworkElement sender, object args)
        {
            BindBlock(DataContext as Block);
        }

        public void AddBlock(Block block)
        {
            if (block == null) return;
            if (localBlock != null)
                localBlock.NextFrom = block.NextFrom;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (block.Links == null) return;
                foreach (var item in block.Links)
                {
                    links.Add(item);
                }
            });
        }
    }
}
