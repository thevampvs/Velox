using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.IO;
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
    public sealed partial class SmartLibraryPage : Microsoft.UI.Xaml.Controls.Page
    {
        private SimplePlaylistProvider _currentProvider;
        private bool _hasLoadedOnce = false;
        private readonly Dictionary<int, (string subtitle, List<Audio> audios)> _tabCache = new();

        public SmartLibraryPage()
        {
            this.InitializeComponent();
            this.Loaded += SmartLibraryPage_Loaded;
        }

        private async void SmartLibraryPage_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_hasLoadedOnce)
            {
                _hasLoadedOnce = true;
                await LoadActiveTabAsync(forceRefresh: false);
            }
        }

        private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
        {
            await LoadActiveTabAsync(forceRefresh: true);
        }

        private async void Tab_Checked(object sender, RoutedEventArgs e)
        {
            if (!this.IsLoaded) return;
            await LoadActiveTabAsync(forceRefresh: false);
        }

        private int GetActiveTabIndex()
        {
            if (TabOnRepeat.IsChecked == true) return 1;
            if (TabForgotten.IsChecked == true) return 2;
            return 0;
        }

        private async Task LoadActiveTabAsync(bool forceRefresh = false)
        {
            int tabIndex = GetActiveTabIndex();
            if (!forceRefresh && _tabCache.TryGetValue(tabIndex, out var cachedTab))
            {
                SubtitleText.Text = cachedTab.subtitle;
                EmptyStatePanel.Visibility = cachedTab.audios.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (cachedTab.audios.Count > 0)
                {
                    _currentProvider = new SimplePlaylistProvider(cachedTab.audios, DispatcherQueue);
                    TracksListView.ItemsSource = _currentProvider.listAudio;
                    PlayAllBtn.Visibility = Visibility.Visible;
                }
                else
                {
                    TracksListView.ItemsSource = null;
                    PlayAllBtn.Visibility = Visibility.Collapsed;
                }
                return;
            }

            LoadingRing.IsActive = true;
            EmptyStatePanel.Visibility = Visibility.Collapsed;
            PlayAllBtn.Visibility = Visibility.Collapsed;
            TracksListView.ItemsSource = null;

            try
            {
                List<Audio> audios = new();

                if (TabCache.IsChecked == true)
                {
                    var cached = TrackCacheManager.GetCachedTracks();
                    long totalBytes = cached.Sum(c => c.SizeBytes);
                    SubtitleText.Text = $"Треков в кеше: {cached.Count} • Занято {totalBytes / (1024.0 * 1024.0):F1} МБ";

                    audios = await ResolveAudiosAsync(
                        cached.Select(c => (c.OwnerId, c.AudioId, (string)null, (string)null, 0L, c.FilePath)).ToList());

                    if (audios.Count == 0)
                    {
                        EmptyStateText.Text = "В кеше пока нет треков. Включите кеширование в настройках и послушайте музыку.";
                    }
                }
                else if (TabOnRepeat.IsChecked == true)
                {
                    var topWeek = ListeningStatsService.GetTopTracks(StatsPeriod.Week, 50)
                        .Concat(ListeningStatsService.GetDevTestSmartTracks(forgotten: false))
                        .GroupBy(t => $"{t.OwnerId}_{t.AudioId}")
                        .Select(g => g.First())
                        .ToList();
                    SubtitleText.Text = $"Ваши главные треки за последние 7 дней ({topWeek.Count})";

                    audios = await ResolveAudiosAsync(
                        topWeek.Select(t => (t.OwnerId, t.AudioId, t.Title, t.Artist, t.TrackDuration, (string)null)).ToList());

                    if (audios.Count == 0)
                    {
                        EmptyStateText.Text = "Недостаточно данных за последнюю неделю. Послушайте музыку или сгенерируйте тест в режиме разработчика.";
                    }
                }
                else if (TabForgotten.IsChecked == true)
                {
                    var forgotten = ListeningStatsService.GetForgottenHits(120, 30, 50)
                        .Concat(ListeningStatsService.GetDevTestSmartTracks(forgotten: true))
                        .GroupBy(t => $"{t.OwnerId}_{t.AudioId}")
                        .Select(g => g.First())
                        .ToList();
                    SubtitleText.Text = $"Любимые треки, которые вы не включали больше 30 дней ({forgotten.Count})";

                    audios = await ResolveAudiosAsync(
                        forgotten.Select(t => (t.OwnerId, t.AudioId, t.Title, t.Artist, t.TrackDuration, (string)null)).ToList());

                    if (audios.Count == 0)
                    {
                        EmptyStateText.Text = "Забытых хитов пока нет. В режиме разработчика можно сгенерировать тестовые данные.";
                    }
                }

                _tabCache[tabIndex] = (SubtitleText.Text, audios);

                if (audios.Count > 0)
                {
                    _currentProvider = new SimplePlaylistProvider(audios, DispatcherQueue);
                    TracksListView.ItemsSource = _currentProvider.listAudio;
                    PlayAllBtn.Visibility = Visibility.Visible;
                }
                else
                {
                    EmptyStatePanel.Visibility = Visibility.Visible;
                }
            }
            catch (Exception ex)
            {
                EmptyStateText.Text = $"Ошибка загрузки: {ex.Message}";
                EmptyStatePanel.Visibility = Visibility.Visible;
            }
            finally
            {
                LoadingRing.IsActive = false;
            }
        }

        private async Task<List<Audio>> ResolveAudiosAsync(
            List<(long ownerId, long audioId, string title, string artist, long duration, string localPath)> items)
        {
            var result = new List<Audio>();
            if (items == null || items.Count == 0) return result;

            // Пробуем подтянуть метаданные и URL из VK API (если есть сеть)
            var vkMap = new Dictionary<string, Audio>();
            try
            {
                var ids = items
                    .Where(x => x.ownerId != 0 && x.audioId != 0 && x.ownerId != -1)
                    .Select(x => $"{x.ownerId}_{x.audioId}")
                    .Distinct()
                    .Take(100)
                    .ToList();

                if (ids.Count > 0)
                {
                    var vkAudios = await VK.api.Audio.GetByIdAsync(ids);
                    if (vkAudios != null)
                    {
                        foreach (var a in vkAudios)
                        {
                            vkMap[$"{a.OwnerId}_{a.Id}"] = a;
                        }
                    }
                }
            }
            catch { }

            // Загружаем локальную БД статистики для оффлайн-метаданных кеша
            Dictionary<string, ListeningStatsRecord> statsMap = new();
            try
            {
                var db = DatabaseHandler.getConnect();
                foreach (var rec in db.Table<ListeningStatsRecord>().ToList())
                {
                    statsMap[$"{rec.OwnerId}_{rec.AudioId}"] = rec;
                }
            }
            catch { }

            foreach (var item in items)
            {
                string key = $"{item.ownerId}_{item.audioId}";
                if (vkMap.TryGetValue(key, out var vkAudio))
                {
                    result.Add(vkAudio);
                    continue;
                }

                // Оффлайн / тестовый фолбэк
                string title = item.title;
                string artist = item.artist;
                int dur = (int)item.duration;

                if (string.IsNullOrEmpty(title) && statsMap.TryGetValue(key, out var st))
                {
                    title = st.Title;
                    artist = st.Artist;
                    if (dur <= 0) dur = (int)st.TrackDuration;
                }

                if (string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(item.localPath) && File.Exists(item.localPath))
                {
                    title = Path.GetFileNameWithoutExtension(item.localPath);
                    artist = "Оффлайн-кеш";
                }

                var offlineAudio = new Audio
                {
                    OwnerId = item.ownerId,
                    Id = item.audioId,
                    Title = string.IsNullOrEmpty(title) ? $"Трек {item.audioId}" : title,
                    Artist = string.IsNullOrEmpty(artist) ? "Неизвестный исполнитель" : artist,
                    Duration = dur > 0 ? dur : 180
                };

                if (!string.IsNullOrEmpty(item.localPath) && File.Exists(item.localPath))
                {
                    offlineAudio.Url = new Uri("file:///" + item.localPath.Replace('\\', '/'));
                }

                result.Add(offlineAudio);
            }

            return result;
        }

        private void PlayAllBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_currentProvider != null && _currentProvider.listAudio.Count > 0)
            {
                _currentProvider.currentTrack = 0;
                MediaPlayerService.PlayList(_currentProvider);
            }
        }

        private class SimplePlaylistProvider : IVKGetAudio
        {
            public SimplePlaylistProvider(List<Audio> audios, Microsoft.UI.Dispatching.DispatcherQueue dispatcher)
                : base(dispatcher)
            {
                itsAll = true;
                foreach (var a in audios)
                {
                    listAudio.Add(new ExtendedAudio(a, this));
                }
            }

            public override void GetTracks()
            {
                itsAll = true;
            }

            public override long? getCount() => listAudio.Count;

            public override Uri getPhoto() => null;

            public override string getName() => "Умная подборка";

            public override List<string> getPhotosList() => new List<string>();
        }
    }
}
