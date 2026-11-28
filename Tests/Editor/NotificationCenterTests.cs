using Cysharp.Threading.Tasks;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Notifications.Tests
{
    public class TestProfile : NotificationProfile { }
    public class OtherProfile : NotificationProfile { }
    public class DerivedProfile : TestProfile { }

    internal sealed class RecordingSource : INotificationSource
    {
        public readonly List<(string id, HandleResult result)> Completed = new();
        public readonly List<string> Discarded = new();

        public void OnCompleted(Notification notification, HandleResult result) => Completed.Add((notification.Key, result));
        public void OnDiscarded(Notification notification) => Discarded.Add(notification.Key);
    }

    internal sealed class FakeClock : IClock
    {
        public DateTime Now { get; set; } = new DateTime(2026, 1, 1, 12, 0, 0);
    }

    public class NotificationCenterTests
    {
        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var item in _created)
                UnityEngine.Object.DestroyImmediate(item);

            _created.Clear();
        }

        private T Profile<T>(string id, int priority = 0, long cooldownMs = 0, bool single = false, int maxPerSession = 0, bool active = true) where T : NotificationProfile
        {
            var profile = ScriptableObject.CreateInstance<T>();
            profile.name = id;
            profile.Configure(id, active, priority, cooldownMs, single, maxPerSession);
            _created.Add(profile);
            return profile;
        }

        private static void TickAll(NotificationCenter center, int times = 20)
        {
            for (int i = 0; i < times; i++)
                center.Tick();
        }

        [Test]
        public void Runs_HighestPriorityFirst_FifoAmongEquals()
        {
            var center = new NotificationCenter();
            var order = new List<string>();
            center.Register<TestProfile>((p, n) => { order.Add(n.Key); return HandleResult.Done; });

            var low = Profile<TestProfile>("low", 1);
            var high = Profile<TestProfile>("high", 5);

            center.Post(new Notification(low, key: "l1"));
            center.Post(new Notification(high, key: "h1"));
            center.Post(new Notification(low, key: "l2"));
            center.Post(new Notification(high, key: "h2"));
            center.Post(new Notification(low, key: "x", priority: 10));

            TickAll(center);

            CollectionAssert.AreEqual(new[] { "x", "h1", "h2", "l1", "l2" }, order);
        }

        [Test]
        public void Post_IgnoresDuplicateKeyWhilePending_AndInactiveProfiles()
        {
            var center = new NotificationCenter();
            var profile = Profile<TestProfile>("p");
            var inactive = Profile<TestProfile>("off", active: false);

            Assert.IsTrue(center.Post(new Notification(profile, key: "a")));
            Assert.IsFalse(center.Post(new Notification(profile, key: "a")));
            Assert.IsFalse(center.Post(new Notification(inactive, key: "b")));
            Assert.IsTrue(center.Post(new Notification(profile)));
            Assert.IsTrue(center.Post(new Notification(profile)));
            Assert.AreEqual(3, center.PendingCount);
        }

        [Test]
        public void Runs_OneAtATime_UntilHandlerCompletes()
        {
            var center = new NotificationCenter();
            var gate = new UniTaskCompletionSource<HandleResult>();
            var started = new List<string>();
            center.Register(new DelegateHandler<TestProfile>((p, n, c, t) => { started.Add(n.Key); return gate.Task; }));

            var profile = Profile<TestProfile>("p");
            center.Post(new Notification(profile, key: "a"));
            center.Post(new Notification(profile, key: "b"));

            TickAll(center);
            CollectionAssert.AreEqual(new[] { "a" }, started);
            Assert.IsTrue(center.IsBusy);
            Assert.IsTrue(center.IsPending("a"));

            var first = gate;
            gate = new UniTaskCompletionSource<HandleResult>();
            first.TrySetResult(HandleResult.Done);

            TickAll(center);
            CollectionAssert.AreEqual(new[] { "a", "b" }, started);
        }

        [Test]
        public void PauseTokens_AndGates_BlockTheQueue()
        {
            var center = new NotificationCenter();
            var ran = 0;
            center.Register<TestProfile>((p, n) => { ran++; return HandleResult.Done; });
            center.Post(new Notification(Profile<TestProfile>("p")));

            var a = center.Pause("a");
            var b = center.Pause("b");
            TickAll(center);
            a.Dispose();
            a.Dispose();
            TickAll(center);
            Assert.AreEqual(0, ran);

            var open = false;
            var gate = center.AddGate(() => open);
            b.Dispose();
            TickAll(center);
            Assert.AreEqual(0, ran);

            open = true;
            TickAll(center);
            Assert.AreEqual(1, ran);
            gate.Dispose();
        }

        [Test]
        public void Results_AreReportedToSource_RetryRequeuesAtEnd()
        {
            var center = new NotificationCenter();
            var source = new RecordingSource();
            var attempts = new Dictionary<string, int>();
            var order = new List<string>();

            center.Register<TestProfile>((p, n) =>
            {
                order.Add(n.Key);
                attempts.TryGetValue(n.Key, out var count);
                attempts[n.Key] = ++count;

                return n.Key switch
                {
                    "retry" => count == 1 ? HandleResult.Retry : HandleResult.Done,
                    "keep" => HandleResult.Keep,
                    "drop" => HandleResult.Drop,
                    _ => HandleResult.Done,
                };
            });

            var profile = Profile<TestProfile>("p");

            foreach (var key in new[] { "retry", "keep", "drop", "done" })
                center.Post(new Notification(profile, key: key, source: source));

            TickAll(center);

            CollectionAssert.AreEqual(new[] { "retry", "keep", "drop", "done", "retry" }, order);
            CollectionAssert.AreEqual(new[]
            {
                ("keep", HandleResult.Keep), ("drop", HandleResult.Drop), ("done", HandleResult.Done), ("retry", HandleResult.Done),
            }, source.Completed);
        }

        [Test]
        public void HandlerException_IsReportedAsKeep()
        {
            var center = new NotificationCenter();
            var source = new RecordingSource();
            center.Register<TestProfile>((p, n) => throw new InvalidOperationException("boom"));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("boom"));

            center.Post(new Notification(Profile<TestProfile>("p"), key: "a", source: source));
            TickAll(center);

            CollectionAssert.AreEqual(new[] { ("a", HandleResult.Keep) }, source.Completed);
            Assert.IsFalse(center.IsBusy);
        }

        [Test]
        public void HandlerResolution_UsesClosestRegisteredBaseType()
        {
            var center = new NotificationCenter();
            var log = new List<string>();
            center.Register<NotificationProfile>((p, n) => { log.Add("base:" + p.Id); return HandleResult.Done; });
            center.Register<TestProfile>((p, n) => { log.Add("test:" + p.Id); return HandleResult.Done; });

            center.Post(new Notification(Profile<DerivedProfile>("derived")));
            center.Post(new Notification(Profile<OtherProfile>("other")));
            TickAll(center);

            CollectionAssert.AreEqual(new[] { "test:derived", "base:other" }, log);
        }

        [Test]
        public void MissingHandler_DropsWithWarning()
        {
            var center = new NotificationCenter();
            var source = new RecordingSource();
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("No handler"));

            center.Post(new Notification(Profile<OtherProfile>("o"), key: "a", source: source));
            TickAll(center);

            CollectionAssert.AreEqual(new[] { ("a", HandleResult.Drop) }, source.Completed);
        }

        [Test]
        public void Drained_FiresOncePerEmptyTransition_AndSetsHasDrainedOnce()
        {
            var center = new NotificationCenter();
            var drained = 0;
            center.Drained += () => drained++;
            center.Register<TestProfile>((p, n) => HandleResult.Done);

            Assert.IsFalse(center.HasDrainedOnce);
            TickAll(center);
            Assert.AreEqual(1, drained);
            Assert.IsTrue(center.HasDrainedOnce);

            center.Post(new Notification(Profile<TestProfile>("p")));
            TickAll(center);
            Assert.AreEqual(2, drained);
        }

        [Test]
        public void Clear_RemovesMatching_AndNotifiesSource()
        {
            var center = new NotificationCenter();
            var source = new RecordingSource();
            var a = Profile<TestProfile>("a");
            var b = Profile<OtherProfile>("b");

            center.Post(new Notification(a, key: "a1", source: source));
            center.Post(new Notification(b, key: "b1", source: source));
            center.Post(new Notification(a, key: "a2", source: source));

            Assert.AreEqual(2, center.Clear(n => n.Profile is TestProfile));
            CollectionAssert.AreEqual(new[] { "a1", "a2" }, source.Discarded);
            Assert.AreEqual(1, center.PendingCount);
        }

        [Test]
        public void CancelActive_CancelsMatchingHandlerToken()
        {
            var center = new NotificationCenter();
            var source = new RecordingSource();
            center.Register(new DelegateHandler<TestProfile>(async (p, n, c, t) =>
            {
                await UniTask.Never(t);
                return HandleResult.Done;
            }));

            center.Post(new Notification(Profile<TestProfile>("p"), key: "a", source: source));
            center.Tick();

            Assert.IsFalse(center.CancelActive(n => n.Key == "other"));
            Assert.IsTrue(center.IsBusy);
            Assert.IsTrue(center.CancelActive(n => n.Key == "a"));
            Assert.IsFalse(center.IsBusy);
            CollectionAssert.AreEqual(new[] { ("a", HandleResult.Keep) }, source.Completed);
        }

        [Test]
        public void DisplayRules_CooldownSingleDisplayAndSessionCap()
        {
            var clock = new FakeClock();
            var rules = new DisplayRules(new MemoryDisplayHistory(), clock);
            var center = new NotificationCenter(rules);
            var ran = new List<string>();
            center.Register<TestProfile>((p, n) => { ran.Add(p.Id); return HandleResult.Done; });

            var cooldown = Profile<TestProfile>("cooldown", cooldownMs: 60_000);
            var single = Profile<TestProfile>("single", single: true);
            var capped = Profile<TestProfile>("capped", maxPerSession: 1);

            void PostAll()
            {
                center.Post(new Notification(cooldown));
                center.Post(new Notification(single));
                center.Post(new Notification(capped));
                TickAll(center);
            }

            PostAll();
            CollectionAssert.AreEqual(new[] { "cooldown", "single", "capped" }, ran);

            ran.Clear();
            clock.Now = clock.Now.AddSeconds(30);
            PostAll();
            CollectionAssert.IsEmpty(ran);

            clock.Now = clock.Now.AddSeconds(31);
            PostAll();
            CollectionAssert.AreEqual(new[] { "cooldown" }, ran);
        }

        [Test]
        public void DisplayRules_DropAndKeep_DoNotCountAsDisplayed()
        {
            var rules = new DisplayRules(new MemoryDisplayHistory(), new FakeClock());
            var center = new NotificationCenter(rules);
            var result = HandleResult.Drop;
            var ran = 0;
            center.Register<TestProfile>((p, n) => { ran++; return result; });
            var single = Profile<TestProfile>("single", single: true);

            center.Post(new Notification(single));
            TickAll(center);
            result = HandleResult.Done;
            center.Post(new Notification(single));
            TickAll(center);
            center.Post(new Notification(single));
            TickAll(center);

            Assert.AreEqual(2, ran);
        }

        [Test]
        public void Dispose_DiscardsPending_AndIgnoresPosts()
        {
            var center = new NotificationCenter();
            var source = new RecordingSource();
            var profile = Profile<TestProfile>("p");
            center.Post(new Notification(profile, key: "a", source: source));

            center.Dispose();

            CollectionAssert.AreEqual(new[] { "a" }, source.Discarded);
            Assert.IsFalse(center.Post(new Notification(profile, key: "b")));
        }
    }
}
