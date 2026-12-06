using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using MusicX.Core.Models.General;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using VK_UI3.Views;
using VK_UI3.VKs;

namespace VK_UI3.Helpers.Animations
{
    public sealed partial class AnimatedSearch : Grid
    {
        private static readonly ConcurrentDictionary<string, (DateTime TimeUtc, ResponseData Data)> _searchCache =
            new(StringComparer.OrdinalIgnoreCase);
        private static readonly TimeSpan SearchCacheTtl = TimeSpan.FromMinutes(3);
        private const int MaxCacheEntries = 25;
        private const int MaxRecentQueries = 8;
        private const string RecentPrefix = "";

        private CancellationTokenSource? _suggestCts;
        private Storyboard? _visibilityStoryboard;
        private bool _isShowing;

        public AnimatedSearch()
        {
            this.InitializeComponent();
        }

        public static readonly DependencyProperty OriginalHeightProperty = DependencyProperty.Register(
            nameof(OriginalHeight), typeof(double?), typeof(AnimatedSearch), new PropertyMetadata(null));

        public double? OriginalHeight
        {
            get => (double?)GetValue(OriginalHeightProperty);
            set => SetValue(OriginalHeightProperty, value);
        }

        public string searchtext
        {
            get => searchTXT.Text;
            set => searchTXT.Text = value ?? string.Empty;
        }

        public static bool TryGetCachedSearch(string query, out ResponseData data)
        {
            data = null!;
            if (string.IsNullOrWhiteSpace(query))
                return false;

            if (_searchCache.TryGetValue(query.Trim(), out var entry))
            {
                if (DateTime.UtcNow - entry.TimeUtc <= SearchCacheTtl && entry.Data != null)
                {
                    data = entry.Data;
                    return true;
                }
                _searchCache.TryRemove(query.Trim(), out _);
            }
            return false;
        }

        public static void StoreCachedSearch(string query, ResponseData data)
        {
            if (string.IsNullOrWhiteSpace(query) || data == null)
                return;

            string key = query.Trim();
            _searchCache[key] = (DateTime.UtcNow, data);

            if (_searchCache.Count > MaxCacheEntries)
            {
                var oldest = _searchCache.OrderBy(kv => kv.Value.TimeUtc).FirstOrDefault().Key;
                if (!string.IsNullOrEmpty(oldest))
                {
                    _searchCache.TryRemove(oldest, out _);
                }
            }
        }

        public static void ClearCache()
        {
            _searchCache.Clear();
        }

        private static List<string> GetRecentQueries()
        {
            try
            {
                var raw = SettingsTable.GetSetting("recentSearchQueries")?.settingValue;
                if (string.IsNullOrWhiteSpace(raw))
                    return new List<string>();

                return raw.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim())
                    .Where(s => !string.IsNullOrEmpty(s))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(MaxRecentQueries)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static void SaveRecentQuery(string query)
        {
            try
            {
                string trimmed = query.Trim();
                if (string.IsNullOrEmpty(trimmed))
                    return;

                var list = GetRecentQueries();
                list.RemoveAll(q => string.Equals(q, trimmed, StringComparison.OrdinalIgnoreCase));
                list.Insert(0, trimmed);
                if (list.Count > MaxRecentQueries)
                    list = list.Take(MaxRecentQueries).ToList();

                SettingsTable.SetSetting("recentSearchQueries", string.Join("\n", list));
            }
            catch { }
        }

        private void ShowRecentSuggestions()
        {
            var recent = GetRecentQueries().Select(q => RecentPrefix + q).ToList();
            searchTXT.ItemsSource = recent.Count > 0 ? recent : null;
        }

        public void FocusSearchBox()
        {
            try
            {
                searchTXT.Focus(FocusState.Programmatic);
            }
            catch { }
        }

        public Task Hide()
        {
            if (!_isShowing && this.Visibility == Visibility.Collapsed)
                return Task.CompletedTask;

            _isShowing = false;
            _suggestCts?.Cancel();
            _visibilityStoryboard?.Stop();

            var sb = new Storyboard();
            var duration = TimeSpan.FromMilliseconds(200);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };

            var moveY = new DoubleAnimation { To = -22, Duration = duration, EasingFunction = ease };
            Storyboard.SetTarget(moveY, SearchTransform);
            Storyboard.SetTargetProperty(moveY, "TranslateY");

            var scaleX = new DoubleAnimation { To = 0.95, Duration = duration, EasingFunction = ease };
            Storyboard.SetTarget(scaleX, SearchTransform);
            Storyboard.SetTargetProperty(scaleX, "ScaleX");

            var scaleY = new DoubleAnimation { To = 0.88, Duration = duration, EasingFunction = ease };
            Storyboard.SetTarget(scaleY, SearchTransform);
            Storyboard.SetTargetProperty(scaleY, "ScaleY");

            var fadeOut = new DoubleAnimation { To = 0, Duration = duration, EasingFunction = ease };
            Storyboard.SetTarget(fadeOut, SearchCard);
            Storyboard.SetTargetProperty(fadeOut, "Opacity");

            sb.Children.Add(moveY);
            sb.Children.Add(scaleX);
            sb.Children.Add(scaleY);
            sb.Children.Add(fadeOut);
            sb.Completed += (_, _) =>
            {
                if (!_isShowing)
                    this.Visibility = Visibility.Collapsed;
            };

            _visibilityStoryboard = sb;
            sb.Begin();
            return Task.CompletedTask;
        }

        public Task Show()
        {
            if (_isShowing && this.Visibility == Visibility.Visible)
                return Task.CompletedTask;

            _isShowing = true;
            _visibilityStoryboard?.Stop();
            this.Visibility = Visibility.Visible;

            var sb = new Storyboard();
            var moveDuration = TimeSpan.FromMilliseconds(360);
            var backEase = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
            var fadeEase = new CubicEase { EasingMode = EasingMode.EaseOut };

            var moveY = new DoubleAnimation { From = -30, To = 0, Duration = moveDuration, EasingFunction = backEase };
            Storyboard.SetTarget(moveY, SearchTransform);
            Storyboard.SetTargetProperty(moveY, "TranslateY");

            var scaleX = new DoubleAnimation { From = 0.94, To = 1.0, Duration = moveDuration, EasingFunction = backEase };
            Storyboard.SetTarget(scaleX, SearchTransform);
            Storyboard.SetTargetProperty(scaleX, "ScaleX");

            var scaleY = new DoubleAnimation { From = 0.86, To = 1.0, Duration = moveDuration, EasingFunction = backEase };
            Storyboard.SetTarget(scaleY, SearchTransform);
            Storyboard.SetTargetProperty(scaleY, "ScaleY");

            var fadeIn = new DoubleAnimation { From = 0, To = 1.0, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = fadeEase };
            Storyboard.SetTarget(fadeIn, SearchCard);
            Storyboard.SetTargetProperty(fadeIn, "Opacity");

            sb.Children.Add(moveY);
            sb.Children.Add(scaleX);
            sb.Children.Add(scaleY);
            sb.Children.Add(fadeIn);

            _visibilityStoryboard = sb;
            sb.Begin();
            return Task.CompletedTask;
        }

        private void AutoSuggestBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(searchTXT.Text))
            {
                ShowRecentSuggestions();
            }
        }

        private void AutoSuggestBox_LostFocus(object sender, RoutedEventArgs e)
        {
        }

        private async void AutoSuggestBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
                return;

            string query = sender.Text?.Trim() ?? string.Empty;
            _suggestCts?.Cancel();

            if (string.IsNullOrEmpty(query))
            {
                SetSuggestLoading(false);
                ShowRecentSuggestions();
                return;
            }

            if (query.Length < 2)
            {
                SetSuggestLoading(false);
                var matchingRecent = GetRecentQueries()
                    .Where(q => q.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .Select(q => RecentPrefix + q)
                    .ToList();
                sender.ItemsSource = matchingRecent.Count > 0 ? matchingRecent : null;
                return;
            }

            _suggestCts = new CancellationTokenSource();
            var token = _suggestCts.Token;

            try
            {
                await Task.Delay(260, token);
                if (token.IsCancellationRequested)
                    return;

                ResponseData res;
                if (!TryGetCachedSearch(query, out res))
                {
                    SetSuggestLoading(true);
                    res = await VK.vkService.GetAudioSearchAsync(query);
                    if (token.IsCancellationRequested)
                        return;
                    StoreCachedSearch(query, res);
                }

                var items = BuildSuggestionsList(res);
                sender.ItemsSource = items.Count > 0 ? items : null;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AnimatedSearch] Autocomplete error: {ex.Message}");
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    SetSuggestLoading(false);
                }
            }
        }

        private void SetSuggestLoading(bool isLoading)
        {
            SuggestLoadingRing.IsActive = isLoading;
            SuggestLoadingRing.Visibility = isLoading ? Visibility.Visible : Visibility.Collapsed;
        }

        private static List<string> BuildSuggestionsList(ResponseData? res)
        {
            var results = new List<string>();
            if (res == null)
                return results;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddUnique(string? text)
            {
                if (string.IsNullOrWhiteSpace(text))
                    return;
                string cleaned = text.Trim();
                if (seen.Add(cleaned))
                    results.Add(cleaned);
            }

            if (res.Suggestions != null)
            {
                foreach (var s in res.Suggestions)
                {
                    AddUnique(s?.Title);
                    if (results.Count >= 10)
                        return results;
                }
            }

            if (res.Artists != null)
            {
                foreach (var a in res.Artists)
                {
                    AddUnique(a?.Name);
                    if (results.Count >= 10)
                        return results;
                }
            }

            if (res.Audios != null)
            {
                foreach (var track in res.Audios)
                {
                    string label = !string.IsNullOrWhiteSpace(track?.Artist) && !string.IsNullOrWhiteSpace(track?.Title)
                        ? $"{track.Artist} — {track.Title}"
                        : (track?.Title ?? track?.Artist ?? string.Empty);
                    AddUnique(label);
                    if (results.Count >= 10)
                        return results;
                }
            }

            return results;
        }

        private void AutoSuggestBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is string selected)
            {
                string cleaned = StripRecentPrefix(selected);
                sender.Text = cleaned;
                ExecuteSearch(cleaned);
            }
        }

        private void AutoSuggestBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            string query = args.ChosenSuggestion is string chosen
                ? StripRecentPrefix(chosen)
                : StripRecentPrefix(args.QueryText ?? searchTXT.Text ?? string.Empty);

            ExecuteSearch(query);
        }

        private static string StripRecentPrefix(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;
            return text.StartsWith(RecentPrefix, StringComparison.Ordinal)
                ? text.Substring(RecentPrefix.Length).Trim()
                : text.Trim();
        }

        private void ExecuteSearch(string query)
        {
            _suggestCts?.Cancel();
            SetSuggestLoading(false);

            if (string.IsNullOrWhiteSpace(query))
            {
                MainView.OpenSection("search", SectionView.SectionType.Search);
                return;
            }

            SaveRecentQuery(query);
            MainView.OpenSearchSection(query);
        }
    }
}
