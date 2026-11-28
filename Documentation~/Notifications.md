# Notifications: user guide

A small, game-agnostic notification system for Unity:

- **Profiles** (ScriptableObjects) describe *what* a notification is and hold every value needed to run it.
- **Handlers** (plain C# classes) describe *how* to run one kind of profile.
- A **queue** (`NotificationCenter`) runs notifications one at a time, highest priority first. It applies display rules: cooldowns, show-once, per-session caps and conditions.
- Extras: **toasts**, **scheduled OS notifications** and a **signal bus**.

The package has no game code and depends only on UniTask.

---

## Contents

1. [Installation](#1-installation)
2. [Five-minute quick start](#2-five-minute-quick-start)
3. [Concepts](#3-concepts)
4. [Profiles](#4-profiles)
5. [Handlers and results](#5-handlers-and-results)
6. [Posting notifications and sources](#6-posting-notifications-and-sources)
7. [Controlling the queue](#7-controlling-the-queue)
8. [Display rules and history](#8-display-rules-and-history)
9. [Conditions](#9-conditions)
10. [Toasts](#10-toasts)
11. [Scheduled (OS) notifications](#11-scheduled-os-notifications)
12. [Signals](#12-signals)
13. [Logging](#13-logging)
14. [Recipes](#14-recipes)
15. [Gotchas](#15-gotchas)
16. [API cheat sheet](#16-api-cheat-sheet)

---

## 1. Installation

**Requirements:** Unity 6 (6000.0+) and [UniTask](https://github.com/Cysharp/UniTask) 2.5.10 or newer.

Install UniTask first if the project doesn't have it yet. Add it to `Packages/manifest.json`, either by git URL or from OpenUPM:

```json
"com.cysharp.unitask": "https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask"
```

Then add this package in one of these ways:

| Way | How |
|---|---|
| **Git URL** | Package Manager > *+* > *Add package from git URL*: `https://github.com/<org>/<repo>.git?path=<path to this folder>#<tag>`. |
| **Embedded copy** | Copy this folder to `<project>/Packages/com.termentica.notifications/`. |
| **Local folder** | Package Manager > *+* > *Add package from disk* and pick this folder's `package.json`. |

To run the package tests in a project, add the package to `testables` in `Packages/manifest.json`:

```json
"testables": [ "com.termentica.notifications" ]
```

Everything is in the `Notifications` namespace and the `Notifications` assembly.

---

## 2. Five-minute quick start

Goal: show a "Welcome back" popup once per day.

**Step 1: profile.** It holds the data the popup needs. Put it in its own file, named after the class.

```csharp
// WelcomeProfile.cs
using Notifications;
using UnityEngine;

[CreateAssetMenu(menuName = "Notifications/Welcome")]
public class WelcomeProfile : NotificationProfile
{
    public WelcomePopup popupPrefab;
    public string message = "Welcome back!";
}
```

**Step 2: handler.** It knows how to run that profile.

```csharp
// WelcomeHandler.cs
using System.Threading;
using Cysharp.Threading.Tasks;
using Notifications;
using UnityEngine;

public class WelcomeHandler : NotificationHandler<WelcomeProfile>
{
    protected override async UniTask<HandleResult> Handle(WelcomeProfile profile, Notification notification,
        NotificationContext context, CancellationToken token)
    {
        var popup = Object.Instantiate(profile.popupPrefab);
        popup.Show(profile.message);

        await popup.WaitUntilClosed(token);   // the queue waits here: nothing else shows meanwhile
        return HandleResult.Done;             // counts as displayed
    }
}
```

**Step 3: runner.** A `NotificationRunner` owns a queue and ticks it every frame. Register handlers and post notifications.

```csharp
// MenuNotifications.cs
using Notifications;
using UnityEngine;

public class MenuNotifications : NotificationRunner
{
    [SerializeField] private WelcomeProfile welcome;

    private void Start()
    {
        Center.Register(new WelcomeHandler());
        Center.Post(new Notification(welcome));
    }
}
```

**Step 4: asset.** *Create > Notifications > Welcome*. Set the prefab, then set **Cooldown Ms** to `86400000` (24 h). Drag the asset onto `MenuNotifications`.

Done. The popup shows at most once a day, and it waits for any higher-priority notification to finish first.

---

## 3. Concepts

```
  Sources ──Post(Notification)──▶ NotificationCenter ──Tick()──▶ Handler for the profile's type
 (server,                         · priority queue               │
  timers,                         · pause tokens / gates         ▼
  game events)                    · display rules        HandleResult (Done/Drop/Retry/Keep)
       ▲                                                         │
       └──────────── OnCompleted / OnDiscarded ◀─────────────────┘
```

| Term | What it is |
|---|---|
| `NotificationProfile` | ScriptableObject describing one *kind* of notification, with its fields and display rules. |
| `Notification` | One queued instance: profile + optional payload + optional key/source/priority. |
| `NotificationHandler<TProfile>` | Runs notifications of one profile type. Async, so it can wait for a popup to close. |
| `NotificationCenter` | The queue. Runs one notification at a time. |
| `NotificationRunner` | MonoBehaviour that creates a center in `Awake`, ticks it in `Update` and disposes it in `OnDestroy`. |
| `INotificationSource` | Optional. Whoever posted a notification can learn how it ended, e.g. to delete it on a server. |

---

## 4. Profiles

Derive from `NotificationProfile` and add the fields your handler needs:

```csharp
[CreateAssetMenu(menuName = "Notifications/Reward Popup")]
public class RewardPopupProfile : NotificationProfile
{
    public RewardPopup prefab;
    public AudioClip sound;
}
```

Built-in fields, all editable in the Inspector:

| Field | Meaning |
|---|---|
| **Id** | Stable identifier. Falls back to the asset name when empty. Used for session counts and the default history key. |
| **Is Active** | Off: posts are ignored. |
| **Priority** | Higher runs first. Equal priorities run in posting order. |
| **Cooldown Ms** | Minimum time between two displays. `0` = no cooldown. |
| **Single Display** | Display at most once, ever. |
| **Max Per Session** | Display at most N times per app session. `0` = unlimited. |
| **Conditions** | All must be true for the notification to run (see [Conditions](#9-conditions)). |

> A profile's class must be in a file with the same name (`RewardPopupProfile.cs`). Otherwise Unity can't create assets of it.

**Profile inheritance and handler lookup.** A handler registered for a base type also runs derived profiles that have no handler of their own. The closest registered type wins:

```csharp
Center.Register(new GenericPopupHandler());   // NotificationHandler<PopupProfile>
Center.Register(new RewardPopupHandler());    // NotificationHandler<RewardPopupProfile> (derives from PopupProfile)
// RewardPopupProfile → RewardPopupHandler, any other PopupProfile → GenericPopupHandler
```

If no handler matches, the notification is dropped with a warning.

---

## 5. Handlers and results

```csharp
public class MyHandler : NotificationHandler<MyProfile>
{
    protected override async UniTask<HandleResult> Handle(MyProfile profile, Notification notification,
        NotificationContext context, CancellationToken token)
    {
        var data = notification.GetPayload<MyData>();   // null/default if the payload is another type
        ...
        return HandleResult.Done;
    }
}
```

- The queue **waits for the returned task**. Await a popup's close to block the queue; return immediately for fire-and-forget work.
- `context.Center` gives access to the queue, for example to post a follow-up.
- `context.HasDrainedOnce` is true once the queue has been empty at least once. Use it to tell the startup backlog apart from live notifications.
- `token` is cancelled by `Center.CancelActive(...)` or when the center is disposed. Close your UI when it fires.

Return one of these results:

| Result | Use it when | Effect |
|---|---|---|
| `Done` | It was shown/handled. | Recorded as displayed (cooldowns, single display); source told `Done`. |
| `Drop` | Not relevant any more (expired, invalid). | Not recorded as displayed; source told `Drop`. |
| `Retry` | Can't run *now* (UI busy). | Put back at the end of its priority. Source not told yet. |
| `Keep` | Not handled; the source should keep it (e.g. on the server). | Source told `Keep`. Also used automatically when the handler throws or is cancelled. |

Small cases don't need a class:

```csharp
Center.Register<LogProfile>((profile, n) => { Debug.Log(n.Payload); return HandleResult.Done; });
```

---

## 6. Posting notifications and sources

```csharp
Center.Post(new Notification(profile));                               // simplest
Center.Post(new Notification(profile, payload: reward));              // with data for the handler
Center.Post(new Notification(profile, reward, key: "reward." + id));   // ignored while the same key is pending/running
Center.Post(new Notification(profile, reward, priority: 500));        // overrides profile.Priority
Center.Post(new Notification(profile, reward, id, source: this));     // report the outcome to a source
```

`Post` returns `false` when the profile is inactive or the key is already pending.

**Sources** learn how their notifications ended. That's the place to acknowledge server messages:

```csharp
public class ServerInboxSource : INotificationSource
{
    public void OnCompleted(Notification n, HandleResult result)
    {
        if (result == HandleResult.Done || result == HandleResult.Drop)
            api.DeleteMessage(n.Key);               // handled → delete on the server
    }

    public void OnDiscarded(Notification n) { }     // removed by Clear() without running: keep it on the server
}
```

**Priority bands.** When several sources share a queue, give each one a band and add the profile priority on top:

```csharp
const int INBOX = 30000, BANNERS = 20000, OFFERS = 10000;
Center.Post(new Notification(profile, msg, msg.Id, this, INBOX + profile.Priority));
```

---

## 7. Controlling the queue

```csharp
// Pause: several owners can pause at once; the queue runs again when all tokens are disposed.
IDisposable pause = Center.Pause("shop open");
pause.Dispose();

// Gate: a condition that must be true for anything to run (checked every tick).
IDisposable gate = Center.AddGate(() => !Matchmaking.IsOpen);

// Remove pending notifications (all, or matching). Their sources get OnDiscarded.
Center.Clear(n => n.Source == inbox);

// Cancel the running handler if it matches (its CancellationToken fires).
Center.CancelActive(n => n.Profile is FriendRequestProfile);

// React when the queue becomes empty (once per transition, and once at startup).
Center.Drained += () => inbox.FlushAcknowledgements();
Center.Completed += (n, result) => Debug.Log($"{n} → {result}");
```

Useful state: `Center.Active`, `IsBusy`, `IsPaused`, `PendingCount`, `Pending`, `HasDrainedOnce`, `IsPending(key)`.

**Without the runner** (custom lifetime or tests):

```csharp
var center = new NotificationCenter(new DisplayRules(new PlayerPrefsDisplayHistory(), SystemClock.Instance));
// call center.Tick() every frame, center.Dispose() when done
```

---

## 8. Display rules and history

`DisplayRules` decides whether a profile may run: active, session cap, cooldown, single display, conditions. Cooldowns and single display need to remember the last display time. That's `IDisplayHistory`:

| Implementation | Storage |
|---|---|
| `PlayerPrefsDisplayHistory` | PlayerPrefs (default for `NotificationRunner`). |
| `MemoryDisplayHistory` | In memory only (tests, per-session rules). |
| Your own | Your save system, cloud saves... |

```csharp
public class MySaveHistory : IDisplayHistory
{
    public bool TryGetLastDisplay(string key, out DateTime time) => SaveSystem.TryGet(key, out time);
    public void SetDisplayed(string key, DateTime time) => SaveSystem.Set(key, time);
}

public class MenuNotifications : NotificationRunner
{
    protected override DisplayRules CreateRules() => new(new MySaveHistory(), new ServerClock());
}
```

Plug in a custom `IClock` (e.g. server time) so players can't skip cooldowns by changing the device clock.

To keep history keys from an older system, override `HistoryKey` in the profile:

```csharp
public override string HistoryKey => "old_offer_key_" + productId;
```

---

## 9. Conditions

Conditions are small serializable classes that a profile requires to be true:

```csharp
[Serializable]
public class MinLevelCondition : INotificationCondition
{
    public int level = 5;
    public bool IsMet() => Player.Level >= level;
}
```

In the profile's Inspector, add an element to **Conditions** and pick the type from the dropdown. Any non-abstract class implementing `INotificationCondition` with a parameterless constructor appears there.

Use the same dropdown on your own `[SerializeReference]` fields:

```csharp
[SerializeReference, TypePicker] private IMyStrategy strategy;
```

---

## 10. Toasts

Short, non-blocking messages. They don't go through the queue.

```csharp
Toast.Show("Copied!");                 // uses the default profile
Toast.Show("Not enough coins", errorToastProfile);
```

Implement a presenter once (usually a persistent UI object) and register it:

```csharp
public class ToastView : MonoBehaviour, IToastPresenter
{
    [SerializeField] private ToastProfile defaultProfile;
    [SerializeField] private TMP_Text text;
    [SerializeField] private Animator animator;

    private void Awake()
    {
        Toast.Channel.DefaultProfile = defaultProfile;
        Toast.Channel.SetPresenter(this);
    }

    private void OnDestroy() => Toast.Channel.ClearPresenter(this);

    public void Present(string message, ToastProfile profile)
    {
        text.text = message;
        animator.Play("Show", 0, 0f);   // profile.Style can select a variant
    }
}
```

`ToastProfile` (*Create > Project > Notifications > Toast Profile*):

| Field | Meaning |
|---|---|
| **Merge Window Ms** | The same text shown again within this window is ignored. `0` = always show. |
| **Style** | Free-form string for your presenter (e.g. `info`, `error`). |
| Is Active / Conditions | As for any profile. Cooldowns and session caps don't apply to toasts. |

---

## 11. Scheduled (OS) notifications

`ScheduledChannel` schedules already-localized OS notifications through a platform backend and remembers which ones are pending.

```csharp
var channel = new ScheduledChannel(new AndroidBackend(), SystemClock.Instance);

channel.Schedule(new ScheduledNotification(id: 100, title: "Free coins!", body: "Come and collect them",
    fireTime: DateTime.Now.AddHours(8), channelId: "default", largeIcon: "large_icon"));

channel.Cancel(100);
channel.CancelAll();
List<ScheduledNotification> pending = channel.GetPending();   // e.g. to reschedule on language change
```

Scheduling an id that is already pending replaces it.

The backend is a few lines over the platform API. Android example, using `com.unity.mobile.notifications`:

```csharp
public class AndroidBackend : IScheduledBackend
{
    public void Schedule(ScheduledNotification n) =>
        AndroidNotificationCenter.SendNotificationWithExplicitID(
            new AndroidNotification { Title = n.Title, Text = n.Body, FireTime = n.FireTime, LargeIcon = n.LargeIcon },
            n.ChannelId, n.Id);

    public void Cancel(int id) => AndroidNotificationCenter.CancelNotification(id);
    public void CancelAll() => AndroidNotificationCenter.CancelAllScheduledNotifications();
}
```

**Localized pushes.** Keep the texts in a profile as `LocalizedString`s and resolve them right before scheduling. Then reschedule the pending ones when `LocalizationSettings.SelectedLocaleChanged` fires; the OS keeps the text it was given.

```csharp
public class LocalPushProfile : NotificationProfile
{
    public int androidId;
    public LocalizedString title;
    public LocalizedString message;
}

async UniTaskVoid ScheduleAsync(LocalPushProfile p, DateTime at)
{
    var title = await p.title.GetLocalizedStringAsync().Task;
    var body = await p.message.GetLocalizedStringAsync().Task;
    channel.Schedule(new ScheduledNotification(p.androidId, title, body, at));
}
```

---

## 12. Signals

A name-keyed event bus. A notification announces that something happened, and the features that care subscribe, so the notification code never calls into them.

```csharp
// Publisher (e.g. a handler)
NotificationSignals.Publish(new NotificationSignal("friends.removed", senderId: userId, content: json));

// Subscriber
void OnEnable()  => NotificationSignals.Subscribe("friends.removed", OnFriendRemoved);
void OnDisable() => NotificationSignals.Unsubscribe("friends.removed", OnFriendRemoved);
void OnFriendRemoved(NotificationSignal s) => RefreshFriendList();
```

- Keep signal names as constants in one class (`public const string FRIEND_REMOVED = "friends.removed";`).
- Publish on the main thread. Each listener is isolated, so one throwing doesn't stop the others.
- Pattern: a generic "signal profile" (`signal` string field) plus one handler that publishes it. Adding a new server event then needs no code: create an asset and subscribe where needed.

---

## 13. Logging

Warnings and errors go to `Debug.Log*` by default. Route them to your logger:

```csharp
NotificationLog.Warning = msg => MyLogger.Warn(msg);
NotificationLog.Error = msg => MyLogger.Error(msg);
```

---

## 14. Recipes

**Wait for a popup to close**

```csharp
var closed = new UniTaskCompletionSource();
popup.OnClosed += () => closed.TrySetResult();
using (token.Register(() => { popup.Close(); closed.TrySetResult(); }))
    await closed.Task;
return HandleResult.Done;
```

**Retry when a shared UI is busy**

```csharp
if (banner.IsOpen) return HandleResult.Retry;
```

**Batch several notifications into one popup.** Collect them and post one batch item at a lower priority. It shows after the rest:

```csharp
if (n.Payload is RewardBatch) return await ShowAll();
pending.Add(n.GetPayload<Reward>());
if (!context.Center.IsPending("reward.batch"))
    context.Center.Post(new Notification(profile, new RewardBatch(), "reward.batch", priority: 15000));
return HandleResult.Keep;   // acknowledge them yourself after the batch popup closes
```

**Hold everything while another screen is open**

```csharp
private IDisposable _pause;
void OnInboxOpened() { _pause = Center.Pause("inbox"); Center.Clear(n => n.Source == inbox); }
void OnInboxClosed() { _pause?.Dispose(); _pause = null; }
```

**Start something after the startup backlog**

```csharp
Center.Drained += () => { if (!offersStarted) { offersStarted = true; PostEligibleOffers(); } };
```

**Unit-test a handler or rules**

```csharp
var center = new NotificationCenter(new DisplayRules(new MemoryDisplayHistory(), fakeClock));
center.Register(new MyHandler());
center.Post(new Notification(ScriptableObject.CreateInstance<MyProfile>()));
center.Tick();
```

---

## 15. Gotchas

- **One class per file for profiles.** ScriptableObject types need a file with the same name, or assets can't be created.
- **`Notifications` vs `Unity.Notifications`.** Inside a namespace that starts with `Unity.`, `Notifications` resolves to Unity's mobile notifications package. Use `global::Notifications` there.
- **Main thread only.** `Post`, `Tick` and `Publish` aren't thread-safe. Dispatch socket or network callbacks to the main thread first.
- **Handlers that never complete block the queue.** Always complete on close *and* on cancellation (see the recipe above).
- **Enter Play Mode without domain reload is supported.** `Toast`, `NotificationSignals` and `NotificationLog` reset their statics at `SubsystemRegistration`. Subscribe to signals after that, e.g. in `Awake`/`Start` or `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`.
- **`PlayerPrefsDisplayHistory` doesn't call `PlayerPrefs.Save()`.** Unity saves on quit. Call `Save()` yourself if you need it written sooner.
- **Dedup is "while pending or running".** Once a notification finishes, the same key can be posted again. Sources that need per-session dedup (e.g. a server inbox re-listed after reconnect) keep their own set of seen ids.

---

## 16. API cheat sheet

| Type | Members |
|---|---|
| `NotificationProfile` | `Id`, `IsActive`, `Priority`, `CooldownMs`, `SingleDisplay`, `MaxPerSession`, `Conditions`, `virtual HistoryKey` |
| `Notification` | `new Notification(profile, payload, key, source, priority)`, `Profile`, `Payload`, `Key`, `Source`, `Priority`, `GetPayload<T>()` |
| `NotificationHandler<TProfile>` | `protected abstract UniTask<HandleResult> Handle(profile, notification, context, token)` |
| `DelegateHandler<TProfile>` | Handler from a lambda (sync or async). |
| `HandleResult` | `Done`, `Drop`, `Retry`, `Keep` |
| `NotificationContext` | `Center`, `HasDrainedOnce` |
| `NotificationCenter` | `Register(handler)`, `Register<T>(func)`, `Post`, `IsPending`, `Pause`, `AddGate`, `Clear`, `CancelActive`, `Tick`, `Dispose`; events `Drained`, `Completed`; `Active`, `IsBusy`, `IsPaused`, `PendingCount`, `Pending`, `HasDrainedOnce`, `Rules` |
| `NotificationRunner` | `Center`; override `CreateRules()`; `Awake`/`Update`/`OnDestroy` are virtual |
| `INotificationSource` | `OnCompleted(notification, result)`, `OnDiscarded(notification)` |
| `DisplayRules` | `new DisplayRules(history, clock)`, `CanDisplay(profile)`, `MarkDisplayed(profile)` |
| `IDisplayHistory` | `TryGetLastDisplay(key, out time)`, `SetDisplayed(key, time)`; `PlayerPrefsDisplayHistory`, `MemoryDisplayHistory` |
| `IClock` | `Now`; `SystemClock.Instance` |
| `INotificationCondition` | `IsMet()` |
| `TypePickerAttribute` | `[SerializeReference, TypePicker]` dropdown in the Inspector |
| `Toast` | `Show(text, profile = null)`, `Channel` |
| `ToastChannel` | `DefaultProfile`, `SetPresenter`, `ClearPresenter`, `Presenter`, `Show` |
| `ToastProfile` | `MergeWindowMs`, `Style` |
| `IToastPresenter` | `Present(text, profile)` |
| `ScheduledChannel` | `new ScheduledChannel(backend, clock)`, `Schedule`, `Cancel`, `CancelAll`, `GetPending` |
| `ScheduledNotification` | `Id`, `Title`, `Body`, `FireTime`, `ChannelId`, `LargeIcon` |
| `IScheduledBackend` | `Schedule`, `Cancel`, `CancelAll`; `NullScheduledBackend.Instance` |
| `NotificationSignals` | `Subscribe(name, listener)`, `Unsubscribe(name, listener)`, `Publish(signal)` |
| `NotificationSignal` | `Name`, `SenderId`, `Content` |
| `NotificationLog` | `Warning`, `Error` (assignable `Action<string>`) |
