using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MusicX.Core.Models;
using System;
using System.Collections.ObjectModel;
using static System.Net.Mime.MediaTypeNames;
using VK_UI3.VKs;
using System.Threading;
using VK_UI3.VKs.IVK;


namespace VK_UI3.Controls.Blocks
{
    public sealed partial class ListPlaylists : UserControl, IBlockAdder
    {

        ObservableCollection<Playlist> playlists = new();
        public ListPlaylists()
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

            if (localBlock != null && localBlock.Layout?.Name != "list" && myControl != null)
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
                if (a.Playlists == null) return;
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    foreach (var item in a.Playlists)
                    {
                        playlists.Add(item);
                    }
                    if (myControl != null && myControl.CheckIfAllContentIsVisible())
                        load();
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

                playlists.Clear();
                localBlock = block;

                switch (localBlock.Layout?.Name)
                {
                    case "list":
                        myControl.disableLoadMode = true;
                        break;
                    default:
                        myControl.disableLoadMode = false;
                        myControl.loadMore = load;
                        myControl.ItemsPanelTemplate = (ItemsPanelTemplate)Microsoft.UI.Xaml.Application.Current.Resources["GlobalItemsPanelTemplate"];
                        break;
                }

                if (block.Meta != null && (block.Meta.anchor == "vibes" || block.Meta.anchor == "genres"))
                {
                    myControl.ItemTemplate = this.Resources["compact"] as DataTemplate;
                }
                else
                {
                    myControl.ItemTemplate = this.Resources["default"] as DataTemplate;
                }

                if (block.Playlists != null)
                {
                    foreach (var item in block.Playlists)
                    {
                        playlists.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"ListPlaylists BindBlock error: {ex.Message}");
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
                if (block.Playlists == null) return;
                foreach (var item in block.Playlists)
                {
                    playlists.Add(item);
                }
            });
        }
    }
}
