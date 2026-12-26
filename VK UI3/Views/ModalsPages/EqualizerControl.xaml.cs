using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using MusicX.Services.Player.Sources;
using System;
using System.Collections.Generic;
using System.Text.Json;
using VK_UI3.DB;
using Windows.Foundation;

namespace VK_UI3.Views.ModalsPages;

public sealed partial class EqualizerControl : UserControl
{
    public event EventHandler EqualizerChanged;

    private Slider[] _sliders;
    private TextBlock[] _gainLabels;
    private Microsoft.UI.Xaml.Shapes.Ellipse[] _dots;
    private bool _isUpdating = false;

    public EqualizerControl()
    {
        this.InitializeComponent();
        EnsureControls();
        LoadSettings();
        this.Loaded += (s, e) => UpdateCurve();
    }

    private void EnsureControls()
    {
        if (_sliders == null)
        {
            _sliders = new[]
            {
                Slider32Hz, Slider64Hz, Slider125Hz, Slider250Hz, Slider500Hz,
                Slider1kHz, Slider2kHz, Slider4kHz, Slider8kHz, Slider16kHz
            };
            _gainLabels = new[]
            {
                Gain32Hz, Gain64Hz, Gain125Hz, Gain250Hz, Gain500Hz,
                Gain1kHz, Gain2kHz, Gain4kHz, Gain8kHz, Gain16kHz
            };
            _dots = new[]
            {
                Dot0, Dot1, Dot2, Dot3, Dot4, Dot5, Dot6, Dot7, Dot8, Dot9
            };
        }
    }

    private void PreampSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (PreampValText != null)
        {
            PreampValText.Text = (PreampSlider.Value > 0 ? "+" : "") + PreampSlider.Value.ToString("0.0") + " dB";
        }
        if (!_isUpdating)
        {
            EqualizerChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Slider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        UpdateCurve();
        if (!_isUpdating)
        {
            EqualizerChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void CurveCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateCurve();
    }

    public void UpdateCurve()
    {
        try
        {
            if (CurveCanvas == null || SplineLinePath == null || SplineAreaPath == null) return;
            EnsureControls();

            double w = CurveCanvas.ActualWidth;
            double h = CurveCanvas.ActualHeight;
            if (w <= 0 || h <= 0) return;

            // Update gain label texts
            for (int i = 0; i < 10; i++)
            {
                double val = _sliders[i].Value;
                _gainLabels[i].Text = (val > 0 ? "+" : "") + val.ToString("0.0") + " dB";
            }

            // Calculate 10 points
            double colW = w / 10.0;
            var points = new List<Point>(10);
            double midY = h / 2.0;
            double usableHalfH = midY - 10.0;

            for (int i = 0; i < 10; i++)
            {
                double px = (i + 0.5) * colW;
                double gain = Math.Clamp(_sliders[i].Value, -12.0, 12.0);
                double py = midY - (gain / 12.0) * usableHalfH;
                points.Add(new Point(px, py));

                Canvas.SetLeft(_dots[i], px - _dots[i].Width / 2.0);
                Canvas.SetTop(_dots[i], py - _dots[i].Height / 2.0);
            }

            // Curved line path
            var lineFigure = new PathFigure
            {
                StartPoint = points[0],
                IsClosed = false
            };

            // Gradient filled area under the curve
            var areaFigure = new PathFigure
            {
                StartPoint = new Point(points[0].X, h),
                IsClosed = true
            };
            areaFigure.Segments.Add(new LineSegment { Point = points[0] });

            // Spline using Catmull-Rom converted to Cubic Bezier segments
            for (int i = 0; i < 9; i++)
            {
                Point p0 = points[i];
                Point p1 = points[i + 1];

                Point pPrev = (i > 0) ? points[i - 1] : new Point(p0.X - (p1.X - p0.X), p0.Y);
                Point pNext = (i < 8) ? points[i + 2] : new Point(p1.X + (p1.X - p0.X), p1.Y);

                Point cp1 = new Point(
                    p0.X + (p1.X - pPrev.X) / 6.0,
                    Math.Clamp(p0.Y + (p1.Y - pPrev.Y) / 6.0, 2.0, h - 2.0)
                );
                Point cp2 = new Point(
                    p1.X - (pNext.X - p0.X) / 6.0,
                    Math.Clamp(p1.Y - (pNext.Y - p0.Y) / 6.0, 2.0, h - 2.0)
                );

                // Separate BezierSegment instances for lineFigure and areaFigure (DependencyObjects cannot share parents)
                lineFigure.Segments.Add(new BezierSegment { Point1 = cp1, Point2 = cp2, Point3 = p1 });
                areaFigure.Segments.Add(new BezierSegment { Point1 = cp1, Point2 = cp2, Point3 = p1 });
            }

            areaFigure.Segments.Add(new LineSegment { Point = new Point(points[9].X, h) });

            var lineGeom = new PathGeometry();
            lineGeom.Figures.Add(lineFigure);
            SplineLinePath.Data = lineGeom;

            var areaGeom = new PathGeometry();
            areaGeom.Figures.Add(areaFigure);
            SplineAreaPath.Data = areaGeom;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Equalizer] UpdateCurve error: {ex}");
        }
    }

    public AudioEqualizer getEqualizes()
    {
        var eq = new AudioEqualizer();
        eq.Preamp = (float)PreampSlider.Value;
        eq.SetBandGain("32Hz", (float)Slider32Hz.Value);
        eq.SetBandGain("64Hz", (float)Slider64Hz.Value);
        eq.SetBandGain("125Hz", (float)Slider125Hz.Value);
        eq.SetBandGain("250Hz", (float)Slider250Hz.Value);
        eq.SetBandGain("500Hz", (float)Slider500Hz.Value);
        eq.SetBandGain("1kHz", (float)Slider1kHz.Value);
        eq.SetBandGain("2kHz", (float)Slider2kHz.Value);
        eq.SetBandGain("4kHz", (float)Slider4kHz.Value);
        eq.SetBandGain("8kHz", (float)Slider8kHz.Value);
        eq.SetBandGain("16kHz", (float)Slider16kHz.Value);
        return eq;
    }

    public string GetEqualizerFilterString()
    {
        var eq = getEqualizes();
        return eq.GetFFmpegFilterString();
    }

    public void ApplyPreset(string presetName)
    {
        _isUpdating = true;
        try
        {
            switch (presetName)
            {
                case "Flat":
                    SetValues(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                    break;

                case "BassBoost":
                    // Бассбуст: мощные суб-басы и низы с компенсацией преампа
                    SetValues(-3.5, 9.0, 7.5, 5.0, 2.0, 0.0, 0.0, 0.0, 1.0, 1.5, 2.5);
                    break;

                case "Rock":
                    // Рок: четкие низы, приподнятые средние и искрящиеся верха
                    SetValues(-2.0, 5.0, 3.5, -1.0, -2.0, -1.0, 1.5, 3.0, 4.0, 4.5, 5.0);
                    break;

                case "Electronic":
                    // Электроника: глубокий клубный панч и яркие высокие
                    SetValues(-2.5, 6.5, 5.0, 1.5, 0.0, -2.0, 2.0, 1.0, 3.5, 5.0, 5.5);
                    break;

                case "Vocal":
                    // Вокал: выделение голоса (500Hz - 2kHz)
                    SetValues(0.0, -2.0, -3.0, -1.0, 1.0, 3.5, 4.5, 4.0, 2.5, 0.5, -1.0);
                    break;

                case "HipHop":
                    // Хип-хоп: плотный 808 бас и акцент на ритм-секцию
                    SetValues(-3.0, 7.5, 6.0, 3.5, 1.0, -1.0, 1.0, -0.5, 1.5, 3.0, 4.0);
                    break;

                case "Pop":
                    SetValues(-1.5, 2.0, 3.5, 4.0, 2.0, 0.0, 1.5, 3.0, 3.5, 3.0, 2.0);
                    break;

                case "Classical":
                    SetValues(0.0, 3.5, 2.5, 1.5, 0.0, 0.0, 0.0, 1.5, 2.5, 3.0, 3.5);
                    break;

                case "Jazz":
                    SetValues(-1.0, 3.0, 2.0, 0.0, 1.5, 2.0, 2.0, 1.5, 2.0, 3.0, 3.5);
                    break;

                case "Acoustic":
                    SetValues(0.0, 3.0, 3.0, 2.0, 1.0, 2.0, 2.5, 3.0, 3.0, 2.5, 2.0);
                    break;

                default:
                    var customList = LoadCustomPresets();
                    var custom = customList.Find(p => p.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase));
                    if (custom != null && custom.Bands != null && custom.Bands.Length == 10)
                    {
                        SetValues(custom.Preamp, custom.Bands[0], custom.Bands[1], custom.Bands[2], custom.Bands[3],
                            custom.Bands[4], custom.Bands[5], custom.Bands[6], custom.Bands[7], custom.Bands[8], custom.Bands[9]);
                    }
                    else
                    {
                        ResetAll();
                    }
                    break;
            }
        }
        finally
        {
            _isUpdating = false;
        }

        UpdateCurve();
        EqualizerChanged?.Invoke(this, EventArgs.Empty);
    }

    public static List<CustomEqPreset> LoadCustomPresets()
    {
        var setting = SettingsTable.GetSetting("Audio_Custom_EQ_Presets");
        if (setting == null || string.IsNullOrWhiteSpace(setting.settingValue))
            return new List<CustomEqPreset>();
        try
        {
            return JsonSerializer.Deserialize<List<CustomEqPreset>>(setting.settingValue) ?? new List<CustomEqPreset>();
        }
        catch
        {
            return new List<CustomEqPreset>();
        }
    }

    public static void SaveCustomPresetsList(List<CustomEqPreset> list)
    {
        string json = JsonSerializer.Serialize(list);
        SettingsTable.SetSetting("Audio_Custom_EQ_Presets", json);
    }

    public void SaveCurrentAsCustomPreset(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        EnsureControls();
        var list = LoadCustomPresets();
        var existing = list.Find(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        var bands = new double[10];
        for (int i = 0; i < 10; i++) bands[i] = _sliders[i].Value;

        if (existing != null)
        {
            existing.Preamp = PreampSlider.Value;
            existing.Bands = bands;
        }
        else
        {
            list.Add(new CustomEqPreset
            {
                Name = name.Trim(),
                Preamp = PreampSlider.Value,
                Bands = bands
            });
        }
        SaveCustomPresetsList(list);
    }

    public static bool DeleteCustomPreset(string name)
    {
        var list = LoadCustomPresets();
        int removed = list.RemoveAll(p => p.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (removed > 0)
        {
            SaveCustomPresetsList(list);
            return true;
        }
        return false;
    }

    private void SetValues(double preamp, double b32, double b64, double b125, double b250, double b500,
                           double b1k, double b2k, double b4k, double b8k, double b16k)
    {
        PreampSlider.Value = preamp;
        Slider32Hz.Value = b32;
        Slider64Hz.Value = b64;
        Slider125Hz.Value = b125;
        Slider250Hz.Value = b250;
        Slider500Hz.Value = b500;
        Slider1kHz.Value = b1k;
        Slider2kHz.Value = b2k;
        Slider4kHz.Value = b4k;
        Slider8kHz.Value = b8k;
        Slider16kHz.Value = b16k;

        if (PreampValText != null)
        {
            PreampValText.Text = (preamp > 0 ? "+" : "") + preamp.ToString("0.0") + " dB";
        }
    }

    public void ResetAll()
    {
        SetValues(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    }

    public void SaveSettings()
    {
        var values = new Dictionary<string, double>
        {
            { "Preamp", PreampSlider.Value },
            { "32Hz", Slider32Hz.Value },
            { "64Hz", Slider64Hz.Value },
            { "125Hz", Slider125Hz.Value },
            { "250Hz", Slider250Hz.Value },
            { "500Hz", Slider500Hz.Value },
            { "1kHz", Slider1kHz.Value },
            { "2kHz", Slider2kHz.Value },
            { "4kHz", Slider4kHz.Value },
            { "8kHz", Slider8kHz.Value },
            { "16kHz", Slider16kHz.Value }
        };
        string json = JsonSerializer.Serialize(values);
        SettingsTable.SetSetting("Equalizer_Settings", json);
    }

    public void LoadSettings()
    {
        var setting = SettingsTable.GetSetting("Equalizer_Settings");
        if (setting == null) return;
        try
        {
            var values = JsonSerializer.Deserialize<Dictionary<string, double>>(setting.settingValue);
            if (values == null) return;

            _isUpdating = true;
            try
            {
                if (values.TryGetValue("Preamp", out var p)) PreampSlider.Value = p;
                if (values.TryGetValue("32Hz", out var v)) Slider32Hz.Value = v;
                if (values.TryGetValue("64Hz", out v)) Slider64Hz.Value = v;
                if (values.TryGetValue("125Hz", out v)) Slider125Hz.Value = v;
                if (values.TryGetValue("250Hz", out v)) Slider250Hz.Value = v;
                if (values.TryGetValue("500Hz", out v)) Slider500Hz.Value = v;
                if (values.TryGetValue("1kHz", out v)) Slider1kHz.Value = v;
                if (values.TryGetValue("2kHz", out v)) Slider2kHz.Value = v;
                if (values.TryGetValue("4kHz", out v)) Slider4kHz.Value = v;
                if (values.TryGetValue("8kHz", out v)) Slider8kHz.Value = v;
                if (values.TryGetValue("16kHz", out v)) Slider16kHz.Value = v;
            }
            finally
            {
                _isUpdating = false;
            }

            if (PreampValText != null)
            {
                PreampValText.Text = (PreampSlider.Value > 0 ? "+" : "") + PreampSlider.Value.ToString("0.0") + " dB";
            }
            UpdateCurve();
        }
        catch { /* ignore parsing errors */ }
    }

    public static AudioEqualizer LoadSavedEqualizer()
    {
        var enabledSetting = SettingsTable.GetSetting("Audio_MasterProcessingEnabled", "1");
        if (enabledSetting.settingValue != "1") return null;

        var eq = new AudioEqualizer();

        var eqEnabledSetting = SettingsTable.GetSetting("Equalizer_Enabled", "1");
        eq.IsEnabled = eqEnabledSetting.settingValue == "1";

        // Preamp & Bands
        var setting = SettingsTable.GetSetting("Equalizer_Settings");
        if (setting != null)
        {
            try
            {
                var values = JsonSerializer.Deserialize<Dictionary<string, double>>(setting.settingValue);
                if (values != null)
                {
                    if (values.TryGetValue("Preamp", out var p)) eq.Preamp = (float)p;
                    foreach (var band in eq.Bands)
                    {
                        if (values.TryGetValue(band.Name, out var v))
                        {
                            band.Gain = (float)v;
                        }
                    }
                }
            }
            catch { }
        }

        // Speed & Pitch
        var speedSetting = SettingsTable.GetSetting("Audio_PlaybackSpeed", "1.0");
        if (float.TryParse(speedSetting?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float sp))
            eq.PlaybackSpeed = sp;

        var pitchSetting = SettingsTable.GetSetting("Audio_PitchSemitones", "0");
        if (float.TryParse(pitchSetting?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float ps))
            eq.PitchSemitones = ps;

        var linkSetting = SettingsTable.GetSetting("Audio_LinkSpeedPitch", "0");
        eq.LinkSpeedAndPitch = linkSetting?.settingValue == "1";

        // Compressor
        var compEnabled = SettingsTable.GetSetting("Audio_Compressor_Enabled", "0");
        eq.CompressorEnabled = compEnabled?.settingValue == "1";

        var compAdv = SettingsTable.GetSetting("Audio_Compressor_Advanced", "0");
        eq.CompressorAdvancedMode = compAdv?.settingValue == "1";

        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_BassBoost", "0")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float bb))
            eq.BassBoostGain = bb;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_TrebleBoost", "0")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tb))
            eq.TrebleBoostGain = tb;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_Punch", "0")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float punch))
            eq.PunchAmount = punch;

        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_Threshold", "-12")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float cth))
            eq.CompThreshold = cth;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_Ratio", "4")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float crt))
            eq.CompRatio = crt;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_Attack", "20")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float catk))
            eq.CompAttack = catk;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_Release", "250")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float crel))
            eq.CompRelease = crel;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Compressor_Makeup", "0")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float cmk))
            eq.CompMakeup = cmk;

        // Limiter
        var limEnabled = SettingsTable.GetSetting("Audio_Limiter_Enabled", "0");
        eq.LimiterEnabled = limEnabled?.settingValue == "1";
        if (float.TryParse(SettingsTable.GetSetting("Audio_Limiter_Ceiling", "-0.5")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lceil))
            eq.LimiterCeiling = lceil;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Limiter_Release", "50")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lrel))
            eq.LimiterRelease = lrel;

        // Reverb
        var revEnabled = SettingsTable.GetSetting("Audio_Reverb_Enabled", "0");
        eq.ReverbEnabled = revEnabled?.settingValue == "1";
        if (float.TryParse(SettingsTable.GetSetting("Audio_Reverb_RoomSize", "0.5")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rsize))
            eq.ReverbRoomSize = rsize;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Reverb_Damping", "0.5")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rdamp))
            eq.ReverbDamping = rdamp;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Reverb_Wet", "0.25")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rwet))
            eq.ReverbWet = rwet;
        if (float.TryParse(SettingsTable.GetSetting("Audio_Reverb_Dry", "0.75")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float rdry))
            eq.ReverbDry = rdry;

        // 8D Audio
        var eightDEnabled = SettingsTable.GetSetting("Audio_8D_Enabled", "0");
        eq.EightDEnabled = eightDEnabled?.settingValue == "1";
        if (float.TryParse(SettingsTable.GetSetting("Audio_8D_SpeedHz", "0.15")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float edSpeed))
            eq.EightDSpeedHz = edSpeed;
        if (float.TryParse(SettingsTable.GetSetting("Audio_8D_Amount", "0.85")?.settingValue, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float edAmt))
            eq.EightDAmount = edAmt;

        // Loudness Normalization
        var normEnabled = SettingsTable.GetSetting("Audio_LoudnessNorm_Enabled", "0");
        eq.LoudnessNormEnabled = normEnabled?.settingValue == "1";

        return eq;
    }
}

public class CustomEqPreset
{
    public string Name { get; set; } = "";
    public double Preamp { get; set; } = 0.0;
    public double[] Bands { get; set; } = new double[10];
}
