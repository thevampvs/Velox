using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Helpers;
using VK_UI3.Services;
using VK_UI3.VKs;
using VK_UI3.VKs.IVK;
using VkNet.Model.Attachments;

namespace VK_UI3.Views
{
    public sealed partial class StatisticsPage : Microsoft.UI.Xaml.Controls.Page
    {
        private StatsPeriod _currentPeriod = StatsPeriod.AllTime;
        private int _currentLimit = 50;
        private bool _isLoading = false;
        private TrackDisplayItem? _topTrackItem;
        private List<TrackDisplayItem> _currentTrackItems = new();
        private List<ArtistDisplayItem> _currentArtistItems = new();
        private long _lastTotalSeconds = 0;
        private int _lastTotalTracks = 0;
        private int _lastTotalArtists = 0;
        private readonly Dictionary<string, Audio> _resolvedAudioCache = new();

        public StatisticsPage()
        {
            this.InitializeComponent();
            this.Loaded += StatisticsPage_Loaded;
            this.Unloaded += StatisticsPage_Unloaded;
        }

        private void StatisticsPage_Loaded(object sender, RoutedEventArgs e)
        {
            ListeningStatsService.StatsUpdated += ListeningStatsService_StatsUpdated;
            LoadStats();
        }

        private void StatisticsPage_Unloaded(object sender, RoutedEventArgs e)
        {
            ListeningStatsService.StatsUpdated -= ListeningStatsService_StatsUpdated;
        }

        private void ListeningStatsService_StatsUpdated(object? sender, EventArgs e)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                LoadStats();
            });
        }

        private void PeriodComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PeriodComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                _currentPeriod = tag switch
                {
                    "Month" => StatsPeriod.Month,
                    "Week" => StatsPeriod.Week,
                    "Today" => StatsPeriod.Today,
                    _ => StatsPeriod.AllTime
                };
                LoadStats();
            }
        }

        private void LimitTracksComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LimitTracksComboBox.SelectedItem is ComboBoxItem item && item.Tag is string tag && int.TryParse(tag, out int limit))
            {
                _currentLimit = limit;
                LoadStats();
            }
        }

        private static readonly System.Net.Http.HttpClient _coverHttp = new() { Timeout = TimeSpan.FromSeconds(3) };

        private static async Task<Microsoft.UI.Xaml.Media.Imaging.BitmapImage?> LoadBitmapForExportAsync(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return null;
            try
            {
                byte[] bytes = await _coverHttp.GetByteArrayAsync(url);
                if (bytes == null || bytes.Length == 0) return null;
                var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                using (var writer = new Windows.Storage.Streams.DataWriter(ms.GetOutputStreamAt(0)))
                {
                    writer.WriteBytes(bytes);
                    await writer.StoreAsync();
                    await writer.FlushAsync();
                }
                ms.Seek(0);
                var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
                await bmp.SetSourceAsync(ms);
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private async void ExportWrappedButton_Click(object sender, RoutedEventArgs e)
        {
            if (ExportWrappedButton == null || WrappedRenderHost == null) return;
            ExportWrappedButton.IsEnabled = false;

            try
            {
                var accent = DynamicAccentService.CurrentAccentColor;
                string periodLabel = _currentPeriod switch
                {
                    StatsPeriod.Month => "ЗА МЕСЯЦ",
                    StatsPeriod.Week => "ЗА НЕДЕЛЮ",
                    StatsPeriod.Today => "СЕГОДНЯ",
                    _ => "ЗА ВСЁ ВРЕМЯ"
                };

                var top5 = _currentTrackItems.Take(5).ToList();
                var top3Artists = _currentArtistItems.Take(3).ToList();

                // Предзагружаем все обложки параллельно, чтобы они гарантированно попали в PNG
                var trackCoverTasks = top5.Select(t => LoadBitmapForExportAsync(t.ThumbnailUrl)).ToArray();
                var artistCoverTasks = top3Artists.Select(a => LoadBitmapForExportAsync(a.ThumbnailUrl)).ToArray();
                await Task.WhenAll(trackCoverTasks.Concat(artistCoverTasks));

                var bgBrush = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0),
                    EndPoint = new Windows.Foundation.Point(1, 1)
                };
                bgBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, (byte)(accent.R * 0.28 + 10), (byte)(accent.G * 0.28 + 10), (byte)(accent.B * 0.28 + 18)), Offset = 0.0 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, 11, 11, 16), Offset = 0.52 });
                bgBrush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, (byte)(accent.R * 0.22 + 8), (byte)(accent.G * 0.22 + 8), (byte)(accent.B * 0.22 + 16)), Offset = 1.0 });

                var layer = new Grid
                {
                    Width = 720,
                    Height = 960,
                    Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, 720, 960) }
                };

                // Декоративные неоновые орбы внутри строго обрезанного Canvas 720x960
                var orbCanvas = new Canvas
                {
                    Width = 720,
                    Height = 960,
                    IsHitTestVisible = false,
                    Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, 720, 960) }
                };

                var orb1 = new Microsoft.UI.Xaml.Shapes.Ellipse
                {
                    Width = 380,
                    Height = 380,
                    Opacity = 0.35
                };
                var orb1Brush = new RadialGradientBrush();
                orb1Brush.GradientStops.Add(new GradientStop { Color = accent, Offset = 0 });
                orb1Brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, accent.R, accent.G, accent.B), Offset = 1 });
                orb1.Fill = orb1Brush;
                Canvas.SetLeft(orb1, 450);
                Canvas.SetTop(orb1, -110);
                orbCanvas.Children.Add(orb1);

                var orb2 = new Microsoft.UI.Xaml.Shapes.Ellipse
                {
                    Width = 340,
                    Height = 340,
                    Opacity = 0.28
                };
                var orb2Brush = new RadialGradientBrush();
                orb2Brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(255, (byte)Math.Min(255, accent.B + 40), (byte)Math.Min(255, accent.R / 2 + 40), accent.G), Offset = 0 });
                orb2Brush.GradientStops.Add(new GradientStop { Color = Windows.UI.Color.FromArgb(0, 0, 0, 0), Offset = 1 });
                orb2.Fill = orb2Brush;
                Canvas.SetLeft(orb2, -120);
                Canvas.SetTop(orb2, 710);
                orbCanvas.Children.Add(orb2);

                layer.Children.Add(orbCanvas);

                var root = new StackPanel { Spacing = 18, Margin = new Thickness(38, 34, 38, 28) };

                // Header
                var headerGrid = new Grid();
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var titleStack = new StackPanel { Spacing = 2 };
                titleStack.Children.Add(new TextBlock
                {
                    Text = "VELOX WRAPPED",
                    FontSize = 34,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = new SolidColorBrush(Colors.White)
                });
                titleStack.Children.Add(new TextBlock
                {
                    Text = $"{periodLabel} • {DateTime.Now:dd.MM.yyyy}",
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(220, accent.R, accent.G, accent.B))
                });
                headerGrid.Children.Add(titleStack);

                var badge = new Border
                {
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(45, accent.R, accent.G, accent.B)),
                    BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(110, accent.R, accent.G, accent.B)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 6, 12, 6),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = $"{DateTime.Now.Year}", FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Colors.White) }
                };
                Grid.SetColumn(badge, 1);
                headerGrid.Children.Add(badge);
                root.Children.Add(headerGrid);

                // Stats row
                var statsGrid = new Grid { ColumnSpacing = 12 };
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                void AddStat(int col, string label, string value)
                {
                    var b = new Border
                    {
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(28, 255, 255, 255)),
                        BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(40, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(14),
                        Padding = new Thickness(14, 12, 14, 12)
                    };
                    var sp = new StackPanel { Spacing = 2 };
                    sp.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(165, 255, 255, 255)) });
                    sp.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Colors.White), TextTrimming = TextTrimming.CharacterEllipsis });
                    b.Child = sp;
                    Grid.SetColumn(b, col);
                    statsGrid.Children.Add(b);
                }

                AddStat(0, "Время", ListeningStatsTimeFormatter.FormatSeconds(_lastTotalSeconds));
                AddStat(1, "Треков", _lastTotalTracks.ToString("N0"));
                AddStat(2, "Артистов", _lastTotalArtists.ToString("N0"));
                root.Children.Add(statsGrid);

                // #1 Hit with cover
                if (_topTrackItem != null)
                {
                    var hitBorder = new Border
                    {
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(48, accent.R, accent.G, accent.B)),
                        BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(125, accent.R, accent.G, accent.B)),
                        BorderThickness = new Thickness(1.5),
                        CornerRadius = new CornerRadius(18),
                        Padding = new Thickness(16)
                    };
                    var hitGrid = new Grid { ColumnSpacing = 16 };
                    hitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
                    hitGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    var hitCover = new Border
                    {
                        Width = 96,
                        Height = 96,
                        CornerRadius = new CornerRadius(14),
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(40, 0, 0, 0)),
                        Child = trackCoverTasks.Length > 0 && trackCoverTasks[0].Result != null
                            ? new Image { Source = trackCoverTasks[0].Result, Stretch = Stretch.UniformToFill }
                            : new FontIcon { Glyph = "\uEC4F", FontSize = 36, Foreground = new SolidColorBrush(Colors.White), Opacity = 0.6 }
                    };
                    Grid.SetColumn(hitCover, 0);
                    hitGrid.Children.Add(hitCover);

                    var hitStack = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                    hitStack.Children.Add(new TextBlock { Text = "ХИТ №1", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(accent) });
                    hitStack.Children.Add(new TextBlock { Text = _topTrackItem.Title, FontSize = 22, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Colors.White), TextWrapping = TextWrapping.Wrap, MaxLines = 2 });
                    hitStack.Children.Add(new TextBlock { Text = $"{_topTrackItem.Artist} • {_topTrackItem.FormattedTime}", FontSize = 13, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(210, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis });
                    Grid.SetColumn(hitStack, 1);
                    hitGrid.Children.Add(hitStack);

                    hitBorder.Child = hitGrid;
                    root.Children.Add(hitBorder);
                }

                // Top 5 tracks with covers
                var topStack = new StackPanel { Spacing = 8 };
                topStack.Children.Add(new TextBlock
                {
                    Text = "ТОП-5 ТРЕКОВ",
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(180, 255, 255, 255))
                });

                for (int i = 0; i < top5.Count; i++)
                {
                    var t = top5[i];
                    var row = new Border
                    {
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(22, 255, 255, 255)),
                        BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(24, 255, 255, 255)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(12),
                        Padding = new Thickness(12, 8, 14, 8)
                    };
                    var rg = new Grid { ColumnSpacing = 12 };
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    rg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var rank = new TextBlock { Text = t.RankDisplay, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(accent), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    Grid.SetColumn(rank, 0);
                    rg.Children.Add(rank);

                    var cover = new Border
                    {
                        Width = 42,
                        Height = 42,
                        CornerRadius = new CornerRadius(8),
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(35, 255, 255, 255)),
                        Child = trackCoverTasks[i].Result != null
                            ? new Image { Source = trackCoverTasks[i].Result, Stretch = Stretch.UniformToFill }
                            : new FontIcon { Glyph = "\uEC4F", FontSize = 18, Foreground = new SolidColorBrush(Colors.White), Opacity = 0.5 }
                    };
                    Grid.SetColumn(cover, 1);
                    rg.Children.Add(cover);

                    var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
                    info.Children.Add(new TextBlock { Text = t.Title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White), TextTrimming = TextTrimming.CharacterEllipsis });
                    info.Children.Add(new TextBlock { Text = t.Artist, FontSize = 11, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(165, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis });
                    Grid.SetColumn(info, 2);
                    rg.Children.Add(info);

                    var time = new TextBlock { Text = t.FormattedTime, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(205, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(time, 3);
                    rg.Children.Add(time);

                    row.Child = rg;
                    topStack.Children.Add(row);
                }
                root.Children.Add(topStack);

                // Top 3 Artists with circular covers
                if (top3Artists.Count > 0)
                {
                    var artSection = new StackPanel { Spacing = 8 };
                    artSection.Children.Add(new TextBlock
                    {
                        Text = "ТОП-3 АРТИСТОВ",
                        FontSize = 12,
                        FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(180, 255, 255, 255))
                    });

                    var artGrid = new Grid { ColumnSpacing = 12 };
                    for (int c = 0; c < top3Artists.Count; c++)
                        artGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    for (int i = 0; i < top3Artists.Count; i++)
                    {
                        var a = top3Artists[i];
                        var aCard = new Border
                        {
                            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(24, 255, 255, 255)),
                            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(36, 255, 255, 255)),
                            BorderThickness = new Thickness(1),
                            CornerRadius = new CornerRadius(14),
                            Padding = new Thickness(10, 12, 10, 12)
                        };
                        var asp = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
                        var av = new Border
                        {
                            Width = 48,
                            Height = 48,
                            CornerRadius = new CornerRadius(24),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(40, accent.R, accent.G, accent.B)),
                            Child = artistCoverTasks[i].Result != null
                                ? new Image { Source = artistCoverTasks[i].Result, Stretch = Stretch.UniformToFill }
                                : new FontIcon { Glyph = "\uE77B", FontSize = 20, Foreground = new SolidColorBrush(Colors.White), Opacity = 0.7 }
                        };
                        asp.Children.Add(av);
                        asp.Children.Add(new TextBlock { Text = a.Artist, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
                        asp.Children.Add(new TextBlock { Text = a.FormattedTime, FontSize = 11, Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(170, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center });
                        aCard.Child = asp;
                        Grid.SetColumn(aCard, i);
                        artGrid.Children.Add(aCard);
                    }
                    artSection.Children.Add(artGrid);
                    root.Children.Add(artSection);
                }

                // Footer — строго Velox
                root.Children.Add(new TextBlock
                {
                    Text = "Velox",
                    FontSize = 14,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Opacity = 0.65,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = new SolidColorBrush(Colors.White),
                    Margin = new Thickness(0, 6, 0, 0)
                });

                layer.Children.Add(root);

                var card = new Border
                {
                    Width = 720,
                    Height = 960,
                    Background = bgBrush,
                    BorderThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(0),
                    Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, 720, 960) },
                    Child = layer
                };

                WrappedRenderHost.Width = 720;
                WrappedRenderHost.Height = 960;
                WrappedRenderHost.Children.Clear();
                WrappedRenderHost.Children.Add(card);
                WrappedRenderHost.UpdateLayout();
                await Task.Delay(120);

                var rtb = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap();
                await rtb.RenderAsync(card);
                var pixelBuffer = await rtb.GetPixelsAsync();

                var picker = new Windows.Storage.Pickers.FileSavePicker
                {
                    SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary,
                    SuggestedFileName = $"Velox-Wrapped-{DateTime.Now:yyyy-MM-dd}"
                };
                picker.FileTypeChoices.Add("PNG изображение", new List<string> { ".png" });

                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(MainWindow.mainWindow);
                WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                var file = await picker.PickSaveFileAsync();
                if (file != null)
                {
                    using var stream = await file.OpenAsync(Windows.Storage.FileAccessMode.ReadWrite);
                    var encoder = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
                    byte[] pixels = new byte[pixelBuffer.Length];
                    using (var reader = Windows.Storage.Streams.DataReader.FromBuffer(pixelBuffer))
                    {
                        reader.ReadBytes(pixels);
                    }
                    encoder.SetPixelData(
                        Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8,
                        Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                        (uint)rtb.PixelWidth,
                        (uint)rtb.PixelHeight,
                        96,
                        96,
                        pixels);
                    await encoder.FlushAsync();

                    if (ExportWrappedText != null) ExportWrappedText.Text = "Сохранено!";
                    await Task.Delay(2000);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[StatisticsPage] ExportWrapped error: {ex.Message}");
            }
            finally
            {
                WrappedRenderHost.Children.Clear();
                if (ExportWrappedText != null) ExportWrappedText.Text = "Карточка";
                ExportWrappedButton.IsEnabled = true;
            }
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            // Сохраняем не сброшенные секунды и обновляем
            ListeningStatsService.FlushPendingStats();
            LoadStats();
        }

        private void ConfirmClear_Click(object sender, RoutedEventArgs e)
        {
            ListeningStatsService.ClearAllStats();
            LoadStats();
        }

        private async void LoadStats()
        {
            if (_isLoading) return;
            _isLoading = true;

            var period = _currentPeriod;
            var limit = _currentLimit;

            try
            {
                await Task.Run(() =>
                {
                    var totalSeconds = ListeningStatsService.GetTotalListeningSeconds(period);
                    var totalTracks = ListeningStatsService.GetUniqueTracksCount(period);
                    var totalArtists = ListeningStatsService.GetUniqueArtistsCount(period);
                    var topTracks = ListeningStatsService.GetTopTracks(period, limit);
                    var topArtists = ListeningStatsService.GetTopArtists(period, 50);
                    var insights = ListeningStatsService.GetListeningInsights(period);

                    DispatcherQueue.TryEnqueue(() =>
                    {
                        try
                        {
                            var trackItems = topTracks.Select((t, index) => new TrackDisplayItem(t, index + 1)).ToList();
                            var artistItems = topArtists.Select((a, index) => new ArtistDisplayItem(a, index + 1)).ToList();

                            _lastTotalSeconds = totalSeconds;
                            _lastTotalTracks = totalTracks;
                            _lastTotalArtists = totalArtists;

                            // Обновляем сводные карточки
                            TotalTimeTextBlock.Text = ListeningStatsTimeFormatter.FormatSeconds(totalSeconds);
                            TotalTracksTextBlock.Text = totalTracks.ToString("N0");
                            TotalArtistsTextBlock.Text = totalArtists.ToString("N0");

                            if (StreakTextBlock != null) StreakTextBlock.Text = $"{insights.StreakDays} дн.";
                            if (AvgDayTextBlock != null) AvgDayTextBlock.Text = ListeningStatsTimeFormatter.FormatSeconds(insights.AvgSecondsPerDay);
                            if (MoodTextBlock != null) MoodTextBlock.Text = insights.MoodLabel;
                            if (PeakHourTextBlock != null) PeakHourTextBlock.Text = insights.PeakHourLabel;
                            if (TopStyleTextBlock != null) TopStyleTextBlock.Text = insights.TopStyleLabel;
                            if (ActiveDayTextBlock != null) ActiveDayTextBlock.Text = $"Пик: {insights.ActiveDayLabel}";

                            var bars = new[] { BarMon, BarTue, BarWed, BarThu, BarFri, BarSat, BarSun };
                            long maxDay = insights.WeekdaySeconds.Length > 0 ? Math.Max(1, insights.WeekdaySeconds.Max()) : 1;
                            var accentBrush = new SolidColorBrush(DynamicAccentService.CurrentAccentColor);
                            for (int i = 0; i < 7; i++)
                            {
                                if (bars[i] == null) continue;
                                double ratio = (double)insights.WeekdaySeconds[i] / maxDay;
                                bars[i].Height = Math.Max(6, Math.Round(ratio * 52));
                                bars[i].Background = accentBrush;
                                bars[i].Opacity = insights.WeekdaySeconds[i] > 0 ? Math.Clamp(0.35 + ratio * 0.65, 0.35, 1.0) : 0.16;
                            }

                            if (topTracks.Count > 0)
                            {
                                var top1 = topTracks[0];
                                _topTrackItem = trackItems[0];
                                TopTrackTitleTextBlock.Text = top1.Title;
                                TopTrackArtistTextBlock.Text = $"{top1.Artist} • {top1.FormattedTime}";
                            }
                            else
                            {
                                _topTrackItem = null;
                                TopTrackTitleTextBlock.Text = "Пока нет треков";
                                TopTrackArtistTextBlock.Text = "Включите любимую песню";
                            }

                            _currentTrackItems = trackItems;
                            _currentArtistItems = artistItems;

                            // Обновляем списки
                            TracksListView.ItemsSource = trackItems;
                            EmptyTracksBorder.Visibility = trackItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                            ArtistsListView.ItemsSource = artistItems;
                            EmptyArtistsBorder.Visibility = artistItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                            _ = EnrichArtistAvatarsAsync(artistItems);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"[StatisticsPage] UI update error: {ex.Message}");
                        }
                        finally
                        {
                            _isLoading = false;
                        }
                    });
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[StatisticsPage] LoadStats error: {ex.Message}");
                _isLoading = false;
            }
        }

        private async Task<Audio> ResolveAudioAsync(TrackDisplayItem item)
        {
            string key = $"{item.OwnerId}_{item.AudioId}";
            if (_resolvedAudioCache.TryGetValue(key, out var cached))
                return cached;

            if (item.OwnerId != 0 && item.OwnerId != -1 && item.AudioId != 0)
            {
                try
                {
                    var vkAudios = await VK.api.Audio.GetByIdAsync(new[] { key });
                    var found = vkAudios?.FirstOrDefault();
                    if (found != null)
                    {
                        _resolvedAudioCache[key] = found;
                        return found;
                    }
                }
                catch { }
            }

            var fallback = new Audio
            {
                OwnerId = item.OwnerId,
                Id = item.AudioId,
                Title = item.Title,
                Artist = item.Artist,
                Duration = item.TrackDuration > 0 ? (int)item.TrackDuration : 180
            };
            _resolvedAudioCache[key] = fallback;
            return fallback;
        }

        private async Task<List<Audio>> ResolveTrackListAsync(List<TrackDisplayItem> items)
        {
            var result = new List<Audio>();
            if (items == null || items.Count == 0) return result;

            var missingIds = items
                .Where(x => x.OwnerId != 0 && x.OwnerId != -1 && x.AudioId != 0 && !_resolvedAudioCache.ContainsKey($"{x.OwnerId}_{x.AudioId}"))
                .Select(x => $"{x.OwnerId}_{x.AudioId}")
                .Distinct()
                .Take(100)
                .ToList();

            if (missingIds.Count > 0)
            {
                try
                {
                    var vkAudios = await VK.api.Audio.GetByIdAsync(missingIds);
                    if (vkAudios != null)
                    {
                        foreach (var a in vkAudios)
                        {
                            _resolvedAudioCache[$"{a.OwnerId}_{a.Id}"] = a;
                        }
                    }
                }
                catch { }
            }

            foreach (var item in items)
            {
                string key = $"{item.OwnerId}_{item.AudioId}";
                if (_resolvedAudioCache.TryGetValue(key, out var resolved))
                {
                    result.Add(resolved);
                }
                else
                {
                    var fallback = new Audio
                    {
                        OwnerId = item.OwnerId,
                        Id = item.AudioId,
                        Title = item.Title,
                        Artist = item.Artist,
                        Duration = item.TrackDuration > 0 ? (int)item.TrackDuration : 180
                    };
                    _resolvedAudioCache[key] = fallback;
                    result.Add(fallback);
                }
            }

            return result;
        }

        private async void PlayTrackStatAsync(TrackDisplayItem? item)
        {
            if (item == null) return;
            var list = _currentTrackItems.Count > 0 ? _currentTrackItems : new List<TrackDisplayItem> { item };
            var audios = await ResolveTrackListAsync(list);
            if (audios.Count == 0) return;

            int idx = list.FindIndex(x => x.AudioId == item.AudioId && x.OwnerId == item.OwnerId);
            if (idx < 0) idx = 0;

            var provider = new StatsPlaylistProvider(audios, DispatcherQueue);
            provider.currentTrack = idx;
            MediaPlayerService.PlayList(provider);
        }

        private async void OpenTrackFlyoutAsync(TrackDisplayItem? item, FrameworkElement anchor, Windows.Foundation.Point pos)
        {
            if (item == null || TrackContextFlyout == null) return;
            var audio = await ResolveAudioAsync(item);
            var provider = new StatsPlaylistProvider(new List<Audio> { audio }, DispatcherQueue);
            TrackContextFlyout.dataTrack = provider.listAudio[0];
            TrackContextFlyout.ShowAt(anchor, pos);
        }

        private void TopTrackCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            PlayTrackStatAsync(_topTrackItem);
        }

        private void TopTrackCard_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (_topTrackItem == null || sender is not FrameworkElement fe) return;
            e.Handled = true;
            OpenTrackFlyoutAsync(_topTrackItem, fe, e.GetPosition(fe));
        }

        private void TrackCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is TrackDisplayItem item)
            {
                PlayTrackStatAsync(item);
            }
        }

        private void TrackCard_RightTapped(object sender, RightTappedRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe && fe.DataContext is TrackDisplayItem item)
            {
                e.Handled = true;
                OpenTrackFlyoutAsync(item, fe, e.GetPosition(fe));
            }
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string? Id, string? PhotoUrl)> _artistResolveCache = new(StringComparer.OrdinalIgnoreCase);

        private static async Task<(string? Id, string? PhotoUrl)> ResolveVkArtistAsync(string artistName)
        {
            if (string.IsNullOrWhiteSpace(artistName)) return (null, null);
            var key = artistName.Trim();
            if (_artistResolveCache.TryGetValue(key, out var cached) && (!string.IsNullOrEmpty(cached.Id) || !string.IsNullOrEmpty(cached.PhotoUrl)))
                return cached;

            try
            {
                var res = await VK.vkService.GetAudioSearchAsync(key);
                MusicX.Core.Models.General.ResponseData? secResp = null;

                // catalog.getAudioSearch does not return blocks when query != null, so fetch DefaultSection explicitly
                if (!string.IsNullOrEmpty(res?.Catalog?.DefaultSection))
                {
                    try
                    {
                        secResp = await VK.vkService.GetSectionAsync(res.Catalog.DefaultSection);
                    }
                    catch { }
                }

                var candidates = new List<MusicX.Core.Models.Artist>();
                if (res?.Artists != null) candidates.AddRange(res.Artists);
                if (secResp?.Artists != null) candidates.AddRange(secResp.Artists);

                if (res?.Catalog?.Sections != null)
                {
                    foreach (var s in res.Catalog.Sections)
                    {
                        if (s?.Blocks == null) continue;
                        foreach (var b in s.Blocks)
                        {
                            if (b?.Artists != null)
                                candidates.AddRange(b.Artists);
                        }
                    }
                }
                if (secResp?.Section?.Blocks != null)
                {
                    foreach (var b in secResp.Section.Blocks)
                    {
                        if (b?.Artists != null)
                            candidates.AddRange(b.Artists);
                    }
                }

                var match = candidates.FirstOrDefault(a => a != null && string.Equals(a.Name?.Trim(), key, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(a => a != null && !string.IsNullOrEmpty(a.Name) && a.Name.Contains(key, StringComparison.OrdinalIgnoreCase))
                    ?? candidates.FirstOrDefault(a => a != null && !string.IsNullOrEmpty(a.Id));

                string? artistId = match?.Id;
                string? photoUrl = match?.Photo?.OrderByDescending(p => p.Width).FirstOrDefault()?.Url;

                // Also inspect /artist/<id> links inside search section blocks
                if ((string.IsNullOrEmpty(artistId) || string.IsNullOrEmpty(photoUrl)) && secResp?.Section?.Blocks != null)
                {
                    foreach (var b in secResp.Section.Blocks)
                    {
                        if (b?.Links == null) continue;
                        foreach (var link in b.Links)
                        {
                            if (link == null || string.IsNullOrEmpty(link.Url)) continue;
                            if (!link.Url.Contains("/artist/", StringComparison.OrdinalIgnoreCase)) continue;
                            if (string.Equals(link.Title?.Trim(), key, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(artistId))
                            {
                                string? extracted = null;
                                try
                                {
                                    var uri = new Uri(link.Url);
                                    for (int si = 0; si < uri.Segments.Length - 1; si++)
                                    {
                                        if (uri.Segments[si].TrimEnd('/').Equals("artist", StringComparison.OrdinalIgnoreCase))
                                        {
                                            extracted = uri.Segments[si + 1].TrimEnd('/');
                                            break;
                                        }
                                    }
                                }
                                catch { }
                                if (!string.IsNullOrEmpty(extracted) && string.IsNullOrEmpty(artistId))
                                    artistId = extracted;
                                var linkImg = link.Image?.OrderByDescending(p => p.Width).FirstOrDefault()?.Url;
                                if (!string.IsNullOrEmpty(linkImg) && string.IsNullOrEmpty(photoUrl))
                                    photoUrl = linkImg;
                            }
                        }
                    }
                }

                // Fallback: extract artist ID from matching track MainArtists / FeaturedArtists
                if (string.IsNullOrEmpty(artistId))
                {
                    var audios = secResp?.Audios ?? res?.Audios;
                    if (audios != null)
                    {
                        foreach (var a in audios)
                        {
                            var ma = a?.MainArtists?.FirstOrDefault(x => string.Equals(x?.Name?.Trim(), key, StringComparison.OrdinalIgnoreCase))
                                ?? a?.FeaturedArtists?.FirstOrDefault(x => string.Equals(x?.Name?.Trim(), key, StringComparison.OrdinalIgnoreCase));
                            if (!string.IsNullOrEmpty(ma?.Id))
                            {
                                artistId = ma.Id;
                                break;
                            }
                        }
                    }
                }

                var result = (artistId, photoUrl);
                if (!string.IsNullOrEmpty(artistId) || !string.IsNullOrEmpty(photoUrl))
                {
                    _artistResolveCache[key] = result;
                }
                return result;
            }
            catch
            {
                return (null, null);
            }
        }

        private async Task EnrichArtistAvatarsAsync(List<ArtistDisplayItem> artistItems)
        {
            if (artistItems == null || artistItems.Count == 0) return;
            using var sem = new System.Threading.SemaphoreSlim(3);
            var targets = artistItems.Take(25).ToList();
            var tasks = targets.Select(async item =>
            {
                await sem.WaitAsync();
                try
                {
                    var (_, photoUrl) = await ResolveVkArtistAsync(item.Artist);
                    if (!string.IsNullOrWhiteSpace(photoUrl) && photoUrl != item.ThumbnailUrl)
                    {
                        this.DispatcherQueue.TryEnqueue(() => item.ThumbnailUrl = photoUrl);
                    }
                }
                finally
                {
                    sem.Release();
                }
            });
            await Task.WhenAll(tasks);
        }

        private async void ArtistCard_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is not FrameworkElement fe || fe.DataContext is not ArtistDisplayItem artistItem) return;
            string artistName = artistItem.Artist;
            if (string.IsNullOrWhiteSpace(artistName)) return;

            var (artistId, photoUrl) = await ResolveVkArtistAsync(artistName);
            if (!string.IsNullOrWhiteSpace(photoUrl) && photoUrl != artistItem.ThumbnailUrl)
            {
                this.DispatcherQueue.TryEnqueue(() => artistItem.ThumbnailUrl = photoUrl);
            }

            if (!string.IsNullOrEmpty(artistId))
            {
                MainView.OpenSection(artistId, SectionView.SectionType.Artist);
                return;
            }

            MainView.OpenSearchSection(artistName);
        }

        private static void AnimateCardTransform(FrameworkElement element, double scale, double translateY, int durationMs)
        {
            if (element.RenderTransform is not CompositeTransform ct) return;
            var dur = TimeSpan.FromMilliseconds(durationMs);
            var ease = new ExponentialEase { Exponent = 5, EasingMode = EasingMode.EaseOut };
            var sb = new Storyboard();

            var sx = new DoubleAnimation { To = scale, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(sx, ct);
            Storyboard.SetTargetProperty(sx, "ScaleX");
            sb.Children.Add(sx);

            var sy = new DoubleAnimation { To = scale, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(sy, ct);
            Storyboard.SetTargetProperty(sy, "ScaleY");
            sb.Children.Add(sy);

            var ty = new DoubleAnimation { To = translateY, Duration = dur, EasingFunction = ease };
            Storyboard.SetTarget(ty, ct);
            Storyboard.SetTargetProperty(ty, "TranslateY");
            sb.Children.Add(ty);

            sb.Begin();
        }

        private void StatCard_PointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 1.015, -2, 160);
        }

        private void StatCard_PointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 1.0, 0, 180);
        }

        private void StatCard_PointerPressed(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 0.985, 0, 80);
        }

        private void StatCard_PointerReleased(object sender, PointerRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
                AnimateCardTransform(fe, 1.015, -2, 140);
        }

        private class StatsPlaylistProvider : IVKGetAudio
        {
            public StatsPlaylistProvider(List<Audio> audios, Microsoft.UI.Dispatching.DispatcherQueue dispatcher)
                : base(dispatcher)
            {
                itsAll = true;
                foreach (var a in audios)
                {
                    listAudio.Add(new ExtendedAudio(a, this));
                }
            }

            public override void GetTracks() => itsAll = true;
            public override long? getCount() => listAudio.Count;
            public override Uri getPhoto() => null;
            public override string getName() => "Топ прослушиваний";
            public override List<string> getPhotosList() => new List<string>();
        }
    }

    public class TrackDisplayItem
    {
        private static SolidColorBrush? _goldBrush;
        private static SolidColorBrush? _silverBrush;
        private static SolidColorBrush? _bronzeBrush;
        private static SolidColorBrush? _defaultRankBrush;

        public static SolidColorBrush GetRankBrush(int rank)
        {
            return rank switch
            {
                1 => _goldBrush ??= new SolidColorBrush(ColorHelper.FromArgb(255, 255, 215, 0)),
                2 => _silverBrush ??= new SolidColorBrush(ColorHelper.FromArgb(255, 192, 192, 192)),
                3 => _bronzeBrush ??= new SolidColorBrush(ColorHelper.FromArgb(255, 205, 127, 50)),
                _ => _defaultRankBrush ??= new SolidColorBrush(ColorHelper.FromArgb(180, 160, 160, 160))
            };
        }

        public int Rank { get; }
        public string RankDisplay { get; }
        public SolidColorBrush RankColorBrush { get; }

        public long AudioId { get; }
        public long OwnerId { get; }
        public string Title { get; }
        public string Artist { get; }
        public string ThumbnailUrl { get; }
        public long TrackDuration { get; }
        public long TotalSeconds { get; }
        public int TotalPlays { get; }
        public string FormattedTime { get; }
        public string FormattedPlays { get; }

        public TrackDisplayItem(TrackStatSummary summary, int rank)
        {
            Rank = rank;
            RankDisplay = rank switch
            {
                1 => "🥇",
                2 => "🥈",
                3 => "🥉",
                _ => $"#{rank}"
            };

            RankColorBrush = GetRankBrush(rank);

            AudioId = summary.AudioId;
            OwnerId = summary.OwnerId;
            Title = summary.Title;
            Artist = summary.Artist;
            ThumbnailUrl = summary.ThumbnailUrl;
            TrackDuration = summary.TrackDuration;
            TotalSeconds = summary.TotalSeconds;
            TotalPlays = summary.TotalPlays;
            FormattedTime = summary.FormattedTime;
            FormattedPlays = summary.FormattedPlays;
        }
    }

    public class ArtistDisplayItem : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        public int Rank { get; }
        public string RankDisplay { get; }
        public SolidColorBrush RankColorBrush { get; }

        public string Artist { get; }
        private string _thumbnailUrl;
        public string ThumbnailUrl
        {
            get => _thumbnailUrl;
            set
            {
                if (_thumbnailUrl != value)
                {
                    _thumbnailUrl = value;
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(ThumbnailUrl)));
                }
            }
        }
        public long TotalSeconds { get; }
        public int TracksCount { get; }
        public int TotalPlays { get; }
        public string FormattedTime { get; }
        public string FormattedTracks { get; }

        public ArtistDisplayItem(ArtistStatSummary summary, int rank)
        {
            Rank = rank;
            RankDisplay = rank switch
            {
                1 => "🥇",
                2 => "🥈",
                3 => "🥉",
                _ => $"#{rank}"
            };

            RankColorBrush = TrackDisplayItem.GetRankBrush(rank);

            Artist = summary.Artist;
            _thumbnailUrl = summary.ThumbnailUrl ?? "";
            TotalSeconds = summary.TotalSeconds;
            TracksCount = summary.TracksCount;
            TotalPlays = summary.TotalPlays;
            FormattedTime = summary.FormattedTime;
            FormattedTracks = summary.FormattedTracks;
        }
    }
}
