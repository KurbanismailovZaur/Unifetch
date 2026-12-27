# Unifetch 1.0.0

[Русский](Guide.ru.md) · [Notion](https://app.notion.com/p/mashabela/Unifetch-443b35befbee809485a4d84614730676)

**Unifetch 1.0.0** lets a Unity game read settings immediately, refresh them from any remote provider and keep working offline. The local asset declares the type of each known key. Only the adapter needs to know which SDK you use.

[GitHub](https://github.com/KurbanismailovZaur/Unifetch) · [Offline sample](https://github.com/KurbanismailovZaur/Unifetch/tree/main/Samples~/QuickStart) · [Firebase adapter](https://github.com/KurbanismailovZaur/Unifetch/blob/main/Samples~/Firebase/FirebaseConfigSource.cs)

## Installation

Use Unity 6.7 (`6000.7.0f1`) or later. Pick one installation method.

- **Git.** Open **Window → Package Management → Package Manager → Install package from git URL** and paste `https://github.com/KurbanismailovZaur/Unifetch.git#main`. Replace `main` with a commit hash to pin the exact code.
- **OpenUPM.** Once version 1.0.0 is available, run `openupm add com.codomaster.unifetch@1.0.0` from your project root. For manual installation, add a scoped registry under **Edit → Project Settings → Package Manager**. Use `https://package.openupm.com` and scope `com.codomaster.unifetch`. Choose **Install package by name** and enter `com.codomaster.unifetch`, version `1.0.0`.

Add a reference to `Unifetch` if you use assembly definitions. Unity supplies the JSON module. The core requires no network SDK, service credentials or debug panel.

## Try it without a server

1. Open **Package Manager → Unifetch → Samples** and import **Quick Start**.
2. Add `UnifetchExample` to an active GameObject. Assign the included `UnifetchSample` asset to **Config**.
3. Enter Play Mode. With an empty cache, the Console shows `lives = 3` from the asset, then `lives = 8` from the example source. The next launch can start at 8 because the snapshot was saved.
4. Disable **Fetch enabled** in the asset and restart Play Mode. The game reads 3 and skips the source. Re-enable it to resume fetching.

## Local defaults and timing

Choose **Assets → Create → Unifetch → Config**. Assign a unique **Cache ID** for each source and environment. Use a separate ID or storage instance for each account if values depend on the player. Keep one active client per ID.

Click **Add**, enter a case-sensitive key, select its type and set the value. Search by key, type or value. **Errors** shows invalid rows and both occurrences of a duplicate. Keys cannot be blank or have leading or trailing whitespace. Invalid defaults or timing settings cause an `ArgumentException` during client construction.

- **String** preserves text, including an empty string. Read `value.Text`.
- **Boolean** accepts `true`, `false`, `1` or `0`. Use `AsBoolean()`.
- **Integer** is a signed 64-bit integer. Use `AsInteger()`.
- **Number** is a finite double. Use a decimal point, for example `1.25`, and read it with `AsNumber()`.
- **Json** validates a complete JSON value. Use `using var doc = value.AsJson();` and read `doc.RootElement`.
- **Bytes** accepts Base64 text, for example `AQID`. Each call to `AsBytes()` returns a new byte array.

The **Editor / Debug** profile applies in the Editor and development builds. Its defaults are 0 seconds between successful fetches and a 10-second timeout. **Release** defaults to 43,200 seconds and a 10-second timeout. The minimum interval can be zero. The timeout must be between 1 and 86,400 seconds. The client reads these settings when it is constructed.

The game decides when to call `FetchAsync()`. The interval limits calls and does not start a polling loop. `FetchAsync(force: true)` skips the interval. Local-only mode, cancellation and server throttling still apply.

## Read from game code

Create a client on Unity's main thread after loading the asset. The following owner expects the Integer key `lives` in the asset.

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

Read `Lives` immediately for the local or cached value. Await `RefreshAsync` before using the updated value. For a setting that may be absent, use `configs.TryGet("season", out var season)`. `Get` throws for a missing key. Calling an accessor for the wrong type throws `InvalidOperationException`.

Use `configs.changed` to update live views. It also fires when the status changes. Unsubscribe when the view closes. Dispose the client with its owner. The caller owns the source and any custom storage.

## Connect a provider

Implement `IRemoteConfigSource` in an assembly that references the SDK. Return a complete snapshot of activated remote values, excluding SDK defaults. Encode numbers with invariant culture, JSON as text and binary data as Base64. Throw on failure and pass the cancellation token to the SDK where possible.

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

For example, create `new GameSettings(config, new DemoSource())`. To switch providers, replace the source at construction. The read path stays the same.

For Firebase, install and configure the Firebase Remote Config Unity SDK in your project before importing the **Firebase Remote Config** sample. Complete the Firebase dependency check, then supply `new Unifetch.Samples.FirebaseConfigSource()`. Reuse the adapter for a given Firebase instance. The sample waits for initialization, calls `FetchAsync(TimeSpan.Zero)`, checks the fetch status and activates the result. It keeps only `ValueSource.RemoteValue` entries. A false activation result can mean that the values are already active.

The service can still throttle requests. A native operation may continue after Unifetch stops waiting. The sample serializes requests and ignores late results. See the [Firebase Unity API](https://firebase.google.com/docs/reference/unity/class/firebase/remote-config/firebase-remote-config) and [value sources](https://firebase.google.com/docs/reference/unity/namespace/firebase/remote-config).

## Values, cache and failures

`Local` contains defaults. `Fetched` contains the last valid remote snapshot. `Overrides` contains session edits. `Effective` merges them in that order. A value of 3 locally, 8 on the server and 12 in the panel resolves to 12. Removing the override restores 8. Clearing the cache then restores 3.

Server-only keys are exposed as strings. Each success replaces the entire fetched layer. A missing remote key falls back to its local value. A successful empty dictionary removes all fetched keys. A malformed typed value rejects the entire new snapshot.

- `Ready` means the client has no cached snapshot. `Fetching` indicates an active request. A second call returns `Busy`. `Success` means the new snapshot was applied. At startup, `Status == FetchStatus.Cached` means a saved snapshot was restored, regardless of age. When `FetchAsync()` returns `Cached`, it skipped the request because the minimum interval has not elapsed.
- `LocalOnly` skips the source and ignores the fetched layer. `NoSource` leaves local and previously cached values available.
- `Failed`, `TimedOut` and `Cancelled` preserve the last valid data. Check `Status`, `LastFetchUtc`, `LastError` and `StorageError`. A disk write can fail after new values are already available in memory. If the device cannot save the reset, the previous cache or a pending local-only launch may reappear on restart.

The default store writes a JSON file under `Application.persistentDataPath/Unifetch`. Do not store secrets in client configuration. To change the storage location, pass an `IConfigStorage` instance as the third constructor argument. Its `Read` returns the saved string or null. `Write` replaces that string and `Clear` removes it.

`ClearCache()` cancels a pending fetch, removes the Unifetch snapshot and resets the interval. Overrides and a scheduled local launch stay intact. The SDK owns its internal cache. Configure your adapter to avoid returning an old SDK snapshot as a fresh response.

## Unibugger on a device

Install [Unibugger](https://github.com/KurbanismailovZaur/Unibugger) 1.1.0 or later and reference `Unifetch.Unibugger` alongside `Unifetch`. The Quick Start sample connects automatically. In your own project, register the client after the panel has initialized. Keep the handle as long as the panel should show the source.

```csharp
IDisposable registration = configs.RegisterWithUnibugger();
```

Call `registration?.Dispose()` before `configs.Dispose()`. A disabled panel returns a null handle. Without a registered source, **Remote Configs** stays hidden.

1. Triple-tap the configured screen area, the top-left corner by default. In Play Mode you can also open **Window → Unibugger → Cheats**.
2. Select **Remote Configs**. Choose **Effective**, **Local**, **Fetched** or **Overrides**. Search matches the key, type and selected layer's value without regard to case.
3. Tap a key. Compare the four values, edit **Override value** and choose **Apply**. An invalid edit leaves the previous value intact. Use **Remove override** or **Manage → Clear all overrides** to undo edits. Overrides survive a refresh and expire with the client.
4. Use **Manage → Clear fetched cache** for an immediate reset. **Local only next launch** clears the snapshot at the next startup and prevents fetching for that entire launch. Recreating the client in the same session does not consume another launch. Turn the switch off before restarting to cancel the request.

Keep the panel disabled in production builds. Remote settings and debug overrides are visible to the client and should never authorize purchases or grant trusted rewards.
