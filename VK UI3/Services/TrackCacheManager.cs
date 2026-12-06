using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;

namespace VK_UI3.Services
{
    /// <summary>
    /// Информация о кешированном треке.
    /// </summary>
    public class CachedTrackInfo
    {
        public long OwnerId { get; set; }
        public long AudioId { get; set; }
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public long SizeBytes { get; set; }
        public DateTime CachedDate { get; set; }
    }

    /// <summary>
    /// Сервис для кеширования аудио-треков (MP3) на диск.
    /// Треки сохраняются в %APPDATA%/Velox/tracksCache/.
    /// Имя файла: {OwnerID}_{AudioID}.mp3
    /// </summary>
    public static class TrackCacheManager
    {
        private const string CACHE_SUBDIR = "tracksCache";

        private static readonly string _cacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Velox",
            CACHE_SUBDIR);

        private static readonly HttpClient _httpClient = new HttpClient();
        // Разрешаем до 3 одновременных скачиваний треков
        private static readonly SemaphoreSlim _downloadSemaphore = new SemaphoreSlim(3, 3);
        private static readonly ConcurrentDictionary<string, byte> _cachedTrackKeys = new(StringComparer.OrdinalIgnoreCase);
        private static readonly object _indexLock = new();
        private static volatile bool _indexInitialized = false;

        private static void EnsureIndexInitialized()
        {
            if (_indexInitialized)
                return;

            lock (_indexLock)
            {
                if (_indexInitialized)
                    return;

                try
                {
                    if (Directory.Exists(_cacheDir))
                    {
                        foreach (var filePath in Directory.EnumerateFiles(_cacheDir))
                        {
                            var ext = Path.GetExtension(filePath);
                            if (ext.Equals(".mp3", StringComparison.OrdinalIgnoreCase) ||
                                ext.Equals(".flac", StringComparison.OrdinalIgnoreCase))
                            {
                                var key = Path.GetFileNameWithoutExtension(filePath);
                                if (!string.IsNullOrEmpty(key))
                                {
                                    _cachedTrackKeys.TryAdd(key, 0);
                                }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    _indexInitialized = true;
                }
            }
        }

        /// <summary>
        /// Возвращает путь к директории кеша треков.
        /// </summary>
        public static string GetCacheDirectory() => _cacheDir;

        /// <summary>
        /// Возвращает полный путь к файлу кеша для указанного трека.
        /// </summary>
        public static string GetCachedFilePath(long ownerId, long audioId, bool isFlac = false)
        {
            return Path.Combine(_cacheDir, $"{ownerId}_{audioId}" + (isFlac ? ".flac" : ".mp3"));
        }

        /// <summary>
        /// Проверяет, существует ли трек в кеше (в формате flac или mp3).
        /// </summary>
        public static bool IsTrackCached(long ownerId, long audioId)
        {
            EnsureIndexInitialized();
            return _cachedTrackKeys.ContainsKey($"{ownerId}_{audioId}");
        }

        /// <summary>
        /// Возвращает путь к кешированному треку, если он существует (предпочитая flac).
        /// Иначе возвращает null.
        /// </summary>
        public static Task<string?> GetCachedTrackPathAsync(long ownerId, long audioId)
        {
            string cacheDir = GetCacheDirectory();
            string flacPath = Path.Combine(cacheDir, $"{ownerId}_{audioId}.flac");
            if (File.Exists(flacPath))
            {
                return Task.FromResult<string?>(flacPath);
            }
            string mp3Path = Path.Combine(cacheDir, $"{ownerId}_{audioId}.mp3");
            if (File.Exists(mp3Path))
            {
                return Task.FromResult<string?>(mp3Path);
            }
            return Task.FromResult<string?>(null);
        }

        /// <summary>
        /// Скачивает трек в кеш. Если файл уже существует — пропускает.
        /// Потокобезопасно — использует SemaphoreSlim для синхронизации.
        /// </summary>
        public static async Task CacheTrackAsync(Uri trackUrl, long ownerId, long audioId)
        {
            // Проверяем URL на null
            if (trackUrl == null)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Cannot cache track {ownerId}_{audioId}: URL is null");
                return;
            }

            bool isFlac = trackUrl.ToString().Contains("type=3") || trackUrl.ToString().EndsWith(".flac", StringComparison.OrdinalIgnoreCase);
            string filePath = GetCachedFilePath(ownerId, audioId, isFlac);

            // Если уже в кеше — ничего не делаем
            if (IsTrackCached(ownerId, audioId))
                return;

            await _downloadSemaphore.WaitAsync();
            try
            {
                // Повторная проверка после захвата семафора
                if (IsTrackCached(ownerId, audioId))
                    return;

                // Создаём директорию, если её нет
                string cacheDir = GetCacheDirectory();
                if (!Directory.Exists(cacheDir))
                    Directory.CreateDirectory(cacheDir);

                System.Diagnostics.Debug.WriteLine($"[TrackCache] Downloading track {ownerId}_{audioId} from {trackUrl}");

                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
                using (var response = await _httpClient.GetAsync(trackUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token))
                {
                    response.EnsureSuccessStatusCode();

                    using (var stream = await response.Content.ReadAsStreamAsync())
                    using (var fileStream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        await stream.CopyToAsync(fileStream);
                    }
                }

                System.Diagnostics.Debug.WriteLine($"[TrackCache] Successfully cached track {ownerId}_{audioId}");
                EnsureIndexInitialized();
                _cachedTrackKeys.TryAdd($"{ownerId}_{audioId}", 0);

                // После сохранения проверяем лимит кеша
                int maxSizeMb = CacheSettingsManager.GetTrackCacheMaxSizeMb();
                EnforceCacheSizeLimit(maxSizeMb);
            }
            catch (OperationCanceledException)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Timeout downloading track {ownerId}_{audioId}");
                if (File.Exists(filePath))
                {
                    try { File.Delete(filePath); } catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Failed to cache track {ownerId}_{audioId}: {ex.Message}");
                // Если файл был частично записан — удаляем
                if (File.Exists(filePath))
                {
                    try { File.Delete(filePath); } catch { }
                }
            }
            finally
            {
                _downloadSemaphore.Release();
            }
        }

        /// <summary>
        /// Кеширует трек в фоне (fire-and-forget). Используется для сохранения трека
        /// сразу после начала проигрывания, без ожидания завершения.
        /// </summary>
        public static async void CacheTrackInBackground(Uri trackUrl, long ownerId, long audioId)
        {
            try
            {
                await CacheTrackAsync(trackUrl, ownerId, audioId);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Background cache failed for track {ownerId}_{audioId}: {ex.Message}");
            }
        }

        private static IEnumerable<FileInfo> GetAudioFiles(DirectoryInfo dir)
        {
            return dir.GetFiles("*.*").Where(f => f.Extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) ||
                                                 f.Extension.Equals(".flac", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Возвращает общий размер кеша треков в байтах.
        /// </summary>
        public static long GetCacheSizeBytes()
        {
            try
            {
                string cacheDir = GetCacheDirectory();
                if (!Directory.Exists(cacheDir))
                    return 0;

                var directoryInfo = new DirectoryInfo(cacheDir);
                return GetAudioFiles(directoryInfo).Sum(f => f.Length);
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Возвращает количество файлов в кеше треков.
        /// </summary>
        public static int GetCacheFileCount()
        {
            try
            {
                string cacheDir = GetCacheDirectory();
                if (!Directory.Exists(cacheDir))
                    return 0;

                return GetAudioFiles(new DirectoryInfo(cacheDir)).Count();
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Очищает весь кеш треков.
        /// </summary>
        public static void ClearCache()
        {
            try
            {
                string cacheDir = GetCacheDirectory();
                if (!Directory.Exists(cacheDir))
                    return;

                var directoryInfo = new DirectoryInfo(cacheDir);
                foreach (var file in GetAudioFiles(directoryInfo))
                {
                    try { file.Delete(); } catch { }
                }

                _cachedTrackKeys.Clear();
                _indexInitialized = true;
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Cache cleared");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Failed to clear cache: {ex.Message}");
            }
        }

        /// <summary>
        /// Проверяет, не превышает ли размер кеша указанный лимит.
        /// Если превышает — удаляет самые старые файлы.
        /// </summary>
        /// <param name="maxSizeMb">Максимальный размер кеша в мегабайтах.</param>
        public static void EnforceCacheSizeLimit(int maxSizeMb)
        {
            try
            {
                string cacheDir = GetCacheDirectory();
                if (!Directory.Exists(cacheDir))
                    return;

                var directoryInfo = new DirectoryInfo(cacheDir);
                var files = GetAudioFiles(directoryInfo)
                    .OrderBy(f => f.CreationTime)
                    .ToList();

                long maxSizeBytes = (long)maxSizeMb * 1024 * 1024;
                long currentSize = files.Sum(f => f.Length);

                if (currentSize <= maxSizeBytes)
                    return;

                System.Diagnostics.Debug.WriteLine($"[TrackCache] Cache size ({currentSize / 1024 / 1024} MB) exceeds limit ({maxSizeMb} MB). Cleaning old files...");

                foreach (var file in files)
                {
                    if (currentSize <= maxSizeBytes)
                        break;

                    try
                    {
                        long fileSize = file.Length;
                        file.Delete();
                        currentSize -= fileSize;
                        var key = Path.GetFileNameWithoutExtension(file.Name);
                        if (!string.IsNullOrEmpty(key) &&
                            !File.Exists(Path.Combine(cacheDir, key + ".flac")) &&
                            !File.Exists(Path.Combine(cacheDir, key + ".mp3")))
                        {
                            _cachedTrackKeys.TryRemove(key, out _);
                        }
                        System.Diagnostics.Debug.WriteLine($"[TrackCache] Deleted old cached track: {file.Name}");
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TrackCache] Error enforcing cache size limit: {ex.Message}");
            }
        }

        /// <summary>
        /// Возвращает список всех кешированных треков с информацией о них.
        /// </summary>
        public static List<CachedTrackInfo> GetCachedTracks()
        {
            var result = new List<CachedTrackInfo>();
            try
            {
                string cacheDir = GetCacheDirectory();
                if (!Directory.Exists(cacheDir))
                    return result;

                var files = GetAudioFiles(new DirectoryInfo(cacheDir))
                    .OrderByDescending(f => f.CreationTime)
                    .ToList();

                foreach (var file in files)
                {
                    // Имя файла: {OwnerID}_{AudioID}.mp3 или .flac
                    string nameWithoutExt = Path.GetFileNameWithoutExtension(file.Name);
                    var parts = nameWithoutExt.Split('_');
                    if (parts.Length == 2 && long.TryParse(parts[0], out long ownerId) && long.TryParse(parts[1], out long audioId))
                    {
                        result.Add(new CachedTrackInfo
                        {
                            OwnerId = ownerId,
                            AudioId = audioId,
                            FileName = file.Name,
                            FilePath = file.FullName,
                            SizeBytes = file.Length,
                            CachedDate = file.CreationTime
                        });
                    }
                }
            }
            catch { }
            return result;
        }
    }
}