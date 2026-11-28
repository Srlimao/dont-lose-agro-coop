using System.Reflection;
using DLAMultiplayer.Features.Networking;
using HarmonyLib;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.RunLifecycle
{
    [HarmonyPatch]
    internal static class RunLifecyclePatches
    {
        private static readonly MethodInfo PauseResumeMethod = AccessTools.Method(typeof(PauseScreen), "ResumeGame");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ExperienceManager), nameof(ExperienceManager.GainExperience))]
        private static void ExperienceManager_GainExperience_Postfix(ExperienceManager __instance)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                RunLifecycleCoordinator.Instance?.BroadcastHostXpProgress(__instance);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlayerHealthManager), nameof(PlayerHealthManager.Heal))]
        private static bool PlayerHealthManager_Heal_Prefix()
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return true;
            var coord = RunLifecycleCoordinator.Instance;
            return coord == null || !coord.IsLocalTankDowned || RunLifecycleCoordinator.AllowReviveHeal;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PauseScreen), "GiveUp")]
        private static bool PauseScreen_GiveUp_Prefix(PauseScreen __instance)
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return true;
            var coord = RunLifecycleCoordinator.Instance;

            if (NetworkSessionManager.Instance.IsHost)
            {
                if (coord != null) coord.ForceHostGiveUpWipe = true;
                return true;
            }

            PauseResumeMethod?.Invoke(__instance, null);
            NetworkSessionManager.Instance.Disconnect();
            SceneManager.LoadScene((int)SceneIndices.Academy);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameOverManager), "PlayerDied")]
        private static bool GameOverManager_PlayerDied_Prefix()
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return true;
            var coord = RunLifecycleCoordinator.Instance;
            if (coord == null) return true;

            if (NetworkSessionManager.Instance.IsHost)
            {
                if (coord.AllowNativeGameOverPassThrough) return true;
                coord.HandleLocalTankDowned();
                return false;
            }

            if (coord.ApplyingAuthoritativeRunEnd) return true;
            coord.HandleLocalTankDowned();
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameOverManager), "PlayerDied")]
        private static void GameOverManager_PlayerDied_Postfix(GameOverManager __instance, bool ____gameEnded)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost && ____gameEnded)
            {
                RunLifecycleCoordinator.Instance?.BroadcastHostRunEnded(__instance, GameEndedType.PlayerDied);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameOverManager), nameof(GameOverManager.StartEndGameLevelCompleted))]
        private static bool GameOverManager_LevelCompleted_Prefix()
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return true;
            var coord = RunLifecycleCoordinator.Instance;
            return coord != null && coord.ApplyingAuthoritativeRunEnd;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameOverManager), nameof(GameOverManager.StartEndGameLevelCompleted))]
        private static void GameOverManager_LevelCompleted_Postfix(GameOverManager __instance, bool ____gameEnded)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost && ____gameEnded)
            {
                RunLifecycleCoordinator.Instance?.BroadcastHostRunEnded(__instance, GameEndedType.LevelCompleted);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(RankingManager), "CalculatePlayerRanking")]
        private static bool RankingManager_CalculatePlayerRanking_Prefix()
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return true;
            return RunLifecycleCoordinator.Instance == null || !RunLifecycleCoordinator.Instance.ApplyingAuthoritativeRunEnd;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameOverScreen), "EnableContinueButton")]
        private static void GameOverScreen_EnableContinueButton_Postfix(InteractableButton ____retryButton)
        {
            if (NetworkSessionManager.IsMultiplayerActive && !NetworkSessionManager.Instance.IsHost && ____retryButton != null)
            {
                ____retryButton.gameObject.SetActive(false);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameOverScreen), "BackToMenu")]
        private static bool GameOverScreen_BackToMenu_Prefix()
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return true;
            RunLifecycleCoordinator.Instance?.NotifyClientClickedContinue();
            return false;
        }
    }
}
