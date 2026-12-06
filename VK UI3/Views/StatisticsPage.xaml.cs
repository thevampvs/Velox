using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.Services;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using VkNet.Model.Attachments;

namespace VK_UI3.Views
{
    public sealed partial class StatisticsPage : Microsoft.UI.Xaml.Controls.Page
    {
        private StatsPeriod _currentPeriod = StatsPeriod.AllTime;
        private int _currentLimit = 50;
        private bool _isLoading = false;
        private TrackDisplayItem? _topTrackItem;
        private List<TrackDisplayItem> _currentTrackItems = new();
        private readonly Dictionary<string, Audio> _resolvedAudioCache = new();

        public StatisticsPage()
        {
            this.InitializeComponent();
            this.Loaded += StatisticsPage_Loaded;
            this.Unloaded += StatisticsPage_Unloaded;
        }

        private void StatisticsPage_Loaded(object sender, RoutedEventArgs e)
        {
            ListeningStatsService.StatsUpdated += ListeningStatsService_StatsUpdated;
            LoadStats();
        }

        private void StatisticsPage_Unloaded(object sender, RoutedEventArgs e)
        {
            ListeningStatsService.StatsUpdated -= ListeningStatsService_StatsUpdated;
        }

        private void ListeningStatsService_StatsUpdated(object? sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                LoadStats();
            });
        }

        private void PeriodComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PeriodComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                _currentPeriod = tag switch
                {
                    "Month" => StatsPeriod.Month,
                    "Week" => StatsPeriod.Week,
                    "Today" => StatsPeriod.Today,
                    _ => StatsPeriod.AllTime
                };
                LoadStats();
            }
        }

        private void LimitTracksComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LimitTracksComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag && int.TryParse(tag, out int limit))
            {
                _currentLimit = limit;
                LoadStats();
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            // Сохраняем не сброшенные секунды и обновляем
            ListeningStatsService.FlushPendingStats();
            LoadStats();
        }

        private void ConfirmClear_Click(object sender, RoutedEventArgs e)
        {
            ListeningStatsService.ClearAllStats();
            LoadStats();
        }

        private async void LoadStats()
        {
            if (_isLoading) return;
            _isLoading = true;

            var period = _currentPeriod;
            var limit = _currentLimit;

            try
            {
                await Task.Run(() =>
                {
                    var totalSeconds = ListeningStatsService.GetTotalListeningSeconds(period);
                    var totalTracks = ListeningStatsService.GetUniqueTracksCount(period);
                    var totalArtists = ListeningStatsService.GetUniqueArtistsCount(period);
                    var topTracks = ListeningStatsService.GetTopTracks(period, limit);
                    var topArtists = ListeningStatsService.GetTopArtists(period, 50);

                    DispatcherQueue.TryEnqueue(() =>
                    {
                        try
                        {
                            var trackItems = topTracks.Select((t, index) => new TrackDisplayItem(t, index + 1)).ToList();
                            var artistItems = topArtists.Select((a, index) => new ArtistDisplayItem(a, index + 1)).ToList();

                            // Обновляем сводные карточки
                            TotalTimeTextBlock.Text = ListeningStatsTimeFormatter.FormatSeconds(totalSeconds);
                            TotalTracksTextBlock.Text = totalTracks.ToString("N0");
                            TotalArtistsTextBlock.Text = totalArtists.ToString("N0");

                            if (topTracks.Count > 0)
                            {
                                var top1 = topTracks[0];
                                _topTrackItem = trackItems[0];
                                TopTrackTitleTextBlock.Text = top1.Title;
                                TopTrackArtistTextBlock.Text = $"{top1.Artist} • {top1.FormattedTime}";
                            }
                            else
                            {
                                _topTrackItem = null;
                                TopTrackTitleTextBlock.Text = "Пока нет треков";
                                TopTrackArtistTextBlock.Text = "Включите любимую песню";
                            }

                            _currentTrackItems = trackItems;

                            // Обновляем списки
                            TracksListView.ItemsSource = trackItems;
                            EmptyTracksBorder.Visibility = trackItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                            ArtistsListView.ItemsSource = artistItems;
                            EmptyArtistsBorder.Visibility = artistItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[StatisticsPage] UI update error: {ex.Message}");
                        }
                        finally
                        {
                            _isLoading = false;
                        }
                    });
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[StatisticsPage] LoadStats error: {ex.Message}");
                _isLoading = false;
            }
        }

        private async Task<Audio> ResolveAudioAsync(TrackDisplayItem item)
        {
            string key = $"{item.OwnerId}_{item.AudioId}";
            if (_resolvedAudioCache.TryGetValue(key, out var cached))
                return cached;

            if (item.OwnerId != 0 && item.OwnerId != -1 && item.AudioId != 0)
            {
                try
                {
                    var vkAudios = await VK.api.Audio.GetByIdAsync(new[] { key });
                    var found = vkAudios?.FirstOrDefault();
                    if (found != null)
                    {
                        _resolvedAudioCache[key] = found;
                        return found;
                    }
                }
                catch { }
            }

            var fallback = new Audio
            {
                OwnerId = item.OwnerId,
                Id = item.AudioId,
                Title = item.Title,
                Artist = item.Artist,
                Duration = item.TrackDuration > 0 ? (int)item.TrackDuration : 180
            };
            _resolvedAudioCache[key] = fallback;
            return fallback;
        }

        private async Task<List<Audio>> ResolveTrackListAsync(List<TrackDisplayItem> items)
        {
            var result = new List<Audio>();
            if (items == null || items.Count == 0) return result;

            var missingIds = items
                .Where(x => x.OwnerId != 0 && x.OwnerId != -1 && x.AudioId != 0 && !_resolvedAudioCache.ContainsKey($"{x.OwnerId}_{x.AudioId}"))
                .Select(x => $"{x.OwnerId}_{x.AudioId}")
                .Distinct()
                .Take(100)
                .ToList();

            if (missingIds.Count > 0)
            {
                try
                {
                    var vkAudios = await VK.api.Audio.GetByIdAsync(missingIds);
                    if (vkAudios != null)
                    {
                        foreach (var a in vkAudios)
                        {
                            _resolvedAudioCache[$"{a.OwnerId}_{a.Id}"] = a;
                        }
                    }
                }
                catch { }
            }

            foreach (var item in items)
            {
                string key = $"{item.OwnerId}_{item.AudioId}";
                if (_resolvedAudioCache.TryGetValue(key, out var resolved))
                {
                    result.Add(resolved);
                }
                else
                {
                    var fallback = new Audio
                    {
                        OwnerId = item.OwnerId,
                        Id = item.AudioId,
                        Title = item.Title,
                        Artist = item.Artist,
                        Duration = item.TrackDuration > 0 ? (int)item.TrackDuration : 180
                    };
                    _resolvedAudioCache[key] = fallback;
                    result.Add(fallback);
                }
            }

            return result;
        }

        private async void PlayTrackStatAsync(TrackDisplayItem? item)
        {
            if (item == null) return;
            var list = _currentTrackItems.Count > 0 ? _currentTrackItems : new List<TrackDisplayItem> { item };
            var audios = await ResolveTrackListAsync(list);
            if (audios.Count == 0) return;

            int idx = list.FindIndex(x => x.AudioId == item.AudioId && x.OwnerId == item.OwnerId);
            if (idx < 0) idx = 0;

            var provider = new StatsPlaylistProvider(audios, DispatcherQueue);
            provider.currentTrack = idx;
            MediaPlayerService.PlayList(provider);
        }

        private async void OpenTrackFlyoutAsync(TrackDisplayItem? item, FrameworkElement anchor, Windows.Foundation.Point pos)
        {
            if (item == null || TrackContextFlyout == null) return;
            var audio = await ResolveAudioAsync(item);
            var provider = new StatsPlaylistProvider(new List<Audio> { audio }, DispatcherQueue);
            TrackContextFlyout.dataTrack = provider.listAudio[0];
            TrackContextFlyout.ShowAt(anchor, pos);
        }

        private void TopTrackCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            PlayTrackStatAsync(_topTrackItem);
        }

        private void TopTrackCard_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (_topTrackItem == null || sender is not FrameworkElement fe) return;
            e.Handled = true;
            OpenTrackFlyoutAsync(_topTrackItem, fe, e.GetPosition(fe));
        }

        private void TrackCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is TrackDisplayItem item)
            {
                PlayTrackStatAsync(item);
            }
        }

        private void TrackCard_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is TrackDisplayItem item)
            {
                e.Handled = true;
                OpenTrackFlyoutAsync(item, fe, e.GetPosition(fe));
            }
        }

        private async void ArtistCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.DataContext is not ArtistDisplayItem artistItem) return;
            string artistName = artistItem.Artist;
            if (string.IsNullOrWhiteSpace(artistName)) return;

            try
            {
                var res = await VK.vkService.GetAudioSearchAsync(artistName);
                var match = res?.Artists?.FirstOrDefault(a => string.Equals(a?.Name, artistName, StringComparison.OrdinalIgnoreCase))
                    ?? res?.Artists?.FirstOrDefault();

                if (!string.IsNullOrEmpty(match?.Id))
                {
                    MainView.OpenSection(match.Id, SectionView.SectionType.Artist);
                    return;
                }
            }
            catch { }

            MainView.OpenSearchSection(artistName);
        }

        private static void AnimateCardTransform(FrameworkElement element, double scale, double translateY, int durationMs)
        {
            if (element.RenderTransform is not CompositeTransform ct) return;
            var dur = TimeSpan.FromMilliseconds(durationMs);
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };
            var sb = new Storyboard();

            var sx = new DoubleAnimation { To = scale, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(sx, ct);
            Storyboard.SetTargetProperty(sx, "ScaleX");
            sb.Children.Add(sx);

            var sy = new DoubleAnimation { To = scale, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(sy, ct);
            Storyboard.SetTargetProperty(sy, "ScaleY");
            sb.Children.Add(sy);

            var ty = new DoubleAnimation { To = translateY, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(ty, ct);
            Storyboard.SetTargetProperty(ty, "TranslateY");
            sb.Children.Add(ty);

            sb.Begin();
        }

        private void StatCard_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 1.015, -2, 160);
        }

        private void StatCard_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 1.0, 0, 180);
        }

        private void StatCard_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 0.985, 0, 80);
        }

        private void StatCard_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 1.015, -2, 140);
        }

        private class StatsPlaylistProvider : IVKGetAudio
        {
            public StatsPlaylistProvider(List<Audio> audios, Microsoft.UI.Dispatching.DispatcherQueue dispatcher)
                : base(dispatcher)
            {
                itsAll = true;
                foreach (var a in audios)
                {
                    listAudio.Add(new ExtendedAudio(a, this));
                }
            }

            public override void GetTracks() => itsAll = true;
            public override long? getCount() => listAudio.Count;
            public override Uri getPhoto() => null;
            public override string getName() => "Топ прослушиваний";
            public override List<string> getPhotosList() => new List<string>();
        }
    }

    public class TrackDisplayItem
    {
        private static SolidColorBrush? _goldBrush;
        private static SolidColorBrush? _silverBrush;
        private static SolidColorBrush? _bronzeBrush;
        private static SolidColorBrush? _defaultRankBrush;

        public static SolidColorBrush GetRankBrush(int rank)
        {
            return rank switch
            {
                1 => _goldBrush ??= new SolidColorBrush(ColorHelper.FromArgb(255, 255, 215, 0)),
                2 => _silverBrush ??= new SolidColorBrush(ColorHelper.FromArgb(255, 192, 192, 192)),
                3 => _bronzeBrush ??= new SolidColorBrush(ColorHelper.FromArgb(255, 205, 127, 50)),
                _ => _defaultRankBrush ??= new SolidColorBrush(ColorHelper.FromArgb(180, 160, 160, 160))
            };
        }

        public int Rank { get; }
        public string RankDisplay { get; }
        public SolidColorBrush RankColorBrush { get; }

        public long AudioId { get; }
        public long OwnerId { get; }
        public string Title { get; }
        public string Artist { get; }
        public string ThumbnailUrl { get; }
        public long TrackDuration { get; }
        public long TotalSeconds { get; }
        public int TotalPlays { get; }
        public string FormattedTime { get; }
        public string FormattedPlays { get; }

        public TrackDisplayItem(TrackStatSummary summary, int rank)
        {
            Rank = rank;
            RankDisplay = rank switch
            {
                1 => "🥇",
                2 => "🥈",
                3 => "🥉",
                _ => $"#{rank}"
            };

            RankColorBrush = GetRankBrush(rank);

            AudioId = summary.AudioId;
            OwnerId = summary.OwnerId;
            Title = summary.Title;
            Artist = summary.Artist;
            ThumbnailUrl = summary.ThumbnailUrl;
            TrackDuration = summary.TrackDuration;
            TotalSeconds = summary.TotalSeconds;
            TotalPlays = summary.TotalPlays;
            FormattedTime = summary.FormattedTime;
            FormattedPlays = summary.FormattedPlays;
        }
    }

    public class ArtistDisplayItem
    {
        public int Rank { get; }
        public string RankDisplay { get; }
        public SolidColorBrush RankColorBrush { get; }

        public string Artist { get; }
        public long TotalSeconds { get; }
        public int TracksCount { get; }
        public int TotalPlays { get; }
        public string FormattedTime { get; }
        public string FormattedTracks { get; }

        public ArtistDisplayItem(ArtistStatSummary summary, int rank)
        {
            Rank = rank;
            RankDisplay = rank switch
            {
                1 => "🥇",
                2 => "🥈",
                3 => "🥉",
                _ => $"#{rank}"
            };

            RankColorBrush = TrackDisplayItem.GetRankBrush(rank);

            Artist = summary.Artist;
            TotalSeconds = summary.TotalSeconds;
            TracksCount = summary.TracksCount;
            TotalPlays = summary.TotalPlays;
            FormattedTime = summary.FormattedTime;
            FormattedTracks = summary.FormattedTracks;
        }
    }
}
