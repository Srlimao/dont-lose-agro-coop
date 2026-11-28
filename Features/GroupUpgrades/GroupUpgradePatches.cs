using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RunLifecycle;
using HarmonyLib;

namespace DLAMultiplayer.Features.GroupUpgrades
{
    [HarmonyPatch]
    internal static class GroupUpgradePatches
    {
        [HarmonyPrefix]
        [HarmonyPatch(typeof(ExperienceManager), "OnEnemyDied")]
        private static bool ExperienceManager_OnEnemyDied_Prefix() =>
            !NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlayerLevelManager), nameof(PlayerLevelManager.LevelUp))]
        private static bool PlayerLevelManager_LevelUp_Prefix()
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return true;
            if (RunLifecycleCoordinator.IsRunEndedOrEnding) return false;
            if (NetworkSessionManager.Instance.IsHost) return true;
            return GroupUpgradeBarrierCoordinator.Instance != null && GroupUpgradeBarrierCoordinator.Instance.ApplyingNetworkLevelUp;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerLevelManager), nameof(PlayerLevelManager.LevelUp))]
        private static void PlayerLevelManager_LevelUp_Postfix(int ____currentLevel)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                GroupUpgradeBarrierCoordinator.Instance?.HostNotifyLevelUp(____currentLevel);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UpgradeScreenView), "StartShowingScreen")]
        private static void UpgradeScreenView_StartShowingScreen_Postfix()
        {
            if (NetworkSessionManager.IsMultiplayerActive)
            {
                GroupUpgradeBarrierCoordinator.Instance?.EnsureBarrierPushed();
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(UpgradesManager), nameof(UpgradesManager.UpgradeChosen))]
        private static void UpgradesManager_UpgradeChosen_Postfix(UpgradesManager __instance, UpgradeSO upgrade)
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return;
            if (__instance.RemainingLevelups == 0)
            {
                GroupUpgradeBarrierCoordinator.Instance?.NotifyLocalUpgradesFinished(upgrade != null ? upgrade.Name : string.Empty);
            }
        }
    }
}
