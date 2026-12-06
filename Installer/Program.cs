using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO.Compression;
using System.Reflection;

namespace VeloxSetup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SetupForm());
    }
}

internal sealed class SetupForm : Form
{
    private readonly TextBox _pathBox;
    private readonly Button _browseBtn;
    private readonly CheckBox _desktopShortcutCheck;
    private readonly CheckBox _startMenuShortcutCheck;
    private readonly CheckBox _launchAfterCheck;
    private readonly Label _statusLabel;
    private readonly Label _percentLabel;
    private readonly Panel _progressTrack;
    private readonly Panel _progressFill;
    private readonly Button _installBtn;
    private readonly Button _cancelBtn;
    private bool _isInstalling;
    private bool _isFinished;

    private static readonly Color BgColor = Color.FromArgb(20, 20, 24);
    private static readonly Color CardColor = Color.FromArgb(30, 30, 36);
    private static readonly Color BorderColor = Color.FromArgb(52, 52, 62);
    private static readonly Color AccentColor = Color.FromArgb(99, 102, 241);
    private static readonly Color TextPrimary = Color.FromArgb(245, 245, 248);
    private static readonly Color TextSecondary = Color.FromArgb(165, 165, 178);

    public SetupForm()
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.1.1";

        Text = $"Установка Velox {version}";
        ClientSize = new Size(520, 360);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgColor;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        try
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch { }

        var titleLabel = new Label
        {
            Text = $"Velox {version}",
            Font = new Font("Segoe UI Semibold", 18f),
            ForeColor = TextPrimary,
            Location = new Point(26, 20),
            AutoSize = true
        };

        var subtitleLabel = new Label
        {
            Text = "Быстрый и плавный музыкальный клиент ВКонтакте",
            Font = new Font("Segoe UI", 9.5f),
            ForeColor = TextSecondary,
            Location = new Point(28, 56),
            AutoSize = true
        };

        var pathCaption = new Label
        {
            Text = "Папка установки:",
            ForeColor = TextSecondary,
            Location = new Point(28, 96),
            AutoSize = true
        };

        _pathBox = new TextBox
        {
            Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velox"),
            Location = new Point(28, 120),
            Size = new Size(374, 28),
            BackColor = CardColor,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };

        _browseBtn = new Button
        {
            Text = "Обзор...",
            Location = new Point(410, 119),
            Size = new Size(82, 29),
            FlatStyle = FlatStyle.Flat,
            BackColor = CardColor,
            ForeColor = TextPrimary,
            Cursor = Cursors.Hand
        };
        _browseBtn.FlatAppearance.BorderColor = BorderColor;
        _browseBtn.Click += BrowseBtn_Click;

        _desktopShortcutCheck = new CheckBox
        {
            Text = "Создать ярлык на Рабочем столе",
            Checked = true,
            ForeColor = TextPrimary,
            Location = new Point(28, 162),
            AutoSize = true
        };

        _startMenuShortcutCheck = new CheckBox
        {
            Text = "Добавить в меню «Пуск»",
            Checked = true,
            ForeColor = TextPrimary,
            Location = new Point(28, 188),
            AutoSize = true
        };

        _launchAfterCheck = new CheckBox
        {
            Text = "Запустить Velox после установки",
            Checked = true,
            ForeColor = TextPrimary,
            Location = new Point(28, 214),
            AutoSize = true
        };

        _statusLabel = new Label
        {
            Text = "Готово к установке",
            ForeColor = TextSecondary,
            Location = new Point(28, 254),
            Size = new Size(390, 20),
            AutoEllipsis = true
        };

        _percentLabel = new Label
        {
            Text = "",
            ForeColor = AccentColor,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Location = new Point(426, 254),
            Size = new Size(66, 20),
            TextAlign = ContentAlignment.MiddleRight
        };

        _progressTrack = new Panel
        {
            Location = new Point(28, 280),
            Size = new Size(464, 10),
            BackColor = CardColor
        };
        _progressFill = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(0, 10),
            BackColor = AccentColor
        };
        _progressTrack.Controls.Add(_progressFill);

        _installBtn = new Button
        {
            Text = "Установить",
            Location = new Point(286, 308),
            Size = new Size(112, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = AccentColor,
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5f),
            Cursor = Cursors.Hand
        };
        _installBtn.FlatAppearance.BorderSize = 0;
        _installBtn.Click += InstallBtn_Click;

        _cancelBtn = new Button
        {
            Text = "Отмена",
            Location = new Point(406, 308),
            Size = new Size(86, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = CardColor,
            ForeColor = TextPrimary,
            Cursor = Cursors.Hand
        };
        _cancelBtn.FlatAppearance.BorderColor = BorderColor;
        _cancelBtn.Click += (_, _) => Close();

        Controls.AddRange(new Control[]
        {
            titleLabel, subtitleLabel,
            pathCaption, _pathBox, _browseBtn,
            _desktopShortcutCheck, _startMenuShortcutCheck, _launchAfterCheck,
            _statusLabel, _percentLabel, _progressTrack,
            _installBtn, _cancelBtn
        });
    }

    private void BrowseBtn_Click(object? sender, EventArgs e)
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Выберите папку для установки Velox",
            SelectedPath = _pathBox.Text
        };
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _pathBox.Text = Path.Combine(dlg.SelectedPath, "Velox");
        }
    }

    private async void InstallBtn_Click(object? sender, EventArgs e)
    {
        if (_isFinished)
        {
            LaunchApp(_pathBox.Text.Trim());
            Close();
            return;
        }

        if (_isInstalling) return;
        _isInstalling = true;

        string installDir = _pathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(installDir))
        {
            MessageBox.Show(this, "Укажите папку установки.", "Velox Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _isInstalling = false;
            return;
        }

        _pathBox.Enabled = false;
        _browseBtn.Enabled = false;
        _desktopShortcutCheck.Enabled = false;
        _startMenuShortcutCheck.Enabled = false;
        _launchAfterCheck.Enabled = false;
        _installBtn.Enabled = false;
        _cancelBtn.Enabled = false;

        bool createDesktop = _desktopShortcutCheck.Checked;
        bool createStartMenu = _startMenuShortcutCheck.Checked;
        bool launchAfter = _launchAfterCheck.Checked;

        try
        {
            SetProgress("Закрытие запущенного Velox...", 4);

            await Task.Run(() =>
            {
                foreach (var proc in Process.GetProcessesByName("Velox"))
                {
                    try
                    {
                        proc.Kill(true);
                        proc.WaitForExit(3000);
                    }
                    catch { }
                }
            });

            SetProgress("Подготовка архива установки...", 8);

            await Task.Run(() =>
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VeloxPayload.zip")
                    ?? throw new InvalidOperationException("Внутренний архив установки не найден.");

                Directory.CreateDirectory(installDir);

                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                var entries = archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name)).ToList();
                int total = Math.Max(1, entries.Count);
                int done = 0;
                string fullInstallRoot = Path.GetFullPath(installDir);

                foreach (var entry in entries)
                {
                    string destPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                    if (!destPath.StartsWith(fullInstallRoot, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string? dir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(dir))
                        Directory.CreateDirectory(dir);

                    entry.ExtractToFile(destPath, overwrite: true);
                    done++;

                    if (done == total || done % 8 == 0)
                    {
                        int pct = 10 + (int)Math.Round(done / (double)total * 82.0);
                        BeginInvoke(() => SetProgress($"Распаковка: {entry.Name}", pct));
                    }
                }
            });

            SetProgress("Создание ярлыков...", 95);
            await Task.Run(() => CreateShortcuts(Path.Combine(installDir, "Velox.exe"), installDir, createDesktop, createStartMenu));

            SetProgress("Установка успешно завершена!", 100);
            _isFinished = true;
            _isInstalling = false;

            if (launchAfter)
            {
                LaunchApp(installDir);
                Close();
                return;
            }

            _installBtn.Text = "Запустить";
            _installBtn.Enabled = true;
            _cancelBtn.Text = "Закрыть";
            _cancelBtn.Enabled = true;
        }
        catch (Exception ex)
        {
            _isInstalling = false;
            _pathBox.Enabled = true;
            _browseBtn.Enabled = true;
            _desktopShortcutCheck.Enabled = true;
            _startMenuShortcutCheck.Enabled = true;
            _launchAfterCheck.Enabled = true;
            _installBtn.Enabled = true;
            _cancelBtn.Enabled = true;
            SetProgress("Ошибка установки", 0);
            MessageBox.Show(this, $"Ошибка установки Velox:\n{ex.Message}", "Velox Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void SetProgress(string status, int percent)
    {
        _statusLabel.Text = status;
        percent = Math.Clamp(percent, 0, 100);
        _percentLabel.Text = percent > 0 ? $"{percent}%" : "";
        _progressFill.Width = (int)Math.Round(_progressTrack.Width * (percent / 100.0));
    }

    private static void LaunchApp(string installDir)
    {
        try
        {
            string exePath = Path.Combine(installDir, "Velox.exe");
            if (File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = installDir,
                    UseShellExecute = true
                });
            }
        }
        catch { }
    }

    private static void CreateShortcuts(string exePath, string workDir, bool desktop, bool startMenu)
    {
        if (!desktop && !startMenu) return;

        try
        {
            var targets = new List<string>();
            if (desktop)
            {
                targets.Add(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "Velox.lnk"));
            }
            if (startMenu)
            {
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "Velox");
                Directory.CreateDirectory(startMenuDir);
                targets.Add(Path.Combine(startMenuDir, "Velox.lnk"));
            }

            string items = string.Join(", ", targets.Select(t => $"'{t.Replace("'", "''")}'"));
            string script = $@"
$ws = New-Object -ComObject WScript.Shell
foreach ($p in @({items})) {{
    $s = $ws.CreateShortcut($p)
    $s.TargetPath = '{exePath.Replace("'", "''")}'
    $s.WorkingDirectory = '{workDir.Replace("'", "''")}'
    $s.IconLocation = '{exePath.Replace("'", "''")},0'
    $s.Save()
}}";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{script.Replace("\"", "\\\"")}\"",
                CreateNoWindow = true,
                UseShellExecute = false
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(5000);
        }
        catch { }
    }
}
