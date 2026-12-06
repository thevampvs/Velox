using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Threading.Tasks;
using Windows.Storage.Streams;

namespace VK_UI3.Helpers
{
    public static class CustomWallpaperHelper
    {
        private static string _lastLoadedPath = null;
        private static double _lastLoadedBlur = -1;
        private static DateTime _lastLoadedWriteTimeUtc = DateTime.MinValue;
        private static BitmapImage _cachedImage = null;

        private static async Task<BitmapImage> LoadBitmapFromMemoryAsync(string imagePath)
        {
            byte[] bytes = await File.ReadAllBytesAsync(imagePath);
            var memStream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(memStream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync();
                await writer.FlushAsync();
            }
            memStream.Seek(0);

            var bmp = new BitmapImage();
            await bmp.SetSourceAsync(memStream);
            return bmp;
        }

        /// <summary>
        /// Возвращает BitmapImage с аппаратным размытием изображения с помощью Direct2D (Win2D).
        /// </summary>
        public static async Task<BitmapImage> GetBlurredWallpaperImageAsync(string imagePath, double blurAmount)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
                return null;

            DateTime writeTimeUtc = File.GetLastWriteTimeUtc(imagePath);

            // Если путь, дата изменения и блюр не менялись, отдаем закешированное изображение
            if (_lastLoadedPath == imagePath &&
                _lastLoadedWriteTimeUtc == writeTimeUtc &&
                Math.Abs(_lastLoadedBlur - blurAmount) < 0.5 &&
                _cachedImage != null)
            {
                return _cachedImage;
            }

            try
            {
                // Если размытие минимальное, возвращаем исходное изображение (из памяти, без блокировки файла)
                if (blurAmount < 1.0)
                {
                    var rawBmp = await LoadBitmapFromMemoryAsync(imagePath);

                    _lastLoadedPath = imagePath;
                    _lastLoadedBlur = blurAmount;
                    _lastLoadedWriteTimeUtc = writeTimeUtc;
                    _cachedImage = rawBmp;
                    return rawBmp;
                }

                var device = CanvasDevice.GetSharedDevice();
                using var fs = File.OpenRead(imagePath);
                using var ras = fs.AsRandomAccessStream();
                using var canvasBitmap = await CanvasBitmap.LoadAsync(device, ras);

                float origWidth = canvasBitmap.SizeInPixels.Width;
                float origHeight = canvasBitmap.SizeInPixels.Height;
                float dpi = canvasBitmap.Dpi > 0 ? canvasBitmap.Dpi : 96f;

                // Для сохранения точного кадрирования и центрирования (1 в 1 как при блюре 0),
                // сохраняем оригинальное разрешение вплоть до 4K (3840x2160).
                // Если картинка гигантская (> 4K), пропорционально масштабируем с ds.Transform.
                float scale = 1.0f;
                if (origWidth > 3840 || origHeight > 2160)
                {
                    scale = Math.Min(3840f / origWidth, 2160f / origHeight);
                }

                int targetWidth = Math.Max(1, (int)(origWidth * scale));
                int targetHeight = Math.Max(1, (int)(origHeight * scale));

                using var renderTarget = new CanvasRenderTarget(device, targetWidth, targetHeight, dpi);
                using (var ds = renderTarget.CreateDrawingSession())
                {
                    ds.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0));

                    if (scale < 0.999f)
                    {
                        ds.Transform = System.Numerics.Matrix3x2.CreateScale(scale);
                    }

                    using var blur = new GaussianBlurEffect
                    {
                        Source = canvasBitmap,
                        BlurAmount = (float)Math.Clamp(blurAmount * scale, 0.0, 100.0),
                        BorderMode = EffectBorderMode.Hard,
                        Optimization = EffectOptimization.Speed
                    };
                    ds.DrawImage(blur, 0f, 0f);
                }

                var memStream = new InMemoryRandomAccessStream();
                await renderTarget.SaveAsync(memStream, CanvasBitmapFileFormat.Jpeg, 0.92f);
                memStream.Seek(0);

                var bitmapImage = new BitmapImage();
                await bitmapImage.SetSourceAsync(memStream);

                _lastLoadedPath = imagePath;
                _lastLoadedBlur = blurAmount;
                _lastLoadedWriteTimeUtc = writeTimeUtc;
                _cachedImage = bitmapImage;

                return bitmapImage;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CustomWallpaperHelper] Error creating blurred wallpaper: {ex.Message}");
                try
                {
                    return await LoadBitmapFromMemoryAsync(imagePath);
                }
                catch
                {
                    return null;
                }
            }
        }

        public static void InvalidateCache()
        {
            _lastLoadedPath = null;
            _lastLoadedBlur = -1;
            _lastLoadedWriteTimeUtc = DateTime.MinValue;
            _cachedImage = null;
        }
    }
}
