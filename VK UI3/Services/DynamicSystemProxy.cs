using Microsoft.Win32;
using System;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace VK_UI3.Services
{
    /// <summary>
    /// Динамический системный прокси для .NET HttpClient.
    /// В отличие от стандартного кэшируемого SystemProxy, реагирует на включение/выключение VPN
    /// без перезапуска приложения и автоматически обходит «мёртвый» локальный прокси (127.0.0.1:10808 и т.п.).
    /// </summary>
    public sealed class DynamicSystemProxy : IWebProxy
    {
        public static DynamicSystemProxy Instance { get; } = new DynamicSystemProxy();

        private static int _installed = 0;
        private readonly object _sync = new object();

        private DateTime _lastRefreshUtc = DateTime.MinValue;
        private bool _proxyEnabled;
        private string? _proxyServerRaw;
        private string? _proxyOverrideRaw;
        private bool _loopbackAlive = true;
        private string? _lastProbedHostPort;

        public ICredentials? Credentials { get; set; }

        private DynamicSystemProxy() { }

        /// <summary>
        /// Устанавливает DynamicSystemProxy как глобальный HttpClient.DefaultProxy
        /// и подписывается на события смены сети Windows (включение/выключение VPN).
        /// </summary>
        public static bool Install()
        {
            if (Interlocked.Exchange(ref _installed, 1) == 1)
                return true;

            try
            {
                HttpClient.DefaultProxy = Instance;
                NetworkChange.NetworkAddressChanged += (_, _) => Instance.InvalidateCache();
                NetworkChange.NetworkAvailabilityChanged += (_, _) => Instance.InvalidateCache();
            }
            catch { }

            return true;
        }

        public void InvalidateCache()
        {
            lock (_sync)
            {
                _lastRefreshUtc = DateTime.MinValue;
                _lastProbedHostPort = null;
            }
        }

        public Uri? GetProxy(Uri destination)
        {
            if (destination == null) return null;
            var proxyUri = ResolveActiveProxyUri(destination);
            return proxyUri ?? destination;
        }

        public bool IsBypassed(Uri host)
        {
            if (host == null) return true;
            if (host.IsLoopback) return true;

            var proxyUri = ResolveActiveProxyUri(host);
            return proxyUri == null;
        }

        private Uri? ResolveActiveProxyUri(Uri destination)
        {
            bool enabled;
            string? rawServer;
            string? rawOverride;

            lock (_sync)
            {
                if ((DateTime.UtcNow - _lastRefreshUtc).TotalSeconds >= 2.0)
                {
                    ReadWindowsProxySettingsLocked();
                    _lastRefreshUtc = DateTime.UtcNow;
                }

                enabled = _proxyEnabled;
                rawServer = _proxyServerRaw;
                rawOverride = _proxyOverrideRaw;
            }

            if (!enabled || string.IsNullOrWhiteSpace(rawServer))
                return null;

            if (IsHostInOverrideList(destination.Host, rawOverride))
                return null;

            var proxyUri = ParseProxyServer(rawServer, destination.Scheme);
            if (proxyUri == null)
                return null;

            // Если системный прокси указывает на локальный VPN-порт (127.0.0.1:10808 и т.п.),
            // проверяем, жив ли он. Если VPN выключили/убили и порт закрыт — идём напрямую.
            if (proxyUri.IsLoopback)
            {
                string hostPort = $"{proxyUri.Host}:{proxyUri.Port}";
                lock (_sync)
                {
                    if (_lastProbedHostPort != hostPort)
                    {
                        _loopbackAlive = ProbeLoopbackPort(proxyUri.Host, proxyUri.Port);
                        _lastProbedHostPort = hostPort;
                    }
                    if (!_loopbackAlive)
                        return null;
                }
            }

            return proxyUri;
        }

        private void ReadWindowsProxySettingsLocked()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: false);
                if (key == null)
                {
                    _proxyEnabled = false;
                    _proxyServerRaw = null;
                    _proxyOverrideRaw = null;
                    _lastProbedHostPort = null;
                    return;
                }

                var enableObj = key.GetValue("ProxyEnable");
                _proxyEnabled = enableObj is int i && i != 0;
                _proxyServerRaw = key.GetValue("ProxyServer") as string;
                _proxyOverrideRaw = key.GetValue("ProxyOverride") as string;
                _lastProbedHostPort = null;
            }
            catch
            {
                _proxyEnabled = false;
                _proxyServerRaw = null;
                _proxyOverrideRaw = null;
                _lastProbedHostPort = null;
            }
        }

        private static bool ProbeLoopbackPort(string host, int port)
        {
            if (port <= 0 || port > 65535) return false;
            try
            {
                using var client = new TcpClient();
                var connectTask = client.ConnectAsync(host, port);
                if (connectTask.Wait(85))
                {
                    return client.Connected;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static Uri? ParseProxyServer(string rawServer, string targetScheme)
        {
            try
            {
                string candidate = rawServer.Trim();
                if (candidate.Contains('='))
                {
                    string? schemeMatch = null;
                    string? httpMatch = null;
                    string? firstMatch = null;

                    foreach (var part in candidate.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        int eq = part.IndexOf('=');
                        if (eq <= 0 || eq >= part.Length - 1) continue;

                        string key = part.Substring(0, eq).Trim().ToLowerInvariant();
                        string val = part.Substring(eq + 1).Trim();
                        if (string.IsNullOrEmpty(val)) continue;

                        if (key == "socks" && !val.Contains("://"))
                            val = "socks5://" + val;

                        firstMatch ??= val;
                        if (key == "http") httpMatch = val;
                        if (key.Equals(targetScheme, StringComparison.OrdinalIgnoreCase))
                            schemeMatch = val;
                    }

                    candidate = schemeMatch ?? httpMatch ?? firstMatch ?? "";
                }

                if (string.IsNullOrWhiteSpace(candidate))
                    return null;

                if (!candidate.Contains("://"))
                    candidate = "http://" + candidate;

                return Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ? uri : null;
            }
            catch
            {
                return null;
            }
        }

        private static bool IsHostInOverrideList(string host, string? overrideList)
        {
            if (string.IsNullOrWhiteSpace(overrideList)) return false;
            foreach (var entry in overrideList.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (entry.Equals("<local>", StringComparison.OrdinalIgnoreCase))
                {
                    if (!host.Contains('.')) return true;
                    continue;
                }
                if (entry.Equals(host, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (entry.StartsWith("*") && host.EndsWith(entry.Substring(1), StringComparison.OrdinalIgnoreCase))
                    return true;
                if (entry.EndsWith("*") && host.StartsWith(entry.Substring(0, entry.Length - 1), StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Создаёт HttpMessageHandler с динамическим прокси, коротким временем жизни пула соединений
        /// и автоматическим однократным повтором при обрыве/отключении локального VPN-прокси.
        /// </summary>
        public static HttpMessageHandler CreateResilientHandler()
        {
            var inner = new SocketsHttpHandler
            {
                Proxy = Instance,
                UseProxy = true,
                PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                PooledConnectionIdleTimeout = TimeSpan.FromSeconds(45),
                ConnectTimeout = TimeSpan.FromSeconds(15),
                AutomaticDecompression = DecompressionMethods.All
            };

            return new ProxyRecoveryHandler(inner);
        }

        private sealed class ProxyRecoveryHandler : DelegatingHandler
        {
            public ProxyRecoveryHandler(HttpMessageHandler innerHandler) : base(innerHandler) { }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                try
                {
                    return await base.SendAsync(request, cancellationToken);
                }
                catch (HttpRequestException ex) when (!cancellationToken.IsCancellationRequested && IsProxyOrSocketFailure(ex))
                {
                    // Сбрасываем кэш прокси и пробуем один раз повторно (уже по актуальному маршруту / напрямую)
                    Instance.InvalidateCache();
                    await Task.Delay(100, cancellationToken);
                    return await base.SendAsync(request, cancellationToken);
                }
            }

            private static bool IsProxyOrSocketFailure(Exception ex)
            {
                for (Exception? cur = ex; cur != null; cur = cur.InnerException)
                {
                    if (cur is SocketException)
                        return true;
                }
                return true;
            }
        }
    }
}
