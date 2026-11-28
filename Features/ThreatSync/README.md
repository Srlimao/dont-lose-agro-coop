# ThreatSync Feature Slice

Maintains Host-authoritative sliding-window threat queues per Tank (`0..3`) alongside the native `Party` `Companion` threat in `ThreatTable`.

- Evaluates all living Tanks (`0..3`) and all living `Companion`s during `ThreatManager.SelectVictim` using native `MeleeThreatFactor` / `RangedThreatFactor` hysteresis.
- Routes `FollowTarget` and `FollowTargetNavMesh` `_currentTargetTransform` to the active Tank (`ActiveTankPlayerId`), lets any Tank body-pull `EnemyPack`s, and delegates Client combat action & incoming Tank hit handling to `MultiTankCombatActionHandler`.
- Reassigns enemies off a downed Tank (`ReassignEnemiesFromDownedTank`) onto another living Tank or surviving Companion.
