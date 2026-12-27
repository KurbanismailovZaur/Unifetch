using System;
using System.Collections.Generic;
using Unibugger;

namespace Unifetch
{
    public static class UnibuggerExtensions
    {
        /// <summary>Возвращает регистрацию или null, если сборка работает без панели.</summary>
        public static IDisposable RegisterWithUnibugger(this RemoteConfigs configs) =>
            DebugPanel.IsEnabled ? new UnibuggerBridge(configs) : null;
    }

    /// <summary>Зарегистрируйте в Play Mode после инициализации Unibugger. Освободите перед RemoteConfigs.</summary>
    public sealed class UnibuggerBridge : IRemoteConfigs, IDisposable
    {
        private readonly RemoteConfigs _configs;
        private IReadOnlyList<RemoteConfigEntry> _entries;

        public bool LocalOnlyNextLaunch
        {
            get => _configs.LocalOnlyNextLaunch;
            set => _configs.LocalOnlyNextLaunch = value;
        }

        public string Status
        {
            get
            {
                string status = _configs.Status.ToString();
                if (_configs.LastFetchUtc is DateTime time)
                    status += $" · {time:yyyy-MM-dd HH:mm:ss} UTC";
                if (_configs.LastError != null)
                    status += " · " + _configs.LastError;
                if (_configs.StorageError != null)
                    status += " · Storage: " + _configs.StorageError;
                return status;
            }
        }

        public IReadOnlyList<RemoteConfigEntry> Entries => _entries ??= BuildEntries();
        public event Action changed;

        public UnibuggerBridge(RemoteConfigs configs)
        {
            _configs = configs ?? throw new ArgumentNullException(nameof(configs));
            _configs.changed += OnConfigsChangedEventHandler;
            DebugPanel.RegisterRemoteConfigs(this);
        }

        private IReadOnlyList<RemoteConfigEntry> BuildEntries()
        {
            var entries = new List<RemoteConfigEntry>(_configs.Effective.Count);
            foreach (var item in _configs.Effective)
            {
                string key = item.Key;
                _configs.Local.TryGetValue(key, out var local);
                _configs.Fetched.TryGetValue(key, out var fetched);
                _configs.Overrides.TryGetValue(key, out var custom);
                entries.Add(new RemoteConfigEntry(key, item.Value.Type.ToString(), local.Text,
                    fetched.Text, custom.Text, item.Value.Text));
            }
            entries.Sort((left, right) => string.CompareOrdinal(left.Key, right.Key));
            return entries.AsReadOnly();
        }

        private void OnConfigsChangedEventHandler()
        {
            _entries = null;
            changed?.Invoke();
        }

        public bool TryOverride(string key, string value, out string error) => _configs.TryOverride(key, value, out error);
        public void ClearOverride(string key) => _configs.ClearOverride(key);
        public void ClearOverrides() => _configs.ClearOverrides();
        public void ClearCache() => _configs.ClearCache();

        public void Dispose()
        {
            DebugPanel.UnregisterRemoteConfigs(this);
            _configs.changed -= OnConfigsChangedEventHandler;
            changed = null;
        }
    }
}
