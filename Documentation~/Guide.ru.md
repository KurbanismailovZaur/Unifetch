# Unifetch 1.0.0

[English](Guide.en.md) · [Notion](https://app.notion.com/p/mashabela/Unifetch-443b35befbee809485a4d84614730676)

**Unifetch 1.0.0** позволяет игре на Unity сразу прочитать настройки, обновить их с сервера и продолжить работу без сети. Тип каждого известного ключа задаётся в локальном ассете. При смене SDK достаточно заменить адаптер.

[GitHub](https://github.com/KurbanismailovZaur/Unifetch) · [Пример без сети](https://github.com/KurbanismailovZaur/Unifetch/tree/main/Samples~/QuickStart) · [Адаптер Firebase](https://github.com/KurbanismailovZaur/Unifetch/blob/main/Samples~/Firebase/FirebaseConfigSource.cs)

## Установка

Используйте Unity 6.7 (`6000.7.0f1`) или новее. Выберите один способ установки.

- **Git.** Откройте **Window → Package Management → Package Manager → Install package from git URL** и вставьте `https://github.com/KurbanismailovZaur/Unifetch.git#main`. Чтобы закрепить точную версию, замените `main` хешем коммита.
- **OpenUPM.** После появления версии 1.0.0 в реестре выполните `openupm add com.codomaster.unifetch@1.0.0` из корня проекта. Для ручной установки откройте **Edit → Project Settings → Package Manager**. Добавьте реестр `https://package.openupm.com` с областью `com.codomaster.unifetch`. В **Install package by name** укажите `com.codomaster.unifetch` и версию `1.0.0`.

Если используете файлы определения сборок, добавьте ссылку на `Unifetch`. Модуль JSON установит Unity. Для работы ядра не нужны сетевой SDK, учётная запись сервиса и панель отладки.

## Быстрый старт без сервера

1. Откройте **Package Manager → Unifetch → Samples** и импортируйте **Quick Start**.
2. Добавьте `UnifetchExample` на активный GameObject. В поле **Config** назначьте ассет `UnifetchSample` из примера.
3. Войдите в Play Mode. При пустом кеше в консоли появится `lives = 3` из ассета, затем `lives = 8` от имитации сервера. При повторном запуске игра может сразу показать 8 из кеша.
4. Отключите **Fetch enabled** в ассете и перезапустите Play Mode. Игра прочитает 3 и пропустит загрузку. Верните флажок, чтобы снова обращаться к источнику.

## Локальные настройки и таймеры

Выберите **Assets → Create → Unifetch → Config**. Задайте уникальный **Cache ID** для каждого источника и окружения. Если параметры зависят от игрока, используйте отдельный идентификатор или хранилище для каждой учётной записи. На один идентификатор нужен один активный клиент.

Нажмите **Add**, введите ключ с учётом регистра, выберите тип и укажите значение. Поиск работает по ключу, типу и значению. Фильтр **Errors** показывает ошибочные строки и все вхождения повторяющегося ключа. Пустые ключи и пробелы по краям запрещены. При неверных локальных данных или таймерах конструктор клиента выбросит `ArgumentException`.

- **String** сохраняет исходный текст, включая пустую строку. Читайте через `value.Text`.
- **Boolean** принимает `true`, `false`, `1` или `0`. Для чтения вызовите `AsBoolean()`.
- **Integer** хранит целое число со знаком в диапазоне `long`. Используйте `AsInteger()`.
- **Number** хранит конечное число типа `double`. Дробную часть отделяйте точкой, например `1.25`. Читайте через `AsNumber()`.
- **Json** проверяет корректность полного значения JSON. Откройте документ через `using var doc = value.AsJson();` и читайте `doc.RootElement`.
- **Bytes** принимает строку в Base64, например `AQID`. Каждый вызов `AsBytes()` возвращает новый массив байтов.

В редакторе и Development Build действует профиль **Editor / Debug**. По умолчанию минимальный интервал равен 0, тайм-аут — 10 секундам. В профиле **Release** эти значения составляют 43 200 и 10 секунд. Минимальный интервал можно обнулить. Тайм-аут задаётся в диапазоне от 1 до 86 400 секунд. Клиент читает настройки при создании.

Игра сама выбирает момент вызова `FetchAsync()`. Интервал ограничивает частоту запросов и отсчитывается от последней успешной загрузки. Автоматического опроса нет. Вызов `FetchAsync(force: true)` пропускает проверку интервала. Локальный режим, отмена и ограничения сервера сохраняют силу.

## Чтение в игре

Создайте клиент в главном потоке Unity после загрузки ассета. В этом примере владелец клиента ожидает в ассете ключ `lives` типа Integer.

```csharp
using System;
using System.Threading;
using System.Threading.Tasks;
using Unifetch;

public sealed class GameSettings : IDisposable
{
    private readonly RemoteConfigs _configs;

    public GameSettings(UnifetchConfig config, IRemoteConfigSource source)
    {
        _configs = new RemoteConfigs(config, source);
    }

    public long Lives => _configs.Get("lives").AsInteger();

    public Task<FetchStatus> RefreshAsync(CancellationToken token) =>
        _configs.FetchAsync(cancellationToken: token);

    public void Dispose() => _configs.Dispose();
}
```

Свойство `Lives` сразу вернёт локальное значение или данные из кеша. Для чтения после обновления дождитесь `RefreshAsync`. Для необязательного ключа используйте `configs.TryGet("season", out var season)`. Метод `Get` выбросит исключение, если ключ отсутствует. При чтении через метод другого типа возникнет `InvalidOperationException`.

Подпишитесь на `configs.changed`, если интерфейс должен обновляться во время работы. Событие приходит и при изменении статуса. Отпишитесь при закрытии экрана. Владелец клиента вызывает `Dispose()` при завершении работы. За время жизни источника и своего хранилища отвечает вызывающий код.

## Подключение сервиса

Реализуйте `IRemoteConfigSource` в сборке, которая имеет доступ к SDK. Верните полный набор активированных серверных значений. Исключите локальные значения SDK по умолчанию. Числа передавайте в независимом от языка формате, JSON — текстом, бинарные данные — в Base64. При ошибке выбрасывайте исключение. Если SDK поддерживает отмену, передавайте ему токен.

```csharp
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unifetch;

public sealed class DemoSource : IRemoteConfigSource
{
    public Task<IReadOnlyDictionary<string, string>> FetchAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyDictionary<string, string>>(
            new Dictionary<string, string> { ["lives"] = "8" });
    }
}
```

Создайте `new GameSettings(config, new DemoSource())`. Для перехода на другой сервис поменяйте источник в конструкторе. Код чтения останется прежним.

Для Firebase сначала установите и настройте Firebase Remote Config Unity SDK в проекте. Затем импортируйте пример **Firebase Remote Config**. Дождитесь проверки зависимостей Firebase и передайте клиенту `new Unifetch.Samples.FirebaseConfigSource()`. Используйте один экземпляр адаптера для одного экземпляра Firebase. Адаптер дожидается инициализации, вызывает `FetchAsync(TimeSpan.Zero)`, проверяет статус загрузки и активирует ответ. Он берёт только записи с источником `ValueSource.RemoteValue`. Результат активации `false` возможен, когда эти значения уже активны.

Сервис по-прежнему может ограничивать частоту запросов. После тайм-аута нативная операция SDK иногда продолжает выполняться. Адаптер выполняет запросы по очереди и игнорирует запоздалый результат. См. [API Firebase для Unity](https://firebase.google.com/docs/reference/unity/class/firebase/remote-config/firebase-remote-config) и [источники значений](https://firebase.google.com/docs/reference/unity/namespace/firebase/remote-config).

## Значения, кеш и ошибки

В `Local` лежат настройки из ассета, в `Fetched` — последний корректный ответ сервера, в `Overrides` — ручные изменения текущего сеанса. В `Effective` они применяются в указанном порядке. Если локально задано 3, сервер вернул 8, а в панели введено 12, игра увидит 12. Уберите переопределение, чтобы вернуть 8. Очистите кеш, чтобы вернуть 3.

Ключи без локального описания доступны как строки. Каждый успешный ответ целиком заменяет серверные значения. Если ключ исчез с сервера, снова действует локальное значение. Успешный пустой словарь удаляет все полученные ключи. Ошибка типа хотя бы в одном значении отклоняет весь новый ответ.

- `Success` означает, что данные применены. `Cached` означает, что интервал ещё не истёк. Повторный вызов во время загрузки вернёт `Busy`.
- `LocalOnly` пропускает запрос и игнорирует серверный кеш. При `NoSource` доступны локальные и ранее сохранённые значения.
- `Failed`, `TimedOut` и `Cancelled` сохраняют последние корректные данные. Для диагностики проверьте `Status`, `LastFetchUtc`, `LastError` и `StorageError`. Запись на диск может завершиться ошибкой уже после того, как новые значения стали доступны в памяти.

По умолчанию клиент пишет JSON в каталог `Application.persistentDataPath/Unifetch`. Не храните секреты в клиентских настройках. Чтобы изменить место хранения, передайте реализацию `IConfigStorage` третьим аргументом конструктора. Метод `Read` возвращает сохранённую строку или null, `Write` заменяет строку целиком, `Clear` удаляет её.

Метод `ClearCache()` отменяет текущий запрос, удаляет кеш Unifetch и сбрасывает интервал. Ручные переопределения и флаг следующего запуска сохраняются. Внутренним кешем SDK управляет сам SDK. Настройте адаптер так, чтобы он не выдавал старые данные SDK за новый ответ сервера.

## Unibugger на устройстве

Установите [Unibugger](https://github.com/KurbanismailovZaur/Unibugger) 1.1.0 или новее. К ссылке на сборку `Unifetch` добавьте `Unifetch.Unibugger`. Пример Quick Start подключит панель автоматически. В своей игре зарегистрируйте клиент после инициализации панели. Храните регистрацию, пока источник должен быть виден.

```csharp
IDisposable registration = configs.RegisterWithUnibugger();
```

Перед `configs.Dispose()` вызовите `registration?.Dispose()`. При отключённой панели метод регистрации вернёт null. Без зарегистрированного источника вкладка **Remote Configs** скрыта.

1. Трижды коснитесь настроенной области экрана. По умолчанию это левый верхний угол. В Play Mode также доступно окно **Window → Unibugger → Cheats**.
2. Откройте **Remote Configs**. Выберите слой **Effective**, **Local**, **Fetched** или **Overrides**. Поиск сравнивает ключ, тип и значение выбранного слоя без учёта регистра.
3. Нажмите на ключ и сравните четыре значения. Измените **Override value** и нажмите **Apply**. При ошибке прежнее значение сохранится. Для отмены используйте **Remove override** или **Manage → Clear all overrides**. Ручные значения переживают повторную загрузку и действуют до освобождения клиента.
4. Для немедленного сброса выберите **Manage → Clear fetched cache**. Переключатель **Local only next launch** очистит кеш при следующем запуске и запретит загрузку до завершения этого сеанса. Повторное создание клиента в том же сеансе сохранит режим. Чтобы отменить действие, выключите переключатель до перезапуска.

Отключайте панель в сборках для игроков. Клиентские настройки и ручные переопределения доступны на устройстве. Проверяйте право на покупки и выдачу ценных наград на сервере.
