# Changelog

## [1.0.0] - 2026-11-28

### Added
- `NotificationProfile` ScriptableObject base with activity, priority, cooldown, single-display, per-session cap and conditions.
- `NotificationCenter` priority queue with handlers per profile type, pause tokens, gates, dedup keys, cancellation and `Drained` event; `NotificationRunner` MonoBehaviour.
- `DisplayRules` with pluggable `IDisplayHistory` and `IClock`.
- Toasts (`Toast`, `ToastChannel`, `ToastProfile`, `IToastPresenter`).
- Scheduled OS notifications (`ScheduledChannel`, `IScheduledBackend`).
- `NotificationSignals` name-keyed signal bus.
- `[TypePicker]` Inspector dropdown for `[SerializeReference]` fields (profile conditions).
