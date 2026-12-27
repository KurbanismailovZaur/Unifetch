# Unifetch

Read a setting before the first network request, after a successful fetch and while offline with the same Unity API. Keep defaults in a searchable asset and swap the remote provider without changing game code.

[Documentation in Notion](https://app.notion.com/p/mashabela/Unifetch-443b35befbee809485a4d84614730676) · [English guide](Documentation~/Guide.en.md) · [Руководство на русском](Documentation~/Guide.ru.md)

<p>
  <img src="Documentation~/Images/Inspector.png" alt="Configure defaults and separate timeouts in the Unity inspector" width="320">
  <img src="Documentation~/Images/Override.png" alt="Compare local, fetched and overridden lives on a device with Unibugger" width="270">
</p>

## Install Unifetch 1.0.0

Requires **Unity 6.7 (6000.7.0f1) or later**. The core works without Firebase or Unibugger.

- **Git** — In Package Manager, choose **Install package from git URL** and enter `https://github.com/KurbanismailovZaur/Unifetch.git#main`. To pin a build, replace `main` with its commit hash.
- **OpenUPM** — Once 1.0.0 is available in the registry, run `openupm add com.codomaster.unifetch@1.0.0` or follow the [installation guide](Documentation~/Guide.en.md#installation).

## Try it offline

1. In Package Manager, import **Quick Start** from the Samples tab. Add `UnifetchExample` to a GameObject and assign the included `UnifetchSample` asset.
2. Enter Play Mode. On a clean cache, the Console shows `lives = 3` from the asset, then `lives = 8` from a simulated server.
3. With [Unibugger](https://github.com/KurbanismailovZaur/Unibugger) 1.1.0 or later, open **Window → Unibugger → Cheats → Remote Configs**. Choose `lives`, enter `12` and press **Apply**. Remove the override to see `8` again.
4. Choose **Manage → Local only next launch** and restart Play Mode. The cache is cleared and `lives` stays at `3` for one run.

## Use your own provider

Create **Assets → Create → Unifetch → Config**. Add `lives` as **Integer** with value `3`. Reference the `Unifetch` assembly. Keep one client per cache ID for the lifetime of your game.

```csharp
using System.Threading;
using System.Threading.Tasks;
using Unifetch;

public static class GameStartup
{
    public static async Task<long> ReadLivesAsync(
        RemoteConfigs configs, CancellationToken cancellationToken)
    {
        await configs.FetchAsync(cancellationToken: cancellationToken);
        return configs.Get("lives").AsInteger();
    }
}
```

Construct the client with `new RemoteConfigs(config, source)`. Implement [IRemoteConfigSource](Runtime/IRemoteConfigSource.cs) to return a complete dictionary of remote values. The [Firebase adapter](Samples~/Firebase/FirebaseConfigSource.cs) is an optional sample for projects that already use the Firebase Remote Config Unity SDK.

An override takes priority over a fetched value, which takes priority over a local default. Successful responses replace the entire fetched layer. Timeouts, failed requests and invalid responses preserve the last valid snapshot. Call `ClearCache()` to discard it or turn off **Fetch enabled** in the asset to ignore it. Dispose the client when its owner shuts down.

[MIT license](LICENSE.md) · [Changelog](CHANGELOG.md)
