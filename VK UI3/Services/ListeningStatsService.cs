using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.Services.Player;
using Windows.Media.Playback;

namespace VK_UI3.Services
{
    public enum StatsPeriod
    {
        AllTime,
        Month,
        Week,
        Today
    }

    public static class ListeningStatsService
    {
        private static readonly object _lock = new object();
        private static System.Threading.Timer? _tickTimer;
        private static bool _isInitialized = false;

        // Текущий трек и накопленные секунды
        private static long _currentAudioId = 0;
        private static long _currentOwnerId = 0;
        private static string _currentTitle = string.Empty;
        private static string _currentArtist = string.Empty;
        private static string _currentAlbumTitle = string.Empty;
        private static string _currentThumbnailUrl = string.Empty;
        private static long _currentTrackDuration = 0;

        private static long _pendingSeconds = 0;
        private static int _pendingPlays = 0;
        private static long _trackSessionSeconds = 0;
        private static bool _trackPlayCountCredited = false;

        public static event EventHandler? StatsUpdated;

        public static void Initialize()
        {
            lock (_lock)
            {
                if (_isInitialized) return;
                _isInitialized = true;

                // Запускаем таймер с интервалом 1 секунда
                _tickTimer = new System.Threading.Timer(OnTimerTick, null, 1000, 1000);

                // Подписываемся на смену трека
                MediaPlayerService.AudioPlayedChangeEvent += MediaPlayerService_AudioPlayedChangeEvent;
            }
        }

        private static void MediaPlayerService_AudioPlayedChangeEvent(object? sender, EventArgs e)
        {
            // Сохраняем накопленное по предыдущему треку
            FlushPendingStats();

            // Переключаемся на новый трек
            var track = MediaPlayerService.PlayingTrack;
            lock (_lock)
            {
                if (track?.audio != null)
                {
                    _currentAudioId = track.audio.Id;
                    _currentOwnerId = track.audio.OwnerId;
                    _currentTitle = track.audio.Title ?? string.Empty;
                    _currentArtist = track.audio.Artist ?? string.Empty;
                    _currentAlbumTitle = track.audio.Album?.Title ?? string.Empty;
                    _currentThumbnailUrl = GetCoverUrl(track) ?? string.Empty;
                    _currentTrackDuration = track.audio.Duration;
                }
                else
                {
                    _currentAudioId = 0;
                    _currentOwnerId = 0;
                    _currentTitle = string.Empty;
                    _currentArtist = string.Empty;
                    _currentAlbumTitle = string.Empty;
                    _currentThumbnailUrl = string.Empty;
                    _currentTrackDuration = 0;
                }

                _trackSessionSeconds = 0;
                _trackPlayCountCredited = false;
            }
        }

        private static void OnTimerTick(object? state)
        {
            try
            {
                var player = MediaPlayerService.MediaPlayer;
                if (player == null) return;

                // Проверяем, играет ли звук в данный момент
                var session = player.PlaybackSession;
                if (session == null || session.PlaybackState != MediaPlaybackState.Playing)
                    return;

                long audioIdToSave = 0;
                bool shouldFlush = false;

                lock (_lock)
                {
                    if (_currentAudioId == 0)
                    {
                        var track = MediaPlayerService.PlayingTrack;
                        if (track?.audio != null)
                        {
                            _currentAudioId = track.audio.Id;
                            _currentOwnerId = track.audio.OwnerId;
                            _currentTitle = track.audio.Title ?? string.Empty;
                            _currentArtist = track.audio.Artist ?? string.Empty;
                            _currentAlbumTitle = track.audio.Album?.Title ?? string.Empty;
                            _currentThumbnailUrl = GetCoverUrl(track) ?? string.Empty;
                            _currentTrackDuration = track.audio.Duration;
                            _trackSessionSeconds = 0;
                            _trackPlayCountCredited = false;
                        }
                    }

                    if (_currentAudioId == 0) return;

                    _pendingSeconds++;
                    _trackSessionSeconds++;

                    // Если прослушали >= 30 секунд или >= 50% трека — засчитываем полноценное прослушивание
                    long threshold = _currentTrackDuration > 0 ? Math.Min(30, _currentTrackDuration / 2) : 30;
                    if (!_trackPlayCountCredited && _trackSessionSeconds >= threshold)
                    {
                        _trackPlayCountCredited = true;
                        _pendingPlays++;
                    }

                    // Сбрасываем в БД каждые 5 секунд накопления
                    if (_pendingSeconds >= 5)
                    {
                        shouldFlush = true;
                    }
                }

                if (shouldFlush)
                {
                    FlushPendingStats();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] Error on timer tick: {ex.Message}");
            }
        }

        public static void FlushPendingStats()
        {
            long audioId;
            long ownerId;
            string title;
            string artist;
            string albumTitle;
            string thumbUrl;
            long duration;
            long secondsToAdd;
            int playsToAdd;

            lock (_lock)
            {
                if (_pendingSeconds <= 0 && _pendingPlays <= 0)
                    return;

                audioId = _currentAudioId;
                ownerId = _currentOwnerId;
                title = _currentTitle;
                artist = _currentArtist;
                albumTitle = _currentAlbumTitle;
                thumbUrl = _currentThumbnailUrl;
                duration = _currentTrackDuration;

                secondsToAdd = _pendingSeconds;
                playsToAdd = _pendingPlays;

                _pendingSeconds = 0;
                _pendingPlays = 0;
            }

            if (audioId == 0) return;

            Task.Run(() =>
            {
                try
                {
                    var db = DatabaseHandler.getConnect();
                    string today = DateTime.Now.ToString("yyyy-MM-dd");

                    // Ищем существующую запись за сегодня для этого трека
                    var existing = db.Table<ListeningStatsRecord>()
                        .FirstOrDefault(x => x.AudioId == audioId && x.OwnerId == ownerId && x.DateString == today);

                    if (existing != null)
                    {
                        existing.ListenedSeconds += secondsToAdd;
                        existing.PlayCount += playsToAdd;
                        existing.LastListenedAt = DateTime.Now;

                        if (!string.IsNullOrEmpty(title)) existing.Title = title;
                        if (!string.IsNullOrEmpty(artist)) existing.Artist = artist;
                        if (!string.IsNullOrEmpty(thumbUrl)) existing.ThumbnailUrl = thumbUrl;
                        if (duration > 0) existing.TrackDuration = duration;

                        db.Update(existing);
                    }
                    else
                    {
                        var newRecord = new ListeningStatsRecord
                        {
                            AudioId = audioId,
                            OwnerId = ownerId,
                            Title = title,
                            Artist = artist,
                            AlbumTitle = albumTitle,
                            ThumbnailUrl = thumbUrl,
                            TrackDuration = duration,
                            ListenedSeconds = secondsToAdd,
                            PlayCount = playsToAdd,
                            DateString = today,
                            LastListenedAt = DateTime.Now
                        };
                        db.Insert(newRecord);
                    }

                    StatsUpdated?.Invoke(null, EventArgs.Empty);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] DB flush error: {ex.Message}");
                }
            });
        }

        #region Queries

        public static string GetDateFilter(StatsPeriod period)
        {
            var now = DateTime.Now;
            return period switch
            {
                StatsPeriod.Today => now.ToString("yyyy-MM-dd"),
                StatsPeriod.Week => now.AddDays(-7).ToString("yyyy-MM-dd"),
                StatsPeriod.Month => now.AddDays(-30).ToString("yyyy-MM-dd"),
                _ => string.Empty
            };
        }

        public static long GetTotalListeningSeconds(StatsPeriod period)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                string filterDate = GetDateFilter(period);

                string sql = string.IsNullOrEmpty(filterDate)
                    ? "SELECT SUM(ListenedSeconds) FROM ListeningStats"
                    : $"SELECT SUM(ListenedSeconds) FROM ListeningStats WHERE DateString >= '{filterDate}'";

                return db.ExecuteScalar<long>(sql);
            }
            catch { return 0; }
        }

        public static int GetUniqueTracksCount(StatsPeriod period)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                string filterDate = GetDateFilter(period);

                string sql = string.IsNullOrEmpty(filterDate)
                    ? "SELECT COUNT(DISTINCT AudioId) FROM ListeningStats"
                    : $"SELECT COUNT(DISTINCT AudioId) FROM ListeningStats WHERE DateString >= '{filterDate}'";

                return db.ExecuteScalar<int>(sql);
            }
            catch { return 0; }
        }

        public static int GetUniqueArtistsCount(StatsPeriod period)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                string filterDate = GetDateFilter(period);

                string sql = string.IsNullOrEmpty(filterDate)
                    ? "SELECT COUNT(DISTINCT LOWER(Artist)) FROM ListeningStats WHERE Artist != ''"
                    : $"SELECT COUNT(DISTINCT LOWER(Artist)) FROM ListeningStats WHERE DateString >= '{filterDate}' AND Artist != ''";

                return db.ExecuteScalar<int>(sql);
            }
            catch { return 0; }
        }

        public static List<TrackStatSummary> GetTopTracks(StatsPeriod period, int limit = 100)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                string filterDate = GetDateFilter(period);

                string whereClause = string.IsNullOrEmpty(filterDate)
                    ? ""
                    : $"WHERE DateString >= '{filterDate}'";

                string sql = $@"
                    SELECT 
                        AudioId, 
                        OwnerId, 
                        MAX(Title) as Title, 
                        MAX(Artist) as Artist, 
                        MAX(ThumbnailUrl) as ThumbnailUrl, 
                        MAX(TrackDuration) as TrackDuration, 
                        SUM(ListenedSeconds) as TotalSeconds, 
                        SUM(PlayCount) as TotalPlays, 
                        MAX(LastListenedAt) as LastListenedAt
                    FROM ListeningStats
                    {whereClause}
                    GROUP BY AudioId, OwnerId
                    ORDER BY TotalSeconds DESC
                    LIMIT {limit}";

                return db.Query<TrackStatSummary>(sql);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] GetTopTracks error: {ex.Message}");
                return new List<TrackStatSummary>();
            }
        }

        public static List<ArtistStatSummary> GetTopArtists(StatsPeriod period, int limit = 50)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                string filterDate = GetDateFilter(period);

                string whereClause = string.IsNullOrEmpty(filterDate)
                    ? "WHERE Artist != ''"
                    : $"WHERE DateString >= '{filterDate}' AND Artist != ''";

                string sql = $@"
                    SELECT 
                        AudioId,
                        OwnerId,
                        MAX(Artist) as Artist,
                        MAX(ThumbnailUrl) as ThumbnailUrl,
                        SUM(ListenedSeconds) as TotalSeconds,
                        SUM(PlayCount) as TotalPlays
                    FROM ListeningStats
                    {whereClause}
                    GROUP BY AudioId, OwnerId";

                var rows = db.Query<TrackStatSummary>(sql);
                var splitRegex = new System.Text.RegularExpressions.Regex(@"\s*(?:,|&|×|\bfeat\.?|\bft\.?|при\s+уч\.?)\s*", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                var map = new Dictionary<string, (string displayName, long seconds, int plays, HashSet<long> audioIds, string thumbUrl, long bestThumbSeconds)>(StringComparer.OrdinalIgnoreCase);

                foreach (var row in rows)
                {
                    if (string.IsNullOrWhiteSpace(row.Artist)) continue;
                    var parts = splitRegex.Split(row.Artist)
                        .Select(p => p.Trim())
                        .Where(p => p.Length > 0)
                        .Distinct(StringComparer.OrdinalIgnoreCase);

                    foreach (var name in parts)
                    {
                        if (!map.TryGetValue(name, out var entry))
                        {
                            entry = (name, 0, 0, new HashSet<long>(), "", -1);
                        }
                        entry.seconds += row.TotalSeconds;
                        entry.plays += row.TotalPlays;
                        entry.audioIds.Add(row.AudioId);
                        if (!string.IsNullOrWhiteSpace(row.ThumbnailUrl) && row.TotalSeconds > entry.bestThumbSeconds)
                        {
                            entry.thumbUrl = row.ThumbnailUrl;
                            entry.bestThumbSeconds = row.TotalSeconds;
                        }
                        map[name] = entry;
                    }
                }

                return map.Values
                    .OrderByDescending(v => v.seconds)
                    .Take(limit)
                    .Select(v => new ArtistStatSummary
                    {
                        Artist = v.displayName,
                        ThumbnailUrl = v.thumbUrl,
                        TotalSeconds = v.seconds,
                        TracksCount = v.audioIds.Count,
                        TotalPlays = v.plays
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] GetTopArtists error: {ex.Message}");
                return new List<ArtistStatSummary>();
            }
        }

        public static List<TrackStatSummary> GetForgottenHits(int minSeconds = 120, int olderThanDays = 30, int limit = 50)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                string cutoffDate = DateTime.Now.AddDays(-olderThanDays).ToString("yyyy-MM-dd");

                string sql = $@"
                    SELECT 
                        AudioId, 
                        OwnerId, 
                        MAX(Title) as Title, 
                        MAX(Artist) as Artist, 
                        MAX(AlbumTitle) as AlbumTitle, 
                        MAX(ThumbnailUrl) as ThumbnailUrl, 
                        MAX(TrackDuration) as TrackDuration,
                        SUM(ListenedSeconds) as TotalSeconds, 
                        SUM(PlayCount) as TotalPlays
                    FROM ListeningStats
                    GROUP BY AudioId, OwnerId
                    HAVING MAX(DateString) < '{cutoffDate}' AND SUM(ListenedSeconds) >= {minSeconds}
                    ORDER BY TotalSeconds DESC
                    LIMIT {limit}";

                return db.Query<TrackStatSummary>(sql);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] GetForgottenHits error: {ex.Message}");
                return new List<TrackStatSummary>();
            }
        }

        [SQLite.Table("DevTestSmartStats")]
        private class DevTestSmartStatsRecord
        {
            [SQLite.PrimaryKey, SQLite.AutoIncrement]
            public int Id { get; set; }
            public long AudioId { get; set; }
            public long OwnerId { get; set; }
            public string Title { get; set; } = string.Empty;
            public string Artist { get; set; } = string.Empty;
            public string AlbumTitle { get; set; } = string.Empty;
            public string ThumbnailUrl { get; set; } = string.Empty;
            public long TrackDuration { get; set; }
            public long ListenedSeconds { get; set; }
            public int PlayCount { get; set; }
            public string DateString { get; set; } = string.Empty;
            public DateTime LastListenedAt { get; set; }
        }

        public static List<TrackStatSummary> GetDevTestSmartTracks(bool forgotten)
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                db.CreateTable<DevTestSmartStatsRecord>();
                string cutoffDate = DateTime.Now.AddDays(-30).ToString("yyyy-MM-dd");
                string cond = forgotten ? $"DateString < '{cutoffDate}'" : $"DateString >= '{cutoffDate}'";
                string sql = $@"
                    SELECT AudioId, OwnerId, MAX(Title) as Title, MAX(Artist) as Artist,
                           MAX(AlbumTitle) as AlbumTitle, MAX(ThumbnailUrl) as ThumbnailUrl,
                           MAX(TrackDuration) as TrackDuration, SUM(ListenedSeconds) as TotalSeconds,
                           SUM(PlayCount) as TotalPlays
                    FROM DevTestSmartStats
                    WHERE {cond}
                    GROUP BY AudioId, OwnerId
                    ORDER BY TotalSeconds DESC";
                return db.Query<TrackStatSummary>(sql);
            }
            catch
            {
                return new List<TrackStatSummary>();
            }
        }

        public static int SeedDevTestSmartStats()
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                db.CreateTable<DevTestSmartStatsRecord>();
                db.Execute("DELETE FROM DevTestSmartStats");

                var sourceTracks = MediaPlayerService.iVKGetAudio?.listAudio?
                    .Where(t => t?.audio != null)
                    .OrderBy(_ => Random.Shared.Next())
                    .Take(10)
                    .ToList();

                int inserted = 0;
                string recentDate = DateTime.Now.AddDays(-Random.Shared.Next(1, 5)).ToString("yyyy-MM-dd");
                string oldDate = DateTime.Now.AddDays(-Random.Shared.Next(35, 65)).ToString("yyyy-MM-dd");

                if (sourceTracks != null && sourceTracks.Count >= 2)
                {
                    int half = Math.Max(1, sourceTracks.Count / 2);
                    for (int i = 0; i < sourceTracks.Count; i++)
                    {
                        var a = sourceTracks[i].audio;
                        bool isOld = i >= half;
                        string dateStr = isOld ? oldDate : recentDate;

                        db.Insert(new DevTestSmartStatsRecord
                        {
                            AudioId = a.Id,
                            OwnerId = a.OwnerId,
                            Title = a.Title ?? "Test Track",
                            Artist = a.Artist ?? "Test Artist",
                            AlbumTitle = "[DevTest]",
                            ThumbnailUrl = GetCoverUrl(sourceTracks[i]) ?? "",
                            TrackDuration = a.Duration > 0 ? a.Duration : 180,
                            ListenedSeconds = (10 - i) * 180 + Random.Shared.Next(30, 150),
                            PlayCount = (10 - i) + Random.Shared.Next(2, 6),
                            DateString = dateStr,
                            LastListenedAt = isOld ? DateTime.Now.AddDays(-45) : DateTime.Now.AddDays(-2)
                        });
                        inserted++;
                    }
                }
                else
                {
                    // Фолбэк, если библиотека ещё не загружена
                    for (int i = 1; i <= 6; i++)
                    {
                        bool isOld = i > 3;
                        string dateStr = isOld ? oldDate : recentDate;
                        long testId = 900000 + i;
                        db.Insert(new DevTestSmartStatsRecord
                        {
                            AudioId = testId,
                            OwnerId = -1,
                            Title = isOld ? $"Забытый тестовый хит #{i - 3}" : $"Хит на повторе #{i}",
                            Artist = "Velox Dev Test",
                            AlbumTitle = "[DevTest]",
                            ThumbnailUrl = "",
                            TrackDuration = 195,
                            ListenedSeconds = 600 + i * 90 + Random.Shared.Next(20, 120),
                            PlayCount = 5 + i,
                            DateString = dateStr,
                            LastListenedAt = isOld ? DateTime.Now.AddDays(-45) : DateTime.Now.AddDays(-2)
                        });
                        inserted++;
                    }
                }

                return inserted;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] SeedDevTestSmartStats error: {ex.Message}");
                return 0;
            }
        }

        public static void ClearAllStats()
        {
            try
            {
                var db = DatabaseHandler.getConnect();
                db.Execute("DELETE FROM ListeningStats WHERE AlbumTitle = '[DevTest]'");
                StatsUpdated?.Invoke(null, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] ClearAllStats error: {ex.Message}");
            }
        }

        public sealed class ListeningInsights
        {
            public int StreakDays { get; set; }
            public long AvgSecondsPerDay { get; set; }
            public string MoodLabel { get; set; } = "—";
            public string PeakHourLabel { get; set; } = "—";
            public string TopStyleLabel { get; set; } = "Разное";
            public long[] WeekdaySeconds { get; set; } = new long[7]; // Пн..Вс
            public string ActiveDayLabel { get; set; } = "—";
        }

        public static ListeningInsights GetListeningInsights(StatsPeriod period)
        {
            var result = new ListeningInsights();
            try
            {
                var db = DatabaseHandler.getConnect();
                string filterDate = GetDateFilter(period);
                string whereClause = string.IsNullOrEmpty(filterDate)
                    ? ""
                    : $"WHERE DateString >= '{filterDate}'";

                var records = db.Query<ListeningStatsRecord>($"SELECT * FROM ListeningStats {whereClause}");
                if (records.Count == 0) return result;

                var byDate = new Dictionary<string, long>();
                var byHour = new long[24];
                var styles = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

                foreach (var r in records)
                {
                    if (!string.IsNullOrEmpty(r.DateString))
                    {
                        byDate[r.DateString] = byDate.GetValueOrDefault(r.DateString) + r.ListenedSeconds;
                        if (DateTime.TryParse(r.DateString, out var dt))
                        {
                            int dow = ((int)dt.DayOfWeek + 6) % 7; // Mon=0..Sun=6
                            result.WeekdaySeconds[dow] += r.ListenedSeconds;
                        }
                    }

                    int hour = r.LastListenedAt.Hour;
                    if (hour >= 0 && hour < 24) byHour[hour] += r.ListenedSeconds;

                    string title = (r.Title ?? "").ToLowerInvariant();
                    string style =
                        (title.Contains("slowed") || title.Contains("sped up") || title.Contains("speed up") || title.Contains("reverb")) ? "Slowed / Sped Up" :
                        (title.Contains("phonk") || title.Contains("фонк") || title.Contains("drift") || title.Contains("montagem")) ? "Phonk / Drift" :
                        (title.Contains("hardtekk") || title.Contains("techno") || title.Contains("rave") || title.Contains("tek")) ? "Hardtekk / Techno" :
                        (title.Contains("remix") || title.Contains("ремикс") || title.Contains("mashup") || title.Contains("bass")) ? "Remix / Bass" :
                        (title.Contains("chill") || title.Contains("lofi") || title.Contains("lo-fi") || title.Contains("acoustic")) ? "Chill / Lo-Fi" :
                        "Основной вайб";
                    styles[style] = styles.GetValueOrDefault(style) + r.ListenedSeconds;
                }

                // Avg per active day
                if (byDate.Count > 0)
                {
                    result.AvgSecondsPerDay = byDate.Values.Sum() / byDate.Count;
                }

                // Streak (consecutive days ending today or yesterday)
                var allDates = db.Query<ListeningStatsRecord>("SELECT DISTINCT DateString FROM ListeningStats")
                    .Select(x => DateTime.TryParse(x.DateString, out var d) ? d.Date : (DateTime?)null)
                    .Where(d => d.HasValue)
                    .Select(d => d!.Value)
                    .ToHashSet();

                int streak = 0;
                var cursor = DateTime.Now.Date;
                if (!allDates.Contains(cursor)) cursor = cursor.AddDays(-1);
                while (allDates.Contains(cursor))
                {
                    streak++;
                    cursor = cursor.AddDays(-1);
                }
                result.StreakDays = streak;

                // Peak hour & Mood
                int peakHour = 0;
                long peakSec = -1;
                for (int h = 0; h < 24; h++)
                {
                    if (byHour[h] > peakSec)
                    {
                        peakSec = byHour[h];
                        peakHour = h;
                    }
                }
                result.PeakHourLabel = $"{peakHour:00}:00–{(peakHour + 1) % 24:00}:00";
                result.MoodLabel = peakHour switch
                {
                    >= 0 and < 6 => "Ночной слушатель",
                    >= 6 and < 12 => "Утренний драйв",
                    >= 12 and < 18 => "Дневной поток",
                    _ => "Вечерний вайб"
                };

                // Most active weekday
                string[] dayNames = { "Понедельник", "Вторник", "Среда", "Четверг", "Пятница", "Суббота", "Воскресенье" };
                int bestDow = 0;
                for (int i = 1; i < 7; i++)
                {
                    if (result.WeekdaySeconds[i] > result.WeekdaySeconds[bestDow]) bestDow = i;
                }
                result.ActiveDayLabel = dayNames[bestDow];

                // Top style
                var topStyle = styles.OrderByDescending(kv => kv.Value).FirstOrDefault();
                result.TopStyleLabel = !string.IsNullOrEmpty(topStyle.Key) ? topStyle.Key : "Основной вайб";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ListeningStatsService] GetListeningInsights error: {ex.Message}");
            }
            return result;
        }

        #endregion

        private static string? GetCoverUrl(ExtendedAudio track)
        {
            if (track?.audio == null) return null;

            if (track.audio.Album?.Thumb != null)
            {
                var url = track.audio.Album.Thumb.Photo300
                    ?? track.audio.Album.Thumb.Photo600
                    ?? track.audio.Album.Thumb.Photo270
                    ?? track.audio.Album.Thumb.Photo1200
                    ?? track.audio.Album.Thumb.Photo68
                    ?? track.audio.Album.Thumb.Photo34;
                if (!string.IsNullOrEmpty(url)) return url;
            }

            if (track.audio.Thumb != null)
            {
                var url = track.audio.Thumb.Photo300
                    ?? track.audio.Thumb.Photo600
                    ?? track.audio.Thumb.Photo270
                    ?? track.audio.Thumb.Photo1200
                    ?? track.audio.Thumb.Photo68
                    ?? track.audio.Thumb.Photo34;
                if (!string.IsNullOrEmpty(url)) return url;
            }

            return null;
        }
    }
}
