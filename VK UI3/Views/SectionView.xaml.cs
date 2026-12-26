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

        public static long PendingUserOwnerId { get; set; }
        public long OwnerUserId { get; set; }

        private void SectionView_Loaded(object sender, RoutedEventArgs e)
        {
            _loadedTickMs = Environment.TickCount64;
            _maxAnimatedBlockIndex = -1;
            scrollViewer =SmallHelpers.FindScrollViewer(scrollVIew);

            if (OwnerUserId == 0 && PendingUserOwnerId != 0)
            {
                OwnerUserId = PendingUserOwnerId;
                PendingUserOwnerId = 0;
            }
            if (OwnerUserId != 0)
            {
                _ = LoadUserHeaderAsync(OwnerUserId);
            }

            _ = Task.Run(async () =>
            {
                if (this.section != null && this.section.Blocks != null && this.section.Blocks.Count != 0)
                {
                    this.nextLoad = this.section.NextFrom;
                    loadBlocks(this.section.Blocks);

                    if (string.IsNullOrEmpty(this.nextLoad))
                    {
                        loadedAll = true;
                        this.DispatcherQueue.TryEnqueue(() =>
                        {
                            if (LoadingIndicator != null)
                            {
                                LoadingIndicator.IsActive = false;
                                LoadingIndicator.Visibility = Visibility.Collapsed;
                            }
                        });
                    }
                    else
                    {
                        await LoadAsync();
                    }
                }
                else
                {
                    await LoadAsync();
                }
            });
        }

        private async Task LoadUserHeaderAsync(long ownerId)
        {
            try
            {
                var users = await VK.api.Users.GetAsync(
                    new[] { ownerId },
                    VkNet.Enums.Filters.ProfileFields.Photo200 | VkNet.Enums.Filters.ProfileFields.Status | VkNet.Enums.Filters.ProfileFields.Counters);
                var user = users?.FirstOrDefault();
                if (user == null) return;

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (UserHeaderBorder == null) return;
                    UserHeaderBorder.Visibility = Visibility.Visible;
                    UserNameText.Text = $"{user.FirstName} {user.LastName}".Trim();

                    if (!string.IsNullOrWhiteSpace(user.Status))
                    {
                        UserStatusText.Text = user.Status;
                        UserStatusText.Visibility = Visibility.Visible;
                    }

                    if (user.Counters?.Audios != null && user.Counters.Audios > 0)
                    {
                        UserTracksCountText.Text = $"Аудиозаписей: {user.Counters.Audios}";
                        UserTracksCountText.Visibility = Visibility.Visible;
                    }

                    var photoUrl = user.Photo200?.ToString();
                    if (!string.IsNullOrWhiteSpace(photoUrl))
                    {
                        try
                        {
                            UserAvatarImage.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(photoUrl));
                        }
                        catch { }
                    }
                });
            }
            catch { }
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
                    _ => loadSection(section?.Id)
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
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (LoadingIndicator != null)
                    {
                        LoadingIndicator.IsActive = false;
                        LoadingIndicator.Visibility = Visibility.Collapsed;
                    }
                });
                throw e;
            }
        }



        private static bool HasBlockContent(Block b)
        {
            if (b == null) return false;
            if (!string.IsNullOrEmpty(b.NextFrom)) return true;

            return (b.Audios != null && b.Audios.Count > 0) ||
                   (b.Playlists != null && b.Playlists.Count > 0) ||
                   (b.RecommendedPlaylists != null && b.RecommendedPlaylists.Count > 0) ||
                   (b.Artists != null && b.Artists.Count > 0) ||
                   (b.Links != null && b.Links.Count > 0) ||
                   (b.Videos != null && b.Videos.Count > 0) ||
                   (b.ArtistVideos != null && b.ArtistVideos.Count > 0) ||
                   (b.Curators != null && b.Curators.Count > 0) ||
                   (b.Groups != null && b.Groups.Count > 0) ||
                   (b.GroupsItemsIds != null && b.GroupsItemsIds.Count > 0) ||
                   (b.PodcastEpisodes != null && b.PodcastEpisodes.Count > 0) ||
                   (b.PodcastSliderItems != null && b.PodcastSliderItems.Count > 0) ||
                   (b.Longreads != null && b.Longreads.Count > 0) ||
                   (b.Suggestions != null && b.Suggestions.Count > 0) ||
                   (b.MarketItems != null && b.MarketItems.Count > 0) ||
                   (b.Concerts != null && b.Concerts.Count > 0) ||
                   (b.MusicOwners != null && b.MusicOwners.Count > 0) ||
                   (b.FollowingsUpdateInfos != null && b.FollowingsUpdateInfos.Count > 0) ||
                   (b.Stations != null && b.Stations.Count > 0) ||
                   (b.Banners != null && b.Banners.Count > 0) ||
                   (b.Texts != null && b.Texts.Count > 0) ||
                   (b.Placeholders != null && b.Placeholders.Count > 0) ||
                   (b.Buttons != null && b.Buttons.Count > 0) ||
                   (b.Actions != null && b.Actions.Count > 0);
        }

        private static bool IsHeaderOrSeparatorBlock(Block b)
        {
            if (b == null || b.DataType != "none") return false;
            string layout = b.Layout?.Name ?? "";
            return layout == "header" ||
                   layout == "header_compact" ||
                   layout == "header_extended" ||
                   layout == "separator" ||
                   layout == "list_header";
        }

        private static List<Block> FilterEmptyCategoryBlocks(List<Block> incoming)
        {
            if (incoming == null || incoming.Count == 0)
                return new List<Block>();

            // 1. Убираем контентные блоки без единого элемента
            var nonEmpty = incoming
                .Where(b => b != null && (IsHeaderOrSeparatorBlock(b) || HasBlockContent(b)))
                .ToList();

            // 2. Убираем заголовки/разделители категорий, за которыми нет контента
            var result = new List<Block>(nonEmpty.Count);
            for (int i = 0; i < nonEmpty.Count; i++)
            {
                var cur = nonEmpty[i];
                if (IsHeaderOrSeparatorBlock(cur))
                {
                    bool hasFollowingContent = false;
                    for (int j = i + 1; j < nonEmpty.Count; j++)
                    {
                        if (IsHeaderOrSeparatorBlock(nonEmpty[j]))
                            break;
                        if (HasBlockContent(nonEmpty[j]))
                        {
                            hasFollowingContent = true;
                            break;
                        }
                    }
                    if (!hasFollowingContent)
                        continue;
                }
                result.Add(cur);
            }

            return result;
        }

        private void loadBlocks(List<Block> block)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                var filtered = FilterEmptyCategoryBlocks(block);
                var blockList = blocks.ToList();
                foreach (var item in filtered)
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
