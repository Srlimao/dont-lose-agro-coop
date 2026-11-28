# RunLifecycle Feature Slice

Synchronizes **end-of-run Account XP (`OverallLevelManager`) / progression** and **multi-tank downed, revive, and party wipe handling**.

## Progression Model (Per-Player Local Save + Synced Run Rewards)

- Each player keeps **their own local save data** (`OverallLevelSettings`, Talent Points, Unlockables, Shields, `PortalBestTimes`, and `EndlessRecords`).
- During a run, Host broadcasts live `ExperienceManager` progress (`RunXpProgressSync`) so Clients see their run XP bar and accumulate total run XP accurately.
- When Host completes or wipes a run, Host broadcasts `RunEndedSummary` (`GameEndedType`, `PlayerRanking` medal multiplier, `TotalRunExpGained`, `TimeElapsed`, `CompanionDamageTaken`, and `EndlessCyclesCleared`).
- Every connected Tank runs native `GameOverManager.EndGame(...)` using the authoritative run summary and awards Account XP, Talent Points, unlocks, and records to **their own account**.

## Downed State, Proximity Revive & Party Wipe

- Individual Tank death (`0` HP) in co-op puts that Tank into a **Downed** state instead of immediately ending the run, and Host reassigns enemies targeting that downed Tank (`MultiTankThreatCoordinator.ReassignEnemiesFromDownedTank`).
- Any living teammate standing within **`3.2m` for `3.0s`** revives the downed Tank back to **`50%` HP** (`LocalTankReviveRestorer`), restoring movement, attacks, Death animator bool, HUD health text, and `RequiresPlayerAlive` ability conditions.
- If **all** connected Tanks are simultaneously downed (or Host uses **Give Up**), Host triggers an authoritative `PlayerDied` party wipe and opens `GameOverScreen` for all players.
- On `GameOverScreen`, `Host #1` Continue/Retry transitions all connected players together via `SceneSyncCoordinator`; disconnected Clients return to the Academy normally.
