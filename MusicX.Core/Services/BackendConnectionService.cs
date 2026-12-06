using System.Net.Http.Json;
using MusicX.Core.Models;
using MusicX.Shared;
using Newtonsoft.Json;
using NLog;

namespace MusicX.Core.Services;

public class BackendConnectionService
{
    private readonly Logger _logger;
    private readonly string _appVersion;
    private string? _token;
    private long _userId;
    public readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    public string Host { get; set; } = "http://127.0.0.1:5000";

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
        try
        {
            Client.BaseAddress = new Uri(Host);
        }
        catch { }
    }

    public BackendConnectionService(Logger logger, string appVersion)
    {
        _logger = logger;
        _appVersion = appVersion;
    }

    public async void ReportMetric(string eventName, string? source = null)
    {
        try
        {
            // in case initial token request failed
            _token ??= await GetTokenAsync(_userId);
            
            using var response = await Client.PostAsJsonAsync($"/metrics/{eventName}/report", new ReportMetricRequest(_appVersion, source));
            response.EnsureSuccessStatusCode();
        }
        catch (Exception e)
        {
            _logger.Error(e, "Error while reporting event metric {0}", eventName);
        }
    }

    public async Task<string> GetTokenAsync(long userId)
    {
        _userId = userId;
        
        if (_token is not null) return _token;
        _logger.Info("Получение временного токена Слушать вместе");

        if (Client.BaseAddress is null)
        {
            var host = await GetHostAsync();
            Client.BaseAddress = new(host);
        }
        
        using var response = await Client.PostAsJsonAsync("/token", userId);
        response.EnsureSuccessStatusCode();

        _token = await response.Content.ReadFromJsonAsync<string>() ??
                       throw new NullReferenceException("Got null response for token request");
        
        Client.DefaultRequestHeaders.Authorization = new("Bearer", _token);
        
        return _token;
    }

    private Task<string> GetHostAsync()
    {
        if (string.IsNullOrEmpty(Host))
            Host = "http://127.0.0.1:5000";

        return Task.FromResult(Host);
    }
}