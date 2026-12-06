using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using VK_UI3.DB;
using VkNet.Model.Attachments;

namespace VK_UI3.Services
{
    public class TrackStreamInfo
    {
        public string Format { get; set; } = "MP3";
        public int BitrateKbps { get; set; }
        public int SampleRateHz { get; set; }
        public string SourceKind { get; set; } = "Stream";
        public string StreamUrl { get; set; }
    }

    public static class AudioTrackInfoService
    {
        private static readonly ConcurrentDictionary<string, TrackStreamInfo> _cache = new();
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(4) };

        public static bool IsDeveloperMode() =>
            (SettingsTable.GetSetting("developerMode", "0")?.settingValue ?? "0") == "1";

        public static void SetDeveloperMode(bool enabled) =>
            SettingsTable.SetSetting("developerMode", enabled ? "1" : "0");

        private static string Key(long ownerId, long audioId) => $"{ownerId}_{audioId}";

        public static void RecordPlaybackStream(Audio audio, string url, int bitrateKbps = 0, int sampleRateHz = 0, string sourceKind = "Stream")
        {
            if (audio == null) return;
            string format = DetectFormat(audio, url);
            if (bitrateKbps <= 0)
            {
                bitrateKbps = format == "FLAC" ? 1411 : (format == "AAC" ? 256 : 320);
            }

            _cache[Key(audio.OwnerId, audio.Id)] = new TrackStreamInfo
            {
                Format = format,
                BitrateKbps = bitrateKbps,
                SampleRateHz = sampleRateHz > 0 ? sampleRateHz : 44100,
                SourceKind = sourceKind,
                StreamUrl = url
            };
        }

        public static TrackStreamInfo GetKnownInfo(Audio audio)
        {
            if (audio == null) return new TrackStreamInfo();

            string key = Key(audio.OwnerId, audio.Id);
            if (_cache.TryGetValue(key, out var existing))
                return existing;

            string url = audio.Url?.ToString() ?? audio.RawUrl?.ToString() ?? "";
            string format = DetectFormat(audio, url);
            bool cached = TrackCacheManager.IsTrackCached(audio.OwnerId, audio.Id);

            int estBitrate = format == "FLAC" ? 1411 : (format == "AAC" ? 256 : 320);
            if (cached)
            {
                try
                {
                    string path = TrackCacheManager.GetCachedTrackPathAsync(audio.OwnerId, audio.Id).GetAwaiter().GetResult();
                    if (!string.IsNullOrEmpty(path) && File.Exists(path) && audio.Duration > 0)
                    {
                        long bytes = new FileInfo(path).Length;
                        estBitrate = (int)Math.Round((bytes * 8.0) / audio.Duration / 1000.0);
                        if (path.EndsWith(".flac", StringComparison.OrdinalIgnoreCase))
                            format = "FLAC";
                    }
                }
                catch { }
            }

            return new TrackStreamInfo
            {
                Format = format,
                BitrateKbps = estBitrate,
                SampleRateHz = 44100,
                SourceKind = cached ? "Cache" : "VK API",
                StreamUrl = url
            };
        }

        public static async Task<TrackStreamInfo> ProbeBitrateAsync(Audio audio)
        {
            var info = GetKnownInfo(audio);
            if (audio == null || info.SourceKind == "Playback" || string.IsNullOrEmpty(info.StreamUrl))
                return info;

            try
            {
                if (!info.StreamUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase) && audio.Duration > 0 &&
                    info.StreamUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                {
                    using var req = new HttpRequestMessage(HttpMethod.Head, info.StreamUrl);
                    using var resp = await _http.SendAsync(req);
                    if (resp.IsSuccessStatusCode && resp.Content.Headers.ContentLength is long len && len > 0)
                    {
                        int kbps = (int)Math.Round((len * 8.0) / audio.Duration / 1000.0);
                        if (kbps > 32 && kbps < 5000)
                        {
                            info.BitrateKbps = kbps;
                            _cache[Key(audio.OwnerId, audio.Id)] = info;
                        }
                    }
                }
            }
            catch { }

            return info;
        }

        private static string DetectFormat(Audio audio, string url)
        {
            if (audio?.HasFlac == true || (!string.IsNullOrEmpty(url) && url.Contains("flac", StringComparison.OrdinalIgnoreCase)))
                return "FLAC";
            if (!string.IsNullOrEmpty(url) && url.Contains(".m3u8", StringComparison.OrdinalIgnoreCase))
                return "HLS/MP3";
            if (audio?.AacStream != null || (!string.IsNullOrEmpty(url) && url.Contains("aac", StringComparison.OrdinalIgnoreCase)))
                return "AAC";
            return "MP3";
        }
    }
}
