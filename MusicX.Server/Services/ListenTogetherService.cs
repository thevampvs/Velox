using Microsoft.AspNetCore.SignalR;
using MusicX.Server.Hubs;
using MusicX.Server.Models;
using MusicX.Server.Shared.ListenTogether;
using MusicX.Server.Shared.Player;

namespace MusicX.Server.Services;

public class ListenTogetherService
{
    private readonly IHubContext<ListenTogetherHub> _hub;
    private readonly ILogger<ListenTogetherService> _logger;
    private readonly SessionService _sessionService;

    public ListenTogetherService(IHubContext<ListenTogetherHub> hub, SessionService service, ILogger<ListenTogetherService> logger)
    {
        _hub = hub;
        _sessionService = service;
        _logger = logger;
    }

    public async Task<string?> StartSessionAsync(string ownerConnectionId, long ownerVkId)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);

        if (session is not null) throw new Exception("Уже существует сессия.");

        var owner = new User(ownerConnectionId, ownerVkId);

        session = _sessionService.AddSession(owner);

        _logger.LogInformation($"Пользователь {ownerConnectionId} создал сессию совместного прослушивания");

        return session.Owner.ConnectionId;
    }

    public async Task<bool> JoinToSessionAsync(string listenerConnectionId, long listenerVkId, string ownerConnectionId)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);

        if (session is null) throw new Exception("Не найдена сессия.");

        await _hub.Groups.AddToGroupAsync(listenerConnectionId, session.Owner.ConnectionId);

        var listener = new User(listenerConnectionId, listenerVkId);

        _sessionService.AddListenerToSesstion(session.Owner.ConnectionId, listener);

        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync(Callbacks.ListenerConnected, listener);

        _logger.LogInformation($"Пользователь {listenerConnectionId} подключился к сессии совместного прослушивания {ownerConnectionId}");

        return true;
    }

    public async Task<bool> LeaveSessionAsync(string connectionId, long vkId)
    {
        var session = _sessionService.GetSessionByListener(vkId);

        if (session is null) return true;

        await _hub.Groups.RemoveFromGroupAsync(connectionId, session.Owner.ConnectionId);

        var listener = session.Listeners.Where(l => l.VkId == vkId).FirstOrDefault();

        if (listener is null) return true;

        _sessionService.RemoveListener(session.Owner.ConnectionId, listener);

        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync(Callbacks.ListenerDisconnected, listener);

        _logger.LogInformation($"Пользователь {connectionId} покинул сессию");

        return true;
    }

    public async Task<bool> LeaveSessionAsync(string connectionId)
    {
        var session = _sessionService.GetSessionByListener(connectionId);

        if (session is null) return true;

        await _hub.Groups.RemoveFromGroupAsync(connectionId, session.Owner.ConnectionId);

        var listener = session.Listeners.Where(l => l.ConnectionId == connectionId).FirstOrDefault();

        if (listener is null) return true;

        _sessionService.RemoveListener(session.Owner.ConnectionId, listener);

        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync(Callbacks.ListenerDisconnected, listener);

        _logger.LogInformation($"Пользователь {connectionId} покинул сессию");

        return true;
    }

    public async Task<bool> StopSessionAsync(string ownerConnectionId)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);

        if (session is null) return true;

        await _hub.Clients.Group(ownerConnectionId).SendAsync(Callbacks.SessionStoped);

        foreach (var listener in session.Listeners)
        {
            await _hub.Groups.RemoveFromGroupAsync(listener.ConnectionId, session.Owner.ConnectionId);
        }

        _sessionService.RemoveSession(ownerConnectionId);

        _logger.LogInformation($"Пользователь {ownerConnectionId} остановил сессию");

        return true;
    }

    public async Task<bool> ChangeTrackAsync(PlaylistTrack track, string ownerConnectionId)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);

        if (session is null) return false;

        await _hub.Clients.Group(ownerConnectionId).SendAsync(Callbacks.TrackChanged, track);

        _logger.LogInformation($"Пользователь {ownerConnectionId} сменил трек.");

        return _sessionService.ChangeTrackInSession(track, ownerConnectionId);
    }

    public async Task<bool> ChangePlayStateAsync(string ownerConnectionId, TimeSpan position, bool pause)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);

        if (session is null) return false;

        session.CurrentPlayState = new PlayState(position, pause);

        await _hub.Clients.Group(ownerConnectionId).SendAsync(Callbacks.PlayStateChanged, session.CurrentPlayState);

        return true;
    }

    public async Task<PlayState?> GetCurrentSessionPlayState(long vkId)
    {
        var session = _sessionService.GetSessionByListener(vkId);

        if (session is null) throw new Exception("сессия не найдена");

        return session.CurrentPlayState;
    }

    public async Task<PlaylistTrack?> GetCurrentSessionTrack(long vkId)
    {
        var session = _sessionService.GetSessionByListener(vkId);

        if (session is null) throw new Exception("сессия не найдена");

        return session.CurrentTrack;
    }

    public async Task<User> GetOwnerSessionInfoAsync(long listenerVkId)
    {
        var session = _sessionService.GetSessionByListener(listenerVkId);

        if (session is null) throw new Exception("Сессия не найдена.");

        var owner = session.Owner;

        return owner;
    }

    public async Task<UsersList?> GetListenersInSessionAsync(string ownerConnectionId)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);

        if (session is null) return null;

        return new(session.Listeners);
    }

    public async Task ClientDisconnected(string connectionId)
    {
        var session = _sessionService.GetSessionByOwner(connectionId);

        if (session is not null)
        {
            await this.StopSessionAsync(connectionId);
            return;
        }

        var s = _sessionService.GetSessionByListener(connectionId);

        if (s is not null) await this.LeaveSessionAsync(connectionId);
    }

    public bool CheckExsistSession(string connectionId)
    {
        var session = _sessionService.GetSessionByOwner(connectionId);
        return session is not null;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _guestQueueAllowed = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<PlaylistTrack>> _sharedQueues = new();

    public async Task SendReactionAsync(string senderConnectionId, string emoji)
    {
        var session = _sessionService.GetSessionByOwner(senderConnectionId) ?? _sessionService.GetSessionByListener(senderConnectionId);
        if (session is null || string.IsNullOrWhiteSpace(emoji)) return;

        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync("ReactionReceived", emoji);
        await _hub.Clients.Group(session.Owner.ConnectionId).SendAsync("ReactionReceived", emoji);
    }

    public async Task<bool> SetAllowGuestQueueAsync(string ownerConnectionId, bool allowed)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);
        if (session is null) return false;

        _guestQueueAllowed[session.Owner.ConnectionId] = allowed;
        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync("GuestQueuePolicyChanged", allowed);
        await _hub.Clients.Group(session.Owner.ConnectionId).SendAsync("GuestQueuePolicyChanged", allowed);
        return true;
    }

    public async Task<bool> EnqueueTrackAsync(string senderConnectionId, PlaylistTrack track)
    {
        var session = _sessionService.GetSessionByOwner(senderConnectionId) ?? _sessionService.GetSessionByListener(senderConnectionId);
        if (session is null || track is null) return false;

        bool isOwner = session.Owner.ConnectionId == senderConnectionId;
        bool allowed = isOwner || _guestQueueAllowed.GetValueOrDefault(session.Owner.ConnectionId, true);
        if (!allowed) return false;

        var queue = _sharedQueues.GetOrAdd(session.Owner.ConnectionId, _ => new List<PlaylistTrack>());
        List<PlaylistTrack> snapshot;
        lock (queue)
        {
            queue.Add(track);
            snapshot = queue.ToList();
        }

        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync("QueueUpdated", snapshot);
        await _hub.Clients.Group(session.Owner.ConnectionId).SendAsync("QueueUpdated", snapshot);
        return true;
    }

    public async Task<PlaylistTrack?> PopQueueTrackAsync(string ownerConnectionId)
    {
        var session = _sessionService.GetSessionByOwner(ownerConnectionId);
        if (session is null) return null;

        if (!_sharedQueues.TryGetValue(session.Owner.ConnectionId, out var queue))
            return null;

        PlaylistTrack? next = null;
        List<PlaylistTrack> snapshot;
        lock (queue)
        {
            if (queue.Count > 0)
            {
                next = queue[0];
                queue.RemoveAt(0);
            }
            snapshot = queue.ToList();
        }

        await _hub.Clients.Client(session.Owner.ConnectionId).SendAsync("QueueUpdated", snapshot);
        await _hub.Clients.Group(session.Owner.ConnectionId).SendAsync("QueueUpdated", snapshot);
        return next;
    }
}
