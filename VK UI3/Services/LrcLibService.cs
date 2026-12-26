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
        public string Source { get; set; } = "LRCLIB";
    }

    public static class LrcLibService
    {
        private static readonly HttpClient _httpClient = CreateHttpClient();
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, LrcLibTrack> _cache = new();
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(3.5)
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Velox/1.1.8 (https://github.com/Velox)");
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

            string cacheKey = $"{audioTrack.OwnerId}_{audioTrack.Id}";
            if (_cache.TryGetValue(cacheKey, out var cached))
                return cached;

            // Запускаем LRCLIB exact, LRCLIB search и NetEase ПАРАЛЛЕЛЬНО для минимальной задержки
            var exactTask = (durationSec > 0 && !string.IsNullOrWhiteSpace(primaryArtist) && !string.IsNullOrWhiteSpace(cleanTitle))
                ? GetExactAsync(cleanTitle, primaryArtist, durationSec, token)
                : Task.FromResult<LrcLibTrack>(null);

            var searchTask = (!string.IsNullOrWhiteSpace(primaryArtist) && !string.IsNullOrWhiteSpace(cleanTitle))
                ? SearchQueryAsync(
                    $"track_name={Uri.EscapeDataString(cleanTitle)}&artist_name={Uri.EscapeDataString(primaryArtist)}",
                    durationSec, token)
                : SearchQueryAsync($"q={Uri.EscapeDataString($"{primaryArtist} {cleanTitle}".Trim())}", durationSec, token);

            var netEaseTask = SearchNetEaseAsync(cleanTitle, primaryArtist, durationSec, token);

            await Task.WhenAll(exactTask, searchTask, netEaseTask);

            var exact = exactTask.Result;
            var searched = searchTask.Result;
            var netEase = netEaseTask.Result;

            LrcLibTrack result = null;
            if (!string.IsNullOrWhiteSpace(exact?.SyncedLyrics))
            {
                exact.Source = "LRCLIB";
                result = exact;
            }
            else if (!string.IsNullOrWhiteSpace(searched?.SyncedLyrics))
            {
                searched.Source = "LRCLIB";
                result = searched;
            }
            else if (!string.IsNullOrWhiteSpace(netEase?.SyncedLyrics))
            {
                result = netEase;
            }
            else if (HasLyrics(exact))
            {
                exact.Source = "LRCLIB";
                result = exact;
            }
            else if (HasLyrics(searched))
            {
                searched.Source = "LRCLIB";
                result = searched;
            }
            else if (!string.IsNullOrWhiteSpace(primaryArtist) && !string.IsNullOrWhiteSpace(cleanTitle))
            {
                var ovh = await SearchLyricsOvhAsync(primaryArtist, cleanTitle, token);
                if (HasLyrics(ovh))
                    result = ovh;
            }

            if (result != null)
            {
                _cache[cacheKey] = result;
            }

            return result;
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

        private static async Task<LrcLibTrack> SearchNetEaseAsync(string title, string artist, long targetDurationSec, CancellationToken token)
        {
            try
            {
                string query = $"{artist} {title}".Trim();
                if (string.IsNullOrWhiteSpace(query)) return null;

                using var searchReq = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://music.163.com/api/search/get/web?s={Uri.EscapeDataString(query)}&type=1&limit=5");
                searchReq.Headers.Referrer = new Uri("https://music.163.com/");

                using var searchResp = await _httpClient.SendAsync(searchReq, token);
                if (!searchResp.IsSuccessStatusCode) return null;

                string searchJson = await searchResp.Content.ReadAsStringAsync(token);
                using var searchDoc = JsonDocument.Parse(searchJson);
                if (!searchDoc.RootElement.TryGetProperty("result", out var resultEl) ||
                    !resultEl.TryGetProperty("songs", out var songsEl) ||
                    songsEl.ValueKind != JsonValueKind.Array)
                {
                    return null;
                }

                long bestId = 0;
                double bestDiff = double.MaxValue;
                string bestName = title;
                string bestArtist = artist;

                foreach (var song in songsEl.EnumerateArray())
                {
                    if (!song.TryGetProperty("id", out var idEl)) continue;
                    long id = idEl.GetInt64();
                    double durSec = song.TryGetProperty("duration", out var durEl) ? durEl.GetDouble() / 1000.0 : 0;
                    double diff = (targetDurationSec > 0 && durSec > 0) ? Math.Abs(durSec - targetDurationSec) : 0;
                    if (diff < bestDiff)
                    {
                        bestDiff = diff;
                        bestId = id;
                        bestName = song.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : title;
                        if (song.TryGetProperty("artists", out var artsEl) && artsEl.ValueKind == JsonValueKind.Array && artsEl.GetArrayLength() > 0)
                        {
                            bestArtist = artsEl[0].TryGetProperty("name", out var aNameEl) ? aNameEl.GetString() : artist;
                        }
                    }
                }

                if (bestId <= 0) return null;

                using var lrcReq = new HttpRequestMessage(
                    HttpMethod.Get,
                    $"https://music.163.com/api/song/lyric?os=pc&id={bestId}&lv=-1&tv=-1");
                lrcReq.Headers.Referrer = new Uri("https://music.163.com/");

                using var lrcResp = await _httpClient.SendAsync(lrcReq, token);
                if (!lrcResp.IsSuccessStatusCode) return null;

                string lrcJson = await lrcResp.Content.ReadAsStringAsync(token);
                using var lrcDoc = JsonDocument.Parse(lrcJson);
                if (!lrcDoc.RootElement.TryGetProperty("lrc", out var lrcEl) ||
                    !lrcEl.TryGetProperty("lyric", out var lyricTextEl))
                {
                    return null;
                }

                string lrc = lyricTextEl.GetString();
                if (string.IsNullOrWhiteSpace(lrc) || !Regex.IsMatch(lrc, @"\[\d+:\d+"))
                    return null;

                return new LrcLibTrack
                {
                    Id = bestId,
                    TrackName = bestName,
                    ArtistName = bestArtist,
                    SyncedLyrics = lrc,
                    Source = "NetEase"
                };
            }
            catch
            {
                return null;
            }
        }

        private static async Task<LrcLibTrack> SearchLyricsOvhAsync(string artist, string title, CancellationToken token)
        {
            try
            {
                string url = $"https://api.lyrics.ovh/v1/{Uri.EscapeDataString(artist)}/{Uri.EscapeDataString(title)}";
                using var response = await _httpClient.GetAsync(url, token);
                if (!response.IsSuccessStatusCode) return null;

                string json = await response.Content.ReadAsStringAsync(token);
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.TryGetProperty("lyrics", out var lyricsEl))
                    return null;

                string lyrics = lyricsEl.GetString();
                if (string.IsNullOrWhiteSpace(lyrics))
                    return null;

                return new LrcLibTrack
                {
                    TrackName = title,
                    ArtistName = artist,
                    PlainLyrics = lyrics.Trim(),
                    Source = "Lyrics.ovh"
                };
            }
            catch
            {
                return null;
            }
        }

        public static string CleanTrackTitle(string title)
        {
            if (string.IsNullOrWhiteSpace(title)) return "";
            // Убираем (feat. ...), [prod. ...], (Official Video), (Audio), (Lyrics), (Slowed), (Sped Up)
            string cleaned = Regex.Replace(
                title,
                @"\s*[\(\[]\s*(feat\.?|ft\.?|prod\.?|при уч\.?|official\s*(music\s*)?video|audio|lyrics?|slowed|sped\s*up)[^\)\]]*[\)\]]",
                "",
                RegexOptions.IgnoreCase);
            return cleaned.Trim();
        }
    }
}
