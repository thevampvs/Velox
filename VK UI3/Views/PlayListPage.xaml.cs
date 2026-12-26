using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using VK_UI3.Controllers;
using VK_UI3.DB;
using VK_UI3.DownloadTrack;
using VK_UI3.Helpers;
using VK_UI3.Helpers.Animations;
using VK_UI3.Views.ModalsPages;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using VkNet.Model.Attachments;
using Windows.Foundation;
using Windows.Storage.Pickers;


namespace VK_UI3.Views
{
    public record PlaylistData(long PlaylistId, long OwnerId, string AccessKey);
    public sealed partial class PlayListPage : Microsoft.UI.Xaml.Controls.Page
    {
        public PlayListPage()
        {
            this.InitializeComponent();
            this.Loaded += PlayListPage_Loaded;
            this.Unloaded += PlayListPage_Unloaded;
            this.PreviewKeyDown += PlayListPage_PreviewKeyDown;
            MainText = new AnimationsChangeText(textBlock1, this.DispatcherQueue);
            descriptionText = new AnimationsChangeText(DescriptionText, this.DispatcherQueue);
        }



        private void desctruct() 
        {
            VK_UI3.Services.MediaPlayerService.onClickonTrack -= AudioPlayer_onClickonTrack;

            this.Loaded -= PlayListPage_Loaded;
            this.Unloaded -= PlayListPage_Unloaded;
            this.PreviewKeyDown -= PlayListPage_PreviewKeyDown;
            try { _loadAllCts?.Cancel(); } catch { }
            Upload.UploadTrack.addedTrack -= addedTrack;
            if (scrollViewer != null) scrollViewer.ViewChanged -= ScrollViewer_ViewChanged;
            if (vkGetAudio != null)
            {
                vkGetAudio.onPhotoUpdated.RemoveHandler(VkGetAudio_onPhotoUpdated);
                vkGetAudio.onListUpdate -= (VkGetAudio_onListUpdate);
                vkGetAudio.onNameUpdated.RemoveHandler(VkGetAudio_onNameUpdated);
                vkGetAudio.onCountUpDated.RemoveHandler(VkGetAudio_onCountUpDated);
                vkGetAudio.onInfoUpdated.RemoveHandler(VkGetAudio_onInfoUpdated);
            }
           
        }

        private void PlayListPage_Unloaded(object sender, RoutedEventArgs e)
        {
            desctruct();
        }

        public IVKGetAudio vkGetAudio = null;
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            VK.EnsureAuthorized();

            vkGetAudio = e.Parameter as IVKGetAudio;
            if (vkGetAudio == null)
            {
                var acc = AccountsDB.activeAccount ?? AccountsDB.GetActiveAccount();
                if (acc != null)
                {
                    vkGetAudio = new UserAudio(acc.id, this.DispatcherQueue);
                }
            }
            if (vkGetAudio == null)
            {
                base.OnNavigatedTo(e);
                return;
            }
            vkGetAudio.onPhotoUpdated.AddHandler(VkGetAudio_onPhotoUpdated);
            vkGetAudio.onListUpdate += (VkGetAudio_onListUpdate);
            vkGetAudio.onNameUpdated.AddHandler(VkGetAudio_onNameUpdated);
            vkGetAudio.onCountUpDated.AddHandler(VkGetAudio_onCountUpDated);
            vkGetAudio.onInfoUpdated.AddHandler(VkGetAudio_onInfoUpdated);

            animationsChangeText = new(textAdd, this.DispatcherQueue);
            animationsChangeicon = new(iconAdd);
            updateUI(true);

            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            desctruct();
            base.OnNavigatedFrom(e);

            
        }

        AudioPlaylist audioPlaylistOriginal;

        AnimationsChangeText MainText;
        AnimationsChangeText descriptionText;
        Helpers.Animations.AnimationsChangeText animationsChangeText;
        Helpers.Animations.AnimationsChangeIcon animationsChangeicon;

        private void updateUI(bool load = false)
        {
            this.DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    GridThumbs.AddImagesToGrid(vkGetAudio.getPhotosList());

                    switch (vkGetAudio)
                    {
                        case MessagesAudio:
                            FontIconTypeVk.Glyph = "\uE8F2";
                            break;

                        case MixAudio:
                            FontIconTypeVk.Glyph = "\uE8F2";
                            break;
                        case PlayListVK:
                            FontIconTypeVk.Glyph = "\uE93C";
                            break;
                        case SectionAudio:
                            FontIconTypeVk.Glyph = "\uE8F2";
                            break;
                        case SimpleAudio:
                            FontIconTypeVk.Glyph = "\uE8F2";
                            break;
                        case UserAudio:
                            FontIconTypeVk.Glyph = "\uE77B";
                            break;

                        default:
                            break;
                    }
                    if (vkGetAudio is (PlayListVK playListVk))
                    {
                        var playlist = playListVk.playlist;
                        if (audioPlaylistOriginal == null)
                            audioPlaylistOriginal = playlist;

                        bool canEdit = false;
                        try { canEdit = playlist?.Permissions?.Edit ?? false; } catch { }

                        if (stackPanel?.Items != null && EditPlaylist != null)
                        {
                            if (!canEdit)
                            {
                                if (stackPanel.Items.Contains(EditPlaylist))
                                    stackPanel.Items.Remove(EditPlaylist);
                            }
                            else
                            {
                                if (TrackListView != null)
                                {
                                    TrackListView.CanReorderItems = true;
                                    TrackListView.ReorderMode = ListViewReorderMode.Enabled;
                                    TrackListView.AllowDrop = true;
                                    TrackListView.CanDragItems = true;
                                }
                            }
                        }

                        if (playlist?.Follower != null)
                        {
                            _ = Task.Run(
                                async () =>
                                {
                                    try
                                    {
                                        playListVk.playlist = VK.api.Audio.GetPlaylistById(playlist.Follower.OwnerId, playlist.Follower.PlaylistId);
                                    }
                                    catch { }
                                });
                        }

                        bool canFollow = false;
                        try { canFollow = playlist?.Permissions?.Follow ?? false; } catch { }
                        long myAccountId = AccountsDB.activeAccount?.id ?? 0;
                        if (stackPanel?.Items != null && AddPlaylist != null)
                        {
                            if (!canFollow && (playlist?.OwnerId != myAccountId || (playlist?.Original == null)))
                            {
                                if (stackPanel.Items.Contains(AddPlaylist))
                                    stackPanel.Items.Remove(AddPlaylist);
                            }
                            else
                            {
                                bool isFollowing = false;
                                try { isFollowing = playlist?.IsFollowing ?? false; } catch { }
                                if (isFollowing && !canEdit)
                                {
                                    if (load)
                                    {
                                        if (iconAdd != null) iconAdd.Symbol = Symbol.Delete;
                                        if (textAdd != null) textAdd.Text = "Удалить";
                                    }
                                    else
                                    {
                                        if (animationsChangeText != null) animationsChangeText.ChangeTextWithAnimation("Удалить");
                                        else if (textAdd != null) textAdd.Text = "Удалить";
                                        if (animationsChangeicon != null) animationsChangeicon.ChangeSymbolIconWithAnimation(Symbol.Delete);
                                        else if (iconAdd != null) iconAdd.Symbol = Symbol.Delete;
                                    }
                                }
                                else
                                {
                                    if (load)
                                    {
                                        if (iconAdd != null) iconAdd.Symbol = Symbol.Add;
                                        if (textAdd != null) textAdd.Text = "Добавить к себе";
                                    }
                                    else
                                    {
                                        if (animationsChangeText != null) animationsChangeText.ChangeTextWithAnimation("Добавить к себе");
                                        else if (textAdd != null) textAdd.Text = "Добавить к себе";
                                        if (animationsChangeicon != null) animationsChangeicon.ChangeSymbolIconWithAnimation(Symbol.Add);
                                        else if (iconAdd != null) iconAdd.Symbol = Symbol.Add;
                                    }
                                }
                            }
                        }

                    string qownerName = "";
                    bool hasOwner = false;
                    if (audioPlaylistOriginal?.userOwner != null)
                    {
                        hasOwner = true;
                        ownerGrid.Visibility = Visibility.Visible;
                        var a = new Helpers.Animations.AnimationsChangeImage(ownerPictire, DispatcherQueue);
                        a.ChangeImageWithAnimation(audioPlaylistOriginal.userOwner.Photo100);
                        qownerName = audioPlaylistOriginal.userOwner.FirstName + " " + audioPlaylistOriginal.userOwner.LastName;
                    }
                    if (audioPlaylistOriginal?.groupOwner != null)
                    {
                        hasOwner = true;
                        ownerGrid.Visibility = Visibility.Visible;
                        var a = new Helpers.Animations.AnimationsChangeImage(ownerPictire, DispatcherQueue);
                        a.ChangeImageWithAnimation(audioPlaylistOriginal.groupOwner.Photo100);
                        qownerName = audioPlaylistOriginal.groupOwner.Name;
                    }
                    if (!hasOwner)
                    {
                        stackPanel.Items.Remove(ownerGrid);
                    }
                    else
                    {
                        ownerName.Text = qownerName;
                    }

                    if (playlist != null)
                    {
                        if (load)
                            DescriptionText.Text = playlist.Description ?? "";
                        else
                            descriptionText.ChangeTextWithAnimation(playlist.Description ?? "");

                        if (string.IsNullOrEmpty(playlist.Description))
                            DescriptionText.Visibility = Visibility.Collapsed;

                        FollowersText.Visibility = Visibility.Visible;
                        FollowersText.Text = $"{playlist.Followers} подписчиков";

                        if (playlist.Genres == null || playlist.Genres.Count == 0)
                        {
                            Genres.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            string GenresText = string.Join(", ", playlist.Genres.Select(g => g.Name));
                            Genres.Text = $"Жанры: {GenresText}";
                            Genres.Visibility = Visibility.Visible;
                        }

                        string dateInDesiredFormat = playlist.CreateTime.ToString("d MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
                        string updateTimeF = playlist.UpdateTime.ToString("d MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture);

                        if (playlist.UpdateTime != DateTime.MinValue && playlist.CreateTime.Date != playlist.UpdateTime.Date)
                        {
                            Year.Text = $"Создан: {dateInDesiredFormat}, обновлён {updateTimeF}";
                        }
                        else
                        {
                            Year.Text = $"Создан: {dateInDesiredFormat}";
                        }
                        Year.Visibility = Visibility.Visible;

                        Plays.Text = $"Прослушиваний : {playlist.Plays}";
                        Plays.Visibility = Visibility.Visible;

                        if (playlist.Year != null)
                        {
                            YearRelease.Text = "Год выхода: " + playlist.Year;
                            YearRelease.Visibility = Visibility.Visible;
                        }

                        CountTrText.Text = $"Треков: {playlist.Count}";
                    }
                }
                else
                {
                    stackPanel.Items.Remove(AddPlaylist);
                    stackPanel.Items.Remove(EditPlaylist);


                    MainText.ChangeTextWithAnimation(vkGetAudio.name);
                    if (vkGetAudio.countTracks == -1) {
                        CountTrText.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        CountTrText.Text = $"Треков: {vkGetAudio.countTracks}";
                    }

                }
                if (vkGetAudio is UserAudio userAudio)
                {
                    
                    if (long.Parse(userAudio.id) == AccountsDB.activeAccount.id)
                    {
                        UploadTrack.Visibility = Visibility.Visible;
                        VK_UI3.Views.Upload.UploadTrack.addedTrack += addedTrack;

                        TrackListView.CanReorderItems = true;
                        TrackListView.ReorderMode = ListViewReorderMode.Enabled;
                        TrackListView.AllowDrop = true;
                        TrackListView.CanDragItems = true;
                    }

                    if (userAudio.user != null)
                    {
                        DescriptionText.Text = userAudio.user.Status;
                        if (
                                userAudio.user.Status != null &&
                                (userAudio.user.Status.Equals("") || DescriptionText.Text == null)
                            )
                                DescriptionText.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    stackPanel.Items.Remove(UploadTrack);


                }


                if (vkGetAudio.getPhotosList() == null && vkGetAudio.getPhoto() == null)
                {
                    ThumbGrid.Visibility = Visibility.Collapsed;
                }





                MainText.ChangeTextWithAnimation(vkGetAudio.name);
                CountTrText.Visibility = Visibility.Visible;

                CheckAndHideGrid(AddInfo);


                if (string.IsNullOrEmpty(DescriptionText.Text)) DescriptionText.Visibility = Visibility.Collapsed;
                if (string.IsNullOrEmpty(textBlock1.Text) && string.IsNullOrEmpty(vkGetAudio.name)) textBlock1.Visibility = Visibility.Collapsed;

                if (string.IsNullOrEmpty(DescriptionText.Text) && string.IsNullOrEmpty(textBlock1.Text) && string.IsNullOrEmpty(vkGetAudio.name))
                    TextsT.Visibility = Visibility.Collapsed;
                else
                {
                    TextsT.Visibility = Visibility.Visible;
                }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[PlayListPage] updateUI error: {ex}");
                }
            });
        }

        public void CheckAndHideGrid(StackPanel grid)
        {
            bool allChildrenHidden = true;

            foreach (UIElement child in grid.Children)
            {
                if (child.Visibility == Visibility.Visible)
                {
                    if (child is TextBlock textblock && (textblock.Text is null || textblock.Text == ""))
                    { textblock.Visibility = Visibility.Collapsed; }
                    else
                    {
                        allChildrenHidden = false;
                        break;
                    }
                }
            }

            if (allChildrenHidden)
            {
                grid.Visibility = Visibility.Collapsed;
            }
            else
            {
                grid.Visibility = Visibility.Visible;
            }
        }


        private void addedTrack(object sender, EventArgs e)
        {
            if (sender is Audio audio)
            {
                vkGetAudio.listAudio.Insert(0, new ExtendedAudio(audio, vkGetAudio));
                vkGetAudio.updateNumbers();
            }
        }

        private void VkGetAudio_onInfoUpdated(object sender, EventArgs e)
        {
            updateUI();
        }

        private void VkGetAudio_onCountUpDated(object sender, EventArgs e)
        {
            updateUI();
        }

        private void VkGetAudio_onNameUpdated(object sender, EventArgs e)
        {
            updateUI();
        }

        private DispatcherTimer _filterDebounceTimer;
        private readonly System.Collections.ObjectModel.ObservableCollection<ExtendedAudio> _filteredList = new();
        private bool _isFiltering = false;
        private bool _isLoadingAllForFilter = false;
        private System.Threading.CancellationTokenSource _loadAllCts;

        private async Task EnsureAllTracksLoadedForFilterAsync()
        {
            if (_isLoadingAllForFilter || vkGetAudio == null || vkGetAudio.itsAll)
                return;

            _isLoadingAllForFilter = true;
            _loadAllCts?.Cancel();
            _loadAllCts = new System.Threading.CancellationTokenSource();
            var token = _loadAllCts.Token;

            try
            {
                int safetyPages = 0;
                while (!token.IsCancellationRequested && vkGetAudio != null && !vkGetAudio.itsAll && safetyPages < 150)
                {
                    safetyPages++;
                    int prevCount = vkGetAudio.listAudio.Count;
                    var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    EventHandler handler = null;
                    handler = (_, _) =>
                    {
                        try { vkGetAudio.onListUpdate -= handler; } catch { }
                        tcs.TrySetResult(true);
                    };
                    vkGetAudio.onListUpdate += handler;
                    vkGetAudio.GetTracks();

                    var completed = await Task.WhenAny(tcs.Task, Task.Delay(4000, token));
                    try { vkGetAudio.onListUpdate -= handler; } catch { }

                    if (token.IsCancellationRequested) break;
                    if (completed != tcs.Task || (vkGetAudio.listAudio.Count == prevCount && vkGetAudio.itsAll))
                        break;

                    if (vkGetAudio.listAudio.Count == prevCount)
                        await Task.Delay(250, token);
                }
            }
            catch { }
            finally
            {
                _isLoadingAllForFilter = false;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_isFiltering)
                        ApplyPlaylistFilter();
                });
            }
        }

        private void PlayListPage_PreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.F)
            {
                var ctrlState = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control);
                if ((ctrlState & Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down)
                {
                    if (PlaylistFilterBox != null)
                    {
                        PlaylistFilterBox.Focus(FocusState.Programmatic);
                        PlaylistFilterBox.SelectAll();
                        e.Handled = true;
                    }
                }
            }
        }

        private void PlaylistFilterBox_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is DependencyObject root)
            {
                HideTextBoxDeleteButton(root);
            }
        }

        private static void HideTextBoxDeleteButton(DependencyObject parent)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is FrameworkElement fe && fe.Name == "DeleteButton")
                {
                    fe.MaxWidth = 0;
                    fe.Width = 0;
                    fe.Opacity = 0;
                    fe.IsHitTestVisible = false;
                    return;
                }
                HideTextBoxDeleteButton(child);
            }
        }

        private void PlaylistFilterBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_filterDebounceTimer == null)
            {
                _filterDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
                _filterDebounceTimer.Tick += (s, _) =>
                {
                    _filterDebounceTimer.Stop();
                    ApplyPlaylistFilter();
                };
            }
            _filterDebounceTimer.Stop();
            _filterDebounceTimer.Start();
        }

        private void PlaylistFilterBox_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Escape && PlaylistFilterBox != null)
            {
                PlaylistFilterBox.Text = string.Empty;
                e.Handled = true;
            }
        }

        private void ClearFilterBtn_Click(object sender, RoutedEventArgs e)
        {
            if (PlaylistFilterBox != null)
                PlaylistFilterBox.Text = string.Empty;
        }

        private void PlaylistSortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (vkGetAudio == null || TrackListView == null) return;
            ApplyPlaylistFilter();
        }

        private void ApplyPlaylistFilter()
        {
            if (vkGetAudio == null || TrackListView == null || PlaylistFilterBox == null) return;

            bool hadFocus = PlaylistFilterBox.FocusState != FocusState.Unfocused;
            int caret = PlaylistFilterBox.SelectionStart;

            string query = PlaylistFilterBox.Text?.Trim() ?? string.Empty;
            string sortMode = (PlaylistSortCombo?.SelectedItem as ComboBoxItem)?.Tag as string ?? "default";

            if (string.IsNullOrEmpty(query) && sortMode == "default")
            {
                try { _loadAllCts?.Cancel(); } catch { }
                if (_isFiltering)
                {
                    _isFiltering = false;
                    TrackListView.ItemsSource = vkGetAudio.listAudio;
                }
                if (ClearFilterBtn != null) ClearFilterBtn.Visibility = Visibility.Collapsed;
                if (FilterCountText != null) FilterCountText.Visibility = Visibility.Collapsed;
            }
            else
            {
                if (vkGetAudio != null && !vkGetAudio.itsAll && !_isLoadingAllForFilter)
                {
                    _ = EnsureAllTracksLoadedForFilterAsync();
                }

                IEnumerable<ExtendedAudio> seq = vkGetAudio.listAudio;
                if (!string.IsNullOrEmpty(query))
                {
                    seq = seq.Where(t =>
                        (t?.audio?.Title != null && t.audio.Title.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                        (t?.audio?.Artist != null && t.audio.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)));
                }

                seq = sortMode switch
                {
                    "reverse" => seq.Reverse(),
                    "artist" => seq.OrderBy(t => t?.audio?.Artist ?? "", StringComparer.OrdinalIgnoreCase).ThenBy(t => t?.audio?.Title ?? "", StringComparer.OrdinalIgnoreCase),
                    "title" => seq.OrderBy(t => t?.audio?.Title ?? "", StringComparer.OrdinalIgnoreCase),
                    "duration" => seq.OrderByDescending(t => t?.audio?.Duration ?? 0),
                    _ => seq
                };

                var matches = seq.ToList();

                _filteredList.Clear();
                foreach (var m in matches) _filteredList.Add(m);

                if (!_isFiltering)
                {
                    _isFiltering = true;
                    TrackListView.ItemsSource = _filteredList;
                }

                if (ClearFilterBtn != null) ClearFilterBtn.Visibility = string.IsNullOrEmpty(query) ? Visibility.Collapsed : Visibility.Visible;
                if (FilterCountText != null)
                {
                    if (!string.IsNullOrEmpty(query) || _isLoadingAllForFilter)
                    {
                        FilterCountText.Text = _isLoadingAllForFilter ? $"{matches.Count}…" : $"{matches.Count}";
                        FilterCountText.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        FilterCountText.Visibility = Visibility.Collapsed;
                    }
                }
            }

            if (hadFocus)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    try
                    {
                        PlaylistFilterBox.Focus(FocusState.Programmatic);
                        PlaylistFilterBox.SelectionStart = Math.Min(caret, PlaylistFilterBox.Text?.Length ?? 0);
                    }
                    catch { }
                });
            }
        }

        private void VkGetAudio_onListUpdate(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() => {
                blockLoad = false;
                if (vkGetAudio.itsAll)
                    LoadingIndicator.Visibility = Visibility.Collapsed;
                else
                {
                    checkBottom();
                }

                if (_isFiltering || (PlaylistFilterBox != null && !string.IsNullOrWhiteSpace(PlaylistFilterBox.Text)))
                {
                    ApplyPlaylistFilter();
                }
            });
        }


        private void VkGetAudio_onPhotoUpdated(object sender, EventArgs e)
        {
            GridThumbs.AddImagesToGrid(vkGetAudio.getPhotosList());
        }


        private ScrollViewer FindScrollViewer(DependencyObject d)
        {
            if (d is ScrollViewer)
                return d as ScrollViewer;

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var sw = FindScrollViewer(VisualTreeHelper.GetChild(d, i));
                if (sw != null) return sw;
            }

            return null;
        }
        private long _loadedTickMs = 0;
        private int _maxAnimatedTrackIndex = -1;

        ScrollViewer scrollViewer;
        private void PlayListPage_Loaded(object sender, RoutedEventArgs e)
        {
            _loadedTickMs = Environment.TickCount64;
            _maxAnimatedTrackIndex = -1;

            PlayHeroEntranceAnimation();

            // Находим ScrollViewer внутри ListView
            VK_UI3.Services.MediaPlayerService.onClickonTrack += AudioPlayer_onClickonTrack;
            scrollViewer = FindScrollViewer(TrackListView);
            if (scrollViewer != null)
            {
                // Подписываемся на событие изменения прокрутки
                scrollViewer.ViewChanged += ScrollViewer_ViewChanged; ;
            }
            checkBottom();
        }

        private void PlayHeroEntranceAnimation()
        {
            if (SettingsTable.GetSetting("disableNavigationAnimations")?.settingValue == "1")
                return;

            try
            {
                var sb = new Storyboard();

                if (ThumbHeroTransform != null)
                {
                    ThumbHeroTransform.ScaleX = 0.88;
                    ThumbHeroTransform.ScaleY = 0.88;
                    ThumbHeroTransform.TranslateY = 18;
                    var backEase = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut };
                    var heroDur = TimeSpan.FromMilliseconds(380);

                    var sx = new DoubleAnimation { From = 0.88, To = 1.0, Duration = heroDur, EasingFunction = backEase };
                    Storyboard.SetTarget(sx, ThumbHeroTransform);
                    Storyboard.SetTargetProperty(sx, "ScaleX");
                    sb.Children.Add(sx);

                    var sy = new DoubleAnimation { From = 0.88, To = 1.0, Duration = heroDur, EasingFunction = backEase };
                    Storyboard.SetTarget(sy, ThumbHeroTransform);
                    Storyboard.SetTargetProperty(sy, "ScaleY");
                    sb.Children.Add(sy);

                    var ty = new DoubleAnimation { From = 18, To = 0, Duration = heroDur, EasingFunction = backEase };
                    Storyboard.SetTarget(ty, ThumbHeroTransform);
                    Storyboard.SetTargetProperty(ty, "TranslateY");
                    sb.Children.Add(ty);
                }

                if (HeaderRootGrid != null && HeaderTransform != null)
                {
                    HeaderRootGrid.Opacity = 0;
                    HeaderTransform.TranslateY = 16;
                    var expEase = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };
                    var dur = TimeSpan.FromMilliseconds(300);

                    var hy = new DoubleAnimation { From = 16, To = 0, Duration = dur, EasingFunction = expEase };
                    Storyboard.SetTarget(hy, HeaderTransform);
                    Storyboard.SetTargetProperty(hy, "TranslateY");
                    sb.Children.Add(hy);

                    var ho = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                    Storyboard.SetTarget(ho, HeaderRootGrid);
                    Storyboard.SetTargetProperty(ho, "Opacity");
                    sb.Children.Add(ho);
                }

                sb.Begin();
            }
            catch { }
        }

        private void TrackListView_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            var container = args.ItemContainer;
            if (container == null || args.InRecycleQueue)
                return;

            bool animationsDisabled = SettingsTable.GetSetting("disableNavigationAnimations")?.settingValue == "1";
            bool isInitialCascade = !animationsDisabled &&
                                    args.ItemIndex > _maxAnimatedTrackIndex &&
                                    args.ItemIndex < 12 &&
                                    (Environment.TickCount64 - _loadedTickMs) < 800;

            if (!isInitialCascade)
            {
                container.Opacity = 1;
                if (container.RenderTransform is CompositeTransform ct)
                {
                    ct.TranslateX = 0;
                }
                return;
            }

            _maxAnimatedTrackIndex = args.ItemIndex;

            if (container.RenderTransform is not CompositeTransform transform)
            {
                transform = new CompositeTransform();
                container.RenderTransform = transform;
            }

            container.Opacity = 0;
            transform.TranslateX = 24;

            var sb = new Storyboard();
            var beginTime = TimeSpan.FromMilliseconds(args.ItemIndex * 22);
            var dur = TimeSpan.FromMilliseconds(280);
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };

            var moveX = new DoubleAnimation { From = 24, To = 0, BeginTime = beginTime, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(moveX, transform);
            Storyboard.SetTargetProperty(moveX, "TranslateX");
            sb.Children.Add(moveX);

            var op = new DoubleAnimation { From = 0, To = 1, BeginTime = beginTime, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            Storyboard.SetTarget(op, container);
            Storyboard.SetTargetProperty(op, "Opacity");
            sb.Children.Add(op);

            sb.Begin();
        }

        private void AudioPlayer_onClickonTrack(object sender, EventArgs e)
        {
            var audio = sender as ExtendedAudio;
            var ins = vkGetAudio.listAudio.IndexOf(audio);

            if (ins < 0)
            {
                audio = vkGetAudio.listAudio.FirstOrDefault(a => a.audio.Id == audio.audio.Id && a.audio.OwnerId == audio.audio.OwnerId);
                ins = vkGetAudio.listAudio.IndexOf(audio);
            }

            if (ins >= 0 && ins < TrackListView.Items.Count)
            {
                var container = TrackListView.ContainerFromIndex(ins) as ListViewItem;
                if (container != null)
                {
                    var transform = container.TransformToVisual(TrackListView);
                    var position = transform.TransformPoint(new Point(0, 0));
                    double itemHeight = position.Y;

                    scrollViewer.ChangeView(null, scrollViewer.VerticalOffset + itemHeight - 5, null);
                }
            }
        }



        bool blockLoad = false;
        private void ScrollViewer_ViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
        {
            checkBottom();
        }

        private void checkBottom()
        {
            if (vkGetAudio.itsAll)
            {
                if (LoadingIndicator.Visibility != Visibility.Collapsed)
                {
                    LoadingIndicator.Visibility = Visibility.Collapsed;
                }
                return;
            }
            var isAtBottom = scrollViewer.VerticalOffset >= scrollViewer.ScrollableHeight - 100;
            if (isAtBottom)
            {
                if (blockLoad) return;
                blockLoad = true;
                LoadingIndicator.Visibility = Visibility.Visible;
                vkGetAudio.GetTracks();
                LoadingIndicator.IsActive = true;
            }
        }

        private async void AddPlaylist_Click(object sender, RoutedEventArgs e)
        {
            var playlist = (vkGetAudio as PlayListVK).playlist;

            _ = Task.Run(
                     async () =>
                     {

                         if (playlist.IsFollowing)
                         {
                             bool deleted = false;
                             if (playlist.Follower != null)
                             {
                                 deleted = await VK.vkService.DeletePlaylistAsync(playlist.Follower.PlaylistId, playlist.Follower.OwnerId);
                             }
                             else
                             {
                                 deleted = await VK.vkService.DeletePlaylistAsync(playlist.Id, playlist.OwnerId);
                             }
                             (vkGetAudio as PlayListVK).playlist = await VK.api.Audio.GetPlaylistByIdAsync(playlist.Original.OwnerId, playlist.Original.PlaylistId);
                         }
                         else
                         {
                             if (playlist.Original != null)
                             {
                                 var js = await VK.vkService.AddPlaylistAsync(playlist.Original.PlaylistId, playlist.Original.OwnerId, playlist.Original.AccessKey);
                                 (vkGetAudio as PlayListVK).playlist = await VK.api.Audio.GetPlaylistByIdAsync((long)js["owner_id"], (long)js["playlist_id"]);
                             }
                             else
                             {
                                 var js = await VK.vkService.AddPlaylistAsync(playlist.Id, playlist.OwnerId, playlist.AccessKey);
                                 (vkGetAudio as PlayListVK).playlist = await VK.api.Audio.GetPlaylistByIdAsync((long)js["owner_id"], (long)js["playlist_id"]);
                             }

                         }
                         updateUI();


                     });

        }

        private void PlayPlaylist_Click(object sender, RoutedEventArgs e)
        {

            vkGetAudio.currentTrack = 0;
            VK_UI3.Services.MediaPlayerService.PlayList(vkGetAudio);
        }

        private void ShufflePlaylist_Click(object sender, RoutedEventArgs e)
        {
            if (vkGetAudio == null) return;
            DB.SettingsTable.SetSetting("playNext", "Shuffle");
            vkGetAudio.StartFreshShuffle();
            VK_UI3.Services.MediaPlayerService.PlayList(vkGetAudio);
        }

        private void EditPlaylist_Click(object sender, RoutedEventArgs e)
        {
            ContentDialog dialog = new CustomDialog();

            dialog.Transitions = new TransitionCollection
            {
                new PopupThemeTransition()
            };


            // XamlRoot must be set in the case of a ContentDialog running in a Desktop app
            dialog.XamlRoot = this.XamlRoot;


            var a = new CreatePlayList((vkGetAudio as PlayListVK).playlist);

            dialog.Content = a;
            dialog.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            a.cancelPressed += ((s, e) =>
            {
                if (s != null && s is AudioPlaylist)
                {
                    (vkGetAudio as PlayListVK).playlist = (AudioPlaylist)s;
                    updateUI();
                    vkGetAudio.name = (s as AudioPlaylist).Title;
                }
                try
                {
                    if (dialog != null)
                        dialog.Hide();
                    dialog = null;
                }
                catch
                {

                }
            });

            dialog.ShowAsync();

        }


        private async void choosePath(object sender, RoutedEventArgs e)
        {
            pickFolder();
        }


        List<MenuFlyoutItem> menuFlyoutItem = new List<MenuFlyoutItem>();
        private void DownloadPlaylist_Click(object sender, RoutedEventArgs e)
        {

            foreach (var item in menuFlyoutItem)
            {
                this.DispatcherQueue.TryEnqueue(async () =>
                {
                    folderFlyOut.Items.Remove(item);
                });
            }
            var paths = PathTable.GetAllPaths();

            if (paths.Count == 0)
            {
                pickFolder();
                return;
            }

            foreach (var item in paths)
            {

                MenuFlyoutItem newItem = new MenuFlyoutItem
                {
                    Text = item.path,
                    Icon = new FontIcon { Glyph = "\uF12B" }
                };

                newItem.Click += (s, e) =>
                {

                    _ = Task.Run(
                                   async () =>
                                   {
                                       PlayListDownload playListDownload = new PlayListDownload(vkGetAudio, item.path, this.DispatcherQueue);
                                   });
                };

                menuFlyoutItem.Add(newItem);
                this.DispatcherQueue.TryEnqueue(async () =>
                {
                    folderFlyOut.Items.Add(newItem);
                });

            }

        }

        private async void UploadTrackClick(object sender, RoutedEventArgs e)
        {
            // Create a file picker
            var openPicker = new Windows.Storage.Pickers.FileOpenPicker();

            // See the sample code below for how to make the window accessible from the App class.
            var window = App.m_window;

            // Retrieve the window handle (HWND) of the current WinUI 3 window.
            var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(window);

            // Initialize the file picker with the window handle (HWND).
            WinRT.Interop.InitializeWithWindow.Initialize(openPicker, hWnd);

            // Set options for your file picker
            openPicker.ViewMode = PickerViewMode.Thumbnail;
            openPicker.FileTypeFilter.Add(".mp3");
            openPicker.FileTypeFilter.Add(".wav");

            var file = await openPicker.PickSingleFileAsync();
            if (file != null)
            {
                ContentDialog dialog = new CustomDialog();
                dialog.XamlRoot = this.XamlRoot;
                var a = new EditTrack(file.Path);
                dialog.Content = a;

                EventHandler handler = null;
                handler = (s, e) =>
                {
                    if (dialog != null)
                        dialog.Hide();
                    //    a.selectedPlayList -= handler; // Отписка от события
                };

                a.cancelPressed += handler;

                TypedEventHandler<ContentDialog, ContentDialogClosedEventArgs> closedHandler = null;
                closedHandler = (s, e) =>
                {
                    a.cancelPressed -= handler;
                    dialog.Closed -= closedHandler;
                    dialog = null;
                };

                dialog.Closed += closedHandler;

                dialog.ShowAsync();

                dialog.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                dialog.Resources["ContentDialogMaxWidth"] = double.PositiveInfinity;
                dialog.Resources["ContentDialogMaxHeight"] = double.PositiveInfinity;
                dialog.BorderBrush = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
                dialog.Translation = new System.Numerics.Vector3(0, 0, 0);
                dialog.Resources.Remove("BackgroundElement");

                dialog.Shadow = null;
                dialog.BorderThickness = new Thickness(0);
            }
        }

        private async void pickFolder()
        {
            try
            {
                FolderPicker folderPicker = new();
                folderPicker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.MusicLibrary;
                folderPicker.FileTypeFilter.Add("*");

                var hwnd = MainWindow.mainWindow != null 
                    ? WinRT.Interop.WindowNative.GetWindowHandle(MainWindow.mainWindow) 
                    : (IntPtr)MainWindow.hvn;
                WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);

                Windows.Storage.StorageFolder folder = await folderPicker.PickSingleFolderAsync();
                if (folder != null)
                {
                    // Директория выбрана, можно продолжить работу с folder
                    PathTable.AddPath(folder.Path);


                    _ = Task.Run(
                        async () =>
                        {
                            new PlayListDownload(vkGetAudio, folder.Path, this.DispatcherQueue);
                        });
                }
                else
                {
                    // Операция была отменена пользователем
                }
            }
            catch (Exception ex)
            {
            }
        }

        private void ownerGrid_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            HideAnimation.Pause();
            ShowAnimation.Begin();
        }

        private void ownerGrid_PointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            ShowAnimation.Pause();
            HideAnimation.Begin();
        }

        private void ownerGrid_PointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            MainView.OpenSection((vkGetAudio as PlayListVK).playlist.OwnerId.ToString(), SectionView.SectionType.UserSection);
        }

        private void GeneratePlayList_Click(object sender, RoutedEventArgs e)
        {
            MainView.mainView.openGenerator(iVKGetAudio: this.vkGetAudio, unicID: $"generate_iVKget_{this.vkGetAudio.name}", $"genBy {this.vkGetAudio.name}");

        }


        private void TrackListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
        {
            var movedItems = args.Items[0];
            var newIndex = TrackListView.Items.IndexOf(movedItems);


            var movedItem = movedItems as ExtendedAudio;

      

            vkGetAudio.updateNumbers();

            int? before = null;
            int? after = null;

            if (vkGetAudio.listAudio.Count < 2)
                return;

            if (newIndex == 0)
            {
                before = (int?)vkGetAudio.listAudio[1].audio.Id;
            }
            else
            {
                after = (int?)vkGetAudio.listAudio[newIndex - 1].audio.Id;
            }



            if (vkGetAudio is UserAudio userAudio)
            {
                VK.ReorderAudio((int)movedItem.audio.Id, (int?)movedItem.audio.OwnerId, before: before, after: after);
            }
            if (vkGetAudio is PlayListVK playListVk)
            {
                VK.ReorderAudio((int)movedItem.audio.Id, (int?)movedItem.audio.OwnerId, (int?) playListVk.playlist.Id, before: before, after: after);
            }

        }
    }
}
