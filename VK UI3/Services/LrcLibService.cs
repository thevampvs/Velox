using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace VK_UI3.Services
{
    public class LrcLibTrack
    {
        public long Id { get; set; }
        public string TrackName { get; set; }
        public string ArtistName { get; set; }
        public string AlbumName { get; set; }
        public double Duration { get; set; }
        public bool Instrumental { get; set; }
        public string PlainLyrics { get; set; }
        public string SyncedLyrics { get; set; }
    }

    public static class LrcLibService
    {
        private static readonly HttpClient _httpClient = CreateHttpClient();
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(8)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Velox/1.1.1 (https://github.com/Velox)");
            return client;
        }

        public static async Task<LrcLibTrack> SearchLyricsAsync(VkNet.Model.Attachments.Audio audioTrack, CancellationToken token = default)
        {
            if (audioTrack == null) return null;

            string rawArtist = audioTrack.MainArtists?.FirstOrDefault()?.Name ?? audioTrack.Artist ?? "";
            string primaryArtist = CleanArtistName(rawArtist);
            string rawTitle = audioTrack.Title ?? "";
            string cleanTitle = CleanTrackTitle(rawTitle);
            long durationSec = audioTrack.Duration;

            if (string.IsNullOrWhiteSpace(cleanTitle) && string.IsNullOrWhiteSpace(primaryArtist))
                return null;

            // 1. Точный запрос /api/get с длительностью (если известна)
            if (durationSec > 0 && !string.IsNullOrWhiteSpace(primaryArtist) && !string.IsNullOrWhiteSpace(cleanTitle))
            {
                var exact = await GetExactAsync(cleanTitle, primaryArtist, durationSec, token);
                if (HasLyrics(exact)) return exact;
            }

            // 2. Поиск по очищенному названию и основному артисту
            if (!string.IsNullOrWhiteSpace(primaryArtist) && !string.IsNullOrWhiteSpace(cleanTitle))
            {
                var res = await SearchQueryAsync(
                    $"track_name={Uri.EscapeDataString(cleanTitle)}&artist_name={Uri.EscapeDataString(primaryArtist)}",
                    durationSec, token);
                if (HasLyrics(res)) return res;
            }

            // 3. Поиск с оригинальным названием (если в нём были скобки/версия)
            if (!string.Equals(rawTitle.Trim(), cleanTitle, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(primaryArtist))
            {
                var res = await SearchQueryAsync(
                    $"track_name={Uri.EscapeDataString(rawTitle.Trim())}&artist_name={Uri.EscapeDataString(primaryArtist)}",
                    durationSec, token);
                if (HasLyrics(res)) return res;
            }

            // 4. Поиск с оригинальной строкой артиста
            if (!string.Equals(rawArtist.Trim(), primaryArtist, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(rawArtist))
            {
                var res = await SearchQueryAsync(
                    $"track_name={Uri.EscapeDataString(cleanTitle)}&artist_name={Uri.EscapeDataString(rawArtist.Trim())}",
                    durationSec, token);
                if (HasLyrics(res)) return res;
            }

            // 5. Fallback: общий текстовый поиск q
            string q = $"{primaryArtist} {cleanTitle}".Trim();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var res = await SearchQueryAsync($"q={Uri.EscapeDataString(q)}", durationSec, token);
                if (HasLyrics(res)) return res;
            }

            return null;
        }

        private static bool HasLyrics(LrcLibTrack t) =>
            t != null && (!string.IsNullOrWhiteSpace(t.SyncedLyrics) || !string.IsNullOrWhiteSpace(t.PlainLyrics));

        private static async Task<LrcLibTrack> GetExactAsync(string title, string artist, long durationSec, CancellationToken token)
        {
            try
            {
                string url = $"https://lrclib.net/api/get?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}&duration={durationSec}";
                using var response = await _httpClient.GetAsync(url, token);
                if (!response.IsSuccessStatusCode) return null;

                string json = await response.Content.ReadAsStringAsync(token);
                return JsonSerializer.Deserialize<LrcLibTrack>(json, _jsonOptions);
            }
            catch
            {
                return null;
            }
        }

        private static async Task<LrcLibTrack> SearchQueryAsync(string queryString, long targetDurationSec, CancellationToken token)
        {
            try
            {
                string url = $"https://lrclib.net/api/search?{queryString}";
                using var response = await _httpClient.GetAsync(url, token);
                if (!response.IsSuccessStatusCode) return null;

                string json = await response.Content.ReadAsStringAsync(token);
                var results = JsonSerializer.Deserialize<List<LrcLibTrack>>(json, _jsonOptions);
                if (results == null || results.Count == 0) return null;

                var withLyrics = results.Where(HasLyrics).ToList();
                if (withLyrics.Count == 0) return null;

                // Приоритет: сначала синхронизированные тексты, затем ближайшая длительность к треку
                return withLyrics
                    .OrderByDescending(r => !string.IsNullOrWhiteSpace(r.SyncedLyrics))
                    .ThenBy(r => targetDurationSec > 0 && r.Duration > 0
                        ? Math.Abs(r.Duration - targetDurationSec)
                        : 0)
                    .FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        public static string CleanArtistName(string artist)
        {
            if (string.IsNullOrWhiteSpace(artist)) return "";
            var parts = artist.Split(new[] { ',', '/', '&', '×' }, StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0] : artist;
            first = Regex.Replace(first, @"\s+(feat\.?|ft\.?|при уч\.?)\s+.*$", "", RegexOptions.IgnoreCase);
            return first.Trim();
        }

        public static string CleanTrackTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            // Убираем (feat. ...), [prod. ...], (prod. by ...)
            string cleaned = Regex.Replace(title, @"\s*[\(\[]\s*(feat\.?|ft\.?|prod\.?|при уч\.?)[^\)\]]*[\)\]]", "", RegexOptions.IgnoreCase);
            return cleaned.Trim();
        }
    }
}
