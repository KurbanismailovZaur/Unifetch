using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Unifetch
{
    /// <summary>Одно хранилище на клиента. Заменяйте содержимое целиком. Если данных нет, верните null.</summary>
    public interface IConfigStorage
    {
        string Read();
        void Write(string data);
        void Clear();
    }

    internal sealed class FileConfigStorage : IConfigStorage
    {
        private readonly string _directory;
        private readonly string _path;

        internal FileConfigStorage(string id)
        {
            _directory = Path.Combine(Application.persistentDataPath, "Unifetch");
            _path = Path.Combine(_directory, Hash128.Compute(id).ToString() + ".json");
        }

        public string Read() => File.Exists(_path) ? File.ReadAllText(_path, Encoding.UTF8) : null;

        public void Write(string data)
        {
            Directory.CreateDirectory(_directory);
            string temp = _path + ".tmp";
            File.WriteAllText(temp, data, Encoding.UTF8);
            if (File.Exists(_path))
                File.Replace(temp, _path, null);
            else
                File.Move(temp, _path);
        }

        public void Clear()
        {
            if (File.Exists(_path))
                File.Delete(_path);
        }
    }

    internal sealed class ConfigCache
    {
        [Serializable]
        private sealed class ItemData
        {
            public string key;
            public string value;
        }

        [Serializable]
        private sealed class CacheData
        {
            public int version;
            public string armedIn;
            public string localIn;
            public long fetchedTicks;
            public List<ItemData> items;
        }

        private readonly IConfigStorage _storage;
        private readonly string _launchId;
        private CacheData _data = Empty();

        internal bool LocalOnly => _data.localIn == _launchId;
        internal bool NextLaunch => !string.IsNullOrEmpty(_data.armedIn);
        internal DateTime? LastFetch => _data.fetchedTicks == 0 ? null : new DateTime(_data.fetchedTicks, DateTimeKind.Utc);
        internal string Error { get; private set; }

        internal ConfigCache(IConfigStorage storage, string launchId)
        {
            _storage = storage;
            _launchId = launchId;
            try
            {
                string json = storage.Read();
                if (string.IsNullOrEmpty(json))
                    return;

                var data = JsonUtility.FromJson<CacheData>(json);
                if (data == null || data.version != 1 || data.items == null || data.fetchedTicks < 0 ||
                    data.fetchedTicks > DateTime.MaxValue.Ticks)
                    throw new InvalidDataException("Invalid Unifetch cache.");

                // Повторная инициализация клиента в этом же процессе не расходует флаг следующего запуска.
                if (!string.IsNullOrEmpty(data.armedIn) && data.armedIn != launchId)
                {
                    _data.localIn = launchId;
                    Persist(_data);
                    return;
                }
                _data = data;
                if (!LocalOnly)
                    _data.localIn = null;
            }
            catch (Exception exception) { Error = exception.Message; }
        }

        private static CacheData Empty() => new() { version = 1, items = new List<ItemData>() };

        private void Persist(CacheData data)
        {
            if (data.fetchedTicks == 0 && string.IsNullOrEmpty(data.localIn) && string.IsNullOrEmpty(data.armedIn))
                _storage.Clear();
            else
                _storage.Write(JsonUtility.ToJson(data));
            Error = null;
        }

        internal Dictionary<string, string> ReadValues()
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in _data.items)
                values.Add(item.key, item.value);
            return values;
        }

        internal void Schedule(bool enabled)
        {
            string previous = _data.armedIn;
            _data.armedIn = enabled ? _launchId : null;
            try { Persist(_data); }
            catch (Exception exception)
            {
                Error = exception.Message;
                _data.armedIn = previous;
                throw;
            }
        }

        internal void Replace(IReadOnlyDictionary<string, ConfigValue> values, DateTime? time)
        {
            var next = Empty();
            next.localIn = _data.localIn;
            next.armedIn = _data.armedIn;
            next.fetchedTicks = time?.Ticks ?? 0;
            foreach (var item in values)
                next.items.Add(new ItemData { key = item.Key, value = item.Value.Text });
            _data = next;
            try { Persist(next); }
            catch (Exception exception) { Error = exception.Message; }
        }
    }
}
