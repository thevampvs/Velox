using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace VK_UI3.Services
{
    /// <summary>
    /// Управляет локальным embedded-сервером совместного прослушивания (MusicX.Server)
    /// для прямого подключения через Radmin VPN / локальную сеть без сторонних внешних серверов.
    /// </summary>
    public static class ListenTogetherHostManager
    {
        private static Process? _serverProcess;
        private static readonly object _lock = new();
        private static bool _registeredExitHandler = false;

        public const int DefaultPort = 5000;

        /// <summary>
        /// Проверяет доступность сервера на 127.0.0.1:port и запускает его, если он не запущен.
        /// </summary>
        public static async Task<bool> EnsureServerRunningAsync(int port = DefaultPort)
        {
            // Если сервер уже отвечает, ничего делать не нужно
            if (await IsServerRespondingAsync(port))
            {
                return true;
            }

            // Убиваем зависшие или не отвечающие процессы сервера, если порт не отвечает
            try
            {
                var zombies = Process.GetProcessesByName("Velox.Server")
                    .Concat(Process.GetProcessesByName("MusicX.Server"));
                foreach (var z in zombies)
                {
                    try { z.Kill(); } catch { }
                }
            }
            catch { }

            lock (_lock)
            {
                if (!_registeredExitHandler)
                {
                    AppDomain.CurrentDomain.ProcessExit += (s, e) => StopServer();
                    _registeredExitHandler = true;
                }
            }

            var serverExe = FindServerExecutable();
            if (string.IsNullOrEmpty(serverExe) || !File.Exists(serverExe))
            {
                Debug.WriteLine("[ListenTogether] MusicX.Server.exe not found in candidate paths!");
                return false;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = serverExe,
                    WorkingDirectory = Path.GetDirectoryName(serverExe),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                _serverProcess = Process.Start(psi);

                // Ждем до 6 секунд (30 итераций по 200 мс), пока сервер инициализируется и начнет слушать порт
                for (int i = 0; i < 30; i++)
                {
                    await Task.Delay(200);
                    if (await IsServerRespondingAsync(port))
                    {
                        Debug.WriteLine($"[ListenTogether] MusicX.Server successfully started and responding on port {port}");
                        return true;
                    }

                    if (_serverProcess != null && _serverProcess.HasExited)
                    {
                        Debug.WriteLine($"[ListenTogether] MusicX.Server exited prematurely with code {_serverProcess.ExitCode}");
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error starting embedded MusicX.Server: {ex.Message}");
            }

            return await IsServerRespondingAsync(port);
        }

        /// <summary>
        /// Быстрая проверка отклика локального сервера.
        /// </summary>
        public static async Task<bool> IsServerRespondingAsync(int port = DefaultPort)
        {
            try
            {
                using var tcp = new TcpClient();
                var connectTask = tcp.ConnectAsync("127.0.0.1", port);
                var timeoutTask = Task.Delay(400);
                var completed = await Task.WhenAny(connectTask, timeoutTask);
                if (completed == connectTask && tcp.Connected)
                {
                    return true;
                }
            }
            catch
            {
                // Не отвечает
            }

            return false;
        }

        /// <summary>
        /// Останавливает локальный сервер.
        /// </summary>
        public static void StopServer()
        {
            try
            {
                if (_serverProcess != null && !_serverProcess.HasExited)
                {
                    _serverProcess.Kill(true);
                    _serverProcess.Dispose();
                    _serverProcess = null;
                }
            }
            catch
            {
                // ignore
            }
        }

        /// <summary>
        /// Ищет исполняемый файл сервера в возможных путях.
        /// </summary>
        private static string? FindServerExecutable()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;

            string[] candidatePaths = new[]
            {
                Path.Combine(baseDir, "Server", "Velox.Server.exe"),
                Path.Combine(baseDir, "Velox.Server.exe"),
                @"A:\Documents\Velox-DEV\VK UI3\bin\x64\Unpacked\net8.0-windows10.0.22621\win-x64\Server\Velox.Server.exe",
                @"A:\Documents\Velox-DEV\MusicX.Server\bin\x64\Debug\net8.0\Velox.Server.exe",
                @"A:\Documents\Velox-DEV\MusicX.Server\bin\Debug\net8.0\Velox.Server.exe",
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\MusicX.Server\bin\x64\Debug\net8.0\Velox.Server.exe")),
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\MusicX.Server\bin\Debug\net8.0\Velox.Server.exe")),
                Path.Combine(baseDir, "Server", "MusicX.Server.exe"),
                Path.Combine(baseDir, "MusicX.Server.exe"),
            };

            return candidatePaths.FirstOrDefault(File.Exists);
        }

        /// <summary>
        /// Находит предпочтительный IPv4-адрес: в первую очередь Radmin VPN (подсеть 26.*),
        /// затем Hamachi/локальная сеть LAN, либо 127.0.0.1.
        /// </summary>
        public static string GetPreferredIpAddress()
        {
            try
            {
                var interfaces = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(ni => ni.OperationalStatus == OperationalStatus.Up &&
                                 ni.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .ToList();

                // 1. Приоритет: Radmin VPN (сеть 26.x.x.x или имя адаптера "Radmin")
                foreach (var iface in interfaces)
                {
                    var isRadminName = iface.Description.Contains("Radmin", StringComparison.OrdinalIgnoreCase) ||
                                       iface.Name.Contains("Radmin", StringComparison.OrdinalIgnoreCase);

                    foreach (var ip in iface.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            var ipStr = ip.Address.ToString();
                            if (ipStr.StartsWith("26.") || isRadminName)
                            {
                                return ipStr;
                            }
                        }
                    }
                }

                // 2. Локальная сеть (Wi-Fi / Ethernet 192.168.* или 10.*)
                foreach (var iface in interfaces)
                {
                    foreach (var ip in iface.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            var ipStr = ip.Address.ToString();
                            if (ipStr.StartsWith("192.168.") || ipStr.StartsWith("10."))
                            {
                                return ipStr;
                            }
                        }
                    }
                }

                // 3. Любой валидный IPv4
                foreach (var iface in interfaces)
                {
                    foreach (var ip in iface.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            var ipStr = ip.Address.ToString();
                            if (!ipStr.StartsWith("169.254.")) // исключаем автонастройку APIPA
                            {
                                return ipStr;
                            }
                        }
                    }
                }
            }
            catch
            {
                // ignore
            }

            return "127.0.0.1";
        }
    }
}
