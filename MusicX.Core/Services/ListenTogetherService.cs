using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using MusicX.Core.Models;
using MusicX.Shared.Extensions;
using MusicX.Shared.ListenTogether;
using MusicX.Shared.Player;
using Newtonsoft.Json;
using NLog;

namespace MusicX.Core.Services
{
    public class ListenTogetherService : IAsyncDisposable
    {
        private readonly Logger _logger;
        private HubConnection _connection;
        private IEnumerable<IDisposable> _subscriptions;

        /// <summary>
        /// Изменилась позиция трека
        /// </summary>
        public event Func<TimeSpan, bool, Task>? PlayStateChanged;

        /// <summary>
        /// Изменился трек
        /// </summary>
        public event Func<PlaylistTrack, Task>? TrackChanged;

        /// <summary>
        /// Текущий пользователь подключился как слушатель
        /// </summary>
        public event Func<PlaylistTrack, PlayState?, Task>? ConnectedToSession;

        /// <summary>
        /// Текущий пользователь запустил сессию
        /// </summary>
        public event Func<string, Task>? StartedSession;

        /// <summary>
        /// К сессии подключился слушатель
        /// </summary>
        public event Func<User, Task>? ListenerConnected;

        /// <summary>
        /// От сесси отключился слушатель
        /// </summary>
        public event Func<User, Task>? ListenerDisconnected;

        /// <summary>
        /// Владелец сессии закрыл её.
        /// </summary>
        public event Func<Task>? SessionOwnerStoped;

        /// <summary>
        /// Текущий пользователь закрыл сессию.
        /// </summary>
        public event Func<Task>? SessionStoped;

        /// <summary>
        /// Текущий пользователь отключился от сесиии.
        /// </summary>
        public event Func<Task>? LeaveSession;

        public event Func<string, Task>? ReactionReceived;
        public event Func<bool, Task>? GuestQueuePolicyChanged;
        public event Func<List<PlaylistTrack>, Task>? QueueUpdated;

        public bool AllowGuestQueue { get; private set; } = true;
        public List<PlaylistTrack> SharedQueue { get; private set; } = new();

        public bool IsConnectedToServer => _connection is not null;

        public PlayerMode PlayerMode { get; set; } = PlayerMode.None;

        public string SessionId { get; set; }

        public string ConnectUrl => $"{Host}/connect?id={SessionId}";

        public string Host { get; set; } = "http://127.0.0.1:5000";
        public string? Token { get; set; }

        public void SetHost(string host)
        {
            if (string.IsNullOrWhiteSpace(host)) return;
            if (!host.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && 
                !host.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                host = $"http://{host}";
            }
            var hostBody = host.Substring(host.IndexOf("//", StringComparison.Ordinal) + 2);
            if (!hostBody.Contains(':'))
            {
                host = $"{host}:5000";
            }
            Host = host.TrimEnd('/');
        }

        public ListenTogetherService(Logger logger)
        {
            _logger = logger;

            SessionOwnerStoped += SessionUserStoped;
        }


        public async Task<string> StartSessionAsync(long userId)
        {
            _logger.Info("Запуск сессии Слушать вместе");
            if (_connection is null)
            {
                await ConnectToServerAsync(userId);
            }

            var result = await _connection.InvokeAsync<SessionId>(ListenTogetherMethods.StartPlaySession);

            if(result is null)
            {
                throw new Exception("Произошла ошибка при создании сессии");
            }

            PlayerMode = PlayerMode.Owner;

            SessionId = result.Id;
            
            _logger.Info($"Сессия {SessionId} запущена");
            StartedSession?.Invoke(SessionId);

            return result.Id;
        }

        public async Task JoinToSesstionAsync(string session)
        {
            session = session.Replace("/", "");
            _logger.Info($"Подключение к сессии {session}");
            if (_connection is null)
            {
                throw new Exception("Невозможно подключится к сессии без подключения к серверу.");
            }

            var (result, _) = await _connection.InvokeAsync<ErrorState>(ListenTogetherMethods.JoinPlaySession, new SessionId(session));

            if(!result)
            {
                throw new Exception("Ошибка при подключении к сессии.");
            }

            PlayerMode = PlayerMode.Listener;

            SessionId = session;

            PlaylistTrack currentTrack = null;

            for (int i = 0; i < 10; i++)
            {
                try
                {
                    currentTrack = await GetCurrentTrackInSession();
                    if (currentTrack != null) break;
                }
                catch { }
                await Task.Delay(200);
            }

            PlayState? currentPlayState = null;
            try
            {
                currentPlayState = await GetCurrentPlayStateInSession();
            }
            catch { }

            ConnectedToSession?.Invoke(currentTrack, currentPlayState);

            _logger.Info($"Успешное подключение к сессии {session}");

        }

        public async Task ChangeTrackAsync(PlaylistTrack track)
        {
            _logger.Info($"Переключение трека в сессии {SessionId}");

            if (_connection is null)
            {
                throw new Exception("Невозможно выполнить запрос без подключения к серверу.");
            }

            var (result, _) = await _connection.InvokeAsync<ErrorState>(ListenTogetherMethods.ChangeTrack, track);

            if (!result)
            {
                throw new Exception("Ошибка при выполнении запроса.");
            }
        }

        public async Task ChangePlayStateAsync(TimeSpan position, bool pause)
        {
            if (_connection is null)
            {
                throw new Exception("Невозможно выполнить запрос без подключения к серверу.");
            }

            var (result, _) = await _connection.InvokeAsync<ErrorState>(ListenTogetherMethods.ChangePlayState, new PlayState(position, pause));

            if (!result)
            {
                throw new Exception("Ошибка при выполнении запроса.");
            }
        }

        public async Task StopPlaySessionAsync()
        {
            _logger.Info($"Остановка сессии {SessionId}");

            PlayerMode = PlayerMode.None;

            if (_connection is null)
            {
                PlayerMode = PlayerMode.None;
                SessionId = null;
                SessionStoped?.Invoke();
                return;
            }

            try
            {
                await _connection.InvokeAsync<ErrorState>(ListenTogetherMethods.StopPlaySession);
            }
            catch { }

            SessionStoped?.Invoke();
        }

        public async Task LeavePlaySessionAsync()
        {
            _logger.Info($"Выход из сессии {SessionId}");

            PlayerMode = PlayerMode.None;

            if (_connection is null)
            {
                throw new Exception("Невозможно выполнить запрос без подключения к серверу.");
            }

            var r = await _connection.InvokeAsync<ErrorState>(ListenTogetherMethods.LeavePlaySession);

            if (!r.Success)
            {
                throw new Exception("Ошибка при выполнении запроса.");
            }

            LeaveSession?.Invoke();
        }

        public async Task SendReactionAsync(string emoji)
        {
            if (_connection is null || string.IsNullOrWhiteSpace(emoji)) return;
            try
            {
                await _connection.InvokeAsync("SendReaction", emoji);
            }
            catch { }
        }

        public async Task SetAllowGuestQueueAsync(bool allowed)
        {
            AllowGuestQueue = allowed;
            if (_connection is null) return;
            try
            {
                await _connection.InvokeAsync<ErrorState>("SetAllowGuestQueue", allowed);
            }
            catch { }
        }

        public async Task<bool> EnqueueTrackAsync(PlaylistTrack track)
        {
            if (_connection is null || track is null) return false;
            try
            {
                var (result, _) = await _connection.InvokeAsync<ErrorState>("EnqueueTrack", track);
                return result;
            }
            catch
            {
                return false;
            }
        }

        public async Task<PlaylistTrack?> PopQueueTrackAsync()
        {
            if (_connection is null) return null;
            try
            {
                return await _connection.InvokeAsync<PlaylistTrack?>("PopQueueTrack");
            }
            catch
            {
                return null;
            }
        }

        public async Task LoginAsync(long userId)
        {
            Token = await GetTokenAsync(userId);
        }

        public async Task ConnectToServerAsync(long userId)
        {
            _logger.Info("Подключение к серверу Слушать вместе");

            await GetListenTogetherHostAsync();

            var token = await GetTokenAsync(userId);

            this.Token = token;

            _connection = new HubConnectionBuilder()
                          .WithAutomaticReconnect()
                          .WithUrl($"{Host}/hubs/listen", options =>
                                       options.AccessTokenProvider = () => Task.FromResult(Token)!)
                          .AddProtobufProtocol()
                          .Build();

            SubsribeToCallbacks();

            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(5));
            await _connection.StartAsync(cts.Token);

            _logger.Info("Успешное подключение");

        }

        public async Task<PlaylistTrack> GetCurrentTrackInSession()
            {
            _logger.Info("Получение текущего трека в сессии");

            if (_connection is null) throw new Exception("Сначала необходимо подключится к серверу");

            var result = await _connection.InvokeAsync<PlaylistTrack>(ListenTogetherMethods.GetCurrentTrack);

            return result;
        }

        public async Task<PlayState?> GetCurrentPlayStateInSession()
        {
            _logger.Info("Получение текущего состояния воспроизведения в сессии");

            if (_connection is null) throw new Exception("Сначала необходимо подключится к серверу");

            try
            {
                var result = await _connection.InvokeAsync<PlayState?>(ListenTogetherMethods.GetCurrentPlayState);
                return result;
            }
            catch
            {
                return null;
            }
        }

        public async Task<User> GetOwnerSessionInfoAsync()
        {
            _logger.Info("Получение получение информации о владельце сессии.");

            if (_connection is null) throw new Exception("Сначала необходимо подключится к серверу");

            var result = await _connection.InvokeAsync<User>(ListenTogetherMethods.GetSessionOwnerInfo);

            return result;
        }

        public async Task<UsersList> GetListenersInSession()
        {
            _logger.Info("Получение получение информации о списке слушателей.");

            if (_connection is null) throw new Exception("Сначала необходимо подключится к серверу");

            var result = await _connection.InvokeAsync<UsersList>(ListenTogetherMethods.GetListenersInSession);

            return result;
        }


        private async Task<string> GetTokenAsync(long userId)
        {
            _logger.Info("Получение временного токена Слушать вместе");

            using var client = new HttpClient
            {
                BaseAddress = new(Host),
                Timeout = TimeSpan.FromSeconds(5)
            };
            using var response = await client.PostAsJsonAsync("/token", userId);
            response.EnsureSuccessStatusCode();

            var token = await response.Content.ReadFromJsonAsync<string>() ?? throw new NullReferenceException("Got null response for token request");

            return token;
        }

        private Task<string> GetListenTogetherHostAsync()
        {
            if (string.IsNullOrEmpty(Host))
                Host = "http://127.0.0.1:5000";

            return Task.FromResult(Host);
        }

        private async Task SessionUserStoped()
        {
            await _connection.StopAsync();
            PlayerMode = PlayerMode.None;
            SessionId = null;
            _connection = null;
        }

        private void SubsribeToCallbacks()
        {
            _subscriptions = new[]
            {
                _connection.On<PlayState>(Callbacks.PlayStateChanged,
                                               (state) => PlayStateChanged?.Invoke(state.Position, state.Pause) ?? Task.CompletedTask),

                _connection.On<PlaylistTrack>(Callbacks.TrackChanged,
                                              (track) => TrackChanged?.Invoke(track) ?? Task.CompletedTask),

                _connection.On<User>(Callbacks.ListenerConnected,
                                               (user) => ListenerConnected?.Invoke(user) ?? Task.CompletedTask),

                _connection.On(Callbacks.SessionStoped, ()=> SessionOwnerStoped?.Invoke() ?? Task.CompletedTask),

                _connection.On<User>(Callbacks.ListenerDisconnected,
                                               (user) => ListenerDisconnected?.Invoke(user) ?? Task.CompletedTask),

                _connection.On<string>("ReactionReceived",
                                       (emoji) => ReactionReceived?.Invoke(emoji) ?? Task.CompletedTask),

                _connection.On<bool>("GuestQueuePolicyChanged",
                                     (allowed) =>
                                     {
                                         AllowGuestQueue = allowed;
                                         return GuestQueuePolicyChanged?.Invoke(allowed) ?? Task.CompletedTask;
                                     }),

                _connection.On<List<PlaylistTrack>>("QueueUpdated",
                                                    (queue) =>
                                                    {
                                                        SharedQueue = queue ?? new List<PlaylistTrack>();
                                                        return QueueUpdated?.Invoke(SharedQueue) ?? Task.CompletedTask;
                                                    }),
            };
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }

            await _connection.StopAsync();
        }
    }
}
