using SQLite;
using System;
using System.Collections.Concurrent;
using VK_UI3.DB;

namespace VK_UI3.DB
{
    public class SettingsTable
    {
        private static readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.Ordinal);
        private static readonly object _initLock = new();
        private static volatile bool _allLoaded = false;

        [PrimaryKey]
        [AutoIncrement]
        public long id { get; set; }

        public string settingName { get; set; }

        public string settingValue { get; set; }

        public SettingsTable(string settingName, string settingValue)
        {
            this.settingName = settingName;
            this.settingValue = settingValue;
        }

        public SettingsTable() { }

        private static void EnsureLoaded()
        {
            if (_allLoaded)
                return;

            lock (_initLock)
            {
                if (_allLoaded)
                    return;

                try
                {
                    var all = DatabaseHandler.getConnect().Query<SettingsTable>("SELECT * FROM SettingsTable");
                    foreach (var row in all)
                    {
                        if (!string.IsNullOrEmpty(row.settingName))
                        {
                            _cache[row.settingName] = row.settingValue;
                        }
                    }
                    _allLoaded = true;
                }
                catch
                {
                    // Если таблица еще не создана, оставляем возможность повторить позже
                }
            }
        }

        public static SettingsTable? GetSetting(string settingName, string standartSetting = null)
        {
            if (string.IsNullOrEmpty(settingName))
                return standartSetting == null ? null : new SettingsTable(settingName, standartSetting);

            EnsureLoaded();

            if (_cache.TryGetValue(settingName, out var cachedValue))
            {
                return new SettingsTable(settingName, cachedValue);
            }

            if (standartSetting == null)
            {
                return null;
            }

            return new SettingsTable(settingName, standartSetting);
        }

        public static void RemoveSetting(string settingName)
        {
            if (string.IsNullOrEmpty(settingName))
                return;

            EnsureLoaded();
            DatabaseHandler.getConnect().Execute("DELETE FROM SettingsTable WHERE settingName = ?", settingName);
            _cache.TryRemove(settingName, out _);
        }

        public static void SetSetting(string settingName, string value)
        {
            if (string.IsNullOrEmpty(settingName))
                return;

            EnsureLoaded();
            var conn = DatabaseHandler.getConnect();
            var existing = conn.Query<SettingsTable>("SELECT * FROM SettingsTable WHERE settingName = ?", settingName);
            if (existing.Count == 0)
            {
                var setting = new SettingsTable(settingName, value);
                conn.Insert(setting);
            }
            else
            {
                var setting = existing[0];
                setting.settingValue = value;
                conn.Update(setting);
            }

            _cache[settingName] = value;
        }
    }
}
