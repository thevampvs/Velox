using Microsoft.Extensions.DependencyInjection;
using MusicX.Core.Services;
using MusicX.Services;
using MusicX.Shared.ListenTogether;
using MusicX.Shared.Player;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using VK_UI3.Helpers;
using VK_UI3.VKs;
using VkNet.Abstractions;
using VkNet.Enums.Filters;

namespace VK_UI3.ViewModels.Controls
{
    public class ListenTogetherControlViewModel : INotifyPropertyChanged
    {
        public ListenTogetherService Service => _service;
        private readonly ListenTogetherService _service;
        private readonly IVkApi _vkApi;
        private readonly VkService _vkService;
        private bool _isConnected;
        private bool _isSessionHost;
        private bool _isLoading;

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<ListenTogetherSession> Sessions { get; } = new();

        public bool IsConnected
        {
            get => _isConnected;
            set
            {
                if (_isConnected != value)
                {
                    _isConnected = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsDisconnected));
                }
            }
        }

        public bool IsDisconnected => !_isConnected;

        public bool IsSessionHost
        {
            get => _isSessionHost;
            set
            {
                if (_isSessionHost != value)
                {
                    _isSessionHost = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool IsLoading
        {
            get => _isLoading;
            set
            {
                if (_isLoading != value)
                {
                    _isLoading = value;
                    OnPropertyChanged();
                }
            }
        }

        public ListenTogetherControlViewModel(ListenTogetherService service, IVkApi vkApi, VkService vkService)
        {
            _service = service;
            _vkApi = vkApi;
            _vkService = vkService;

            service.LeaveSession += OnDisconnected;
            service.SessionStoped += OnDisconnected;
            service.SessionOwnerStoped += OnDisconnected;
            service.StartedSession += OnSessionStarted;
            service.ConnectedToSession += OnSessionConnected;
            service.ListenerConnected += OnListenerConnected;
            service.ListenerDisconnected += OnListenerDisconnected;
        }

        public async Task<string> StartSessionAsync()
        {
            try
            {
                IsLoading = true;

                // 1. Запускаем локальный микро-сервер в фоне (если не запущен)
                var started = await VK_UI3.Services.ListenTogetherHostManager.EnsureServerRunningAsync();
                if (!started)
                {
                    throw new Exception("Не удалось запустить локальный сервер совместного прослушивания.");
                }

                _service.SetHost("http://127.0.0.1:5000");
                var connectionService = StaticService.Container.GetRequiredService<BackendConnectionService>();
                connectionService.SetHost("http://127.0.0.1:5000");
                connectionService.ReportMetric("StartSession");

                var userId = await GetCurrentUserIdAsync();
                var rawSessionId = await _service.StartSessionAsync(userId);

                // Отправляем текущий трек в сессию
                var currentTrack = GetCurrentPlaylistTrack();
                if (currentTrack != null)
                {
                    await _service.ChangeTrackAsync(currentTrack);
                }

                // Формируем код сессии для друзей (IP Radmin / локалки : SessionId)
                var ip = VK_UI3.Services.ListenTogetherHostManager.GetPreferredIpAddress();
                return $"{ip}:{rawSessionId}";
            }
            catch (Exception ex) when (ex is not HttpRequestException)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                throw new Exception($"Локальный сервер не отвечает: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
            }
        }

        public async Task ConnectToSessionAsync(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput))
                throw new ArgumentException("Введите ID сессии или IP хоста");

            IsLoading = true;
            try
            {
                rawInput = rawInput.Trim();
                string targetHost = "http://127.0.0.1:5000";
                string targetSessionId = rawInput;

                // Разбираем входной формат: "IP:SessionId" или просто "IP"
                if (rawInput.Contains(':'))
                {
                    var clean = rawInput;
                    if (clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(7);
                    else if (clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) clean = clean.Substring(8);

                    var parts = clean.Split(':');
                    if (parts.Length == 2)
                    {
                        if (int.TryParse(parts[1], out var port))
                        {
                            targetHost = $"http://{parts[0]}:{port}";
                            targetSessionId = await FetchActiveSessionAsync(targetHost) ?? "";
                        }
                        else
                        {
                            targetHost = $"http://{parts[0]}:5000";
                            targetSessionId = parts[1];
                        }
                    }
                    else if (parts.Length >= 3)
                    {
                        targetHost = $"http://{parts[0]}:{parts[1]}";
                        targetSessionId = parts[2];
                    }
                }
                else if (rawInput.Count(c => c == '.') == 3)
                {
                    // Введен просто IP адрес хоста в Radmin/локалке
                    targetHost = $"http://{rawInput}:5000";
                    targetSessionId = await FetchActiveSessionAsync(targetHost) ?? "";
                }

                if (string.IsNullOrWhiteSpace(targetSessionId))
                {
                    throw new Exception("На указанном хосте не найдено активной сессии совместного прослушивания.");
                }

                _service.SetHost(targetHost);
                var connectionService = StaticService.Container.GetRequiredService<BackendConnectionService>();
                connectionService.SetHost(targetHost);
                connectionService.ReportMetric("ConnectToSession");

                var userId = await GetCurrentUserIdAsync();
                await _service.ConnectToServerAsync(userId);
                await _service.JoinToSesstionAsync(targetSessionId);
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new Exception($"Не удалось подключиться к хосту. Убедитесь, что оба в Radmin VPN. ({ex.Message})");
            }
            finally
            {
                IsLoading = false;
            }
        }

        private static async Task<string?> FetchActiveSessionAsync(string host)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                var response = await http.GetAsync($"{host.TrimEnd('/')}/activeSession");
                if (response.IsSuccessStatusCode)
                {
                    var id = await response.Content.ReadAsStringAsync();
                    return id?.Trim('"', ' ', '\r', '\n');
                }
            }
            catch { }
            return null;
        }

        public async Task StopAsync()
        {
            bool wasHost = IsSessionHost;
            try
            {
                if (wasHost)
                    await _service.StopPlaySessionAsync();
                else
                    await _service.LeavePlaySessionAsync();
            }
            catch { }
            finally
            {
                IsConnected = false;
                IsSessionHost = false;
                Sessions.Clear();
                if (wasHost)
                {
                    VK_UI3.Services.ListenTogetherHostManager.StopServer();
                }
            }
        }

        private async Task<long> GetCurrentUserIdAsync()
        {
            try
            {
                if (_vkApi.IsAuthorized && _vkApi.UserId.HasValue)
                    return _vkApi.UserId.Value;
                
                // Пробуем получить из VK
                var user = await _vkService.GetCurrentUserAsync();
                if (user != null)
                    return user.Id;
            }
            catch
            {
                // Ignore
            }
            
            return 0L;
        }

        private PlaylistTrack GetCurrentPlaylistTrack()
        {
            var playingTrack = Services.MediaPlayerService.PlayingTrack;
            if (playingTrack?.audio == null) return null;

            var audio = playingTrack.audio;
            var mainArtists = new System.Collections.Generic.List<TrackArtist>();

            if (!string.IsNullOrEmpty(audio.Artist))
            {
                mainArtists.Add(new TrackArtist(audio.Artist, null));
            }

            var trackData = new VkTrackData(
                audio.Url?.ToString() ?? "",
                false,
                false,
                null,
                TimeSpan.FromSeconds(audio.Duration),
                new IdInfo(audio.Id, audio.OwnerId, ""),
                "",
                null,
                null
            );

            return new PlaylistTrack(
                audio.Title ?? "Unknown",
                audio.Artist ?? "Unknown",
                null,
                mainArtists,
                null,
                trackData
            );
        }

        public string SessionUsersTitle => IsSessionHost ? "С вами слушают:" : "Вы слушаете с:";
        public bool HasSessionsOrIsHost => IsSessionHost || Sessions.Count > 0;

        private Task OnListenerDisconnected(User user)
        {
            var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
            void removeAction()
            {
                var session = Sessions.FirstOrDefault(b => b.VkId == user.VkId);
                if (session != null)
                {
                    Sessions.Remove(session);
                    OnPropertyChanged(nameof(HasSessionsOrIsHost));
                }
            }

            if (dispatcher != null && !dispatcher.HasThreadAccess)
                dispatcher.TryEnqueue(removeAction);
            else
                removeAction();

            return Task.CompletedTask;
        }

        private async Task OnListenerConnected(User user)
        {
            try
            {
                var vkUsers = StaticService.Container.GetRequiredService<VkNet.Abstractions.IUsersCategory>();
                var users = await vkUsers.GetAsync(new[] { user.VkId },
                    ProfileFields.FirstName | ProfileFields.LastName | ProfileFields.Photo100 | ProfileFields.Photo200);

                string name = $"ID {user.VkId}";
                string photo = "https://vk.ru/images/camera_200.png";

                if (users.Any())
                {
                    var u = users[0];
                    name = $"{u.FirstName} {u.LastName}".Trim();
                    photo = u.Photo100?.ToString() ?? u.Photo200?.ToString() ?? u.JustGetPhoto?.ToString() ?? photo;
                }

                var item = new ListenTogetherSession(user.VkId, name, photo);

                var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
                void addAction()
                {
                    if (!Sessions.Any(s => s.VkId == user.VkId))
                    {
                        Sessions.Add(item);
                        OnPropertyChanged(nameof(HasSessionsOrIsHost));
                    }
                }

                if (dispatcher != null && !dispatcher.HasThreadAccess)
                    dispatcher.TryEnqueue(addAction);
                else
                    addAction();
            }
            catch
            {
                var fallbackItem = new ListenTogetherSession(user.VkId, $"ID {user.VkId}", "https://vk.ru/images/camera_200.png");
                var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
                void fallbackAction()
                {
                    if (!Sessions.Any(s => s.VkId == user.VkId))
                    {
                        Sessions.Add(fallbackItem);
                        OnPropertyChanged(nameof(HasSessionsOrIsHost));
                    }
                }

                if (dispatcher != null && !dispatcher.HasThreadAccess)
                    dispatcher.TryEnqueue(fallbackAction);
                else
                    fallbackAction();
            }
        }

        private async Task OnSessionConnected(PlaylistTrack arg, PlayState? state)
        {
            IsConnected = true;
            IsSessionHost = false;
            OnPropertyChanged(nameof(SessionUsersTitle));
            OnPropertyChanged(nameof(HasSessionsOrIsHost));

            try
            {
                // Загружаем инфо о владельце сессии, чтобы слушатель видел аватарку хоста
                var owner = await _service.GetOwnerSessionInfoAsync();
                if (owner != null && owner.VkId != 0)
                {
                    var vkUsers = StaticService.Container.GetRequiredService<VkNet.Abstractions.IUsersCategory>();
                    var users = await vkUsers.GetAsync(new[] { owner.VkId },
                        ProfileFields.FirstName | ProfileFields.LastName | ProfileFields.Photo100 | ProfileFields.Photo200);

                    string name = $"ID {owner.VkId}";
                    string photo = "https://vk.ru/images/camera_200.png";

                    if (users.Any())
                    {
                        var u = users[0];
                        name = $"{u.FirstName} {u.LastName}".Trim();
                        photo = u.Photo100?.ToString() ?? u.Photo200?.ToString() ?? u.JustGetPhoto?.ToString() ?? photo;
                    }

                    var hostItem = new ListenTogetherSession(owner.VkId, name, photo);

                    var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
                    void showHostAction()
                    {
                        Sessions.Clear();
                        Sessions.Add(hostItem);
                        OnPropertyChanged(nameof(HasSessionsOrIsHost));
                    }

                    if (dispatcher != null && !dispatcher.HasThreadAccess)
                        dispatcher.TryEnqueue(showHostAction);
                    else
                        showHostAction();
                }
            }
            catch { }
        }

        private Task OnSessionStarted(string sessionId)
        {
            IsConnected = true;
            IsSessionHost = true;
            OnPropertyChanged(nameof(SessionUsersTitle));
            OnPropertyChanged(nameof(HasSessionsOrIsHost));
            return Task.CompletedTask;
        }

        private Task OnDisconnected()
        {
            IsConnected = false;
            IsSessionHost = false;

            var dispatcher = MainWindow.mainWindow?.DispatcherQueue;
            void clearAction()
            {
                Sessions.Clear();
                OnPropertyChanged(nameof(SessionUsersTitle));
                OnPropertyChanged(nameof(HasSessionsOrIsHost));
            }

            if (dispatcher != null && !dispatcher.HasThreadAccess)
                dispatcher.TryEnqueue(clearAction);
            else
                clearAction();

            return Task.CompletedTask;
        }

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public record ListenTogetherSession(long VkId, string Name, string AvatarUrl);
}