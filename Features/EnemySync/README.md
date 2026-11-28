# EnemySync Feature Slice

Assigns deterministic network IDs to pre-placed scene enemies and dynamic spawns (`EnemyNetworkCoordinator.cs`), replicates Host enemy transforms/HP/targets at 20Hz and AI `Party` Companions at 10Hz (`EnemyClientReplicator.cs`), suppresses Client-side wave/drop/AI simulation (`EnemySyncPatches.cs`), and forwards Client Tank Damage, Taunt, Pull, Knockdown, and Interrupt actions to the Host.
