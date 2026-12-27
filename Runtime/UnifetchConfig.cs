using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("Unifetch.Editor.Tests")]

namespace Unifetch
{
    [Serializable]
    public sealed class FetchTiming
    {
        [SerializeField, Tooltip("Минимальный интервал между успешными загрузками в секундах. Ноль отключает ограничение.")]
        private int _minimumIntervalSeconds;
        [SerializeField, Tooltip("Время ожидания ответа в секундах, от 1 до 86400.")]
        private int _timeoutSeconds;

        public int MinimumIntervalSeconds => _minimumIntervalSeconds;
        public int TimeoutSeconds => _timeoutSeconds;

        internal FetchTiming(int minimumIntervalSeconds, int timeoutSeconds)
        {
            _minimumIntervalSeconds = minimumIntervalSeconds;
            _timeoutSeconds = timeoutSeconds;
        }

        internal void Validate()
        {
            if (_minimumIntervalSeconds < 0 || _timeoutSeconds < 1 || _timeoutSeconds > 86400)
                throw new ArgumentException("Invalid fetch interval or timeout.");
        }
    }

    [Serializable]
    public sealed class ConfigEntry
    {
        [SerializeField, Tooltip("Уникальный ключ с учётом регистра.")] private string _key;
        [SerializeField, Tooltip("Тип значения во всех слоях.")] private ConfigType _type;
        [SerializeField, Tooltip("Значение до первой успешной загрузки.")] private string _value;

        public string Key => _key;
        public ConfigType Type => _type;
        public string Value => _value;
    }

    [CreateAssetMenu(menuName = "Unifetch/Config", fileName = "UnifetchConfig")]
    public sealed class UnifetchConfig : ScriptableObject
    {
        [SerializeField, Tooltip("Разрешить запросы и чтение полученных ранее значений.")] private bool _fetchEnabled = true;
        [SerializeField, Tooltip("Задайте отдельный идентификатор для каждого окружения и источника.")]
        private string _cacheId = "default";
        [SerializeField, Tooltip("Параметры редактора и Development Build.")] private FetchTiming _debug = new(0, 10);
        [SerializeField, Tooltip("Параметры релизной сборки.")] private FetchTiming _release = new(43200, 10);
        [SerializeField, Tooltip("Локальная схема и значения по умолчанию.")] private ConfigEntry[] _entries = Array.Empty<ConfigEntry>();

        public bool FetchEnabled => _fetchEnabled;
        public string CacheId => _cacheId;
        public FetchTiming DebugTiming => _debug;
        public FetchTiming ReleaseTiming => _release;
        public IReadOnlyList<ConfigEntry> Entries => Array.AsReadOnly(_entries);
    }
}
