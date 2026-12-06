using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using MusicX.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using VK_UI3.VKs;

namespace VK_UI3.Views
{
    public sealed partial class MixPage : Page
    {
        public ObservableCollection<Block> Blocks { get; } = new ObservableCollection<Block>();

        public MixPage()
        {
            this.InitializeComponent();
            this.Loaded += MixPage_Loaded;
        }

        private async void MixPage_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            if (Blocks.Count > 0) return;
            await LoadExploreBlocksAsync();
        }

        private async Task LoadExploreBlocksAsync()
        {
            try
            {
                var section = MainView.CachedExploreSection;
                if (section == null || section.Blocks == null || section.Blocks.Count == 0)
                {
                    var catalog = await VK.vkService.GetAudioCatalogAsync("https://vk.ru/audio?section=explore");
                    if (catalog?.Catalog?.Sections != null && catalog.Catalog.Sections.Count > 0)
                    {
                        section = catalog.Catalog.Sections[0];
                        MainView.CachedExploreSection = section;
                    }
                }

                if (section?.Blocks != null)
                {
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        var mixBlock = section.Blocks.FirstOrDefault(b => b.DataType != null && b.DataType.Contains("mix"));
                        if (mixBlock != null)
                        {
                            MixControlBlock.DataContext = mixBlock;
                        }

                        var otherBlocks = section.Blocks
                            .Where(b => b.DataType == null || !b.DataType.Contains("mix"))
                            .ToList();

                        Blocks.Clear();
                        foreach (var b in otherBlocks)
                        {
                            Blocks.Add(b);
                        }
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MixPage] LoadExploreBlocks error: {ex.Message}");
            }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            if (e.Parameter is Block block)
            {
                MixControlBlock.DataContext = block;
            }
            else if (MixControlBlock.DataContext == null)
            {
                MixControlBlock.DataContext = new Block
                {
                    DataType = "audio_stream_mixes",
                    Audio_Stream_Mixes_Ids = new List<string> { "common", "my_music" }
                };
            }
        }
    }
}
