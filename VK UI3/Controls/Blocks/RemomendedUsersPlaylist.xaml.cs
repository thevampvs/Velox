using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MusicX.Core.Models;
using System;
using System.Collections.ObjectModel;
using System.Threading;
using VK_UI3.VKs;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Controls.Blocks
{
    public sealed partial class RemomendedUsersPlaylist : UserControl, IBlockAdder
    {
        public RemomendedUsersPlaylist()
        {
            this.InitializeComponent();

            this.DataContextChanged += (_, _) => BindBlock(DataContext as Block);
            this.Loading += RecommsPlaylistBlock_Loading;
            this.Loaded += RecommsPlaylistBlock_Loaded;
            this.Unloaded += RecommsPlaylistBlock_Unloaded;
            myControl.loadMore = load;
        }

        private void RecommsPlaylistBlock_Loaded(object sender, RoutedEventArgs e)
        {
            BindBlock(DataContext as Block);
            if (localBlock != null && localBlock.Layout?.Name != "list" && myControl != null)
            {
                myControl.loadMore = load;
            }
        }

        private void RecommsPlaylistBlock_Unloaded(object sender, RoutedEventArgs e)
        {
            if (myControl != null)
                myControl.loadMore = null;
        }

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

                if (block.RecommendedPlaylists != null)
                {
                    foreach (var item in block.RecommendedPlaylists)
                    {
                        playlists.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"RemomendedUsersPlaylist BindBlock error: {ex.Message}");
            }
        }

        private void RecommsPlaylistBlock_Loading(FrameworkElement sender, object args)
        {
            BindBlock(DataContext as Block);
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
        Block localBlock;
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
                    if (a.RecommendedPlaylists == null) return;
                    foreach (var item in a.RecommendedPlaylists)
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

        public void AddBlock(Block block)
        {
            if (block == null) return;
            if (localBlock != null)
                localBlock.NextFrom = block.NextFrom;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                if (block.RecommendedPlaylists == null) return;
                foreach (var item in block.RecommendedPlaylists)
                {
                    playlists.Add(item);
                }
            });
        }

        ObservableCollection<RecommendedPlaylist> playlists = new();


    }
}
