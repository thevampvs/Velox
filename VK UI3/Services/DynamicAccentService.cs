using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace VK_UI3.Services
{
    public static class DynamicAccentService
    {
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(6) };
        private static readonly ConcurrentDictionary<string, Color> _coverColorCache = new();
        private static CancellationTokenSource _cts;
        private static DispatcherQueue _dispatcher;
        private static bool _initialized;

        private static Color? _originalSystemAccent;
        public static Color CurrentAccentColor { get; private set; } = Color.FromArgb(255, 0, 120, 212);

        public static event EventHandler<Color> AccentColorChanged;
        public static event EventHandler UiPreferencesChanged;

        public static void Initialize(DispatcherQueue dispatcher)
        {
            _dispatcher = dispatcher;
            if (_initialized) return;
            _initialized = true;

            try
            {
                if (Application.Current?.Resources != null &&
                    Application.Current.Resources.TryGetValue("SystemAccentColor", out var sysVal) &&
                    sysVal is Color sysColor)
                {
                    _originalSystemAccent = sysColor;
                    CurrentAccentColor = sysColor;
                }
            }
            catch { }

            MediaPlayerService.AudioPlayedChangeEvent += (s, e) =>
            {
                if (GetAccentMode() == "dynamic")
                {
                    _ = UpdateFromCurrentTrackAsync(explicitTrack: s as VK_UI3.Helpers.ExtendedAudio);
                }
            };

            ApplyCurrentAccent();
        }

        public static string GetAccentMode() =>
            SettingsTable.GetSetting("uiAccentMode", "system")?.settingValue ?? "system";

        public static void SetAccentMode(string mode)
        {
            SettingsTable.SetSetting("uiAccentMode", mode);
            ApplyCurrentAccent();
        }

        public static Color GetCustomAccentColor()
        {
            var hex = SettingsTable.GetSetting("uiCustomAccentColor", "#FF6366F1")?.settingValue;
            return ParseHexColor(hex, Color.FromArgb(255, 99, 102, 241));
        }

        public static void SetCustomAccentColor(Color color)
        {
            string hex = $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";
            SettingsTable.SetSetting("uiCustomAccentColor", hex);
            if (GetAccentMode() == "custom")
            {
                ApplyAccentColor(color);
            }
        }

        public static int GetDynamicIntensity()
        {
            var val = SettingsTable.GetSetting("uiDynamicIntensity", "80")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 20, 100) : 80;
        }

        public static void SetDynamicIntensity(int intensity)
        {
            SettingsTable.SetSetting("uiDynamicIntensity", Math.Clamp(intensity, 20, 100).ToString());
            if (GetAccentMode() == "dynamic")
            {
                _ = UpdateFromCurrentTrackAsync(forceRecompute: true);
            }
        }

        public static bool IsPlayerAmbientGlowEnabled() =>
            (SettingsTable.GetSetting("uiPlayerAmbientGlow", "1")?.settingValue ?? "1") == "1";

        public static void SetPlayerAmbientGlow(bool enabled)
        {
            SettingsTable.SetSetting("uiPlayerAmbientGlow", enabled ? "1" : "0");
            NotifyUiPreferencesChanged();
        }

        public static string GetCornerRadiusStyle() =>
            SettingsTable.GetSetting("uiCornerRadiusStyle", "rounded")?.settingValue ?? "rounded";

        public static int GetCornerRadiusPixels() => GetCornerRadiusStyle() switch
        {
            "sharp" => 4,
            "pill" => 14,
            _ => 8
        };

        public static void SetCornerRadiusStyle(string style)
        {
            SettingsTable.SetSetting("uiCornerRadiusStyle", style);
            NotifyUiPreferencesChanged();
        }

        public static int GetPlayerOpacity()
        {
            var val = SettingsTable.GetSetting("uiPlayerOpacity", "90")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 30, 100) : 90;
        }

        public static void SetPlayerOpacity(int opacity)
        {
            SettingsTable.SetSetting("uiPlayerOpacity", Math.Clamp(opacity, 30, 100).ToString());
            NotifyUiPreferencesChanged();
        }

        public static bool IsCompactTrackList() =>
            (SettingsTable.GetSetting("uiCompactTrackList", "0")?.settingValue ?? "0") == "1";

        public static void SetCompactTrackList(bool compact)
        {
            SettingsTable.SetSetting("uiCompactTrackList", compact ? "1" : "0");
            NotifyUiPreferencesChanged();
        }

        // Фоновое Ambient-свечение интерфейса (off | aura | blobs | bass | wave)
        public static string GetMainAmbientStyle() =>
            SettingsTable.GetSetting("uiMainAmbientStyle", "blobs")?.settingValue ?? "blobs";

        public static void SetMainAmbientStyle(string style)
        {
            SettingsTable.SetSetting("uiMainAmbientStyle", style);
            NotifyUiPreferencesChanged();
        }

        public static int GetMainAmbientIntensity()
        {
            var val = SettingsTable.GetSetting("uiMainAmbientIntensity", "55")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 10, 100) : 55;
        }

        public static void SetMainAmbientIntensity(int intensity)
        {
            SettingsTable.SetSetting("uiMainAmbientIntensity", Math.Clamp(intensity, 10, 100).ToString());
            NotifyUiPreferencesChanged();
        }

        public static int GetMainAmbientSize()
        {
            var val = SettingsTable.GetSetting("uiMainAmbientSize", "130")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 50, 200) : 130;
        }

        public static void SetMainAmbientSize(int size)
        {
            SettingsTable.SetSetting("uiMainAmbientSize", Math.Clamp(size, 50, 200).ToString());
            NotifyUiPreferencesChanged();
        }

        public static int GetMainAmbientSpeed()
        {
            var val = SettingsTable.GetSetting("uiMainAmbientSpeed", "120")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 25, 250) : 120;
        }

        public static void SetMainAmbientSpeed(int speed)
        {
            SettingsTable.SetSetting("uiMainAmbientSpeed", Math.Clamp(speed, 25, 250).ToString());
            NotifyUiPreferencesChanged();
        }

        public static bool IsFullScreenAmbientEnabled() =>
            (SettingsTable.GetSetting("fsAmbientEnabled", "1")?.settingValue ?? "1") == "1";

        public static void SetFullScreenAmbientEnabled(bool enabled)
        {
            SettingsTable.SetSetting("fsAmbientEnabled", enabled ? "1" : "0");
            NotifyUiPreferencesChanged();
        }

        // Liquid Glass (жидкое стекло) для плеера и карточек
        public static bool IsLiquidGlassEnabled() =>
            (SettingsTable.GetSetting("uiLiquidGlassEnabled", "1")?.settingValue ?? "1") == "1";

        public static void SetLiquidGlassEnabled(bool enabled)
        {
            SettingsTable.SetSetting("uiLiquidGlassEnabled", enabled ? "1" : "0");
            NotifyUiPreferencesChanged();
        }

        public static int GetLiquidGlassIntensity()
        {
            var val = SettingsTable.GetSetting("uiLiquidGlassIntensity", "70")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 20, 100) : 70;
        }

        public static void SetLiquidGlassIntensity(int intensity)
        {
            SettingsTable.SetSetting("uiLiquidGlassIntensity", Math.Clamp(intensity, 20, 100).ToString());
            NotifyUiPreferencesChanged();
        }

        // Полноэкранный плеер: 3D параллакс обложки + бас-свечение
        public static bool IsFullScreenParallaxEnabled() =>
            (SettingsTable.GetSetting("fsParallaxEnabled", "1")?.settingValue ?? "1") == "1";

        public static void SetFullScreenParallaxEnabled(bool enabled)
        {
            SettingsTable.SetSetting("fsParallaxEnabled", enabled ? "1" : "0");
            NotifyUiPreferencesChanged();
        }

        public static int GetFullScreenParallaxStrength()
        {
            var val = SettingsTable.GetSetting("fsParallaxStrength", "10")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 4, 18) : 10;
        }

        public static void SetFullScreenParallaxStrength(int deg)
        {
            SettingsTable.SetSetting("fsParallaxStrength", Math.Clamp(deg, 4, 18).ToString());
            NotifyUiPreferencesChanged();
        }

        public static bool IsFullScreenBassGlowEnabled() =>
            (SettingsTable.GetSetting("fsBassGlowEnabled", "1")?.settingValue ?? "1") == "1";

        public static void SetFullScreenBassGlowEnabled(bool enabled)
        {
            SettingsTable.SetSetting("fsBassGlowEnabled", enabled ? "1" : "0");
            NotifyUiPreferencesChanged();
        }

        public static int GetFullScreenBassGlowIntensity()
        {
            var val = SettingsTable.GetSetting("fsBassGlowIntensity", "75")?.settingValue;
            return int.TryParse(val, out int res) ? Math.Clamp(res, 20, 100) : 75;
        }

        public static void SetFullScreenBassGlowIntensity(int intensity)
        {
            SettingsTable.SetSetting("fsBassGlowIntensity", Math.Clamp(intensity, 20, 100).ToString());
            NotifyUiPreferencesChanged();
        }

        // Полноэкранный плеер: караоке-заливка (sweep | word | line) и цвет (accent | white | gold | cyan)
        public static string GetFullScreenKaraokeMode() =>
            SettingsTable.GetSetting("fsKaraokeMode", "sweep")?.settingValue ?? "sweep";

        public static void SetFullScreenKaraokeMode(string mode)
        {
            SettingsTable.SetSetting("fsKaraokeMode", mode);
            NotifyUiPreferencesChanged();
        }

        public static string GetFullScreenKaraokeColorMode() =>
            SettingsTable.GetSetting("fsKaraokeColor", "accent")?.settingValue ?? "accent";

        public static void SetFullScreenKaraokeColorMode(string colorMode)
        {
            SettingsTable.SetSetting("fsKaraokeColor", colorMode);
            NotifyUiPreferencesChanged();
        }

        // Полноэкранный плеер: эффект обложки под бит (off | pulse | stretch)
        public static string GetFullScreenCoverBeatStyle() =>
            SettingsTable.GetSetting("fsCoverBeatStyle", "pulse")?.settingValue ?? "pulse";

        public static void SetFullScreenCoverBeatStyle(string style)
        {
            SettingsTable.SetSetting("fsCoverBeatStyle", style);
            NotifyUiPreferencesChanged();
        }

        public static Color ShiftHue(Color c, double hueDeltaNormalized, double satBoost = 1.0, double lightOffset = 0.0)
        {
            RgbToHsl(c.R, c.G, c.B, out double h, out double s, out double l);
            h = (h + hueDeltaNormalized) % 1.0;
            if (h < 0) h += 1.0;
            s = Math.Clamp(s * satBoost, 0.15, 0.95);
            l = Math.Clamp(l + lightOffset, 0.25, 0.72);
            return HslToRgb(h, s, l);
        }

        public static void NotifyUiPreferencesChanged()
        {
            if (_dispatcher != null)
            {
                _dispatcher.TryEnqueue(() => UiPreferencesChanged?.Invoke(null, EventArgs.Empty));
            }
            else
            {
                UiPreferencesChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        public static void ApplyCurrentAccent()
        {
            string mode = GetAccentMode();
            switch (mode)
            {
                case "dynamic":
                    _ = UpdateFromCurrentTrackAsync();
                    break;
                case "custom":
                    ApplyAccentColor(GetCustomAccentColor());
                    break;
                default:
                    if (_originalSystemAccent.HasValue)
                    {
                        ApplyAccentColor(_originalSystemAccent.Value);
                    }
                    break;
            }
        }

        public static async Task UpdateFromCurrentTrackAsync(bool forceRecompute = false, VK_UI3.Helpers.ExtendedAudio explicitTrack = null)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            var token = _cts.Token;

            try
            {
                var track = explicitTrack ?? MediaPlayerService.PlayingTrack ?? MediaPlayerService._trackDataThis;
                var audio = track?.audio;
                if (audio == null) return;

                string coverUrl = null;
                if (audio.Album?.Thumb != null)
                {
                    var t = audio.Album.Thumb;
                    coverUrl = t.Photo300 ?? t.Photo270 ?? t.Photo600 ?? t.Photo68;
                }
                else if (audio.Thumb != null)
                {
                    var t = audio.Thumb;
                    coverUrl = t.Photo300 ?? t.Photo270 ?? t.Photo600 ?? t.Photo68;
                }

                if (string.IsNullOrEmpty(coverUrl))
                    return;

                Color baseColor;
                if (!forceRecompute && _coverColorCache.TryGetValue(coverUrl, out var cached))
                {
                    baseColor = cached;
                }
                else
                {
                    byte[] bytes = await _http.GetByteArrayAsync(coverUrl, token);
                    if (token.IsCancellationRequested) return;

                    baseColor = await ExtractDominantColorAsync(bytes);
                    _coverColorCache[coverUrl] = baseColor;
                }

                if (token.IsCancellationRequested) return;

                var tuned = TuneColorForIntensity(baseColor, GetDynamicIntensity());
                ApplyAccentColor(tuned);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DynamicAccentService] Error: {ex.Message}");
            }
        }

        private static async Task<Color> ExtractDominantColorAsync(byte[] imageBytes)
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(imageBytes.AsBuffer());
            stream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(stream);
            var transform = new BitmapTransform
            {
                ScaledWidth = 24,
                ScaledHeight = 24,
                InterpolationMode = BitmapInterpolationMode.Fant
            };

            var pixelProvider = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage);

            byte[] pixels = pixelProvider.DetachPixelData();

            double bestScore = -1;
            Color bestColor = Color.FromArgb(255, 99, 102, 241);

            long sumR = 0, sumG = 0, sumB = 0, count = 0;

            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                byte b = pixels[i];
                byte g = pixels[i + 1];
                byte r = pixels[i + 2];
                byte a = pixels[i + 3];

                if (a < 128) continue;

                sumR += r;
                sumG += g;
                sumB += b;
                count++;

                RgbToHsl(r, g, b, out double h, out double s, out double l);

                // Игнорируем слишком тёмные и слишком светлые пиксели
                if (l < 0.14 || l > 0.88) continue;

                // Оценка сочности цвета: приоритет насыщенным оттенкам средней яркости
                double lumWeight = 1.0 - Math.Abs(l - 0.52) * 1.3;
                double score = (s * s * 2.2 + 0.15) * Math.Max(0.1, lumWeight);

                if (score > bestScore)
                {
                    bestScore = score;
                    bestColor = Color.FromArgb(255, r, g, b);
                }
            }

            if (bestScore < 0 && count > 0)
            {
                bestColor = Color.FromArgb(255, (byte)(sumR / count), (byte)(sumG / count), (byte)(sumB / count));
            }

            return bestColor;
        }

        private static Color TuneColorForIntensity(Color c, int intensityPercent)
        {
            RgbToHsl(c.R, c.G, c.B, out double h, out double s, out double l);
            double factor = intensityPercent / 100.0;

            // Мягко адаптируем насыщенность и яркость, чтобы акцент всегда читался
            double targetS = Math.Clamp(s * (0.55 + 0.65 * factor), 0.25, 0.92);
            double targetL = Math.Clamp(l, 0.42, 0.64);

            return HslToRgb(h, targetS, targetL);
        }

        public static void ApplyAccentColor(Color color)
        {
            CurrentAccentColor = color;

            void ApplyOnUi()
            {
                try
                {
                    var res = Application.Current?.Resources;
                    if (res != null)
                    {
                        res["SystemAccentColor"] = color;

                        Color lighter = BlendWithWhite(color, 0.22);
                        Color darker = BlendWithBlack(color, 0.22);
                        Color disabled = Color.FromArgb(140, color.R, color.G, color.B);

                        res["SystemAccentColorLight1"] = lighter;
                        res["SystemAccentColorLight2"] = BlendWithWhite(color, 0.4);
                        res["SystemAccentColorDark1"] = darker;

                        UpdateBrushResource(res, "AccentAAFillColorDefaultBrush", color);
                        UpdateBrushResource(res, "AccentFillColorDefaultBrush", color);
                        UpdateBrushResource(res, "AccentFillColorSecondaryBrush", Color.FromArgb(225, color.R, color.G, color.B));
                        UpdateBrushResource(res, "AccentFillColorTertiaryBrush", Color.FromArgb(200, color.R, color.G, color.B));
                        UpdateBrushResource(res, "AccentAAFillColorDisabledBrush", disabled);
                        UpdateBrushResource(res, "AccentTextFillColorPrimaryBrush", lighter);
                        UpdateBrushResource(res, "AccentTextFillColorSecondaryBrush", color);
                        UpdateBrushResource(res, "SystemControlHighlightAccentBrush", color);
                        UpdateBrushResource(res, "SystemControlForegroundAccentBrush", lighter);
                    }

                    AccentColorChanged?.Invoke(null, color);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DynamicAccentService] Apply error: {ex.Message}");
                }
            }

            if (_dispatcher != null)
            {
                _dispatcher.TryEnqueue(ApplyOnUi);
            }
            else
            {
                ApplyOnUi();
            }
        }

        private static void UpdateBrushResource(ResourceDictionary res, string key, Color color)
        {
            if (res.TryGetValue(key, out var val) && val is SolidColorBrush brush)
            {
                brush.Color = color;
            }
        }

        public static Color BlendWithWhite(Color c, double amount) => Color.FromArgb(
            255,
            (byte)Math.Clamp(c.R + (255 - c.R) * amount, 0, 255),
            (byte)Math.Clamp(c.G + (255 - c.G) * amount, 0, 255),
            (byte)Math.Clamp(c.B + (255 - c.B) * amount, 0, 255));

        public static Color BlendWithBlack(Color c, double amount) => Color.FromArgb(
            255,
            (byte)Math.Clamp(c.R * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.G * (1 - amount), 0, 255),
            (byte)Math.Clamp(c.B * (1 - amount), 0, 255));

        public static Color ParseHexColor(string hex, Color fallback)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(hex)) return fallback;
                hex = hex.TrimStart('#');
                if (hex.Length == 6)
                {
                    return Color.FromArgb(255,
                        Convert.ToByte(hex.Substring(0, 2), 16),
                        Convert.ToByte(hex.Substring(2, 2), 16),
                        Convert.ToByte(hex.Substring(4, 2), 16));
                }
                if (hex.Length == 8)
                {
                    return Color.FromArgb(
                        Convert.ToByte(hex.Substring(0, 2), 16),
                        Convert.ToByte(hex.Substring(2, 2), 16),
                        Convert.ToByte(hex.Substring(4, 2), 16),
                        Convert.ToByte(hex.Substring(6, 2), 16));
                }
            }
            catch { }
            return fallback;
        }

        private static void RgbToHsl(byte rByte, byte gByte, byte bByte, out double h, out double s, out double l)
        {
            double r = rByte / 255.0;
            double g = gByte / 255.0;
            double b = bByte / 255.0;

            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2.0;

            if (Math.Abs(max - min) < 1e-6)
            {
                h = 0;
                s = 0;
                return;
            }

            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

            if (max == r)
                h = (g - b) / d + (g < b ? 6.0 : 0.0);
            else if (max == g)
                h = (b - r) / d + 2.0;
            else
                h = (r - g) / d + 4.0;

            h /= 6.0;
        }

        private static Color HslToRgb(double h, double s, double l)
        {
            if (s <= 0)
            {
                byte v = (byte)Math.Round(l * 255);
                return Color.FromArgb(255, v, v, v);
            }

            double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
            double p = 2.0 * l - q;

            double r = HueToRgb(p, q, h + 1.0 / 3.0);
            double g = HueToRgb(p, q, h);
            double b = HueToRgb(p, q, h - 1.0 / 3.0);

            return Color.FromArgb(255,
                (byte)Math.Clamp(Math.Round(r * 255), 0, 255),
                (byte)Math.Clamp(Math.Round(g * 255), 0, 255),
                (byte)Math.Clamp(Math.Round(b * 255), 0, 255));
        }

        private static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) t += 1.0;
            if (t > 1) t -= 1.0;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 1.0 / 2.0) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }
    }
}
