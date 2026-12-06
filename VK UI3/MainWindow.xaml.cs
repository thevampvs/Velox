#define SKIP_ERROR_PRONE_CODE
using DevWinUI;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using SetupLib;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using VK_UI3.DB;
using DevWinUI;

using VK_UI3.DownloadTrack;
using VK_UI3.Helpers;
using VK_UI3.Services;
using VK_UI3.Views;
using VK_UI3.Views.LoginWindow;
using VK_UI3.Views.Notification;
using VK_UI3.Views.Upload;
using VK_UI3.VKs;
using Windows.Foundation;
using Windows.Media;
using Windows.UI.ViewManagement;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using WinRT.Interop;

namespace VK_UI3
{
    public sealed partial class MainWindow : Microsoft.UI.Xaml.Window
    {
        #region Fields and Properties
        internal static HWND hvn;
        AppWindow m_AppWindow = null;
        public static MainWindow mainWindow;
        public static DispatcherQueue dispatcherQueue { get; private set; }
        public static Frame contentFrame;
        public static EventHandler updateMica;
        public static EventHandler onRefreshClicked;
        public EventHandler onBackClicked;
        public ConfettiService ConfettiService { get; private set; }
        public static WeakEventManager onDownloadClicked = new WeakEventManager();
        public static DownloadFileWithProgress downloadFileWithProgress = null;

        private Microsoft.Win32.SafeHandles.SafeFileHandle iIcon;

        private delegate IntPtr WinProc(HWND hWnd, uint Msg, WPARAM wParam, IntPtr lParam);
        private WinProc newWndProc = null;
        private IntPtr oldWndProc = IntPtr.Zero;
        private bool addClosed = false;
        public bool justClose = false;
        #endregion

        #region Constants
        private const uint WM_GETMINMAXINFO = 0x0024;
        #endregion

        #region Initialization
        public MainWindow()
        {
            InitializeSystemIntegration();

            InitializeComponent();
            InitializeWindowProperties();
            InitializeEventHandlers();
            InitializeUIComponents();
            InitializeNavigation();
            MediaPlayerService.Initialize(this);
        }

        private void InitializeWindowProperties()
        {
            m_AppWindow = this.AppWindow;
            this.Title = "Velox";
            if (m_AppWindow != null)
            {
                m_AppWindow.Title = "Velox";
            }
            mainWindow = this;
            contentFrame = ContentFrame;
            this.ExtendsContentIntoTitleBar = true;
            this.SetTitleBar(AppTitleBar);

            try
            {
                var hwnd = WindowNative.GetWindowHandle(this);
                if (hwnd != IntPtr.Zero)
                {
                    int darkMode = 1;
                    DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref darkMode, sizeof(int));
                    int darkBorder = 0x00181818;
                    DwmSetWindowAttribute(hwnd, 34 /* DWMWA_BORDER_COLOR */, ref darkBorder, sizeof(int));
                }
            }
            catch { }
        }

        private void InitializeEventHandlers()
        {
            this.Activated += MainWindow_Activated;
            this.Closed += MainWindow_CloseRequested;
            AppTitleBar.Loaded += AppTitleBar_Loaded;
            AppTitleBar.SizeChanged += AppTitleBar_SizeChanged;
            ContentFrame.Navigated += ContentFrame_Navigated;

            PlayListDownload.OnEndAllDownload += OnEndAllDownload_Event;
            VK_UI3.Views.Tasks.TaskAction.tasks.CollectionChanged += Tasks_CollectionChanged;
            VK_UI3.Views.Notification.Notification.Notifications.CollectionChanged += Notifications_CollectionChanged;
            UploadTrack.UploadsTracks.CollectionChanged += UploadsTracks_CollectionChanged;

            AnimatedButton.AnimationCompleted += ResizeTabBar;
            DownLoadBTN.AnimationCompleted += ResizeTabBar;
            BackBTN.AnimationCompleted += ResizeTabBar;
            ProfilesBTN.AnimationCompleted += ResizeTabBar;
            UploadBTN.AnimationCompleted += ResizeTabBar;

        }
        // Win32 API функции
        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);


        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        // Константы стилей
        private const int GWL_EXSTYLE = -20;
        private const uint WS_EX_TOOLWINDOW = 0x00000080;

        private TrayIconManager _trayIconManager = null;
        public void HideFromTaskbar()
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            if (hwnd == IntPtr.Zero)
                return;

            var extendedStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
            SetWindowLongPtr(hwnd, GWL_EXSTYLE,
                (IntPtr)(extendedStyle.ToInt64() | WS_EX_TOOLWINDOW));

            ShowWindow(hwnd, 0);
        }
        private const int WS_EX_APPWINDOW = 0x00040000;

        public void ShowWindowAgain()
        {
            var hwnd = WindowNative.GetWindowHandle(this);
            if (hwnd == IntPtr.Zero)
                return;

            // Получаем текущие расширенные стили
            IntPtr extendedStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE);

            // Убираем флаг WS_EX_TOOLWINDOW
            extendedStyle = (IntPtr)(extendedStyle.ToInt64() & ~WS_EX_TOOLWINDOW);

            // Опционально: добавляем WS_EX_APPWINDOW для явного указания на показ в панели задач
            extendedStyle = (IntPtr)(extendedStyle.ToInt64() | WS_EX_APPWINDOW);

            // Устанавливаем обновлённые стили
            SetWindowLongPtr(hwnd, GWL_EXSTYLE, extendedStyle);

            var hWnd = WindowNative.GetWindowHandle(this);
            ShowWindow(hWnd, 5); // Показать окно
            _trayIconManager?.HideTrayIcon();
        }




        private void SetRegionsForCustomTitleBar()
        {
            // Specify the interactive regions of the title bar.
            if (AppTitleBar.XamlRoot == null)
                return;
            double scaleAdjustment = AppTitleBar.XamlRoot.RasterizationScale;
            var nonClientInputSrc = InputNonClientPointerSource.GetForWindowId(m_AppWindow.Id);


            // Получите все дочерние элементы StackPanel
            var children = AppTitleBar.Children;

            // Создайте список для хранения прямоугольников каждого элемента
            List<Windows.Graphics.RectInt32> rects = new List<Windows.Graphics.RectInt32>();

            foreach (var child in children)
            {
                var frameworkElement = child as FrameworkElement;
                // Пропустите TitIcon и AppTitle
                if (frameworkElement.Name == "TitIcon" || frameworkElement.Name == "AppTitle")
                    continue;

                // Получите границы каждого элемента
                var transform = child.TransformToVisual(null);
                var bounds = transform.TransformBounds(new Rect(0, 0, frameworkElement.ActualWidth, frameworkElement.ActualHeight));

                // Преобразуйте координаты DPI

                var rect = new Windows.Graphics.RectInt32(
                    _X: (int)Math.Round(bounds.X * scaleAdjustment),
                    _Y: (int)Math.Round(bounds.Y * scaleAdjustment),
                    _Width: (int)Math.Round(bounds.Width * scaleAdjustment),
                    _Height: (int)Math.Round(bounds.Height * scaleAdjustment)
                );

                // Добавьте прямоугольник в список
                rects.Add(rect);
            }

            // Установите области, которые будут прозрачными для кликов мыши
            nonClientInputSrc.SetRegionRects(NonClientRegionKind.Passthrough, rects.ToArray());


        }

        private void ResizeTabBar()
        {
            SetRegionsForCustomTitleBar();
        }

        private static bool _ambientExitHooked = false;

        private void InitializeUIComponents()
        {
            if (!_ambientExitHooked)
            {
                _ambientExitHooked = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanupAmbientCoverCache();
            }
            CleanupAmbientCoverCache();

            VK.api.RequestsPerSecond = 150;
            CheckMica();
            updateMica += OnUpdateMica;
            VK_UI3.Services.MediaPlayerService.AudioPlayedChangeEvent += MediaPlayerService_AudioPlayedChangeEvent;
            VK_UI3.Services.DynamicAccentService.Initialize(this.DispatcherQueue);

            AppWindowTitleBar m_TitleBar = m_AppWindow.TitleBar;
            ApplyTransparentTitleBarColors(m_TitleBar);

            UISettings uI = new();
            uI.ColorValuesChanged += UI_ColorValuesChanged;
        }

        private bool _isClosing = false;

        private void ShutdownAppResources()
        {
            if (_isClosing) return;
            _isClosing = true;
            try
            {
                this.Activated -= MainWindow_Activated;
                VK_UI3.Services.MediaPlayerService.AudioPlayedChangeEvent -= MediaPlayerService_AudioPlayedChangeEvent;
            }
            catch { }

            try
            {
                if (VK_UI3.Services.MediaPlayerService.MediaPlayer != null)
                {
                    VK_UI3.Services.MediaPlayerService.MediaPlayer.Pause();
                    VK_UI3.Services.MediaPlayerService.MediaPlayer.Source = null;
                }
            }
            catch { }

            try { VK_UI3.Services.AudioVisualizerService.Stop(); } catch { }
            try { VK_UI3.Services.ListenTogetherHostManager.StopServer(); } catch { }
            try { MiniPlayerWindow.CurrentInstance?.Close(); } catch { }
            try
            {
                if (CustomWallpaperImage != null)
                    CustomWallpaperImage.Source = null;
            }
            catch { }
            CleanupAmbientCoverCache();
        }

        private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
        {
            if (_isClosing) return;
            try
            {
                if (m_AppWindow?.TitleBar != null)
                {
                    ApplyTransparentTitleBarColors(m_AppWindow.TitleBar);
                }
            }
            catch { }
        }

        private void ApplyTransparentTitleBarColors(AppWindowTitleBar titleBar)
        {
            bool isDark = true;
            if (this.Content is FrameworkElement fe && fe.ActualTheme != ElementTheme.Default)
            {
                isDark = fe.ActualTheme == ElementTheme.Dark;
            }
            else if (Application.Current != null)
            {
                isDark = Application.Current.RequestedTheme == ApplicationTheme.Dark;
            }

            titleBar.ButtonForegroundColor = isDark ? Colors.White : Colors.Black;
            titleBar.ButtonInactiveForegroundColor = isDark
                ? Windows.UI.Color.FromArgb(160, 255, 255, 255)
                : Windows.UI.Color.FromArgb(160, 0, 0, 0);
            titleBar.BackgroundColor = Colors.Transparent;
            titleBar.InactiveBackgroundColor = Colors.Transparent;
            titleBar.ButtonBackgroundColor = Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        }

        private void InitializeSystemIntegration()
        {
            
            dispatcherQueue = this.DispatcherQueue;
            SubClassing();

            // Инициализируем сервис горячих клавиш после создания оконной процедуры
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (hwnd != IntPtr.Zero)
            {
                HotkeyService.Initialize(hwnd, this.DispatcherQueue);
            }

            string assetsPath;
            try
            {
                 assetsPath = Windows.ApplicationModel.Package.Current.InstalledLocation.Path;
            }
            catch (InvalidOperationException)
            {
                assetsPath = Path.Combine(AppContext.BaseDirectory, "Assets");
            }
            string iconPath = Path.Combine(assetsPath, "icon.ico");
            LoadIcon(iconPath);

            hvn = (HWND)WinRT.Interop.WindowNative.GetWindowHandle(this);
        }

        private void InitializeNavigation()
        {
            if (SettingsTable.GetSetting("createShortcut") is null)
            {
               _= ShortcutManager.CreateDesktopShortcutAsync();
                SettingsTable.SetSetting("createShortcut", "1");

                if (!Packaged.IsPackaged())
                {
                   _= ShortcutManager.CreateStartMenuShortcutAsync();
                }
            }

            var navigationInfo = new NavigationInfo { SourcePageType = this };
            if (AccountsDB.GetAllAccounts().Count == 0)
            {
                GoLogin();
            }
            else
            {
                ContentFrame.Navigate(typeof(MainView), navigationInfo, new DrillInNavigationTransitionInfo());
            }
        }

        #endregion

        #region Window Management
        private void MainWindow_CloseRequested(object sender, WindowEventArgs args)
        {
            // Если включено скрытие в трей, сразу прячем окно и не проверяем активные загрузки.
            var hideTray = DB.SettingsTable.GetSetting("hideTray");
            if (hideTray == null)
            {
                args.Handled = true;

                showDialogTrayAsync();
                return;
            }



        
            // Если принудительное закрытие (justClose) – завершаем приложение.
            if (justClose)
            {
                ShutdownAppResources();
                Application.Current.Exit();
                return;
            }
            if (hideTray.settingValue.Equals("1"))
            {
                args.Handled = true;
                var hwnd = WindowNative.GetWindowHandle(this);
                if (_trayIconManager == null)
                {
                    _trayIconManager = new TrayIconManager(hwnd, this);
                } else
                {
                    _trayIconManager.ShowTrayIconAgain();
                }
                HideFromTaskbar();
                return;
            }
            // Если есть активные загрузки – предлагаем пользователю варианты.
            if (PlayListDownload.PlayListDownloads.Count != 0)
            {
                args.Handled = true;
                HandleCloseWithActiveDownloads();
                return;
            }

            // Если нет никаких особенностей – закрываем приложение.
            ShutdownAppResources();
            Application.Current.Exit();
        }

        private async Task showDialogTrayAsync()
        {
            var dialog = new ContentDialog
            {
                Title = "Спрятать окно в трей?",
                Content = "Укажите, как желаете, чтобы вело себя окно при закрытии?",
                PrimaryButtonText = "Закрывать",
                SecondaryButtonText = "Прятать в трей",
                CloseButtonText = "Отмена"
            };

            dialog.Resources["ContentDialogMaxWidth"] = double.PositiveInfinity;
            dialog.XamlRoot = this.Content.XamlRoot;

            var result = await dialog.ShowAsync();

            if (result == ContentDialogResult.Primary)
            {
                DB.SettingsTable.SetSetting("hideTray", "0");
                ShutdownAppResources();
                Application.Current.Exit();
            }
            else if (result == ContentDialogResult.Secondary)
            {

                DB.SettingsTable.SetSetting("hideTray", "1");
                Application.Current.Exit();

            }
        }

        private async void HandleCloseWithActiveDownloads()
        {
            var dialog = new ContentDialog
            {
                Title = "Загрузка еще не завершена",
                Content = "Вы уверены, что хотите закрыть приложение, несмотря на активные загрузки?",
                PrimaryButtonText = "Да, закрыть",
                SecondaryButtonText = "Закрыть по завершению",
                CloseButtonText = "Отмена"
            };

            dialog.Resources["ContentDialogMaxWidth"] = double.PositiveInfinity;
            dialog.XamlRoot = this.Content.XamlRoot;

            var result = await dialog.ShowAsync();

            if (result == ContentDialogResult.Primary)
            {
                // Закрываем приложение немедленно.
                justClose = true;
                ShutdownAppResources();
                Application.Current.Exit();
            }
            else if (result == ContentDialogResult.Secondary && !addClosed)
            {
                // Подписываемся на событие завершения всех загрузок, чтобы закрыть приложение после их окончания.
                addClosed = true;
                PlayListDownload.OnEndAllDownload += close;
            }
            // При выборе "Отмена" – ничего не делаем, окно остаётся открытым.
        }

        private void close(object sender, EventArgs e)
        {
            ShutdownAppResources();
            Application.Current.Exit();
        }
        #endregion

        #region UI Controls Visibility
        public void backBTNShow() => BackBTN.ShowButton();
        public void backBTNHide() => BackBTN.HideButton();

        private static readonly Random _reactionRandom = new();

        public void ShowFloatingReaction(string emoji)
        {
            if (string.IsNullOrWhiteSpace(emoji) || ReactionOverlayCanvas == null) return;

            this.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    double canvasW = ReactionOverlayCanvas.ActualWidth > 100 ? ReactionOverlayCanvas.ActualWidth : 900;
                    double canvasH = ReactionOverlayCanvas.ActualHeight > 100 ? ReactionOverlayCanvas.ActualHeight : 600;

                    var tb = new TextBlock
                    {
                        Text = emoji,
                        FontSize = 34,
                        Opacity = 1.0,
                        IsHitTestVisible = false
                    };

                    double startX = _reactionRandom.NextDouble() * Math.Max(100, canvasW - 140) + 60;
                    double startY = canvasH - 110;

                    Canvas.SetLeft(tb, startX);
                    Canvas.SetTop(tb, startY);
                    ReactionOverlayCanvas.Children.Add(tb);

                    var sb = new Storyboard();
                    var moveY = new DoubleAnimation
                    {
                        From = startY,
                        To = startY - 240 - _reactionRandom.Next(0, 80),
                        Duration = TimeSpan.FromMilliseconds(1600),
                        EnableDependentAnimation = true,
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                    };
                    Storyboard.SetTarget(moveY, tb);
                    Storyboard.SetTargetProperty(moveY, "(Canvas.Top)");

                    var fadeOut = new DoubleAnimation
                    {
                        From = 1.0,
                        To = 0.0,
                        BeginTime = TimeSpan.FromMilliseconds(600),
                        Duration = TimeSpan.FromMilliseconds(1000)
                    };
                    Storyboard.SetTarget(fadeOut, tb);
                    Storyboard.SetTargetProperty(fadeOut, "Opacity");

                    sb.Children.Add(moveY);
                    sb.Children.Add(fadeOut);
                    sb.Completed += (_, _) => ReactionOverlayCanvas.Children.Remove(tb);
                    sb.Begin();
                }
                catch { }
            });
        }

        public void ShowFullScreenPlayer()
        {
            if (FullScreenPlayer != null && FullScreenPlayer.TopBarDragArea != null)
            {
                this.SetTitleBar(FullScreenPlayer.TopBarDragArea);
            }
            else
            {
                ClearTitleBar();
            }
            FullScreenPlayer?.Show();
        }

        public void HideFullScreenPlayer()
        {
            FullScreenPlayer?.Hide();
            RestoreTitleBar();
        }

        public void ClearTitleBar()
        {
            this.SetTitleBar(null);
        }

        public void RestoreTitleBar()
        {
            this.SetTitleBar(AppTitleBar);
        }

        public void MainWindow_showRefresh()
        {
            AnimatedButton.ShowButton();
            UpdateTitleBarRegions();
        }

        public void MainWindow_hideRefresh()
        {
            AnimatedButton.HideButton();
            UpdateTitleBarRegions();
        }

        public void MainWindow_showDownload()
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                DownLoadBTN.ShowButton();
                DownLoadBTN.Flyout.ShowAt(DownLoadBTN);
                UpdateTitleBarRegions();
            });
        }

        public void MainWindow_hideDownload()
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                try
                {
                    DownLoadBTN.Flyout?.Hide();
                }
                catch { }
                DownLoadBTN.HideButton();
                UpdateTitleBarRegions();
            });
        }
        #endregion

        #region Title Bar and Regions Management
        private void AppTitleBar_Loaded(object sender, RoutedEventArgs e)
        {
            if (ExtendsContentIntoTitleBar)
            {
                MainWindow_hideDownload();
                MainWindow_hideRefresh();
                backBTNHide();
                UploadBTN.HideButton();
                UpdateTitleBarRegions();
            }
            checkNotifications();
            InitializeSnow();

            // Инициализация конфетти
            ConfettiService = new ConfettiService(ConfettiCanon);
            ConfettiService.Initialize();

            // Проверка версии и запуск приветственного конфетти при обновлении
            CheckVersionAndFireConfetti();
        }

        private void CheckVersionAndFireConfetti()
        {
            try
            {
                var assemblyVersion = Assembly.GetExecutingAssembly().GetName().Version;
                var currentVersion = $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}.{assemblyVersion.Revision}";

                var savedVersion = SettingsTable.GetSetting("appVersion");
                if (savedVersion == null || savedVersion.settingValue != currentVersion)
                {
                    SettingsTable.SetSetting("appVersion", currentVersion);

                    // Если конфетти включено, запускаем приветственный салют
                    if (ConfettiService != null)
                    {
                        ConfettiService.FireSchoolPrideConfetti();
                    }
                }
            }
            catch
            {
                // Игнорируем ошибки при проверке версии
            }
        }

        private async void checkNotifications()
        {
            try
            {
                var not = new Helpers.NotificationsGetter();
                var notifs = await not.GetNotificationsAsync();

                foreach (var item in notifs)
                {
                    try
                    {
                        // Преобразуем кнопки из нового формата
                        var buttons = new List<ButtonNotification>();
                        if (item.Buttons != null && item.Buttons.Count > 0)
                        {
                            foreach (var btn in item.Buttons)
                            {
                                buttons.Add(CreateButtonNotification(btn));
                            }
                        }
                        // Для обратной совместимости: если есть Links, но нет Buttons
                        else if (item.Links != null && item.Links.Count > 0)
                        {
                            foreach (var link in item.Links)
                            {
                                buttons.Add(CreateButtonNotification(link));
                            }
                        }

                        // Создаем поле ввода, если есть
                        InputField inputField = null;
                        if (item.Input != null)
                        {
                            inputField = new InputField(
                                item.Input.Type,
                                item.Input.Placeholder,
                                item.Input.Required,
                                item.Input.MaxLength,
                                ""
                            );
                        }

                        // Определяем, нужно ли показывать до ответа
                        bool showUntilAnswered = item.Type == NotificationType.Survey && item.ShowUntilAnswered;

                        // Создаем уведомление
                        if (item.Type == NotificationType.Survey)
                        {
                            new Notification(
                                item.Header,
                                item.Message,
                                buttons,
                                inputField,
                                showUntilAnswered,
                                item.DismissButton,
                                item.Id
                            );
                        }
                        else
                        {
                            // Стандартное уведомление (для обратной совместимости используем старый конструктор)
                            // Но поддерживаем список кнопок
                            var notification = new Notification(item.Header, item.Message);
                            notification.Type = NotificationType.Standard;
                            notification.Buttons.AddRange(buttons);
                            if (inputField != null)
                                notification.InputField = inputField;
                            // Если есть ID, устанавливаем SurveyId (может быть полезно для отслеживания)
                            if (item.Id > 0)
                                notification.SurveyId = item.Id;
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Ошибка создания уведомления: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Ошибка загрузки уведомлений: {ex.Message}");
            }
        }

        private ButtonNotification CreateButtonNotification(NotificationLink link)
        {
            // Используем новый конструктор с ActionType.Url
            return new ButtonNotification(
                link.Name,
                ButtonActionType.Url,
                link.Url,
                true // закрыть уведомление после нажатия
            );
        }

        private ButtonNotification CreateButtonNotification(NotificationButton button)
        {
            // Используем конструктор с ActionType и ActionValue
            // closeNotification = true, чтобы уведомление закрывалось после нажатия
            return new ButtonNotification(
                button.Text,
                button.Action,
                button.Value,
                true
            );
        }


        #region Snow
        private void InitializeSnow()
        {
            var enabledSnowSetting = SettingsTable.GetSetting("snowflakesEnabled");

            if (enabledSnowSetting == null)
            {
                InitializeSnowBySeason();
                return;
            }

            if (enabledSnowSetting.settingValue == "1")
            {
                SetFlakeCount();
                SetRainbowMode();
                SetFlakeColor();
                snow.Start();
            }
            else
            {
                snow.Stop();
                // Устанавливаем свойства, даже если снежинки выключены
                SetFlakeCount();
                SetRainbowMode();
                SetFlakeColor();
            }

            
        }

        private void InitializeSnowBySeason()
        {
            int currentMonth = DateTime.Now.Month;
            bool isWinter = currentMonth == 12 || currentMonth == 1 || currentMonth == 2;

            if (isWinter)
            {
                SetFlakeCount();
                SetRainbowMode();
                SetFlakeColor();
                snow.Start();
            }
        }

        private void SetFlakeCount()
        {
            var countSetting = SettingsTable.GetSetting("snowflakesCount");
            snow.FlakeCount = countSetting == null
                ? 100
                : ParseSnowflakeCount(countSetting.settingValue);
        }

        private int ParseSnowflakeCount(string value)
        {
            if (int.TryParse(value, out int count) && count > 0)
            {
                return count;
            }

            // Значение по умолчанию при некорректных данных
            return 100;
        }

        private void SetRainbowMode()
        {
            var rainbowSetting = SettingsTable.GetSetting("snowflakesUseRainbowColors");
            snow.UseRainbowColors = rainbowSetting != null && rainbowSetting.settingValue.Equals("1");
        }

        private void SetFlakeColor()
        {
            var colorSetting = SettingsTable.GetSetting("snowflakesColor");
            if (colorSetting != null && !string.IsNullOrEmpty(colorSetting.settingValue))
            {
                try
                {
                    string colorStr = colorSetting.settingValue.Trim();
                    if (colorStr.StartsWith("#"))
                    {
                        colorStr = colorStr.Substring(1);
                        if (colorStr.Length == 6)
                        {
                            colorStr = "FF" + colorStr;
                        }
                        if (colorStr.Length == 8)
                        {
                            byte a = Convert.ToByte(colorStr.Substring(0, 2), 16);
                            byte r = Convert.ToByte(colorStr.Substring(2, 2), 16);
                            byte g = Convert.ToByte(colorStr.Substring(4, 2), 16);
                            byte b = Convert.ToByte(colorStr.Substring(6, 2), 16);
                            snow.FlakeColor = Windows.UI.Color.FromArgb(a, r, g, b);
                            return;
                        }
                    }
                }
                catch
                {
                    // В случае ошибки используем цвет по умолчанию
                }
            }
            // Цвет по умолчанию (белый)
            snow.FlakeColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
        }

        public VK_UI3.SnowFlake.SnowFlakeEffect Snow { get { return snow; }  }

        #endregion

        private void AppTitleBar_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (ExtendsContentIntoTitleBar)
                UpdateTitleBarRegions();
        }

        private void UpdateTitleBarRegions()
        {
            if (AppTitleBar.XamlRoot == null)
                return;

            double scaleAdjustment = AppTitleBar.XamlRoot.RasterizationScale;
            var nonClientInputSrc = InputNonClientPointerSource.GetForWindowId(m_AppWindow.Id);
            var children = AppTitleBar.Children;
            var rects = new List<Windows.Graphics.RectInt32>();

            foreach (var child in children)
            {
                if (child is not FrameworkElement frameworkElement)
                    continue;
                if (frameworkElement.Name == "TitIcon" || frameworkElement.Name == "AppTitle")
                    continue;

                var transform = child.TransformToVisual(null);
                var bounds = transform.TransformBounds(new Rect(0, 0, frameworkElement.ActualWidth, frameworkElement.ActualHeight));

                rects.Add(new Windows.Graphics.RectInt32(
                    _X: (int)Math.Round(bounds.X * scaleAdjustment),
                    _Y: (int)Math.Round(bounds.Y * scaleAdjustment),
                    _Width: (int)Math.Round(bounds.Width * scaleAdjustment),
                    _Height: (int)Math.Round(bounds.Height * scaleAdjustment)
                ));
            }

            nonClientInputSrc.SetRegionRects(NonClientRegionKind.Passthrough, rects.ToArray());
        }
        #endregion

        #region Event Handlers
        private void ContentFrame_Navigated(object sender, NavigationEventArgs e) => backBTNHide();

        private void OnEndAllDownload_Event(object sender, EventArgs e)
        {
            if (MainWindow.downloadFileWithProgress == null)
            {
                MainWindow_hideDownload();
            }
        }

        private void OnUpdateMica(object sender, EventArgs e) => CheckMica();

        private void UI_ColorValuesChanged(UISettings sender, object args)
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () =>
            {
                if (m_AppWindow?.TitleBar != null)
                {
                    ApplyTransparentTitleBarColors(m_AppWindow.TitleBar);
                }
            });
        }

        private void Tasks_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (VK_UI3.Views.Tasks.TaskAction.tasks.Count == 0)
            {
                TasksBTN.HideButton();
                TasksBTN.Flyout.Hide();
            }
            else
            {
                TasksBTN.ShowButton();
                TasksBTN.Flyout.ShowAt(TasksBTN);
            }
        }

        private void UploadsTracks_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (sender is ObservableCollection<UploadTrack> traks)
            {
                if (traks.Count > 0)
                {
                    UploadBTN.ShowButton();
                    UploadBTN.Flyout.ShowAt(UploadBTN);
                }
                else
                {
                    UploadBTN.HideButton();
                    UploadBTN.Flyout.Hide();
                }
            }
        }

        private void Notifications_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (VK_UI3.Views.Notification.Notification.Notifications.Count == 0)
            {
                NotifList.Hide();
                NotifIndicator.Visibility = Visibility.Collapsed;
            }
            else
            {
                NotifList.ShowAt(TitIcon);
                NotifIndicator.Visibility = Visibility.Visible;
            }
        }
        #endregion

        #region Navigation
        public void GoLogin()
        {
            ContentFrame.Navigate(typeof(Login), this, new DrillInNavigationTransitionInfo());
        }
        #endregion

        #region System Integration
        private void LoadIcon(string aIconName)
        {
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, aIconName);
            var hwnd = new HWND(WinRT.Interop.WindowNative.GetWindowHandle(this));
            iIcon = PInvoke.LoadImage(null, iconPath, GDI_IMAGE_TYPE.IMAGE_ICON, 128, 128, IMAGE_FLAGS.LR_LOADFROMFILE);
            PInvoke.SendMessage(hwnd, PInvoke.WM_SETICON, new WPARAM(0), new LPARAM(iIcon.DangerousGetHandle()));
        }

        private void SubClassing()
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (hwnd == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                throw new InvalidOperationException($"Failed to get window handler: error code {error}");
            }

            newWndProc = new(NewWindowProc);
            oldWndProc = SetWindowLong((HWND)hwnd, WINDOW_LONG_PTR_INDEX.GWL_WNDPROC, Marshal.GetFunctionPointerForDelegate(newWndProc));

            if (oldWndProc == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                throw new InvalidOperationException($"Failed to set GWL_WNDPROC: error code {error}");
            }
        }

        private const uint WM_HOTKEY = 0x0312;
        private const uint WM_APPCOMMAND = 0x0319;

        private IntPtr NewWindowProc(HWND hWnd, uint Msg, WPARAM wParam, IntPtr lParam)
        {
            if (Msg == WM_HOTKEY)
            {
                int hotkeyId = (int)(wParam.Value);

                // Передаём в HotkeyService (пользовательские горячие клавиши)
                HotkeyService.Instance?.HandleHotkeyPressed(hotkeyId);
                return IntPtr.Zero;
            }

            if (Msg == WM_APPCOMMAND)
            {
                // Медиа-клавиши обрабатываются через MediaPlayerService.
                // WM_APPCOMMAND приходит, когда окно в фокусе.
                // Когда окно свёрнуто - SystemMediaTransportControls обрабатывает глобально.
                const int APPCOMMAND_MASK = 0xF000;
                int cmd = (int)((lParam.ToInt64() >> 16) & 0xFFFF) & ~APPCOMMAND_MASK;
                MediaPlayerService.HandleAppCommand(cmd);
                return IntPtr.Zero;
            }

            if (Msg == WM_GETMINMAXINFO)
            {
                var dpi = PInvoke.GetDpiForWindow(hWnd);
                float scalingFactor = (float)dpi / 96;

                var minMaxInfo = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                minMaxInfo.ptMinTrackSize.x = (int)(700 * scalingFactor);
                minMaxInfo.ptMinTrackSize.y = (int)(500 * scalingFactor);
                Marshal.StructureToPtr(minMaxInfo, lParam, true);
            }

            WNDPROC oldWndProcDelegate = (WNDPROC)Marshal.GetDelegateForFunctionPointer(oldWndProc, typeof(WNDPROC));
            return PInvoke.CallWindowProc(oldWndProcDelegate, hWnd, Msg, wParam, lParam);
        }

        private static IntPtr SetWindowLong(HWND hWnd, WINDOW_LONG_PTR_INDEX nIndex, IntPtr newProc)
        {
            if (IntPtr.Size == 8)
            {
                return PInvoke.SetWindowLongPtr(hWnd, nIndex, newProc);
            }
            return new IntPtr(PInvoke.SetWindowLong(hWnd, nIndex, newProc.ToInt32()));
        }
        #endregion

        #region Background and Theme
        private void CheckMica()
        {
            var set = SettingsTable.GetSetting("backDrop");
            string backdropKey = set?.settingValue ?? "acrylic_default";

            // Migration from old binary format ("1" meant Mica BaseAlt)
            if (backdropKey == "1")
            {
                backdropKey = "mica_basealt";
                SettingsTable.SetSetting("backDrop", "mica_basealt");
            }

            switch (backdropKey)
            {
                case "null":
                    if (SystemBackdrop != null)
                        SystemBackdrop = null;
                    CustomWallpaperContainer.Visibility = Visibility.Collapsed;
                    CustomWallpaperImage.Source = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    break;

                case "mica_base":
                    CustomWallpaperContainer.Visibility = Visibility.Collapsed;
                    CustomWallpaperImage.Source = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    if (!(SystemBackdrop is MicaBackdrop) ||
                        (SystemBackdrop is MicaBackdrop mica && mica.Kind != MicaKind.Base))
                        SystemBackdrop = new MicaBackdrop() { Kind = MicaKind.Base };
                    break;

                case "mica_basealt":
                    CustomWallpaperContainer.Visibility = Visibility.Collapsed;
                    CustomWallpaperImage.Source = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    if (!(SystemBackdrop is MicaBackdrop) ||
                        (SystemBackdrop is MicaBackdrop micaAlt && micaAlt.Kind != MicaKind.BaseAlt))
                        SystemBackdrop = new MicaBackdrop() { Kind = MicaKind.BaseAlt };
                    break;

                case "acrylic_default":
                    CustomWallpaperContainer.Visibility = Visibility.Collapsed;
                    CustomWallpaperImage.Source = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    if (!(SystemBackdrop is DesktopAcrylicBackdrop))
                        SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;

                case "transparent":
                    CustomWallpaperContainer.Visibility = Visibility.Collapsed;
                    CustomWallpaperImage.Source = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    if (!(SystemBackdrop is TransparentBackdrop))
                        SystemBackdrop = new TransparentBackdrop();
                    break;

                case "custom_image":
                    if (SystemBackdrop != null)
                        SystemBackdrop = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    CustomWallpaperContainer.Visibility = Visibility.Visible;
                    UpdateCustomWallpaper();
                    break;

                case "track_cover":
                    if (SystemBackdrop != null)
                        SystemBackdrop = null;
                    CustomWallpaperContainer.Visibility = Visibility.Visible;
                    UpdateTrackCoverWallpaper();
                    break;

                default:
                    CustomWallpaperContainer.Visibility = Visibility.Collapsed;
                    CustomWallpaperImage.Source = null;
                    _lastTrackCoverUrl = null;
                    _downloadedAmbientUrl = null;
                    CleanupAmbientCoverCache();
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    if (!(SystemBackdrop is DesktopAcrylicBackdrop))
                        SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;
            }
        }

        public async void UpdateCustomWallpaper(bool forceReload = false)
        {
            try
            {
                var pathSetting = SettingsTable.GetSetting("customWallpaperPath");
                string path = pathSetting?.settingValue;

                if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path))
                {
                    CustomWallpaperImage.Source = null;
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    return;
                }

                if (forceReload)
                {
                    CustomWallpaperHelper.InvalidateCache();
                }

                double blurAmount = 25;
                var blurSetting = SettingsTable.GetSetting("customWallpaperBlur");
                if (blurSetting != null && double.TryParse(blurSetting.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double b))
                {
                    blurAmount = b;
                }

                var image = await CustomWallpaperHelper.GetBlurredWallpaperImageAsync(path, blurAmount);
                if (image != null)
                {
                    CustomWallpaperImage.Source = image;
                }

                // Затемнение
                double dimAmount = 25;
                var dimSetting = SettingsTable.GetSetting("customWallpaperDim");
                if (dimSetting != null && double.TryParse(dimSetting.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d))
                {
                    dimAmount = d;
                }

                SetCustomWallpaperDim(dimAmount);

                MainView.mainView?.UpdateWallpaper(image, dimAmount);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindow] Error in UpdateCustomWallpaper: {ex.Message}");
            }
        }

        private static readonly System.Net.Http.HttpClient _ambientHttp = new System.Net.Http.HttpClient();
        private static readonly string _ambientDir = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Velox",
            "ambient");
        private static readonly string _ambientFilePath = System.IO.Path.Combine(_ambientDir, "ambient_current.jpg");
        private static readonly System.Threading.SemaphoreSlim _ambientLock = new(1, 1);
        private string _lastTrackCoverUrl = null;
        private string _downloadedAmbientUrl = null;

        public static void CleanupAmbientCoverCache()
        {
            try
            {
                CustomWallpaperHelper.InvalidateCache();
                if (System.IO.Directory.Exists(_ambientDir))
                {
                    foreach (var file in System.IO.Directory.EnumerateFiles(_ambientDir))
                    {
                        try { System.IO.File.Delete(file); } catch { }
                    }
                    try { System.IO.Directory.Delete(_ambientDir, true); } catch { }
                }
            }
            catch { }
        }

        private void MediaPlayerService_AudioPlayedChangeEvent(object sender, EventArgs e)
        {
            this.DispatcherQueue.TryEnqueue(() =>
            {
                var backdropSetting = SettingsTable.GetSetting("backDrop");
                if (backdropSetting?.settingValue == "track_cover")
                {
                    UpdateTrackCoverWallpaper();
                }
            });
        }

        public async void UpdateTrackCoverWallpaper(bool forceReload = false)
        {
            try
            {
                var backdropSetting = SettingsTable.GetSetting("backDrop");
                if (backdropSetting?.settingValue != "track_cover") return;

                var track = VK_UI3.Services.MediaPlayerService._playingTrack ?? VK_UI3.Services.MediaPlayerService._trackDataThis;
                if (track == null)
                {
                    try { track = VK_UI3.Services.MediaPlayerService._TrackDataThisGet().Result; } catch { }
                }
                string coverUrl = null;

                if (track?.audio?.Album?.Thumb != null)
                {
                    var albumThumb = track.audio.Album.Thumb;
                    coverUrl = albumThumb.Photo1200 ?? albumThumb.Photo600 ?? albumThumb.Photo300 ?? albumThumb.Photo270 ?? albumThumb.Photo68;
                }
                else if (track?.audio?.Thumb != null)
                {
                    var audioThumb = track.audio.Thumb;
                    coverUrl = audioThumb.Photo1200 ?? audioThumb.Photo600 ?? audioThumb.Photo300 ?? audioThumb.Photo270 ?? audioThumb.Photo68;
                }

                if (string.IsNullOrEmpty(coverUrl))
                {
                    CustomWallpaperImage.Source = null;
                    MainView.mainView?.UpdateWallpaper(null, 0);
                    return;
                }

                if (!forceReload && _lastTrackCoverUrl == coverUrl)
                    return;

                _lastTrackCoverUrl = coverUrl;

                string localPath = (_downloadedAmbientUrl == coverUrl &&
                                    System.IO.File.Exists(_ambientFilePath) &&
                                    new System.IO.FileInfo(_ambientFilePath).Length > 0)
                    ? _ambientFilePath
                    : await DownloadTrackCoverTempAsync(coverUrl);

                if (string.IsNullOrEmpty(localPath) || !System.IO.File.Exists(localPath))
                    return;

                double blurAmount = 50;
                var blurSetting = SettingsTable.GetSetting("customWallpaperBlur");
                if (blurSetting != null && double.TryParse(blurSetting.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double b))
                {
                    blurAmount = b;
                }

                var image = await CustomWallpaperHelper.GetBlurredWallpaperImageAsync(localPath, blurAmount);
                if (image != null)
                {
                    CustomWallpaperImage.Source = image;
                }

                double dimAmount = 25;
                var dimSetting = SettingsTable.GetSetting("customWallpaperDim");
                if (dimSetting != null && double.TryParse(dimSetting.settingValue, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double d))
                {
                    dimAmount = d;
                }

                SetCustomWallpaperDim(dimAmount);
                MainView.mainView?.UpdateWallpaper(image, dimAmount);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindow] Error in UpdateTrackCoverWallpaper: {ex.Message}");
            }
        }

        private async Task<string> DownloadTrackCoverTempAsync(string url)
        {
            await _ambientLock.WaitAsync();
            try
            {
                if (!System.IO.Directory.Exists(_ambientDir))
                    System.IO.Directory.CreateDirectory(_ambientDir);

                foreach (var file in System.IO.Directory.EnumerateFiles(_ambientDir))
                {
                    if (!string.Equals(file, _ambientFilePath, StringComparison.OrdinalIgnoreCase))
                    {
                        try { System.IO.File.Delete(file); } catch { }
                    }
                }

                var bytes = await _ambientHttp.GetByteArrayAsync(url);
                await System.IO.File.WriteAllBytesAsync(_ambientFilePath, bytes);
                CustomWallpaperHelper.InvalidateCache();
                _downloadedAmbientUrl = url;
                return _ambientFilePath;
            }
            catch
            {
                return null;
            }
            finally
            {
                _ambientLock.Release();
            }
        }

        public void SetCustomWallpaperBlur(double blurPercent)
        {
            var backdropSetting = SettingsTable.GetSetting("backDrop");
            if (backdropSetting?.settingValue == "track_cover")
                UpdateTrackCoverWallpaper(forceReload: true);
            else
                UpdateCustomWallpaper();
        }

        public void SetCustomWallpaperDim(double opacityPercent)
        {
            if (CustomWallpaperDimRectangle != null)
            {
                CustomWallpaperDimRectangle.Opacity = Math.Clamp(opacityPercent / 100.0, 0.0, 0.95);
            }
            MainView.mainView?.SetWallpaperDim(opacityPercent);
        }
        #endregion

        #region Button Handlers
        public void ShowTaskFlyOut() => TasksBTN.Flyout.ShowAt(TasksBTN);

        public static void onRefreshClickedvoid()
        {
            MainWindow.mainWindow.RotationStoryboard.Begin();
            onRefreshClicked?.Invoke(null, EventArgs.Empty);
        }

        private void BackClick(object sender, RoutedEventArgs e)
        {
            ScaleStoryboardBackBTN.Begin();
            onBackClicked?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshClick_Click(object sender, RoutedEventArgs e)
        {
            RotationStoryboard.Begin();
            onRefreshClicked?.Invoke(this, EventArgs.Empty);
        }

        private void DownLoadBTN_Click(object sender, RoutedEventArgs e)
        {
            onDownloadClicked?.RaiseEvent(this, EventArgs.Empty);
        }

        private void TitIcon_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
        {
            if (VK_UI3.Views.Notification.Notification.Notifications.Count > 0)
                NotifList.ShowAt(TitIcon);
        }

        #endregion

        #region Updates and Downloads
        // Укажите владельца и имя репозитория GitHub (например, "username" и "Velox") для автообновлений из Releases
        private const string GitHubUpdateOwner = "";
        private const string GitHubUpdateRepo = "";

        public async Task<bool> checkUpdate()
        {
            if (string.IsNullOrWhiteSpace(GitHubUpdateOwner) || string.IsNullOrWhiteSpace(GitHubUpdateRepo))
                return false;

            try
            {
                var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.1.1";
                var updater = new SetupLib.AppUpdater(ver);
                if (await updater.CheckForUpdates(GitHubUpdateOwner, GitHubUpdateRepo))
                {
                    var updatePage = new UpdatePage(updater);
                    var win = new Window { Title = $"Обновление Velox {updater.version}", Content = updatePage };
                    win.Activate();
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal async Task requstDownloadFFMpegAsync()
        {
            try
            {
                if (downloadFileWithProgress == null)
                {
                    downloadFileWithProgress = new DownloadFileWithProgress();
                }

                if (downloadFileWithProgress != null && new CheckFFmpeg().getLinkFFMPEG() != null)
                {
                    downloadFileWithProgress.DownloadFile();
                    MainWindow_showDownload();
                }
            }
            catch (Exception e)
            {
                // Обработка ошибок
            }
        }

        internal SystemMediaTransportControls getCurrentView()
        {
            return SystemMediaTransportControls.GetForCurrentView();
        }
        #endregion

        #region Structs for Window Processing
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MINMAXINFO
        {
            public POINT ptReserved;
            public POINT ptMaxSize;
            public POINT ptMaxPosition;
            public POINT ptMinTrackSize;
            public POINT ptMaxTrackSize;
        }
        #endregion
    }
}