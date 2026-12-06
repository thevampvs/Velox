using System;
using System.Threading.Tasks;
using VK_UI3.DB;
using VkNet.AudioBypassService.Abstractions;
using VkNet.Extensions.DependencyInjection;
using static VK_UI3.DB.AccountsDB;

public class RegistryTokenStore : IVkTokenStore, IExchangeTokenStore, IDeviceIdStore
{
    private DateTimeOffset? Expiration
    {
        get => activeAccount?.Expiration;
        set
        {
            if (activeAccount != null)
            {
                activeAccount.Expiration = value ?? DateTimeOffset.MaxValue;
                DatabaseHandler.getConnect().Update(activeAccount);
            }
        }
    }

    public string Token
    {
        get
        {
            return activeAccount.Token ?? activeAccount.AnonToken ??
                 throw new InvalidOperationException("Authorization is required");

        }
    }

    public Task SetAsync(string? token, DateTimeOffset? expiration = null)
    {

        if (token?.StartsWith("anonym") == true)
        {
            activeAccount.AnonToken = token;
        }
        else
        {
            activeAccount.Token = token;
        }

        Expiration = expiration;

        return Task.CompletedTask;
    }

    public ValueTask<string?> GetExchangeTokenAsync() => new ValueTask<string?>(activeAccount.ExchangeToken);

    public ValueTask SetExchangeTokenAsync(string token)
    {

        activeAccount.ExchangeToken = token;

        return ValueTask.CompletedTask;
    }

    public ValueTask<string?> GetDeviceIdAsync()
    {
        if (!string.IsNullOrEmpty(activeAccount?.DeviceId))
            return new ValueTask<string?>(activeAccount.DeviceId);

        try
        {
            var saved = SettingsTable.GetSetting("PersistentInstallationDeviceId");
            if (!string.IsNullOrEmpty(saved?.settingValue))
            {
                if (activeAccount != null) activeAccount.DeviceId = saved.settingValue;
                return new ValueTask<string?>(saved.settingValue);
            }
        }
        catch { }

        return new ValueTask<string?>((string?)null);
    }

    public ValueTask SetDeviceIdAsync(string deviceId)
    {
        if (activeAccount != null)
        {
            activeAccount.DeviceId = deviceId;
            if (activeAccount.id != 0)
            {
                try { activeAccount.Update(); } catch { }
            }
        }

        if (!string.IsNullOrEmpty(deviceId))
        {
            try
            {
                SettingsTable.SetSetting("PersistentInstallationDeviceId", deviceId);
            }
            catch { }
        }

        return ValueTask.CompletedTask;
    }


}
