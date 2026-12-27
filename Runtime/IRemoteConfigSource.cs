using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Unifetch
{
    /// <summary>
    /// Возвращает полный активированный снимок сервера без значений SDK по умолчанию.
    /// Пустой словарь означает удаление всех ключей. При ошибке выбрасывайте исключение.
    /// </summary>
    public interface IRemoteConfigSource
    {
        Task<IReadOnlyDictionary<string, string>> FetchAsync(CancellationToken cancellationToken);
    }

    public enum FetchStatus
    {
        Ready, LocalOnly, NoSource, Cached, Fetching, Success, Failed, TimedOut, Cancelled, Busy
    }
}
