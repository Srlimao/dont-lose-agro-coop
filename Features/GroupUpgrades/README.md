# GroupUpgrades Feature Slice

Suppresses independent Client kill XP so the Host's `ExperienceManager` and `PlayerLevelManager` drive shared level-ups (`GroupUpgradePatches.cs`), then holds `Time.timeScale = 0f` via a `"GroupUpgradeBarrier"` `UIScreenHandle` (`GroupUpgradeBarrierCoordinator.cs`) while displaying a waiting banner until every connected Tank finishes choosing their upgrade cards (or disconnects).
