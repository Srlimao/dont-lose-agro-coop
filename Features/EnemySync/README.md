# EnemySync Feature Slice

Assigns unique network IDs to all Host enemy spawns (`EnemyNetworkCoordinator.cs`), replays active enemy snapshots when Clients finish loading a scene (`SceneLoadedAck`), replicates Host enemy transforms/HP/targets at 20Hz (`EnemyClientReplicator.cs`), suppresses all Client-side wave/pack/spawner/enemy-ability simulation (`EnemySyncPatches.cs`, `EnemyAbilityClientSuppressionPatches.cs`), and forwards Client Tank & Companion damage and CC actions to the Host.
