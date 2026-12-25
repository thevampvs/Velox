using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using VK_UI3.DB;
using Windows.Foundation;
using Windows.UI;

namespace VK_UI3.Services
{
    public sealed class ConfettiService
    {
        private const int MaxActiveParticles = 450;

        private readonly Canvas _canvas;
        private readonly Random _random = new();
        private readonly List<ConfettiParticle> _particles = new();
        private readonly List<DispatcherTimer> _activeTimers = new();
        private readonly Stopwatch _frameClock = new();

        private DispatcherTimer _continuousTimer;
        private bool _isRendering = false;
        private double _lastFrameSeconds = 0;

        private static readonly Color[] DefaultColors = new[]
        {
            Color.FromArgb(255, 255, 107, 107),
            Color.FromArgb(255, 255, 217, 61),
            Color.FromArgb(255, 107, 203, 119),
            Color.FromArgb(255, 77, 150, 255),
            Color.FromArgb(255, 155, 93, 229),
            Color.FromArgb(255, 241, 91, 181),
            Color.FromArgb(255, 0, 245, 212),
        };

        private static readonly Color[] StarColors = new[]
        {
            Color.FromArgb(255, 255, 228, 0),
            Color.FromArgb(255, 255, 189, 105),
            Color.FromArgb(255, 232, 154, 60),
            Color.FromArgb(255, 255, 202, 108),
            Color.FromArgb(255, 253, 255, 184),
        };

        public ConfettiService(Canvas canvas)
        {
            _canvas = canvas ?? throw new ArgumentNullException(nameof(canvas));
        }

        public void Initialize()
        {
            var enabledSetting = SettingsTable.GetSetting("confettiEnabled");

            if (enabledSetting != null && enabledSetting.settingValue == "1")
            {
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                timer.Tick += (s, e) =>
                {
                    timer.Stop();
                    _activeTimers.Remove(timer);
                    StartContinuousMode();
                };
                _activeTimers.Add(timer);
                timer.Start();
            }
        }

        public void StartContinuousMode()
        {
            StopContinuousMode();

            int intervalSeconds = GetIntSetting("confettiContinuousInterval", 8);
            if (intervalSeconds < 1) intervalSeconds = 1;

            _continuousTimer = new DispatcherTimer();
            _continuousTimer.Interval = TimeSpan.FromSeconds(intervalSeconds);
            _continuousTimer.Tick += (s, e) => FireConfetti();
            _continuousTimer.Start();
            FireConfetti();
        }

        public void StopContinuousMode()
        {
            if (_continuousTimer != null)
            {
                _continuousTimer.Stop();
                _continuousTimer = null;
            }

            foreach (var timer in _activeTimers.ToList())
            {
                timer.Stop();
            }
            _activeTimers.Clear();

            StopRendering();
            _canvas.Children.Clear();
            _particles.Clear();
        }

        public void FireConfetti()
        {
            var presetSetting = SettingsTable.GetSetting("confettiPreset");
            string preset = presetSetting?.settingValue ?? "FireBasic";

            switch (preset)
            {
                case "FireBasic":
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 100,
                        Angle = 90,
                        Spread = 70,
                        StartVelocity = 42,
                        Origin = new Point(0.5, 0.6),
                    });
                    break;

                case "FireRandomDirection":
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 80,
                        Angle = 55 + _random.NextDouble() * 70,
                        Spread = 50 + _random.NextDouble() * 20,
                        StartVelocity = 42,
                        Origin = new Point(0.5, 0.6),
                    });
                    break;

                case "FireRealistic":
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 50,
                        Angle = 90,
                        Spread = 26,
                        StartVelocity = 55,
                        Origin = new Point(0.5, 0.7),
                    });
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 40,
                        Angle = 90,
                        Spread = 60,
                        StartVelocity = 45,
                        Origin = new Point(0.5, 0.7),
                    });
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 70,
                        Angle = 90,
                        Spread = 100,
                        StartVelocity = 38,
                        Scalar = 0.8,
                        Origin = new Point(0.5, 0.7),
                    });
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 20,
                        Angle = 90,
                        Spread = 120,
                        StartVelocity = 25,
                        Scalar = 1.2,
                        Origin = new Point(0.5, 0.7),
                    });
                    break;

                case "FireFireworks":
                    StartFireworks();
                    break;

                case "FireStars":
                    FireBurst(new BurstOptions
                    {
                        ParticleCount = 45,
                        Angle = 90,
                        Spread = 360,
                        StartVelocity = 30,
                        Gravity = 0.15,
                        Ticks = 110,
                        Scalar = 1.25,
                        Origin = new Point(0.5, 0.45),
                        Colors = StarColors.ToList(),
                        Shapes = new List<string> { "star" },
                    });
                    break;

                case "FireSnow":
                    StartSnowBurst();
                    break;

                case "FireSchoolPride":
                    FireSchoolPrideConfetti();
                    break;

                case "Custom":
                default:
                    FireBurst(BuildOptions());
                    break;
            }
        }

        public void FireSchoolPrideConfetti()
        {
            const int durationMs = 3000;
            DateTime animationEnd = DateTime.Now + TimeSpan.FromMilliseconds(durationMs);

            var colors = new List<Color> { ParseColor("#bb0000"), ParseColor("#ffffff") };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            timer.Tick += (_, __) =>
            {
                if (DateTime.Now >= animationEnd)
                {
                    timer.Stop();
                    _activeTimers.Remove(timer);
                    return;
                }

                FireBurst(new BurstOptions
                {
                    ParticleCount = 3,
                    Angle = 60,
                    Spread = 55,
                    StartVelocity = 48,
                    Origin = new Point(0, 0.55),
                    Colors = colors,
                });
                FireBurst(new BurstOptions
                {
                    ParticleCount = 3,
                    Angle = 120,
                    Spread = 55,
                    StartVelocity = 48,
                    Origin = new Point(1, 0.55),
                    Colors = colors,
                });
            };
            _activeTimers.Add(timer);
            timer.Start();
        }

        private void StartFireworks()
        {
            int burstsLeft = 4;
            void SpawnOne()
            {
                FireBurst(new BurstOptions
                {
                    ParticleCount = 45,
                    Angle = 90,
                    Spread = 360,
                    StartVelocity = 28 + _random.NextDouble() * 14,
                    Ticks = 130,
                    Origin = new Point(0.15 + _random.NextDouble() * 0.7, 0.2 + _random.NextDouble() * 0.35),
                });
            }

            SpawnOne();
            burstsLeft--;

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += (_, __) =>
            {
                if (burstsLeft <= 0)
                {
                    timer.Stop();
                    _activeTimers.Remove(timer);
                    return;
                }

                SpawnOne();
                burstsLeft--;
            };
            _activeTimers.Add(timer);
            timer.Start();
        }

        private void StartSnowBurst()
        {
            int ticksLeft = 18;
            var snowColor = new List<Color> { Color.FromArgb(230, 255, 255, 255) };
            var snowShapes = new List<string> { "circle" };

            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            timer.Tick += (_, __) =>
            {
                if (ticksLeft <= 0)
                {
                    timer.Stop();
                    _activeTimers.Remove(timer);
                    return;
                }

                FireBurst(new BurstOptions
                {
                    ParticleCount = 3,
                    Angle = 270,
                    Spread = 45,
                    StartVelocity = 2 + _random.NextDouble() * 4,
                    Gravity = 0.22,
                    Drift = (_random.NextDouble() - 0.5) * 1.4,
                    Ticks = 220,
                    Scalar = 0.75 + _random.NextDouble() * 0.5,
                    Origin = new Point(_random.NextDouble(), 0.02),
                    Colors = snowColor,
                    Shapes = snowShapes,
                });
                ticksLeft--;
            };
            _activeTimers.Add(timer);
            timer.Start();
        }

        private void FireBurst(BurstOptions options)
        {
            double width = _canvas.ActualWidth;
            double height = _canvas.ActualHeight;
            if (width <= 1 || height <= 1)
                return;

            int count = Math.Clamp(options.ParticleCount, 1, 250);
            var colors = options.Colors != null && options.Colors.Count > 0 ? options.Colors : DefaultColors.ToList();
            var shapes = options.Shapes != null && options.Shapes.Count > 0
                ? options.Shapes
                : new List<string> { "square", "circle" };

            double originX = options.Origin.X * width;
            double originY = options.Origin.Y * height;
            double radAngle = options.Angle * Math.PI / 180.0;
            double radSpread = options.Spread * Math.PI / 180.0;

            for (int i = 0; i < count; i++)
            {
                if (_particles.Count >= MaxActiveParticles)
                {
                    var oldest = _particles[0];
                    _canvas.Children.Remove(oldest.Shape);
                    _particles.RemoveAt(0);
                }

                Color color = colors[_random.Next(colors.Count)];
                string shapeType = shapes[_random.Next(shapes.Count)].Trim().ToLowerInvariant();
                double scalar = Math.Clamp(options.Scalar, 0.2, 3.0);

                Shape element = CreateShape(shapeType, color, scalar);
                var transform = new CompositeTransform();
                element.RenderTransformOrigin = new Point(0.5, 0.5);
                element.RenderTransform = transform;

                double particleAngle = radAngle + (_random.NextDouble() - 0.5) * radSpread;
                double speed = (options.StartVelocity * 0.42) * (0.55 + _random.NextDouble() * 0.65);

                var particle = new ConfettiParticle
                {
                    Shape = element,
                    Transform = transform,
                    X = originX,
                    Y = originY,
                    Vx = Math.Cos(particleAngle) * speed,
                    Vy = -Math.Sin(particleAngle) * speed,
                    Gravity = options.Gravity * 0.45,
                    Drift = options.Drift * 0.35,
                    Rotation = _random.NextDouble() * 360.0,
                    RotationSpeed = (_random.NextDouble() - 0.5) * 14.0,
                    TiltAngle = _random.NextDouble() * Math.PI * 2.0,
                    TiltSpeed = 0.08 + _random.NextDouble() * 0.14,
                    Age = 0,
                    MaxAge = Math.Max(20, options.Ticks * (0.75 + _random.NextDouble() * 0.35)),
                };

                transform.TranslateX = particle.X;
                transform.TranslateY = particle.Y;
                transform.Rotation = particle.Rotation;

                _canvas.Children.Add(element);
                _particles.Add(particle);
            }

            StartRendering();
        }

        private Shape CreateShape(string shapeType, Color color, double scalar)
        {
            var brush = new SolidColorBrush(color);

            if (shapeType == "circle")
            {
                double size = 8.0 * scalar;
                return new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = brush,
                    IsHitTestVisible = false,
                };
            }

            if (shapeType == "star")
            {
                double outer = 7.5 * scalar;
                double inner = 3.4 * scalar;
                var pts = new PointCollection();
                for (int i = 0; i < 10; i++)
                {
                    double r = (i % 2 == 0) ? outer : inner;
                    double a = i * Math.PI / 5.0 - Math.PI / 2.0;
                    pts.Add(new Point(outer + Math.Cos(a) * r, outer + Math.Sin(a) * r));
                }

                return new Polygon
                {
                    Points = pts,
                    Width = outer * 2,
                    Height = outer * 2,
                    Fill = brush,
                    IsHitTestVisible = false,
                };
            }

            return new Rectangle
            {
                Width = 10.0 * scalar,
                Height = 6.0 * scalar,
                RadiusX = 1.0,
                RadiusY = 1.0,
                Fill = brush,
                IsHitTestVisible = false,
            };
        }

        private void StartRendering()
        {
            if (_isRendering) return;
            _isRendering = true;
            _frameClock.Restart();
            _lastFrameSeconds = 0;
            CompositionTarget.Rendering += OnRendering;
        }

        private void StopRendering()
        {
            if (!_isRendering) return;
            _isRendering = false;
            CompositionTarget.Rendering -= OnRendering;
            _frameClock.Stop();
        }

        private void OnRendering(object sender, object e)
        {
            double now = _frameClock.Elapsed.TotalSeconds;
            double dt = Math.Clamp(now - _lastFrameSeconds, 0.004, 0.05);
            _lastFrameSeconds = now;
            double step = dt * 60.0;

            double height = _canvas.ActualHeight;
            double width = _canvas.ActualWidth;
            double drag = Math.Pow(0.94, step);

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Age += step;

                p.Vx = (p.Vx + p.Drift * step) * drag;
                p.Vy = (p.Vy + p.Gravity * step) * drag;
                p.X += p.Vx * step;
                p.Y += p.Vy * step;
                p.Rotation += p.RotationSpeed * step;
                p.TiltAngle += p.TiltSpeed * step;

                double progress = p.Age / p.MaxAge;
                if (progress >= 1.0 || p.Y > height + 40 || p.X < -60 || p.X > width + 60)
                {
                    _canvas.Children.Remove(p.Shape);
                    _particles.RemoveAt(i);
                    continue;
                }

                double opacity = progress > 0.72 ? Math.Clamp(1.0 - (progress - 0.72) / 0.28, 0.0, 1.0) : 1.0;
                p.Shape.Opacity = opacity;
                p.Transform.TranslateX = p.X;
                p.Transform.TranslateY = p.Y;
                p.Transform.Rotation = p.Rotation;
                p.Transform.ScaleX = Math.Cos(p.TiltAngle);
            }

            if (_particles.Count == 0)
            {
                StopRendering();
            }
        }

        private BurstOptions BuildOptions()
        {
            var options = new BurstOptions
            {
                ParticleCount = GetIntSetting("confettiParticleCount", 100),
                Angle = GetDoubleSetting("confettiAngle", 90),
                Spread = GetDoubleSetting("confettiSpread", 45),
                StartVelocity = GetDoubleSetting("confettiStartVelocity", 45),
                Gravity = GetDoubleSetting("confettiGravity", 1),
                Drift = GetDoubleSetting("confettiDrift", 0),
                Ticks = GetIntSetting("confettiTicks", 200),
                Scalar = GetDoubleSetting("confettiScalar", 1),
            };

            var shapesStr = SettingsTable.GetSetting("confettiShapes")?.settingValue ?? "square,circle";
            options.Shapes = shapesStr
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();

            var useRandomColors = SettingsTable.GetSetting("confettiUseRandomColors")?.settingValue == "1";
            if (!useRandomColors)
            {
                var colorStr = SettingsTable.GetSetting("confettiColor")?.settingValue;
                if (!string.IsNullOrEmpty(colorStr))
                {
                    options.Colors = new List<Color> { ParseColor(colorStr) };
                }
            }

            var useRandomOrigin = SettingsTable.GetSetting("confettiUseRandomOrigin")?.settingValue != "0";
            options.Origin = useRandomOrigin
                ? new Point(_random.NextDouble(), _random.NextDouble() * 0.8 + 0.1)
                : new Point(0.5, 0.6);

            return options;
        }

        private int GetIntSetting(string key, int defaultValue)
        {
            var setting = SettingsTable.GetSetting(key);
            if (setting != null && int.TryParse(setting.settingValue, out int value))
                return value;
            return defaultValue;
        }

        private double GetDoubleSetting(string key, double defaultValue)
        {
            var setting = SettingsTable.GetSetting(key);
            if (setting != null && double.TryParse(setting.settingValue, NumberStyles.Any, CultureInfo.InvariantCulture, out double value))
                return value;
            return defaultValue;
        }

        private Color ParseColor(string colorStr)
        {
            try
            {
                string str = colorStr.Trim();
                if (str.StartsWith("#"))
                {
                    str = str.Substring(1);
                    if (str.Length == 6)
                        str = "FF" + str;
                    if (str.Length == 8)
                    {
                        byte a = Convert.ToByte(str.Substring(0, 2), 16);
                        byte r = Convert.ToByte(str.Substring(2, 2), 16);
                        byte g = Convert.ToByte(str.Substring(4, 2), 16);
                        byte b = Convert.ToByte(str.Substring(6, 2), 16);
                        return Color.FromArgb(a, r, g, b);
                    }
                }
            }
            catch { }

            return Color.FromArgb(255, 255, 105, 180);
        }

        private sealed class BurstOptions
        {
            public int ParticleCount { get; set; } = 100;
            public double Angle { get; set; } = 90;
            public double Spread { get; set; } = 45;
            public double StartVelocity { get; set; } = 45;
            public double Gravity { get; set; } = 1;
            public double Drift { get; set; } = 0;
            public int Ticks { get; set; } = 200;
            public double Scalar { get; set; } = 1;
            public Point Origin { get; set; } = new Point(0.5, 0.6);
            public List<Color> Colors { get; set; }
            public List<string> Shapes { get; set; }
        }

        private sealed class ConfettiParticle
        {
            public Shape Shape { get; set; }
            public CompositeTransform Transform { get; set; }
            public double X { get; set; }
            public double Y { get; set; }
            public double Vx { get; set; }
            public double Vy { get; set; }
            public double Gravity { get; set; }
            public double Drift { get; set; }
            public double Rotation { get; set; }
            public double RotationSpeed { get; set; }
            public double TiltAngle { get; set; }
            public double TiltSpeed { get; set; }
            public double Age { get; set; }
            public double MaxAge { get; set; }
        }
    }
}
