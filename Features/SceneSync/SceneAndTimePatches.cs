using System.Reflection;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;

namespace DLAMultiplayer.Features.SceneSync
{
    [HarmonyPatch]
    internal static class SceneAndTimePatches
    {
        private static readonly FieldInfo HandleRequestField = AccessTools.Field(typeof(UIScreenHandle), "Request");
        private const string ClientStartBlockedMsg = "Only the Host can start a map/dungeon.";

        private static bool BlockIfClient(string context)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return true;
            SceneSyncCoordinator.Instance?.ShowClientBlockNotice(ClientStartBlockedMsg);
            DLAMultiplayerPlugin.Log?.LogInfo($"Blocked client map/dungeon start at {context}.");
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameStarter), nameof(GameStarter.StartGame))]
        private static bool GameStarter_StartGame_Prefix() => BlockIfClient("GameStarter.StartGame");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(MainMenu), "PlayButton_OnClick")]
        private static bool MainMenu_PlayButton_OnClick_Prefix() => BlockIfClient("MainMenu.PlayButton_OnClick");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameOverScreen), "RetryRun")]
        private static bool GameOverScreen_RetryRun_Prefix() => BlockIfClient("GameOverScreen.RetryRun");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LoadingScreen), nameof(LoadingScreen.LoadScene))]
        private static bool LoadingScreen_LoadScene_Prefix(int sceneId)
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return true;
            if (NetworkSessionManager.Instance.IsHost)
            {
                SceneSyncCoordinator.Instance?.BroadcastHostSceneLoad(sceneId);
                return true;
            }
            if ((SceneSyncCoordinator.Instance?.ApplyingRemoteSceneLoad ?? false) || sceneId == (int)SceneIndices.MainMenu)
            {
                return true;
            }
            SceneSyncCoordinator.Instance?.ShowClientBlockNotice(ClientStartBlockedMsg);
            DLAMultiplayerPlugin.Log?.LogInfo($"Blocked client LoadingScreen.LoadScene({sceneId}).");
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TimeManager), "ToggleSlowMotion")]
        private static bool TimeManager_ToggleSlowMotion_Prefix()
        {
            return !NetworkSessionManager.IsMultiplayerActive;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UIScreenStack), nameof(UIScreenStack.Push))]
        private static void UIScreenStack_Push_Prefix(ref UIScreenRequest request)
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return;

            if (request.Name != "GroupUpgradeBarrier" && request.Name != "GameOver")
            {
                request.PauseTime = false;
                request.TimeScale = 1f;
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UIScreenStack), nameof(UIScreenStack.SetTimeScale))]
        private static bool UIScreenStack_SetTimeScale_Prefix(UIScreenHandle handle)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || handle == null || HandleRequestField == null) return true;
            if (HandleRequestField.GetValue(handle) is UIScreenRequest req)
            {
                return req.Name == "GroupUpgradeBarrier" || req.Name == "GameOver";
            }
            return true;
        }
    }
}
