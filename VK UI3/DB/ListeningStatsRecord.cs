using SQLite;
using System;
using System.Collections.Generic;
using System.Linq;

namespace VK_UI3.DB
{
    [Table("ListeningStats")]
    public class ListeningStatsRecord
    {
        [PrimaryKey, AutoIncrement]
        public long Id { get; set; }

        [Indexed]
        public long AudioId { get; set; }

        [Indexed]
        public long OwnerId { get; set; }

        public string Title { get; set; } = string.Empty;

        [Indexed]
        public string Artist { get; set; } = string.Empty;

        public string AlbumTitle { get; set; } = string.Empty;

        public string ThumbnailUrl { get; set; } = string.Empty;

        public long TrackDuration { get; set; }

        /// <summary>
        /// Секунды, прослушанные в этот календарный день
        /// </summary>
        public long ListenedSeconds { get; set; }

        /// <summary>
        /// Количество засчитанных прослушиваний
        /// </summary>
        public int PlayCount { get; set; }

        /// <summary>
        /// Формат даты yyyy-MM-dd для быстрой выборки по дням
        /// </summary>
        [Indexed]
        public string DateString { get; set; } = string.Empty;

        public DateTime LastListenedAt { get; set; } = DateTime.Now;
    }

    public class TrackStatSummary
    {
        public long AudioId { get; set; }
        public long OwnerId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Artist { get; set; } = string.Empty;
        public string ThumbnailUrl { get; set; } = string.Empty;
        public long TrackDuration { get; set; }
        public long TotalSeconds { get; set; }
        public int TotalPlays { get; set; }
        public DateTime LastListenedAt { get; set; }

        public string FormattedTime => ListeningStatsTimeFormatter.FormatSeconds(TotalSeconds);
        public string FormattedPlays => $"{TotalPlays} " + ListeningStatsTimeFormatter.GetDeclension(TotalPlays, "прослушивание", "прослушивания", "прослушиваний");
    }

    public class ArtistStatSummary
    {
        public string Artist { get; set; } = string.Empty;
        public string ThumbnailUrl { get; set; } = string.Empty;
        public long TotalSeconds { get; set; }
        public int TracksCount { get; set; }
        public int TotalPlays { get; set; }

        public string FormattedTime => ListeningStatsTimeFormatter.FormatSeconds(TotalSeconds);
        public string FormattedTracks => $"{TracksCount} " + ListeningStatsTimeFormatter.GetDeclension(TracksCount, "трек", "трека", "треков");
    }

    public static class ListeningStatsTimeFormatter
    {
        public static string FormatSeconds(long totalSeconds)
        {
            if (totalSeconds < 60)
                return $"{totalSeconds} сек";

            var time = TimeSpan.FromSeconds(totalSeconds);
            if (time.TotalHours >= 1)
            {
                int hours = (int)time.TotalHours;
                int minutes = time.Minutes;
                return minutes > 0 ? $"{hours} ч {minutes} мин" : $"{hours} ч";
            }

            int mins = time.Minutes;
            int secs = time.Seconds;
            return secs > 0 ? $"{mins} мин {secs} сек" : $"{mins} мин";
        }

        public static string GetDeclension(int number, string nominative, string genitiveSingular, string genitivePlural)
        {
            number = Math.Abs(number) % 100;
            int n1 = number % 10;
            if (number > 10 && number < 20) return genitivePlural;
            if (n1 > 1 && n1 < 5) return genitiveSingular;
            if (n1 == 1) return nominative;
            return genitivePlural;
        }
    }
}
