# Notifications (`com.termentica.notifications`)

A profile-driven notification system for Unity, with no game-specific code.

- **Profiles** (ScriptableObjects) hold everything a notification needs to run.
- **Handlers** run one profile type each.
- A **queue** shows one notification at a time, by priority, with cooldowns, show-once, per-session caps and conditions.
- Also: **toasts**, **scheduled OS notifications** and a **signal bus**.

📖 **Full guide:** [`Documentation~/Notifications.md`](Documentation~/Notifications.md)

## Install

Requires Unity 6 and [UniTask](https://github.com/Cysharp/UniTask) (2.5.10+). Then add the package by one of:

- **Git URL:** `https://github.com/<org>/<repo>.git?path=<path to this folder>#<tag>`
- **Embedded:** copy this folder to `Packages/com.termentica.notifications/`
- **Local folder:** Package Manager > *Add package from disk* > this `package.json`

## Quick start

```csharp
// 1. Profile: data (own file, same name as the class)
[CreateAssetMenu(menuName = "Notifications/Welcome")]
public class WelcomeProfile : NotificationProfile
{
    public WelcomePopup popupPrefab;
}

// 2. Handler: behaviour
public class WelcomeHandler : NotificationHandler<WelcomeProfile>
{
    protected override async UniTask<HandleResult> Handle(WelcomeProfile profile, Notification n,
        NotificationContext context, CancellationToken token)
    {
        var popup = Object.Instantiate(profile.popupPrefab);
        await popup.WaitUntilClosed(token);
        return HandleResult.Done;
    }
}

// 3. Runner: owns and ticks the queue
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

Create the asset and set its cooldown, single display or conditions in the Inspector. Toasts work anywhere: `Toast.Show("Copied!")`.

## Layout

| Folder | Content |
|---|---|
| `Runtime/` | Assembly `Notifications`: profiles, queue, toasts, scheduled channel, signals |
| `Editor/` | Assembly `Notifications.Editor`: `[TypePicker]` drawer |
| `Tests/Editor/` | Assembly `Notifications.Tests`: EditMode tests. To run them from another project, add the package to `testables` |
| `Documentation~/` | User guide (not imported by Unity) |
