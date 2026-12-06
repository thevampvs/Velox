using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using MusicX.Core.Models;
using MusicX.Core.Models.General;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using TagLib.Riff;
using VK_UI3.Controls;
using VK_UI3.Controls.Blocks;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using Windows.Foundation;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Views
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class SectionView : Page
    {
        public Section section;


        string nextLoad = null;

        public SectionType sectionType;

        public SectionView()
        {
            this.InitializeComponent();

            this.Loaded += SectionView_Loaded;
            this.Unloaded += SectionView_Unloaded;
        }

        private void SectionView_Unloaded(object sender, RoutedEventArgs e)
        {

            this.Loaded -= SectionView_Loaded;
            this.Unloaded -= SectionView_Unloaded;
            this.scrollVIew.ViewChanged -= scrollVIew_ViewChanged;
        }

        public void ScrollToElement(Block element, double point)
        {
            var ins = blocks.IndexOf(element);


            if (ins >= 0 && ins < ListBlocks.Items.Count)
            {
                var container = ListBlocks.ContainerFromIndex(ins) as ListViewItem;
                if (container != null)
                {
                    var transform = container.TransformToVisual(ListBlocks);
                    var position = transform.TransformPoint(new Point(0, 0));
                    double itemHeight = position.Y;


                    scrollVIew.ScrollTo(0, scrollViewer.VerticalOffset + itemHeight + point - 5, new ScrollingScrollOptions(ScrollingAnimationMode.Enabled) {SnapPointsMode = ScrollingSnapPointsMode.Default});
                }
            }
        }


        private long _loadedTickMs = 0;
        private int _maxAnimatedBlockIndex = -1;

        private void SectionView_Loaded(object sender, RoutedEventArgs e)
        {
            _loadedTickMs = Environment.TickCount64;
            _maxAnimatedBlockIndex = -1;
            scrollViewer =SmallHelpers.FindScrollViewer(scrollVIew);
            _ = Task.Run(async () =>
            {
                if (this.section != null && this.section.Blocks != null && this.section.Blocks.Count != 0)
                {
                    this.nextLoad = this.section.NextFrom;
                    loadBlocks(this.section.Blocks);
                }
                else
                {

                    LoadAsync();
                }
            });
        }

        private void ListBlocks_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            var container = args.ItemContainer;
            if (container == null)
                return;

            if (args.InRecycleQueue)
                return;

            bool animationsDisabled = SettingsTable.GetSetting("disableNavigationAnimations")?.settingValue == "1";
            if (animationsDisabled || args.ItemIndex <= _maxAnimatedBlockIndex)
            {
                container.Opacity = 1;
                if (container.RenderTransform is CompositeTransform ct)
                {
                    ct.TranslateY = 0;
                    ct.ScaleX = 1;
                    ct.ScaleY = 1;
                }
                return;
            }

            _maxAnimatedBlockIndex = args.ItemIndex;

            if (container.RenderTransform is not CompositeTransform transform)
            {
                transform = new CompositeTransform();
                container.RenderTransformOrigin = new Point(0.5, 0.5);
                container.RenderTransform = transform;
            }

            bool isInitialCascade = (Environment.TickCount64 - _loadedTickMs) < 900 && args.ItemIndex < 10;
            double startY = isInitialCascade ? 30 : 22;
            double startScale = isInitialCascade ? 0.96 : 1.0;
            int delayMs = isInitialCascade ? args.ItemIndex * 35 : 0;
            int durationMs = isInitialCascade ? 360 : 240;

            container.Opacity = 0;
            transform.TranslateY = startY;
            transform.ScaleX = startScale;
            transform.ScaleY = startScale;

            var sb = new Storyboard();
            var duration = TimeSpan.FromMilliseconds(durationMs);
            var beginTime = TimeSpan.FromMilliseconds(delayMs);
            EasingFunctionBase ease = isInitialCascade
                ? new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut }
                : new CubicEase { EasingMode = EasingMode.EaseOut };

            var moveY = new DoubleAnimation { From = startY, To = 0, BeginTime = beginTime, Duration = duration, EasingFunction = ease };
            Storyboard.SetTarget(moveY, transform);
            Storyboard.SetTargetProperty(moveY, "TranslateY");
            sb.Children.Add(moveY);

            var opacity = new DoubleAnimation { From = 0, To = 1, BeginTime = beginTime, Duration = TimeSpan.FromMilliseconds(isInitialCascade ? 260 : 200), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Storyboard.SetTarget(opacity, container);
            Storyboard.SetTargetProperty(opacity, "Opacity");
            sb.Children.Add(opacity);

            if (isInitialCascade)
            {
                var scaleX = new DoubleAnimation { From = startScale, To = 1.0, BeginTime = beginTime, Duration = duration, EasingFunction = ease };
                Storyboard.SetTarget(scaleX, transform);
                Storyboard.SetTargetProperty(scaleX, "ScaleX");
                sb.Children.Add(scaleX);

                var scaleY = new DoubleAnimation { From = startScale, To = 1.0, BeginTime = beginTime, Duration = duration, EasingFunction = ease };
                Storyboard.SetTarget(scaleY, transform);
                Storyboard.SetTargetProperty(scaleY, "ScaleY");
                sb.Children.Add(scaleY);
            }

            sb.Begin();
        }



        ScrollViewer scrollViewer = null;

        bool loadedAll = false;

        private bool CheckIfAllContentIsVisible(ScrollViewer scrollViewer)
        {
            if (scrollVIew.ViewportHeight >= scrollVIew.ExtentHeight)
            {
                return true;
            }
            return false;
        }


        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                //   this.ImgUri = uri;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            });
        }
        public static SectionView openedSectionView;

        public enum SectionType
        {
            None,
            Artist,
            Search,
            MyListAudio,
            PlayList,
            UserPlayListList,
            UserSection,
            MessConv,
            ConversDialogs,
            LoadFriends,
            CustomIVKGetAudio,
            WhatListening,
            Mix,
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);

            openedSectionView = this;

            var section = e.Parameter as Section;
            if (section == null) return;
            this.section = section;

        }




        ResponseData artist = null;
        private async Task LoadArtistSection(string artistId)
        {
            try
            {
                if (artist == null)
                    artist = await VK.vkService.GetAudioArtistAsync(artistId);
                loadSection(artist.Catalog.DefaultSection);
            }
            catch (Exception ex)
            {

            }
        }
        ResponseData res = null;
        private async Task LoadSearchSection(string query)
        {

            try
            {
                if (query == null && nowOpenSearchSug) return;

                if (res == null)
                    res = await VK.vkService.GetAudioSearchAsync(query);

                if (query == null)
                {

                    try
                    {
                        res.Catalog.Sections[0].Blocks[1].Suggestions = res.Suggestions;
                        loadBlocks(res.Catalog.Sections[0].Blocks);
                        nowOpenSearchSug = true;
                    }
                    catch (Exception ex)
                    {
                        loadBlocks(res.Catalog.Sections[0].Blocks);
                    }

                    return;
                }

                nowOpenSearchSug = false;
                loadSection(res.Catalog.DefaultSection);

            }
            catch (Exception ex)
            {


            }
        }


        public async Task LoadAsync()
        {
            try
            {

               


                await (sectionType switch
                {
                    SectionType.None => loadSection(section.Id),
                    SectionType.Artist => LoadArtistSection(section.Id),
                    SectionType.Search => LoadSearchSection(section.Id),
                    //_ => throw new ArgumentOutOfRangeException()
                });
            }
            finally
            {

            }
        }

        bool blockLoad = false;



        private void HideLoad()
        {
            LoadingIndicator.Visibility = Visibility.Collapsed;
        }

        bool hidedLoad = false;
        private async Task loadSection(string sectionID, bool showTitle = false)
        {
            try
            {
                
                // string key = string.IsNullOrEmpty(block.Layout?.Name) ? block.DataType : $"{block.DataType}_{block.Layout.Name}";
                if (nextLoad == null || loadedAll)
                {
                    if (hidedLoad) return;
                    hidedLoad = true;
                    HideLoad();
                    return;
                }
                if (blockLoad) return;

                blockLoad = true;

                var sectin = await VK.vkService.GetSectionAsync(sectionID, nextLoad);
                nextLoad = sectin.Section.NextFrom;
                if (sectin.Section.NextFrom == null)
                {
                    loadedAll = true;
                }
                this.section = sectin.Section;
                if (section.Blocks.Count() == 0)
                {
                    blockLoad = false;
                    loadedAll = true;
                    return;
                }
              

                loadBlocks(sectin.Section.Blocks);
            }
            catch (Exception e)
            {
                blockLoad = false;
               
                throw e;
            }
        }



        private void loadBlocks(List<Block> block)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                var blockList = blocks.ToList();
                foreach (var item in block)
                {
                    int index = blockList.FindIndex(b => b.Id == item.Id);
                    if (index != -1)
                    {
                        var controller = ListBlocks.ContainerFromIndex(index) as ListViewItem;
                        if (controller?.ContentTemplateRoot is IBlockAdder blockAdder)
                        {
                            blockAdder.AddBlock(item);
                        }
                        else
                        {
                            blocks.Add(item);
                        }
                    }
                    else
                    {
                        blocks.Add(item);
                    }
                }
                if (CheckIfAllContentIsVisible(scrollViewer))
                {
                    LoadAsync();
                }
                if (nextLoad == null || loadedAll && !hidedLoad)
                {
                    hidedLoad = true;
                    HideLoad();
                }
                blockLoad = false;

            });
        }



        private void SectionAudio_onListUpdate(object sender, EventArgs e)
        {
            if ((sender as SectionAudio).itsAll)
                this.DispatcherQueue.TryEnqueue(async() =>
                {
                    HideLoad();
                });

        }

        private bool nowOpenSearchSug = false;


        public ObservableCollection<Block> blocks = new ObservableCollection<Block>();


        internal async void ReplaceBlocks(string replaceId)
        {
            nowOpenSearchSug = false;
            try
            {
                var replaces = await (VK.vkService.ReplaceBlockAsync(replaceId).ConfigureAwait(false));

                var toReplaceBlockIds = replaces.Replacements.ReplacementsModels.SelectMany(b => b.FromBlockIds)
                    .ToHashSet();

                // ����� �����, ������� ����� ��������
                var blocksToReplace = blocks.Where(block => toReplaceBlockIds.Contains(block.Id)).ToList();

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    // ������� �����
                    foreach (var block in blocksToReplace)
                    {
                        blocks.Remove(block);
                    }

                    // �������� ����� �����
                    foreach (var block in replaces.Replacements.ReplacementsModels.SelectMany(b => b.ToBlocks))
                    {
                        blocks.Add(block);
                    }
                });
            }
            catch (Exception ex)
            {
                // ��������� ����������
            }
        }

        


        private void scrollVIew_ViewChanged(ScrollView sender, object args)
        {
            var scrollViewer = sender as ScrollView;

            var isAtBottom = scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 50;
            if (isAtBottom)
            {
                if (nextLoad == null || loadedAll)
                {
                    if (hidedLoad) return;
                    hidedLoad = true;
                    HideLoad();
                }

                if (!loadedAll)
                {
                    _ = LoadAsync();
                }
            }
        }

       
    }



    public class BlockTemplateSelector : DataTemplateSelector
    {
        private BlockControl? _templateHost;

        protected override DataTemplate? SelectTemplateCore(object? item, DependencyObject container)
        {
            if (item is Block block)
            {
                _templateHost ??= new BlockControl();
                string key = string.IsNullOrEmpty(block.Layout?.Name) ? block.DataType : $"{block.DataType}_{block.Layout.Name}";

                if (_templateHost.Resources.TryGetValue(key, out object resource) ||
                    _templateHost.Resources.TryGetValue(block.DataType, out resource) ||
                    _templateHost.Resources.TryGetValue("default", out resource))
                {
                    return resource as DataTemplate;
                }
            }

            return null;
        }
    }
}
