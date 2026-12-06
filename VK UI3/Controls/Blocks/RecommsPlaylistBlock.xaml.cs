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
    public sealed partial class RecommsPlaylistBlock : UserControl, IBlockAdder
    {
        ObservableCollection<Playlist> playlists = new();
        public RecommsPlaylistBlock()
        {
            this.InitializeComponent();

            this.DataContextChanged += (_, _) => BindBlock(DataContext as Block);
            this.Loading += RecommsPlaylistBlock_Loading;
            this.Unloaded += RecommsPlaylistBlock_Unloaded;
            this.Loaded += RecommsPlaylistBlock_Loaded;
        }

        private void RecommsPlaylistBlock_Loaded(object sender, RoutedEventArgs e)
        {
            BindBlock(DataContext as Block);
            if (localBlock != null && localBlock.Layout?.Name != "list" && myControl != null)
            {
                myControl.loadMore = load;
            }
        }
        Block localBlock;
        private void RecommsPlaylistBlock_Unloaded(object sender, RoutedEventArgs e)
        {
            if (myControl != null)
                myControl.loadMore = null;
        }
        private SemaphoreSlim semaphore = new SemaphoreSlim(1, 1);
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
                    if (a.Playlists == null) return;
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
                System.Diagnostics.Debug.WriteLine($"RecommsPlaylistBlock BindBlock error: {ex.Message}");
            }
        }

        private void RecommsPlaylistBlock_Loading(FrameworkElement sender, object args)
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

        public bool itsAll
        {
            get
            {
                if (localBlock == null) return true;
                if (localBlock.NextFrom == null) return true; else return false;
            }
        }

    }
}
