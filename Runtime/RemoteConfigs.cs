using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Unifetch
{
    /// <summary>Один экземпляр на Cache ID. Создавайте, изменяйте и освобождайте в главном потоке Unity.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class RemoteConfigs : IDisposable
    {
        private static string _launchId = Guid.NewGuid().ToString("N");

        private readonly IRemoteConfigSource _source;
        private readonly ConfigCache _cache;
        private readonly ConfigLayers _layers;
        private readonly TimeSpan _interval;
        private readonly TimeSpan _timeout;
        private CancellationTokenSource _request;
        private bool _disposed;

        public FetchStatus Status { get; private set; }
        public string LastError { get; private set; }
        public bool IsLocalOnly { get; }
        public DateTime? LastFetchUtc => IsLocalOnly ? null : _cache.LastFetch;
        public string StorageError => _cache.Error;
        public IReadOnlyDictionary<string, ConfigValue> Local => _layers.Local;
        public IReadOnlyDictionary<string, ConfigValue> Fetched => _layers.Fetched;
        public IReadOnlyDictionary<string, ConfigValue> Overrides => _layers.Overrides;
        public IReadOnlyDictionary<string, ConfigValue> Effective => _layers.Effective;

        public bool LocalOnlyNextLaunch
        {
            get => _cache.NextLaunch;
            set
            {
                EnsureActive();
                if (value == _cache.NextLaunch)
                    return;
                _cache.Schedule(value);
                Notify();
            }
        }

        public event Action changed;

        public RemoteConfigs(UnifetchConfig config, IRemoteConfigSource source = null, IConfigStorage storage = null)
            : this(config, source, storage, Application.isEditor || Debug.isDebugBuild, _launchId) { }

        internal RemoteConfigs(UnifetchConfig config, IRemoteConfigSource source, IConfigStorage storage,
            bool debug, string launchId)
        {
            if (config == null)
                throw new ArgumentNullException(nameof(config));
            if (string.IsNullOrWhiteSpace(config.CacheId) || config.CacheId.Trim() != config.CacheId)
                throw new ArgumentException("Invalid cache ID.", nameof(config));
            config.DebugTiming.Validate();
            config.ReleaseTiming.Validate();
            var timing = debug ? config.DebugTiming : config.ReleaseTiming;
            _interval = TimeSpan.FromSeconds(timing.MinimumIntervalSeconds);
            _timeout = TimeSpan.FromSeconds(timing.TimeoutSeconds);
            _source = source;
            _layers = new ConfigLayers(config.Entries);
            _cache = new ConfigCache(storage ?? new FileConfigStorage(config.CacheId), launchId);
            IsLocalOnly = !config.FetchEnabled || _cache.LocalOnly;
            if (IsLocalOnly)
                Status = FetchStatus.LocalOnly;
            else if (_cache.LastFetch.HasValue)
            {
                try
                {
                    _layers.Replace(_cache.ReadValues());
                    Status = FetchStatus.Cached;
                }
                catch (Exception exception)
                {
                    LastError = exception.Message;
                    _cache.Replace(Fetched, null);
                }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void StartSession() => _launchId = Guid.NewGuid().ToString("N");

        private static void Cancel(CancellationTokenSource request)
        {
            try { request?.Cancel(); }
            catch (AggregateException exception) { Debug.LogException(exception); }
        }

        private static async Task ObserveLateAsync(Task request)
        {
            // SDK может не поддерживать отмену. Поздний результат не должен попасть в кеш.
            try { await request.ConfigureAwait(false); }
            catch (Exception) { }
        }

        private static async Task<IReadOnlyDictionary<string, string>> WaitForSourceAsync(
            Task<IReadOnlyDictionary<string, string>> response, CancellationToken token)
        {
            if (!response.IsCompleted)
            {
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var registration = token.Register(() => cancelled.TrySetResult(true));
                if (await Task.WhenAny(response, cancelled.Task) != response)
                {
                    _ = ObserveLateAsync(response);
                    throw new OperationCanceledException(token);
                }
            }
            return await response ?? throw new InvalidOperationException("Missing remote snapshot.");
        }

        private void EnsureActive()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(RemoteConfigs));
        }

        private void Notify()
        {
            if (changed == null)
                return;
            foreach (Action listener in changed.GetInvocationList())
            {
                try { listener(); }
                catch (Exception exception) { Debug.LogException(exception); }
            }
        }

        private FetchStatus Report(FetchStatus status, string error = null)
        {
            Status = status;
            LastError = error;
            Notify();
            return status;
        }

        public ConfigValue Get(string key) => Effective[key];
        public bool TryGet(string key, out ConfigValue value) => Effective.TryGetValue(key, out value);

        public bool TryOverride(string key, string value, out string error)
        {
            EnsureActive();
            if (!_layers.TryOverride(key, value, out error))
                return false;
            Notify();
            return true;
        }

        public void ClearOverride(string key)
        {
            EnsureActive();
            _layers.ClearOverride(key);
            Notify();
        }

        public void ClearOverrides()
        {
            EnsureActive();
            _layers.ClearOverrides();
            Notify();
        }

        public void ClearCache()
        {
            EnsureActive();
            var request = _request;
            _request = null;
            _layers.ClearFetched();
            _cache.Replace(Fetched, null);
            Cancel(request);
            Report(IsLocalOnly ? FetchStatus.LocalOnly : FetchStatus.Ready);
        }

        /// <summary>force пропускает только минимальный интервал. Загрузка никогда не запускается в локальном режиме.</summary>
        public async Task<FetchStatus> FetchAsync(bool force = false, CancellationToken cancellationToken = default)
        {
            EnsureActive();
            if (IsLocalOnly)
                return FetchStatus.LocalOnly;
            if (_request != null)
                return FetchStatus.Busy;
            if (cancellationToken.IsCancellationRequested)
                return Report(FetchStatus.Cancelled);
            if (_source == null)
                return Report(FetchStatus.NoSource);
            if (!force && LastFetchUtc is DateTime last)
            {
                TimeSpan age = DateTime.UtcNow - last;
                if (age >= TimeSpan.Zero && age < _interval)
                    return Report(FetchStatus.Cached);
            }

            using var timeout = new CancellationTokenSource(_timeout);
            using var request = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            _request = request;
            Report(FetchStatus.Fetching);

            FetchStatus result;
            string error = null;
            try
            {
                var token = request.Token;
                token.ThrowIfCancellationRequested();
                var response = _source.FetchAsync(token) ?? throw new InvalidOperationException("Missing fetch task.");
                var snapshot = await WaitForSourceAsync(response, token);
                token.ThrowIfCancellationRequested();
                _layers.Replace(snapshot, token);
                _cache.Replace(Fetched, DateTime.UtcNow);
                result = FetchStatus.Success;
            }
            catch (Exception exception)
            {
                if (request.IsCancellationRequested || exception is OperationCanceledException)
                    result = timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested
                        ? FetchStatus.TimedOut : FetchStatus.Cancelled;
                else
                {
                    error = exception.Message;
                    result = FetchStatus.Failed;
                }
            }
            if (_request != request)
                return FetchStatus.Cancelled;
            _request = null;
            return Report(result, error);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            changed = null;
            var request = _request;
            _request = null;
            Cancel(request);
        }
    }
}
