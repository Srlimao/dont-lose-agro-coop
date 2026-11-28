using System.Reflection;
using DLAMultiplayer.Features.Networking;
using HarmonyLib;

namespace DLAMultiplayer.Features.SceneSync
{
    [HarmonyPatch]
    internal static class SceneAndTimePatches
    {
        private static readonly FieldInfo HandleRequestField = AccessTools.Field(typeof(UIScreenHandle), "Request");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(LoadingScreen), nameof(LoadingScreen.LoadScene))]
        private static void LoadingScreen_LoadScene_Prefix(int sceneId)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                SceneSyncCoordinator.Instance?.BroadcastHostSceneLoad(sceneId);
            }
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
