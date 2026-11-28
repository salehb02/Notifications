using NUnit.Framework;
using System.Collections.Generic;
using UnityEngine;

namespace Notifications.Tests
{
    public class ChannelTests
    {
        private sealed class RecordingPresenter : IToastPresenter
        {
            public readonly List<string> Shown = new();
            public void Present(string text, ToastProfile profile) => Shown.Add(text);
        }

        private sealed class RecordingBackend : IScheduledBackend
        {
            public readonly List<string> Calls = new();
            public void Schedule(ScheduledNotification n) => Calls.Add($"schedule:{n.Id}:{n.Body}");
            public void Cancel(int id) => Calls.Add($"cancel:{id}");
            public void CancelAll() => Calls.Add("cancelAll");
        }

        private sealed class Flag : INotificationCondition
        {
            public bool Value;
            public bool IsMet() => Value;
        }

        [Test]
        public void Toast_MergesIdenticalTextWithinWindow()
        {
            var clock = new FakeClock();
            var channel = new ToastChannel(clock);
            var presenter = new RecordingPresenter();
            channel.SetPresenter(presenter);

            var profile = ScriptableObject.CreateInstance<ToastProfile>();
            profile.ConfigureToast(1000);
            channel.DefaultProfile = profile;

            Assert.IsTrue(channel.Show("a"));
            Assert.IsFalse(channel.Show("a"));
            Assert.IsTrue(channel.Show("b"));
            clock.Now = clock.Now.AddSeconds(2);
            Assert.IsTrue(channel.Show("b"));
            Assert.IsFalse(channel.Show(""));

            CollectionAssert.AreEqual(new[] { "a", "b", "b" }, presenter.Shown);
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void Toast_RespectsConditions_AndWorksWithoutProfile()
        {
            var channel = new ToastChannel(new FakeClock());
            var presenter = new RecordingPresenter();
            channel.SetPresenter(presenter);

            Assert.IsTrue(channel.Show("x"));
            Assert.IsTrue(channel.Show("x"));

            var flag = new Flag();
            var profile = ScriptableObject.CreateInstance<ToastProfile>();
            profile.AddCondition(flag);

            Assert.IsFalse(channel.Show("y", profile));
            flag.Value = true;
            Assert.IsTrue(channel.Show("y", profile));

            CollectionAssert.AreEqual(new[] { "x", "x", "y" }, presenter.Shown);
            Object.DestroyImmediate(profile);
        }

        [Test]
        public void Scheduled_ReplacesSameId_AndTracksPending()
        {
            var clock = new FakeClock();
            var backend = new RecordingBackend();
            var channel = new ScheduledChannel(backend, clock);

            channel.Schedule(new ScheduledNotification(1, "t", "a", clock.Now.AddHours(1)));
            channel.Schedule(new ScheduledNotification(1, "t", "b", clock.Now.AddHours(2)));
            channel.Schedule(new ScheduledNotification(2, "t", "c", clock.Now.AddMinutes(1)));

            CollectionAssert.AreEqual(new[] { "cancel:1", "schedule:1:a", "cancel:1", "schedule:1:b", "cancel:2", "schedule:2:c" }, backend.Calls);
            Assert.AreEqual(2, channel.GetPending().Count);

            clock.Now = clock.Now.AddMinutes(5);
            var pending = channel.GetPending();
            Assert.AreEqual(1, pending.Count);
            Assert.AreEqual("b", pending[0].Body);

            channel.CancelAll();
            Assert.AreEqual(0, channel.GetPending().Count);
        }

        [Test]
        public void Signals_DeliverByName_AndIsolateFailures()
        {
            var got = new List<string>();
            void Throwing(NotificationSignal s) => throw new System.Exception("listener boom");
            void Recording(NotificationSignal s) => got.Add(s.SenderId);

            NotificationSignals.Subscribe("test.signal", Throwing);
            NotificationSignals.Subscribe("test.signal", Recording);
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("listener boom"));

            Assert.AreEqual(2, NotificationSignals.Publish(new NotificationSignal("test.signal", "u1")));
            Assert.AreEqual(0, NotificationSignals.Publish(new NotificationSignal("other", "u2")));

            NotificationSignals.Unsubscribe("test.signal", Throwing);
            NotificationSignals.Unsubscribe("test.signal", Recording);
            Assert.AreEqual(0, NotificationSignals.Publish(new NotificationSignal("test.signal", "u3")));

            CollectionAssert.AreEqual(new[] { "u1" }, got);
        }
    }
}
