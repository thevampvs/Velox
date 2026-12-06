using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;

namespace VeloxSetup;

internal static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private static int Main()
    {
        try
        {
            string installDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Velox");

            // Закрываем запущенный Velox, если обновляем поверх
            foreach (var proc in Process.GetProcessesByName("Velox"))
            {
                try
                {
                    proc.Kill(true);
                    proc.WaitForExit(3000);
                }
                catch { }
            }

            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("VeloxPayload.zip");
            if (stream == null)
            {
                MessageBoxW(IntPtr.Zero, "Внутренний архив установки не найден.", "Velox Setup", 0x10);
                return 1;
            }

            Directory.CreateDirectory(installDir);

            string tempZip = Path.Combine(Path.GetTempPath(), $"VeloxSetup_{Guid.NewGuid():N}.zip");
            try
            {
                using (var fs = File.Create(tempZip))
                {
                    stream.CopyTo(fs);
                }
                ZipFile.ExtractToDirectory(tempZip, installDir, overwriteFiles: true);
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }

            string exePath = Path.Combine(installDir, "Velox.exe");
            CreateShortcuts(exePath, installDir);

            if (File.Exists(exePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = installDir,
                    UseShellExecute = true
                });
            }

            return 0;
        }
        catch (Exception ex)
        {
            MessageBoxW(IntPtr.Zero, $"Ошибка установки Velox:\n{ex.Message}", "Velox Setup", 0x10);
            return 1;
        }
    }

    private static void CreateShortcuts(string exePath, string workDir)
    {
        try
        {
            string desktopLnk = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "Velox.lnk");
            string startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "Velox");
            Directory.CreateDirectory(startMenuDir);
            string startLnk = Path.Combine(startMenuDir, "Velox.lnk");

            string script = $@"
$ws = New-Object -ComObject WScript.Shell
foreach ($p in @('{desktopLnk.Replace("'", "''")}', '{startLnk.Replace("'", "''")}')) {{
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
