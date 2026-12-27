using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Unifetch.Samples
{
    /// <summary>Назначьте UnifetchSample в инспекторе и запустите сцену. Сеть не используется.</summary>
    public sealed class UnifetchExample : MonoBehaviour
    {
        private sealed class ExampleSource : IRemoteConfigSource
        {
            public Task<IReadOnlyDictionary<string, string>> FetchAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>
                {
                    ["lives"] = "8",
                    ["event_enabled"] = "true",
                    ["shop_bonus"] = "1.5",
                    ["season"] = "Winter edition"
                });
            }
        }

        [SerializeField, Tooltip("Назначьте ассет UnifetchSample из папки примера.")] private UnifetchConfig _config;
        private RemoteConfigs _configs;
        private IDisposable _panel;

        private void OnEnable()
        {
            if (_config == null)
            {
                Debug.LogError("Assign UnifetchSample to the Config field.", this);
                return;
            }

            _configs = new RemoteConfigs(_config, new ExampleSource());
            _configs.changed += OnConfigsChangedEventHandler;
#if UNIFETCH_SAMPLE_UNIBUGGER
            _panel = _configs.RegisterWithUnibugger();
#endif
            OnConfigsChangedEventHandler();
            _ = _configs.FetchAsync();
        }

        private void OnConfigsChangedEventHandler()
        {
            if (_configs.TryGet("lives", out var value))
                Debug.Log($"Unifetch · {_configs.Status} · lives = {value.Text}", this);
        }

        private void OnDisable()
        {
            _panel?.Dispose();
            _panel = null;
            if (_configs == null)
                return;
            _configs.changed -= OnConfigsChangedEventHandler;
            _configs.Dispose();
            _configs = null;
        }
    }
}
