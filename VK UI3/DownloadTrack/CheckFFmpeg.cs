using System;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using VK_UI3.DB;

namespace VK_UI3.DownloadTrack
{
    public class CheckFFmpeg
    {
        public async Task<double?> getFileSizeInMBAsync()
        {
            try
            {
                using (var client = new HttpClient())
                {
                    var response = await client.GetAsync(getLinkFFMPEG(), HttpCompletionOption.ResponseHeadersRead);
                    if (response.IsSuccessStatusCode)
                    {
                        var contentLength = response.Content.Headers.ContentLength;
                        return contentLength.HasValue ? (double)contentLength.Value / (1024 * 1024) : (double?)null;
                    }
                }
            }
            catch
            {
                // Log error if needed
            }
            return null;
        }

        public string GetFFmpegDirectory()
        {
            try
            {
                var path = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                path = Path.Combine(path, "Velox", "FFmpeg");

                // Создаем все поддиректории, если они не существуют
                if (!Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }

                // Не прячем папку Velox: она должна быть видимой в Проводнике и в %APPDATA%
                var parentDir = Path.GetDirectoryName(path);
                if (Directory.Exists(parentDir))
                {
                    try
                    {
                        var attrs = File.GetAttributes(parentDir);
                        attrs &= ~FileAttributes.Hidden;
                        File.SetAttributes(parentDir, attrs);
                    }
                    catch
                    {
                        // Если не удалось снять атрибут - игнорируем
                    }
                }

                return path;
            }
            catch (Exception ex)
            {
                // Логируем ошибку, если нужно
                Console.WriteLine($"Ошибка при создании директории FFmpeg: {ex.Message}");
                throw; // или возвращаем путь к временной директории
            }
        }

        public string GetFFmpegPath()
        {
            return Path.Combine(GetFFmpegDirectory(), RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ffmpeg.exe" : "ffmpeg");
        }

        public bool IsExist()
        {
            string directory = GetFFmpegDirectory();

            if (!Directory.Exists(directory))
            {
                return false;
            }

            string[] requiredPrefixes = new string[]
            {
                "avcodec-",
                "avdevice-",
                "avfilter-",
                "avformat-",
                "avutil-",
                "swresample-",
                "swscale-"
            };

            foreach (string prefix in requiredPrefixes)
            {
                if (!Directory.EnumerateFiles(directory, prefix + "*.dll", SearchOption.AllDirectories).Any())
                {
                    return false;
                }
            }

            return File.Exists(Path.Combine(directory, RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ffmpeg.exe" : "ffmpeg"));
        }

        public string? getLinkFFMPEG()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return null;
            }

            switch (RuntimeInformation.OSArchitecture)
            {
                case Architecture.X64:
                    return "https://github.com/BtbN/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-win64-gpl-shared.zip";
                case Architecture.Arm64:
                    return "https://github.com/BtbN/FFmpeg-Builds/releases/latest/download/ffmpeg-master-latest-winarm64-gpl.zip";
                default:
                    return null;
            }
        }
    }

    public class DownloadFileWithProgress
    {
        public bool isNowDownload = false;
        public delegate void DownloadCompletedHandler(object sender, EventArgs e);
        public event DownloadCompletedHandler DownloadCompleted;

        public delegate void ProgressChangedHandler(object sender, DownloadProgressChangedEventArgs e);
        public event ProgressChangedHandler ProgressChanged;

        private WebClient webClient;
        private CheckFFmpeg checkFFmpeg = new CheckFFmpeg();
        private static bool isDownloading = false;
        private static object downloadLock = new object();

        public DownloadFileWithProgress()
        {
            if (MainWindow.downloadFileWithProgress == null)
            {
                MainWindow.downloadFileWithProgress = this;

                webClient = new WebClient();
                webClient.DownloadFileCompleted += new AsyncCompletedEventHandler(Completed);
                webClient.DownloadProgressChanged += new DownloadProgressChangedEventHandler(ProgressChangedEvent);

                lock (downloadLock)
                {
                    if (!checkFFmpeg.IsExist() && !isDownloading)
                    {
                        MainWindow.mainWindow.requstDownloadFFMpegAsync();
                    }
                    else if (isDownloading)
                    {
                        MainWindow.mainWindow.MainWindow_showDownload();
                    }
                }
            }
            else
            {
                MainWindow.mainWindow.MainWindow_showDownload();
            }
        }

        public double? mb;

        public async void DownloadFile()
        {
            string? url = checkFFmpeg.getLinkFFMPEG();

            if (url == null)
            {
                lock (downloadLock)
                {
                    isDownloading = false;
                }
                MainWindow.downloadFileWithProgress = null;
                return;
            }

            lock (downloadLock)
            {
                if (isDownloading)
                    return;
                isDownloading = true;
            }

            await Task.Run(async () =>
            {
                string tempZipPath = Path.Combine(Path.GetTempPath(), "ffmpeg_temp.zip");

                if (File.Exists(tempZipPath))
                {
                    File.Delete(tempZipPath);
                }

                mb = await checkFFmpeg.getFileSizeInMBAsync();
                webClient.DownloadFileAsync(new Uri(url), tempZipPath);
            });
        }

        public void CancelDownload()
        {
            webClient.CancelAsync();
            foreach (var item in PlayListDownload.PlayListDownloads)
            {
                item.Cancel();
            }
            lock (downloadLock)
            {
                isDownloading = false;
            }
            MainWindow.downloadFileWithProgress = null;
            if (PlayListDownload.PlayListDownloads.Count == 0)
            {
                MainWindow.mainWindow.MainWindow_hideDownload();
            }
        }

        private void ExtractFFmpegFromZip(string zipPath)
        {
            string extractPath = checkFFmpeg.GetFFmpegDirectory();
            string ffmpegBinaryName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "ffmpeg.exe" : "ffmpeg";

            if (Directory.Exists(extractPath))
            {
                Directory.Delete(extractPath, true);
            }
            Directory.CreateDirectory(extractPath);

            ZipFile.ExtractToDirectory(zipPath, extractPath);

            string? binPath = null;
            string candidateBinPath = Path.Combine(extractPath, "bin");
            if (Directory.Exists(candidateBinPath))
            {
                binPath = candidateBinPath;
            }
            else
            {
                foreach (string childDirectory in Directory.GetDirectories(extractPath, "*", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFileName(childDirectory), "bin", StringComparison.OrdinalIgnoreCase))
                    {
                        binPath = childDirectory;
                        break;
                    }
                }
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && !string.IsNullOrEmpty(binPath) && Directory.Exists(binPath))
            {
                foreach (string file in Directory.GetFiles(binPath))
                {
                    string fileName = Path.GetFileName(file);
                    string destinationPath = Path.Combine(extractPath, fileName);
                    if (File.Exists(destinationPath))
                    {
                        File.Delete(destinationPath);
                    }
                    File.Move(file, destinationPath);
                }

                string nestedRoot = Path.GetDirectoryName(binPath)!;
                if (!string.Equals(nestedRoot, extractPath, StringComparison.OrdinalIgnoreCase) && Directory.Exists(nestedRoot))
                {
                    Directory.Delete(nestedRoot, true);
                }
            }

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                string ffmpegInRoot = Path.Combine(extractPath, ffmpegBinaryName);
                if (File.Exists(ffmpegInRoot))
                {
                    File.SetAttributes(ffmpegInRoot, FileAttributes.Normal);
                }
            }

            File.Delete(zipPath);
        }

        private void Completed(object sender, AsyncCompletedEventArgs e)
        {
            lock (downloadLock)
            {
                isDownloading = false;
            }

            if (e.Error != null)
            {
                // Handle download error
                DownloadCompleted?.Invoke(this, e);
                MainWindow.downloadFileWithProgress = null;
                if (PlayListDownload.PlayListDownloads.Count == 0)
                {
                    MainWindow.mainWindow.MainWindow_hideDownload();
                }
                return;
            }

            try
            {
                string tempZipPath = Path.Combine(Path.GetTempPath(), "ffmpeg_temp.zip");
                if (File.Exists(tempZipPath))
                {
                    ExtractFFmpegFromZip(tempZipPath);
                }

                DownloadCompleted?.Invoke(this, EventArgs.Empty);

                if (SettingsTable.GetSetting("downloadALL") == null)
                    PlayListDownload.ResumeOnlyFirst();
                else
                    PlayListDownload.ResumeAll();
            }
            catch (Exception ex)
            {
                // Handle extraction error
                DownloadCompleted?.Invoke(this, new AsyncCompletedEventArgs(ex, false, null));
            }
            finally
            {
                MainWindow.downloadFileWithProgress = null;
                if (PlayListDownload.PlayListDownloads.Count == 0)
                {
                    MainWindow.mainWindow.MainWindow_hideDownload();
                }
                else
                {
                    MainWindow.mainWindow.MainWindow_showDownload();
                }
            }
        }

        private void ProgressChangedEvent(object sender, DownloadProgressChangedEventArgs e)
        {
            ProgressChanged?.Invoke(this, e);
        }
    }
}