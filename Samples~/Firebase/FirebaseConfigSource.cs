using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Firebase.RemoteConfig;

namespace Unifetch.Samples
{
    /// <summary>Установите Firebase Remote Config и проверьте зависимости Firebase перед вызовом FetchAsync.</summary>
    public sealed class FirebaseConfigSource : IRemoteConfigSource
    {
        // У SDK нет CancellationToken. Не запускаем следующую операцию поверх незавершённой.
        private readonly SemaphoreSlim _gate = new(1, 1);

        public async Task<IReadOnlyDictionary<string, string>> FetchAsync(CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sdk = FirebaseRemoteConfig.DefaultInstance;
                await sdk.EnsureInitializedAsync();
                cancellationToken.ThrowIfCancellationRequested();

                // Интервал контролирует Unifetch. Ограничения сервера сохраняются.
                await sdk.FetchAsync(TimeSpan.Zero);
                cancellationToken.ThrowIfCancellationRequested();
                if (sdk.Info.LastFetchStatus != LastFetchStatus.Success)
                    throw new InvalidOperationException($"Firebase fetch: {sdk.Info.LastFetchStatus}.");

                // false означает, например, что данные уже были активированы.
                await sdk.ActivateAsync();
                cancellationToken.ThrowIfCancellationRequested();
                var values = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var item in sdk.AllValues)
                    if (item.Value.Source == ValueSource.RemoteValue)
                        values.Add(item.Key, item.Value.StringValue);
                return values;
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
