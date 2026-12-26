using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using MusicX.Core.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.VKs;
using Windows.Foundation;
using Windows.UI;

namespace VK_UI3.Views
{
    public class AlgorithmicPlaylistCard
    {
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string? CoverUrl { get; set; }
        public int GradientIndex { get; set; }
        public long PlaylistId { get; set; }
        public long OwnerId { get; set; }
        public string? AccessKey { get; set; }
        public bool IsForYou { get; set; }

        public BitmapImage? CoverImage
        {
            get
            {
                if (string.IsNullOrWhiteSpace(CoverUrl)) return null;
                try
                {
                    return new BitmapImage(new Uri(CoverUrl));
                }
                catch
                {
                    return null;
                }
            }
        }

        public Visibility ImageVisibility => string.IsNullOrWhiteSpace(CoverUrl) ? Visibility.Collapsed : Visibility.Visible;
        public Brush FallbackBrush => MixPage.CreateGradientBrush(GradientIndex);
    }

    public sealed partial class MixPage : Page
    {
        public ObservableCollection<AlgorithmicPlaylistCard> AlgorithmicPlaylists { get; } = new ObservableCollection<AlgorithmicPlaylistCard>();

        private static List<AlgorithmicPlaylistCard>? _cachedAlgoCards;
        private static Block? _cachedMixBlock;
        private static readonly SemaphoreSlim _preloadLock = new SemaphoreSlim(1, 1);

        private static readonly (Color c1, Color c2)[] CardGradients = new[]
        {
            (Color.FromArgb(255, 0, 119, 255), Color.FromArgb(255, 56, 198, 255)),   // blue
            (Color.FromArgb(255, 168, 52, 235), Color.FromArgb(255, 235, 84, 189)),  // purple-pink
            (Color.FromArgb(255, 19, 194, 134), Color.FromArgb(255, 26, 160, 210)),  // emerald-teal
            (Color.FromArgb(255, 255, 108, 44), Color.FromArgb(255, 240, 62, 132)),  // orange-rose
            (Color.FromArgb(255, 123, 63, 228), Color.FromArgb(255, 52, 110, 255)),  // violet-blue
            (Color.FromArgb(255, 24, 190, 90), Color.FromArgb(255, 0, 150, 120)),    // green
        };

        private static readonly string[] AlgoKeywords = new[]
        {
            "алгоритм", "для вас", "плейлист дня", "подборк", "новинк", "открыти", "новый год", "искр", "рекомендац"
        };

        public static LinearGradientBrush CreateGradientBrush(int index)
        {
            var pair = CardGradients[Math.Abs(index) % CardGradients.Length];
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(1, 1)
            };
            brush.GradientStops.Add(new GradientStop { Offset = 0, Color = pair.c1 });
            brush.GradientStops.Add(new GradientStop { Offset = 1, Color = pair.c2 });
            return brush;
        }

        private static AlgorithmicPlaylistCard CreateForYouCard(string? coverUrl = null, string? subtitle = null)
        {
            return new AlgorithmicPlaylistCard
            {
                Title = "Для вас",
                Subtitle = string.IsNullOrWhiteSpace(subtitle) ? "Персональные рекомендации" : subtitle,
                CoverUrl = coverUrl,
                IsForYou = true,
                PlaylistId = -21,
                OwnerId = AccountsDB.activeAccount?.id ?? 0,
                GradientIndex = 0
            };
        }

        public MixPage()
        {
            this.InitializeComponent();
            this.Loaded += MixPage_Loaded;
            ApplyCards(_cachedAlgoCards);
            if (_cachedMixBlock != null)
            {
                MixControlBlock.DataContext = _cachedMixBlock;
            }
        }

        private void ApplyCards(List<AlgorithmicPlaylistCard>? cards)
        {
            AlgorithmicPlaylists.Clear();
            if (cards != null && cards.Count > 0)
            {
                foreach (var c in cards)
                {
                    AlgorithmicPlaylists.Add(c);
                }
            }
            else
            {
                AlgorithmicPlaylists.Add(CreateForYouCard());
            }
        }

        private async void MixPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (_cachedAlgoCards != null && _cachedAlgoCards.Count > 1)
            {
                return;
            }

            if (AlgoLoadingRing != null)
            {
                AlgoLoadingRing.IsActive = true;
                AlgoLoadingRing.Visibility = Visibility.Visible;
            }

            try
            {
                await PreloadAlgorithmicPlaylistsAsync();
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (_cachedMixBlock != null)
                    {
                        MixControlBlock.DataContext = _cachedMixBlock;
                    }
                    ApplyCards(_cachedAlgoCards);
                });
            }
            finally
            {
                this.DispatcherQueue.TryEnqueue(() =>
                {
                    if (AlgoLoadingRing != null)
                    {
                        AlgoLoadingRing.IsActive = false;
                        AlgoLoadingRing.Visibility = Visibility.Collapsed;
                    }
                });
            }
        }

        private static readonly string[] StrictAlgoTitles = new[]
        {
            "для вас", "новый год", "открытия", "новинки", "плейлист дня", "искры"
        };

        private static bool IsStrictAlgoTitle(string? title)
        {
            if (string.IsNullOrWhiteSpace(title)) return false;
            var t = title.Trim().ToLowerInvariant();
            return StrictAlgoTitles.Any(k => t.StartsWith(k) || t.Contains(k));
        }

        private static async Task<List<Playlist>> ExtractBlockPlaylistsAsync(Block b)
        {
            List<Playlist> pls = b.Playlists != null ? new List<Playlist>(b.Playlists) : new List<Playlist>();
            bool needsMore = (b.PlaylistsIds != null && pls.Count < b.PlaylistsIds.Count)
                || !string.IsNullOrEmpty(b.NextFrom)
                || pls.Count == 0;

            if (needsMore && !string.IsNullOrEmpty(b.Id))
            {
                try
                {
                    var itemsResp = await VK.vkService.GetBlockItemsAsync(b.Id);
                    var fetched = itemsResp?.Block?.Playlists;
                    if (fetched != null && fetched.Count > 0)
                    {
                        var seen = new HashSet<string>(pls.Select(p => $"{p.OwnerId}_{p.Id}"), StringComparer.OrdinalIgnoreCase);
                        foreach (var p in fetched)
                        {
                            if (p != null && seen.Add($"{p.OwnerId}_{p.Id}"))
                                pls.Add(p);
                        }
                    }
                }
                catch { }
            }
            return pls;
        }

        public static async Task PreloadAlgorithmicPlaylistsAsync()
        {
            if (!await _preloadLock.WaitAsync(0)) return;
            try
            {
                if (_cachedAlgoCards != null && _cachedAlgoCards.Count > 1)
                    return;

                long myAccountId = AccountsDB.activeAccount?.id ?? 0;
                var candidateSections = new List<MusicX.Core.Models.Section>();

                // 1) Try recoms and explore endpoints explicitly (never overwrite MainView.CachedExploreSection)
                foreach (var url in new[] { "https://vk.com/audio?section=recoms", "https://vk.ru/audio?section=explore" })
                {
                    try
                    {
                        var catalog = await VK.vkService.GetAudioCatalogAsync(url);
                        var hint = url.Contains("recoms") ? "recoms" : "explore";
                        var sec = MainView.PickTargetSection(catalog?.Catalog, hint);
                        if (sec != null)
                        {
                            if ((sec.Blocks == null || sec.Blocks.Count == 0) && !string.IsNullOrEmpty(sec.Id))
                            {
                                try
                                {
                                    var full = await VK.vkService.GetSectionAsync(sec.Id);
                                    if (full?.Section != null)
                                        sec = full.Section;
                                }
                                catch { }
                            }
                            candidateSections.Add(sec);
                        }
                    }
                    catch { }
                }

                // 2) Also inspect cached explore section read-only
                var cachedExplore = MainView.CachedExploreSection;
                if (cachedExplore != null && !string.Equals(cachedExplore.Title?.Trim(), "Моя музыка", StringComparison.OrdinalIgnoreCase))
                {
                    candidateSections.Add(cachedExplore);
                }

                var prioritizedPlaylists = new List<Playlist>();
                Block? foundMixBlock = null;

                foreach (var sec in candidateSections)
                {
                    if (sec.Blocks == null || sec.Blocks.Count == 0) continue;

                    if (foundMixBlock == null)
                    {
                        foundMixBlock = sec.Blocks.FirstOrDefault(b => b.DataType != null && b.DataType.Contains("mix"));
                    }

                    string lastHeaderText = string.Empty;
                    foreach (var b in sec.Blocks)
                    {
                        string blockText = ((b.Layout?.Title ?? string.Empty) + " " + (b.Layout?.Subtitle ?? string.Empty) + " " + lastHeaderText).ToLowerInvariant();
                        bool isHeader = b.Layout?.Name?.Contains("header", StringComparison.OrdinalIgnoreCase) == true
                            || (b.DataType != null && b.DataType.Contains("header", StringComparison.OrdinalIgnoreCase));

                        if (isHeader)
                        {
                            lastHeaderText = (b.Layout?.Title ?? b.Layout?.Subtitle ?? string.Empty);
                            continue;
                        }

                        bool isAlgoBlock = blockText.Contains("алгоритм") || blockText.Contains("для вас") || blockText.Contains("плейлист дня");
                        bool hasStrictAlgoTitle = b.Playlists != null && b.Playlists.Any(p => IsStrictAlgoTitle(p?.Title));

                        if (!isAlgoBlock && !hasStrictAlgoTitle)
                        {
                            lastHeaderText = string.Empty;
                            continue;
                        }

                        var pls = await ExtractBlockPlaylistsAsync(b);
                        foreach (var pl in pls)
                        {
                            if (pl == null) continue;
                            bool isPersonalUserPlaylist = (myAccountId != 0 && pl.OwnerId == myAccountId && pl.Id > 0);
                            if (isPersonalUserPlaylist) continue;

                            // Strictly keep only VK algorithmic playlists (reject artist albums like Bang, Папа, etc.)
                            if (IsStrictAlgoTitle(pl.Title))
                            {
                                prioritizedPlaylists.Add(pl);
                            }
                        }

                        lastHeaderText = string.Empty;
                    }
                }

                var result = new List<AlgorithmicPlaylistCard>();
                var forYou = CreateForYouCard();

                // Fetch real VK cover & description for "Для вас" playlist (-21)
                if (myAccountId != 0)
                {
                    try
                    {
                        var forYouPl = await Task.Run(() => VK.api.Audio.GetPlaylistById(myAccountId, -21));
                        if (forYouPl != null)
                        {
                            var coverUrl = forYouPl.Photo?.Photo600?.ToString()
                                ?? forYouPl.Photo?.Photo300?.ToString()
                                ?? forYouPl.Photo?.Photo270?.ToString()
                                ?? forYouPl.Photo?.Photo135?.ToString()
                                ?? forYouPl.Photo?.Photo68?.ToString();
                            if (!string.IsNullOrWhiteSpace(coverUrl))
                                forYou.CoverUrl = coverUrl;
                            if (!string.IsNullOrWhiteSpace(forYouPl.Description))
                                forYou.Subtitle = forYouPl.Description;
                        }
                    }
                    catch { }
                }

                result.Add(forYou);

                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { $"{myAccountId}_-21" };
                int gradIdx = 1;

                foreach (var pl in prioritizedPlaylists)
                {
                    if (pl == null) continue;
                    string key = $"{pl.OwnerId}_{pl.Id}";
                    if (!seenIds.Add(key)) continue;

                    if (!string.IsNullOrWhiteSpace(pl.Title) &&
                        pl.Title.Trim().Equals("Для вас", StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(forYou.CoverUrl))
                            forYou.CoverUrl = GetPlaylistCover(pl);
                        if (!string.IsNullOrWhiteSpace(pl.Description))
                            forYou.Subtitle = pl.Description;
                        continue;
                    }

                    result.Add(new AlgorithmicPlaylistCard
                    {
                        Title = string.IsNullOrWhiteSpace(pl.Title) ? "Подборка" : pl.Title,
                        Subtitle = !string.IsNullOrWhiteSpace(pl.Description) ? pl.Description : string.Empty,
                        CoverUrl = GetPlaylistCover(pl),
                        GradientIndex = gradIdx++,
                        PlaylistId = pl.Id,
                        OwnerId = pl.OwnerId,
                        AccessKey = pl.AccessKey,
                        IsForYou = false
                    });

                    if (result.Count >= 14) break;
                }

                if (foundMixBlock != null)
                {
                    _cachedMixBlock = foundMixBlock;
                }
                _cachedAlgoCards = result;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MixPage] PreloadAlgorithmicPlaylists error: {ex.Message}");
            }
            finally
            {
                _preloadLock.Release();
            }
        }

        private static string? GetPlaylistCover(Playlist pl)
        {
            if (pl.Photo != null)
            {
                return pl.Photo.Photo600 ?? pl.Photo.Photo300 ?? pl.Photo.Photo270 ?? pl.Photo.Photo135 ?? pl.Photo.Photo68;
            }
            if (pl.Thumbs != null && pl.Thumbs.Count > 0)
            {
                var t = pl.Thumbs[0];
                return t?.Photo600 ?? t?.Photo300 ?? t?.Photo270 ?? t?.Photo135;
            }
            return null;
        }

        private void AlgoCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Microsoft.UI.Xaml.Controls.Button btn && btn.Tag is AlgorithmicPlaylistCard card)
            {
                if (card.IsForYou)
                {
                    long myId = AccountsDB.activeAccount?.id ?? card.OwnerId;
                    MainView.OpenPlayList(-21, myId);
                }
                else
                {
                    MainView.OpenPlayList(card.PlaylistId, card.OwnerId, card.AccessKey);
                }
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
                MixControlBlock.DataContext = _cachedMixBlock ?? new Block
                {
                    DataType = "audio_stream_mixes",
                    Audio_Stream_Mixes_Ids = new List<string> { "common", "my_music" }
                };
            }
        }
    }
}
