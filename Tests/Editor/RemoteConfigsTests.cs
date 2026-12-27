using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Unifetch.Tests
{
    public sealed class RemoteConfigsTests
    {
        private sealed class MemoryStorage : IConfigStorage
        {
            private string _data;

            public string Read() => _data;
            public void Write(string data) => _data = data;
            public void Clear() => _data = null;
        }

        private sealed class Source : IRemoteConfigSource
        {
            public Dictionary<string, string> values = new() { ["lives"] = "8", ["server"] = "123" };
            public Task<IReadOnlyDictionary<string, string>> response;
            public int calls;
            public CancellationToken token;

            public Task<IReadOnlyDictionary<string, string>> FetchAsync(CancellationToken cancellationToken)
            {
                calls++;
                token = cancellationToken;
                return response ?? Task.FromResult<IReadOnlyDictionary<string, string>>(values);
            }
        }

        private UnifetchConfig _config;
        private Source _source;
        private MemoryStorage _storage;

        private static void SetTiming(SerializedProperty profile, int interval, int timeout)
        {
            profile.FindPropertyRelative("_minimumIntervalSeconds").intValue = interval;
            profile.FindPropertyRelative("_timeoutSeconds").intValue = timeout;
        }

        private void Configure(bool fetch = true, string lives = "3", string secondKey = "label")
        {
            using var asset = new SerializedObject(_config);
            asset.FindProperty("_fetchEnabled").boolValue = fetch;
            asset.FindProperty("_cacheId").stringValue = "tests";
            SetTiming(asset.FindProperty("_debug"), 0, 1);
            SetTiming(asset.FindProperty("_release"), 3600, 30);
            var entries = asset.FindProperty("_entries");
            entries.arraySize = 2;
            SetEntry(0, "lives", ConfigType.Integer, lives);
            SetEntry(1, secondKey, ConfigType.String, "local");
            asset.ApplyModifiedPropertiesWithoutUndo();

            void SetEntry(int index, string key, ConfigType type, string value)
            {
                var entry = entries.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("_key").stringValue = key;
                entry.FindPropertyRelative("_type").intValue = (int)type;
                entry.FindPropertyRelative("_value").stringValue = value;
            }
        }

        private RemoteConfigs Open(string launch = "first", bool debug = true) =>
            new(_config, _source, _storage, debug, launch);

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<UnifetchConfig>();
            _source = new Source();
            _storage = new MemoryStorage();
            Configure();
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_config);

        [Test]
        public void ParsesSupportedTypesWithoutGuessingStringContents()
        {
            Assert.IsTrue(ConfigValue.TryParse(ConfigType.String, "001", out var text));
            Assert.AreEqual("001", text.Text);
            Assert.Throws<InvalidOperationException>(() => text.AsInteger());
            Assert.IsTrue(ConfigValue.TryParse(ConfigType.Boolean, "1", out var flag));
            Assert.IsTrue(flag.AsBoolean());
            Assert.IsTrue(ConfigValue.TryParse(ConfigType.Integer, "9223372036854775807", out var integer));
            Assert.AreEqual(long.MaxValue, integer.AsInteger());
            Assert.IsTrue(ConfigValue.TryParse(ConfigType.Number, "-2.5e2", out var number));
            Assert.AreEqual(-250d, number.AsNumber());
            Assert.IsTrue(ConfigValue.TryParse(ConfigType.Json, "{\"items\":[1,true]}", out var json));
            using var document = json.AsJson();
            Assert.IsTrue(document.RootElement.GetProperty("items")[1].GetBoolean());
            Assert.IsTrue(ConfigValue.TryParse(ConfigType.Bytes, "AP8=", out var bytes));
            bytes.AsBytes()[0] = 9;
            CollectionAssert.AreEqual(new byte[] { 0, 255 }, bytes.AsBytes());
        }

        [TestCase(ConfigType.Integer, "9223372036854775808")]
        [TestCase(ConfigType.Integer, "2.5")]
        [TestCase(ConfigType.Boolean, "2")]
        [TestCase(ConfigType.Number, "1,5")]
        [TestCase(ConfigType.Number, "NaN")]
        [TestCase(ConfigType.Number, "Infinity")]
        [TestCase(ConfigType.Json, "{\"items\":[1}")]
        [TestCase(ConfigType.Bytes, "not base64!")]
        public void RejectsMalformedValues(ConfigType type, string value) =>
            Assert.IsFalse(ConfigValue.TryParse(type, value, out _));

        [TestCase("x", "label")]
        [TestCase("3", "lives")]
        [TestCase("3", " label")]
        [TestCase("3", "")]
        public void InvalidLocalDataFailsBeforeFetch(string lives, string secondKey)
        {
            Configure(lives: lives, secondKey: secondKey);
            Assert.Throws<ArgumentException>(() => Open().Dispose());
            Assert.AreEqual(0, _source.calls);
        }

        [Test]
        public async Task MissingSourceLeavesLocalValuesAvailable()
        {
            using var configs = new RemoteConfigs(_config, null, _storage, true, "first");
            Assert.AreEqual(FetchStatus.NoSource, await configs.FetchAsync());
            Assert.AreEqual(3L, configs.Get("lives").AsInteger());
        }

        [Test]
        public async Task AlreadyCancelledRequestDoesNotCallSource()
        {
            using var configs = Open();
            var result = await configs.FetchAsync(cancellationToken: new CancellationToken(true));
            Assert.AreEqual(FetchStatus.Cancelled, result);
            Assert.AreEqual(0, _source.calls);
        }

        [Test]
        public async Task UnknownCacheFormatFallsBackToDefaultsAndAllowsFreshFetch()
        {
            _storage.Write("{\"version\":-1,\"items\":[]}");
            using var configs = Open(debug: false);
            Assert.AreEqual(3L, configs.Get("lives").AsInteger());
            Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
            Assert.AreEqual(8L, configs.Get("lives").AsInteger());
        }

        [Test]
        public async Task OverridesWinAcrossRefreshAndAreNeverPersisted()
        {
            using (var configs = Open())
            {
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
                Assert.AreEqual(3L, configs.Local["lives"].AsInteger());
                Assert.AreEqual(8L, configs.Fetched["lives"].AsInteger());
                Assert.AreEqual("local", configs.Get("label").Text);
                Assert.AreEqual(ConfigType.String, configs.Get("server").Type);
                Assert.IsTrue(configs.TryOverride("lives", "9", out _));
                Assert.IsFalse(configs.TryOverride("lives", "9.2", out var error));
                Assert.IsNotEmpty(error);
                _source.values["lives"] = "10";
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
                Assert.AreEqual(10L, configs.Fetched["lives"].AsInteger());
                Assert.AreEqual(9L, configs.Effective["lives"].AsInteger());
                configs.ClearOverride("lives");
                Assert.AreEqual(10L, configs.Get("lives").AsInteger());
                Assert.IsTrue(configs.TryOverride("server", "", out _));
                Assert.AreEqual("", configs.Get("server").Text);
                configs.ClearOverrides();
                Assert.AreEqual("123", configs.Get("server").Text);
                Assert.IsTrue(configs.TryOverride("lives", "42", out _));
            }
            using var next = Open("second");
            Assert.AreEqual(0, next.Overrides.Count);
            Assert.AreEqual(10L, next.Get("lives").AsInteger());
        }

        [Test]
        public async Task FailedFetchPreservesEntireLastSuccessfulSnapshot()
        {
            using (var configs = Open())
            {
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
                _source.values = new() { ["label"] = "new", ["lives"] = "bad" };
                Assert.AreEqual(FetchStatus.Failed, await configs.FetchAsync());
                Assert.AreEqual("local", configs.Get("label").Text);
                Assert.AreEqual("123", configs.Get("server").Text);
                _source.response = Task.FromException<IReadOnlyDictionary<string, string>>(new Exception("Offline"));
                Assert.AreEqual(FetchStatus.Failed, await configs.FetchAsync());
                Assert.AreEqual(8L, configs.Get("lives").AsInteger());
            }
            using var restored = Open("second");
            Assert.AreEqual(8L, restored.Get("lives").AsInteger());
            Assert.AreEqual("123", restored.Get("server").Text);
        }

        [Test]
        public async Task EmptyResponseRemovesAllPreviousRemoteKeys()
        {
            using var configs = Open();
            Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
            _source.values.Clear();
            Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
            Assert.AreEqual(0, configs.Fetched.Count);
            Assert.IsFalse(configs.TryGet("server", out _));
            Assert.AreEqual(3L, configs.Get("lives").AsInteger());
        }

        [Test]
        public async Task ReleaseIntervalSurvivesRestartAndCanBeBypassed()
        {
            using (var configs = Open(debug: false))
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
            using var restored = Open("second", debug: false);
            Assert.AreEqual(FetchStatus.Cached, await restored.FetchAsync());
            Assert.AreEqual(1, _source.calls);
            Assert.AreEqual(FetchStatus.Success, await restored.FetchAsync(force: true));
            Assert.AreEqual(2, _source.calls);
            restored.ClearCache();
            Assert.AreEqual(FetchStatus.Success, await restored.FetchAsync());
            Assert.AreEqual(3, _source.calls);
        }

        [Test]
        public async Task DisabledFetchIgnoresCacheEvenWhenForced()
        {
            using (var configs = Open())
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
            Configure(fetch: false);
            using var local = Open("second");
            Assert.AreEqual(FetchStatus.LocalOnly, await local.FetchAsync(force: true));
            Assert.AreEqual(3L, local.Get("lives").AsInteger());
            Assert.IsFalse(local.TryGet("server", out _));
            Assert.AreEqual(1, _source.calls);
        }

        [Test]
        public async Task DisarmingLocalOnlyKeepsNextFetchEnabled()
        {
            using (var configs = Open())
            {
                configs.LocalOnlyNextLaunch = true;
                configs.LocalOnlyNextLaunch = false;
            }
            using var next = Open("second");
            Assert.AreEqual(FetchStatus.Success, await next.FetchAsync());
        }

        [Test]
        public async Task LocalOnlyAppliesToOneLaunchIncludingRecreatedInstances()
        {
            using (var configs = Open())
            {
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
                configs.LocalOnlyNextLaunch = true;
                Assert.IsTrue(configs.LocalOnlyNextLaunch);
            }
            using (var sameLaunch = Open())
                Assert.IsTrue(sameLaunch.LocalOnlyNextLaunch);
            for (int i = 0; i < 2; i++)
            {
                using var local = Open("second");
                Assert.IsFalse(local.LocalOnlyNextLaunch);
                Assert.AreEqual(FetchStatus.LocalOnly, await local.FetchAsync(force: true));
                Assert.AreEqual(3L, local.Get("lives").AsInteger());
                Assert.AreEqual(0, local.Fetched.Count);
            }
            Assert.AreEqual(1, _source.calls);
            using var next = Open("third");
            Assert.AreEqual(0, next.Fetched.Count);
            Assert.AreEqual(FetchStatus.Success, await next.FetchAsync());
            Assert.AreEqual(2, _source.calls);
        }

        [Test]
        public async Task ClearCacheCancelsInFlightFetchAndIgnoresLateResult()
        {
            using (var configs = Open())
            {
                Assert.AreEqual(FetchStatus.Success, await configs.FetchAsync());
                var pending = new TaskCompletionSource<IReadOnlyDictionary<string, string>>();
                _source.response = pending.Task;
                var fetch = configs.FetchAsync();
                Assert.AreEqual(FetchStatus.Busy, await configs.FetchAsync(force: true));
                Assert.AreEqual(2, _source.calls);
                configs.ClearCache();
                Assert.IsTrue(_source.token.IsCancellationRequested);
                pending.SetResult(_source.values);
                Assert.AreEqual(FetchStatus.Cancelled, await fetch);
                Assert.AreEqual(3L, configs.Get("lives").AsInteger());
            }
            using var restored = Open("second");
            Assert.AreEqual(0, restored.Fetched.Count);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task UncooperativeSourceCannotBlockCancellationOrTimeout(bool cancel)
        {
            using var configs = Open();
            using var cancellation = new CancellationTokenSource();
            var pending = new TaskCompletionSource<IReadOnlyDictionary<string, string>>();
            _source.response = pending.Task;
            var fetch = configs.FetchAsync(cancellationToken: cancellation.Token);
            if (cancel)
                cancellation.Cancel();
            var completed = await Task.WhenAny(fetch, Task.Delay(5000));
            pending.SetResult(_source.values);
            Assert.AreSame(fetch, completed);
            Assert.AreEqual(cancel ? FetchStatus.Cancelled : FetchStatus.TimedOut, await fetch);
            Assert.IsTrue(_source.token.IsCancellationRequested);
            Assert.AreEqual(0, configs.Fetched.Count);
        }
    }
}
