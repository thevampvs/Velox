using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using MusicX.Core.Exceptions.Boom;
using MusicX.Core.Models;
using System;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Views.LoginWindow;
using VK_UI3.Views.Share;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using VkNet.Model;
using VkNet.Model.Attachments;
using VkNet.Model.RequestParams;
using VkNet.Utils;
using static VK_UI3.Views.SectionView;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace VK_UI3.Views
{

    public class WaitParameters
    {
        public SectionType sectionType;
        public string SectionID;
        public Section section;
        public IVKGetAudio iVKGetAudio;
        public OpenedPlayList openedPlayList;
        public AudioPlaylist Playlist;
        public Object moreParams;
        public MainView mainView;
        public string searchText;
    }

    public sealed partial class WaitView : Microsoft.UI.Xaml.Controls.Page, IDisposable
    {
        public WaitView()
        {
            this.InitializeComponent();
            this.Loaded += WaitView_Loaded;
            this.Unloaded += WaitView_Unloaded;
        }

        private void WaitView_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {

            LoadAsync();
            MainWindow.onRefreshClicked += MainWindow_onRefreshClicked;
        }

        WaitParameters waitParameters;

        private NavigationTransitionInfo GetNavigationTransitionInfo()
        {
            var setting = SettingsTable.GetSetting("disableNavigationAnimations");
            bool animationsDisabled = setting != null && setting.settingValue == "1";
            return animationsDisabled ? null : new DrillInNavigationTransitionInfo();
        }

        private void WaitView_Unloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            MainWindow.onRefreshClicked -= MainWindow_onRefreshClicked;
            this.handlerContainer.Handler = null;
            this.Loaded -= WaitView_Loaded;
            this.Unloaded -= WaitView_Unloaded;
        }


        private void MainWindow_onRefreshClicked(object sender, EventArgs e)
        {
            if (MainView.mainView == null ||
            MainView.mainView.ContentFramePublic?.frameCurrent?.Frame?.Content != this)
            {
                return;
            }

            VK_UI3.Helpers.Animations.AnimatedSearch.ClearCache();
            if (waitParameters != null)
                waitParameters.section = null;
            frameSection.Navigate(typeof(waitPage), null, new SuppressNavigationTransitionInfo());
            LoadAsync();
        }




        protected override void OnNavigatedTo(NavigationEventArgs e)
        {

            frameSection.Navigated += FrameSection_Navigated;
            frameSection.Navigate(typeof(waitPage), null, new SuppressNavigationTransitionInfo());

            var waitView = e.Parameter as WaitParameters;
            if (waitView == null)
                return;
            waitParameters = waitView;


        }

        private void FrameSection_Navigated(object sender, NavigationEventArgs e)
        {
            frameSection.BackStack.Clear();

            if (e.SourcePageType == typeof(waitPage))
                return;

            var setting = SettingsTable.GetSetting("disableNavigationAnimations");
            bool animationsDisabled = setting != null && setting.settingValue == "1";
            if (animationsDisabled)
            {
                frameSection.Opacity = 1;
                FrameTransform.TranslateY = 0;
                FrameTransform.ScaleX = 1;
                FrameTransform.ScaleY = 1;
                return;
            }

            var sb = new Storyboard();
            var moveDuration = TimeSpan.FromMilliseconds(360);
            var backEase = new BackEase { Amplitude = 0.22, EasingMode = EasingMode.EaseOut };
            var fadeEase = new CubicEase { EasingMode = EasingMode.EaseOut };

            var moveY = new DoubleAnimation { From = 34, To = 0, Duration = moveDuration, EasingFunction = backEase };
            Storyboard.SetTarget(moveY, FrameTransform);
            Storyboard.SetTargetProperty(moveY, "TranslateY");

            var scaleX = new DoubleAnimation { From = 0.95, To = 1.0, Duration = moveDuration, EasingFunction = backEase };
            Storyboard.SetTarget(scaleX, FrameTransform);
            Storyboard.SetTargetProperty(scaleX, "ScaleX");

            var scaleY = new DoubleAnimation { From = 0.95, To = 1.0, Duration = moveDuration, EasingFunction = backEase };
            Storyboard.SetTarget(scaleY, FrameTransform);
            Storyboard.SetTargetProperty(scaleY, "ScaleY");

            var fade = new DoubleAnimation { From = 0.0, To = 1.0, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = fadeEase };
            Storyboard.SetTarget(fade, frameSection);
            Storyboard.SetTargetProperty(fade, "Opacity");

            sb.Children.Add(moveY);
            sb.Children.Add(scaleX);
            sb.Children.Add(scaleY);
            sb.Children.Add(fade);
            sb.Begin();
        }

        private void FrameSection_Navigating(object sender, NavigatingCancelEventArgs e)
        {

        }

        private static Section? ResolveCatalogDefaultSection(MusicX.Core.Models.General.ResponseData? res)
        {
            if (res?.Catalog?.Sections == null || res.Catalog.Sections.Count == 0)
                return null;

            return System.Linq.Enumerable.FirstOrDefault(
                       res.Catalog.Sections,
                       s => s.Id == res.Catalog.DefaultSection)
                   ?? res.Catalog.Sections[0];
        }

        private async Task LoadArtistSection(string artistId)
        {
            try
            {
                var artist = await VK.vkService.GetAudioArtistAsync(artistId);
                var preloaded = ResolveCatalogDefaultSection(artist);
                if (preloaded?.Blocks != null && preloaded.Blocks.Count > 0)
                {
                    this.waitParameters.section = preloaded;
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        frameSection.Navigate(typeof(SectionView), waitParameters.section, new SuppressNavigationTransitionInfo());
                    });
                    return;
                }
                await loadSection(artist.Catalog.DefaultSection);
            }
            catch (Exception ex)
            {
                throw ex;
            }
        }


        private async Task LoadUserCestion(string ownerID)
        {
            try
            {
                if (long.TryParse(ownerID, out long parsedId))
                {
                    SectionView.PendingUserOwnerId = parsedId;
                }
                var artist = await VK.vkService.GetAudioUser(ownerID);
                var preloaded = ResolveCatalogDefaultSection(artist);
                if (preloaded?.Blocks != null && preloaded.Blocks.Count > 0)
                {
                    this.waitParameters.section = preloaded;
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        frameSection.Navigate(typeof(SectionView), waitParameters.section, new SuppressNavigationTransitionInfo());
                    });
                    return;
                }
                await loadSection(artist.Catalog.DefaultSection);
            }
            catch (Exception ex)
            {

                throw ex;
            }
        }

        private async Task LoadSearchSection(string query)
        {
            try
            {
                query = query?.Trim();
                if (string.IsNullOrEmpty(query))
                    return;

                if (!VK_UI3.Helpers.Animations.AnimatedSearch.TryGetCachedSearch(query, out var res))
                {
                    res = await VK.vkService.GetAudioSearchAsync(query);
                    VK_UI3.Helpers.Animations.AnimatedSearch.StoreCachedSearch(query, res);
                }

                var preloaded = ResolveCatalogDefaultSection(res);
                if (preloaded?.Blocks != null && preloaded.Blocks.Count > 0)
                {
                    this.waitParameters.section = preloaded;
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        frameSection.Navigate(typeof(SectionView), waitParameters.section, new SuppressNavigationTransitionInfo());
                    });
                    return;
                }

                await loadSection(res.Catalog.DefaultSection);
            }
            catch (Exception ex)
            {

                throw ex;
            }
        }

        public class HandlerContainer
        {
            public EventHandler Handler { get; set; }

            public EventHandler HandlerException { get; set; }
           
        }
        HandlerContainer handlerContainer = new HandlerContainer();
        public async Task LoadAsync()
        {


            try
            {
                await (waitParameters.sectionType switch
                {
                    SectionType.None => loadSection(waitParameters.SectionID),
                    SectionType.Artist => LoadArtistSection(waitParameters.SectionID),
                    SectionType.UserSection => LoadUserCestion(waitParameters.SectionID),

                    SectionType.Search => string.IsNullOrEmpty(waitParameters.searchText) ?
                                             loadSection(waitParameters.SectionID) :
                                             LoadSearchSection(waitParameters.searchText),

                    SectionType.PlayList => LoadPlayList(handlerContainer),
                    SectionType.UserPlayListList => UserPlayListList(),
                    SectionType.MyListAudio => LoadMyAudioList(handlerContainer),
                    SectionType.ConversDialogs => LoadDialogs(),
                    SectionType.LoadFriends => LoadFriends(),
                    SectionType.CustomIVKGetAudio => LoadCustomiVKGetAudio(handlerContainer),
                    SectionType.WhatListening => Task.Run(() =>
                    {
                        this.DispatcherQueue.TryEnqueue(() =>
                        {
                            frameSection.Navigate(typeof(WhatListeningPage), null, GetNavigationTransitionInfo());
                        });
                    }),
                    SectionType.Mix => Task.Run(() =>
                    {
                        this.DispatcherQueue.TryEnqueue(() =>
                        {
                            frameSection.Navigate(typeof(MixPage), null, GetNavigationTransitionInfo());
                        });
                    }),

                    _ => throw new ArgumentOutOfRangeException()
                });
                ;

                if (waitParameters.sectionType == SectionType.Search)
                {
                    MainView.mainView.showSearch();
                }
                else
                {
                    MainView.mainView.hideSearch();

                }
            }
            catch (Exception ex)
            {
                frameSection.Navigate(typeof(ErrorPage), ex, new DrillInNavigationTransitionInfo());
            }
            finally
            {

            }
        }



        private async Task LoadDialogs()
        {

            _ = Task.Run(async () =>
            {
                var parameters = new GetConversationsParams();
                parameters.Count = 50;
                parameters.Offset = 0;
                parameters.Extended = true;
                parameters.Fields = new string[] {
                "photo_max_orig",
                "online",
                "can_write_private_message"
            };

                var a = (await VK.api.Messages.GetConversationsAsync(parameters));

                ConversationsListParams conversationsListParams;
                if (waitParameters.moreParams != null && waitParameters.moreParams is ConversationsListParams paramss)
                    conversationsListParams = paramss;
                else
                    conversationsListParams = new();
                conversationsListParams.result = a;
                if (a.Count < 50)
                    conversationsListParams.itsAll = true;

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    frameSection.Navigate(typeof(ConversationsList), conversationsListParams, new DrillInNavigationTransitionInfo());
                });
            });

        }

        private async Task LoadFriends()
        {

            await Task.Run(async () =>
            {
                var parameters = new VkParameters
            {
                { "count", 25 },
                { "fields", "can_see_audio,photo_50,online,online,photo_100,photo_200_orig,status,nickname,can_write_private_message"},
                { "offset", 0 },
                { "order", "name" }
            };

                var a = (await VK.api.CallAsync("friends.get", parameters)).ToVkCollectionOf<User>(
                    x =>
                    {
                        try
                        {
                            return parameters["fields"] != null
                                ? (User)x
                                : new User
                                {
                                    Id = (long)x
                                };
                        }
                        catch
                        {
                            return new User
                            {
                                Id = (long)(x["id"] ?? x["user_id"] ?? 0L),
                                FirstName = (string)x["first_name"] ?? "Пользователь",
                                LastName = (string)x["last_name"] ?? ""
                            };
                        }
                    }
                    );
                FriendsListParametrs userPlayListParameters;
                if (waitParameters.moreParams != null && waitParameters.moreParams is FriendsListParametrs paramss)
                    userPlayListParameters = paramss;
                else
                    userPlayListParameters = new();
                if (a.Count < 25)
                    userPlayListParameters.itsAll = true;
                userPlayListParameters.friends = a;
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    frameSection.Navigate(typeof(FriendsList), userPlayListParameters, new DrillInNavigationTransitionInfo());
                });
            });
        }

        private async Task UserPlayListList()
        {
            await Task.Run(async () =>
            {
                var id = long.Parse(waitParameters.SectionID);
                var list = await VK.api.Audio.GetPlaylistsAsync(id, 100);
                UserPlayListParameters userPlayListParameters = new UserPlayListParameters();
                userPlayListParameters.VKaudioPlaylists = list;
                userPlayListParameters.UserId = id;
                userPlayListParameters.offset = 100;
                userPlayListParameters.LoadedAll = (list.Count != 100);
                userPlayListParameters.openedPlayList = waitParameters.openedPlayList;

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    frameSection.Navigate(typeof(UserPlayList), userPlayListParameters, new DrillInNavigationTransitionInfo());
                });
            });
        }

        private async Task LoadPlayList(HandlerContainer handlerContainer)
        {
            await Task.Run(async () =>
            {
                if (waitParameters.iVKGetAudio == null)
                    waitParameters.iVKGetAudio = new PlayListVK(this.waitParameters.Playlist, this.DispatcherQueue);

                if (waitParameters.iVKGetAudio.listAudio.Count != 0)
                {
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        frameSection.Navigate(typeof(PlayListPage), waitParameters.iVKGetAudio, new DrillInNavigationTransitionInfo());
                    });
                }
                else
                {

                    handlerContainer.Handler = (sender, e) =>
                        {
                            //    iVKGetAudio.onListUpdate.RemoveHandler(handlerContainer.Handler);
                            this.DispatcherQueue.TryEnqueue(async () =>
                            {
                                handlerContainer.Handler = null; // Освободить ссылку на обработчик
                                frameSection.Navigate(typeof(PlayListPage), waitParameters.iVKGetAudio, new DrillInNavigationTransitionInfo());
                            });
                            waitParameters.iVKGetAudio.onListUpdate -= (handlerContainer.Handler);
                        };
                    waitParameters.iVKGetAudio.onListUpdate += (handlerContainer.Handler);
                    if (!waitParameters.iVKGetAudio.getLoadedTracks)
                        waitParameters.iVKGetAudio.GetTracks();
                }
            });
        }

        private async Task LoadMyAudioList(HandlerContainer handlerContainer)
        {
            waitParameters.iVKGetAudio = new UserAudio(AccountsDB.activeAccount.id, this.DispatcherQueue);

            handlerContainer.Handler = (sender, e) =>
            {

                this.DispatcherQueue.TryEnqueue(async () =>
                {

                    handlerContainer.Handler = null;
                    frameSection.Navigate(typeof(PlayListPage), waitParameters.iVKGetAudio, new DrillInNavigationTransitionInfo());
                });
                waitParameters.iVKGetAudio.onListUpdate -= (handlerContainer.Handler);
                waitParameters.iVKGetAudio.onErrorLoad += (handlerContainer.HandlerException);
            };

            handlerContainer.HandlerException = (sender, e) =>
            {

                this.DispatcherQueue.TryEnqueue(async () =>
                {
                    handlerContainer.Handler = null;
                    frameSection.Navigate(typeof(ErrorPage), (e as ErrorLoad).exception.Message, new DrillInNavigationTransitionInfo());


                });
                waitParameters.iVKGetAudio.onListUpdate -= (handlerContainer.Handler);
                waitParameters.iVKGetAudio.onErrorLoad += (handlerContainer.HandlerException);
            };


            waitParameters.iVKGetAudio.onListUpdate += (handlerContainer.Handler);
            waitParameters.iVKGetAudio.onErrorLoad += (handlerContainer.HandlerException);

        }

        private async Task LoadCustomiVKGetAudio(HandlerContainer handlerContainer)
        {
            if (waitParameters.iVKGetAudio.listAudio.Count == 0)
            {
                handlerContainer.Handler = async (sender, e) =>
                {
                    this.DispatcherQueue.TryEnqueue(async () =>
                    {

                        handlerContainer.Handler = null;
                        frameSection.Navigate(typeof(PlayListPage), waitParameters.iVKGetAudio, new DrillInNavigationTransitionInfo());
                    });
                    waitParameters.iVKGetAudio.onListUpdate -= handlerContainer.Handler;
                };

                waitParameters.iVKGetAudio.GetTracks();
                waitParameters.iVKGetAudio.onListUpdate += handlerContainer.Handler;
            }
            else
            {
                this.DispatcherQueue.TryEnqueue(async () =>
                {
                    frameSection.Navigate(typeof(PlayListPage), waitParameters.iVKGetAudio, new DrillInNavigationTransitionInfo());
                });
            }
        }


        private async Task loadSection(string sectionID, bool showTitle = false)
        {
            if (this.waitParameters.section?.Blocks != null &&
                this.waitParameters.section.Blocks.Count > 0 &&
                !TempPlayLists.TempPlayLists.updateNextRequest)
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    frameSection.Navigate(typeof(SectionView), waitParameters.section, new SuppressNavigationTransitionInfo());
                });
                return;
            }

            await Task.Run(async () =>
            {
                try
                {
                    var sectin = await VK.vkService.GetSectionAsync(sectionID);
                    this.waitParameters.section = sectin.Section;
                    this.DispatcherQueue.TryEnqueue(() =>
                    {
                        frameSection.Navigate(typeof(SectionView), waitParameters.section, new SuppressNavigationTransitionInfo());
                    });
                }
                catch (Exception ex)
                {
                    throw ex;
                }
            });
        }

        public void Dispose()
        {
            MainWindow.onRefreshClicked -= MainWindow_onRefreshClicked;
            this.handlerContainer.Handler = null;
        }
    }
}
