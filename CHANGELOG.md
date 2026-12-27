# Changelog

## [1.0.0] - 2026-12-27

### Added

- Define typed local defaults in a searchable Unity inspector. Validate keys, numbers, booleans, JSON and Base64 before use.
- Plug in a remote service through `IRemoteConfigSource`. Control the minimum interval and timeout separately for development and release builds.
- Cache complete snapshots and fall back to the last valid data when a request fails. Clear the cache or run entirely on local values.
- Connect Unibugger 1.1.0 or later to compare layers, test overrides and schedule one launch without network requests.
- Try the offline Quick Start sample or import the optional Firebase Remote Config adapter.
