# CompanionSync Feature Slice

Allows each tank to bring their own chosen `Party` companions (`SceneSyncCoordinator` no longer overrides Client party selection), broadcasts each tank's active companions with `OwnerPlayerId` and movement speed at 10Hz (`CompanionSyncCoordinator.cs`), relays companion batches through the Host for 3-4 player sessions, and renders remote tanks' followers on all peers using stripped `RemoteCompanionAvatar` clones (`RemoteCompanionAvatarFactory.cs`, `RemoteCompanionAvatar.cs`).
