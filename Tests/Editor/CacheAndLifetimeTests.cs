using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

namespace Unifetch.Tests
{
    public sealed class CacheAndLifetimeTests
    {
        private sealed class Storage : IConfigStorage
        {
            public bool readOnly;
            public string content;

            public string Read() => content;
            public void Write(string data)
            {
                if (readOnly)
                    throw new IOException("Disk full");
                content = data;
            }

            public void Clear() => Write(null);
        }

        private sealed class Source : IRemoteConfigSource
        {
            public Task<IReadOnlyDictionary<string, string>> response;
            public CancellationToken token;

            public Task<IReadOnlyDictionary<string, string>> FetchAsync(CancellationToken cancellationToken)
            {
                token = cancellationToken;
                return response;
            }
        }

        private UnifetchConfig _config;
        private Storage _storage;
        private Source _source;

        private static Task<IReadOnlyDictionary<string, string>> Snapshot(string key, string value) =>
            Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { [key] = value });

        private RemoteConfigs Open(string launchId = "A") => new(_config, _source, _storage, false, launchId);

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<UnifetchConfig>();
            _storage = new Storage();
            _source = new Source { response = Snapshot("name", "Winter") };
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_config);

        [Test]
        public async Task SuccessfulFetchDoesNotTriggerCancellationCallbacks()
        {
            using var client = Open();
            Assert.AreEqual(FetchStatus.Success, await client.FetchAsync());
            Assert.IsFalse(_source.token.IsCancellationRequested);
            Assert.IsTrue(client.LastFetchUtc.HasValue);
            Assert.IsNull(client.LastError);
        }

        [Test]
        public async Task WriteFailureDoesNotLoseValuesOrArmNextLaunch()
        {
            _storage.readOnly = true;
            using var client = Open();
            Assert.AreEqual(FetchStatus.Success, await client.FetchAsync());
            Assert.AreEqual("Winter", client.Get("name").Text);
            Assert.AreEqual("Disk full", client.StorageError);
            Assert.Throws<IOException>(() => client.LocalOnlyNextLaunch = true);
            Assert.IsFalse(client.LocalOnlyNextLaunch);
            _storage.readOnly = false;
            client.ClearCache();
            Assert.IsNull(client.StorageError);
            Assert.IsNull(client.LastFetchUtc);
        }

        [Test]
        public async Task ChangedSchemaRejectsIncompatibleCacheWithoutThrottling()
        {
            using (var client = Open())
                Assert.AreEqual(FetchStatus.Success, await client.FetchAsync());
            JsonUtility.FromJsonOverwrite("{\"_entries\":[{\"_key\":\"name\",\"_type\":2,\"_value\":\"3\"}]}", _config);
            using var other = Open("B");
            Assert.IsNull(other.LastFetchUtc);
            Assert.AreEqual(0, other.Fetched.Count);
            Assert.AreEqual(3L, other.Get("name").AsInteger());
            _source.response = Snapshot("name", "100");
            Assert.AreEqual(FetchStatus.Success, await other.FetchAsync());
            Assert.AreEqual(100L, other.Get("name").AsInteger());
        }

        [Test]
        public async Task CacheClearKeepsOverrideAndPendingLaunch()
        {
            using (var client = Open())
            {
                await client.FetchAsync();
                client.LocalOnlyNextLaunch = true;
                Assert.IsTrue(client.TryOverride("name", "", out _));
                client.ClearCache();
                Assert.AreEqual("", client.Get("name").Text);
                Assert.IsFalse(client.Fetched.ContainsKey("name"));
                client.ClearOverride("name");
                Assert.IsFalse(client.TryGet("name", out _));
            }
            using var other = Open("B");
            Assert.AreEqual(FetchStatus.LocalOnly, await other.FetchAsync(true));
            Assert.AreEqual(0, other.Effective.Count);
        }

        [Test]
        public async Task DisposeUnblocksRequestWithoutChangingStorage()
        {
            var pending = new TaskCompletionSource<IReadOnlyDictionary<string, string>>();
            _source.response = pending.Task;
            var client = Open();
            var task = client.FetchAsync();
            client.Dispose();
            client.Dispose();
            Assert.That(await Task.WhenAny(task, Task.Delay(3000)), Is.SameAs(task));
            Assert.AreEqual(FetchStatus.Cancelled, await task);
            pending.SetResult(new Dictionary<string, string> { ["changed"] = "true" });
            Assert.IsNull(_storage.content);
            Assert.Throws<ObjectDisposedException>(() => client.ClearCache());
        }

        [Test]
        public async Task NullResultsDoNotWipeTheLastSnapshot()
        {
            using var client = Open();
            await client.FetchAsync();
            _source.response = null;
            Assert.AreEqual(FetchStatus.Failed, await client.FetchAsync(true));
            _source.response = Task.FromResult<IReadOnlyDictionary<string, string>>(null);
            Assert.AreEqual(FetchStatus.Failed, await client.FetchAsync(true));
            Assert.AreEqual("Winter", client.Get("name").Text);
            Assert.IsNotEmpty(client.LastError);
        }

        [Test]
        public async Task MalformedCacheIsRecoverable()
        {
            _storage.content = "{";
            using var client = Open();
            Assert.IsNotEmpty(client.StorageError);
            Assert.IsNull(client.LastFetchUtc);
            Assert.AreEqual(FetchStatus.Success, await client.FetchAsync());
            Assert.IsNull(client.StorageError);
        }
    }
}
