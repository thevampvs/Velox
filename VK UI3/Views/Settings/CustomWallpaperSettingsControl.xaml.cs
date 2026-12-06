using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VK_UI3.DB;
using Windows.Storage.Pickers;

namespace VK_UI3.Views.Settings
{
    public sealed partial class CustomWallpaperSettingsControl : UserControl
    {
        private bool _isInitializing = true;
        private CancellationTokenSource _blurCts;

        public CustomWallpaperSettingsControl()
        {
            this.InitializeComponent();
            this.Loaded += CustomWallpaperSettingsControl_Loaded;
            this.Unloaded += CustomWallpaperSettingsControl_Unloaded;
        }

        private void CustomWallpaperSettingsControl_Loaded(object sender, RoutedEventArgs e)
        {
            MainWindow.updateMica += OnBackdropChanged;
            this.DispatcherQueue.TryEnqueue(() =>
            {
                LoadSettings();
                UpdateVisibility();
            });
        }

        private void CustomWallpaperSettingsControl_Unloaded(object sender, RoutedEventArgs e)
        {
            MainWindow.updateMica -= OnBackdropChanged;
        }

        private void OnBackdropChanged(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                UpdateVisibility();
            });
        }

        private void UpdateVisibility()
        {
            var backdropSetting = SettingsTable.GetSetting("backDrop");
            string val = backdropSetting?.settingValue;
            bool isCustom = val == "custom_image";
            bool isTrackCover = val == "track_cover";

            if (isCustom)
            {
                this.Visibility = Visibility.Visible;
                HeaderTextBlock.Text = "Настройки своего фона";
                PickImageSection.Visibility = Visibility.Visible;
            }
            else if (isTrackCover)
            {
                this.Visibility = Visibility.Visible;
                HeaderTextBlock.Text = "Настройки адаптивного фона (обложки)";
                PickImageSection.Visibility = Visibility.Collapsed;
                PreviewBorder.Visibility = Visibility.Collapsed;
            }
            else
            {
                this.Visibility = Visibility.Collapsed;
            }
        }

        private void LoadSettings()
        {
            _isInitializing = true;
            try
            {
                var pathSetting = SettingsTable.GetSetting("customWallpaperPath");
                string path = pathSetting?.settingValue;

                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    PreviewBorder.Visibility = Visibility.Visible;
                    FileNameTextBlock.Text = Path.GetFileName(path);
                    try
                    {
                        using var fileStream = File.OpenRead(path);
                        var bmp = new BitmapImage();
                        _ = bmp.SetSourceAsync(fileStream.AsRandomAccessStream());
                        PreviewImage.Source = bmp;
                    }
                    catch
                    {
                        PreviewImage.Source = new BitmapImage(new Uri(path));
                    }
                }
                else
                {
                    PreviewBorder.Visibility = Visibility.Collapsed;
                    FileNameTextBlock.Text = string.Empty;
                    PreviewImage.Source = null;
                }

                double blur = 25;
                var blurSetting = SettingsTable.GetSetting("customWallpaperBlur");
                if (blurSetting != null && double.TryParse(blurSetting.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double b))
                {
                    blur = b;
                }
                BlurSlider.Value = blur;
                BlurValueTextBlock.Text = $"{(int)blur} px";

                double dim = 25;
                var dimSetting = SettingsTable.GetSetting("customWallpaperDim");
                if (dimSetting != null && double.TryParse(dimSetting.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d))
                {
                    dim = d;
                }
                DimSlider.Value = dim;
                DimValueTextBlock.Text = $"{(int)dim} %";
            }
            finally
            {
                _isInitializing = false;
            }
        }

        private async void PickImageButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var openPicker = new FileOpenPicker();
                var window = App.m_window ?? MainWindow.mainWindow;
                var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
                WinRT.Interop.InitializeWithWindow.Initialize(openPicker, hWnd);

                openPicker.ViewMode = PickerViewMode.Thumbnail;
                openPicker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
                openPicker.FileTypeFilter.Add(".jpg");
                openPicker.FileTypeFilter.Add(".jpeg");
                openPicker.FileTypeFilter.Add(".png");
                openPicker.FileTypeFilter.Add(".bmp");
                openPicker.FileTypeFilter.Add(".webp");

                var file = await openPicker.PickSingleFileAsync();
                if (file != null)
                {
                    string ext = Path.GetExtension(file.Path);
                    string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Velox");
                    if (!Directory.Exists(appDataDir))
                    {
                        Directory.CreateDirectory(appDataDir);
                    }

                    // Удаляем предыдущие временные файлы обоев
                    try
                    {
                        foreach (var oldFile in Directory.GetFiles(appDataDir, "custom_wallpaper*.*"))
                        {
                            try { File.Delete(oldFile); } catch { }
                        }
                    }
                    catch { }

                    string targetPath = Path.Combine(appDataDir, $"custom_wallpaper_{DateTime.Now.Ticks}{ext}");
                    File.Copy(file.Path, targetPath, true);

                    SettingsTable.SetSetting("customWallpaperPath", targetPath);

                    PreviewBorder.Visibility = Visibility.Visible;
                    FileNameTextBlock.Text = file.Name;
                    try
                    {
                        using var fileStream = File.OpenRead(targetPath);
                        var bmp = new BitmapImage();
                        await bmp.SetSourceAsync(fileStream.AsRandomAccessStream());
                        PreviewImage.Source = bmp;
                    }
                    catch
                    {
                        PreviewImage.Source = new BitmapImage(new Uri(targetPath));
                    }

                    MainWindow.mainWindow?.UpdateCustomWallpaper(forceReload: true);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CustomWallpaperSettingsControl] Error picking image: {ex.Message}");
            }
        }

        private void ClearImageButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SettingsTable.SetSetting("customWallpaperPath", string.Empty);
                PreviewBorder.Visibility = Visibility.Collapsed;
                FileNameTextBlock.Text = string.Empty;
                PreviewImage.Source = null;

                try
                {
                    string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Velox");
                    foreach (var oldFile in Directory.GetFiles(appDataDir, "custom_wallpaper*.*"))
                    {
                        try { File.Delete(oldFile); } catch { }
                    }
                }
                catch { }

                MainView.mainView?.UpdateWallpaper(null, 0);
                MainWindow.mainWindow?.UpdateCustomWallpaper(forceReload: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[CustomWallpaperSettingsControl] Error clearing image: {ex.Message}");
            }
        }

        private void BlurSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_isInitializing) return;

            int blurVal = (int)e.NewValue;
            BlurValueTextBlock.Text = $"{blurVal} px";
            SettingsTable.SetSetting("customWallpaperBlur", blurVal.ToString());

            _blurCts?.Cancel();
            _blurCts = new CancellationTokenSource();
            var token = _blurCts.Token;

            _ = Task.Run(async () =>
            {
                await Task.Delay(50, token);
                if (token.IsCancellationRequested) return;

                this.DispatcherQueue.TryEnqueue(() =>
                {
                    MainWindow.mainWindow?.SetCustomWallpaperBlur(blurVal);
                });
            });
        }

        private void DimSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_isInitializing) return;

            int dimVal = (int)e.NewValue;
            DimValueTextBlock.Text = $"{dimVal} %";
            SettingsTable.SetSetting("customWallpaperDim", dimVal.ToString());

            MainWindow.mainWindow?.SetCustomWallpaperDim(dimVal);
        }
    }
}
