using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace Unifetch
{
    internal sealed class ConfigLayers
    {
        private readonly Dictionary<string, ConfigValue> _local = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ConfigValue> _fetched = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ConfigValue> _overrides = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ConfigValue> _effective = new(StringComparer.Ordinal);

        internal IReadOnlyDictionary<string, ConfigValue> Local { get; }
        internal IReadOnlyDictionary<string, ConfigValue> Fetched { get; }
        internal IReadOnlyDictionary<string, ConfigValue> Overrides { get; }
        internal IReadOnlyDictionary<string, ConfigValue> Effective { get; }

        internal ConfigLayers(IReadOnlyList<ConfigEntry> defaults)
        {
            Local = new ReadOnlyDictionary<string, ConfigValue>(_local);
            Fetched = new ReadOnlyDictionary<string, ConfigValue>(_fetched);
            Overrides = new ReadOnlyDictionary<string, ConfigValue>(_overrides);
            Effective = new ReadOnlyDictionary<string, ConfigValue>(_effective);
            foreach (var entry in defaults)
            {
                if (entry == null || !ValidKey(entry.Key) || !ConfigValue.TryParse(entry.Type, entry.Value, out var value))
                    throw new ArgumentException($"Invalid local entry '{entry?.Key}'.");
                if (!_local.TryAdd(entry.Key, value))
                    throw new ArgumentException($"Duplicate key '{entry.Key}'.");
            }
            Merge();
        }

        private static bool ValidKey(string key) => !string.IsNullOrWhiteSpace(key) && key.Trim() == key;

        private void Merge()
        {
            _effective.Clear();
            foreach (var item in _local)
                _effective.Add(item.Key, item.Value);
            foreach (var item in _fetched)
                _effective[item.Key] = item.Value;
            foreach (var item in _overrides)
                _effective[item.Key] = item.Value;
        }

        internal void Replace(IReadOnlyDictionary<string, string> snapshot, CancellationToken cancellationToken = default)
        {
            // До полной проверки не меняем текущие слои. Удалённые на сервере ключи исчезают.
            var parsed = new Dictionary<string, ConfigValue>(StringComparer.Ordinal);
            foreach (var item in snapshot)
            {
                if (!ValidKey(item.Key))
                    throw new ArgumentException("Invalid remote key.");
                var type = _local.TryGetValue(item.Key, out var local) ? local.Type : ConfigType.String;
                if (!ConfigValue.TryParse(type, item.Value, out var value))
                    throw new FormatException($"Invalid {type} for '{item.Key}'.");
                parsed.Add(item.Key, value);
            }
            cancellationToken.ThrowIfCancellationRequested();
            _fetched.Clear();
            foreach (var item in parsed)
                _fetched.Add(item.Key, item.Value);
            Merge();
        }

        internal bool TryOverride(string key, string text, out string error)
        {
            if (key == null || !_effective.TryGetValue(key, out var current))
            {
                error = "Unknown key.";
                return false;
            }
            if (!ConfigValue.TryParse(current.Type, text, out var value))
            {
                error = $"Invalid value. Expected {current.Type}.";
                return false;
            }
            _overrides[key] = value;
            _effective[key] = value;
            error = null;
            return true;
        }

        internal void ClearFetched()
        {
            _fetched.Clear();
            Merge();
        }

        internal void ClearOverride(string key)
        {
            _overrides.Remove(key);
            Merge();
        }

        internal void ClearOverrides()
        {
            _overrides.Clear();
            Merge();
        }
    }
}
