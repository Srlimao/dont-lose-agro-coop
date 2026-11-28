using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using DLAMultiplayer.Features.CompanionSync;
using DLAMultiplayer.Features.EnemySync;
using DLAMultiplayer.Features.GroupUpgrades;
using DLAMultiplayer.Features.Lobby;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RemoteTanks;
using DLAMultiplayer.Features.RunLifecycle;
using DLAMultiplayer.Features.SceneSync;
using DLAMultiplayer.Features.ThreatSync;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.PluginBootstrap
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class DLAMultiplayerPlugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.dla.multiplayer";
        public const string PluginName = "Don't Lose Aggro Multiplayer";
        public const string PluginVersion = "0.2.0";

        public static DLAMultiplayerPlugin Instance { get; private set; }
        internal static ManualLogSource Log { get; private set; }
        internal static ConfigEntry<string> PlayerNameConfig { get; private set; }

        private static bool s_bootstrapped;
        private static Harmony s_harmony;
        private static GameObject s_rootObject;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Application.runInBackground = true;

            if (!s_bootstrapped)
            {
                s_bootstrapped = true;
                PlayerNameConfig = Config.Bind("Player", "DisplayName", "", "Custom player name displayed in lobby and overhead nameplate.");
                SceneManager.sceneLoaded += OnSceneLoadedStatic;
                s_harmony = new Harmony(PluginGuid);
                s_harmony.PatchAll(typeof(DLAMultiplayerPlugin).Assembly);
                Logger.LogInfo($"{PluginName} v{PluginVersion} bootstrapped.");
            }

            if (SceneManager.GetActiveScene().isLoaded)
            {
                EnsureRootSpawned("Awake");
            }
        }

        private static void OnSceneLoadedStatic(Scene scene, LoadSceneMode mode)
        {
            Application.runInBackground = true;
            EnsureRootSpawned($"sceneLoaded:{scene.name}");
        }

        internal static void EnsureRootSpawned(string trigger)
        {
            if (s_rootObject != null) return;

            s_rootObject = new GameObject("DLAMultiplayerRoot");
            s_rootObject.hideFlags = HideFlags.DontUnloadUnusedAsset;
            DontDestroyOnLoad(s_rootObject);

            s_rootObject.AddComponent<NetworkSessionManager>();
            s_rootObject.AddComponent<LobbyOverlayHud>();
            s_rootObject.AddComponent<SceneSyncCoordinator>();
            s_rootObject.AddComponent<RemoteTankManager>();
            s_rootObject.AddComponent<LocalTankStateBroadcaster>();
            s_rootObject.AddComponent<EnemyNetworkCoordinator>();
            s_rootObject.AddComponent<CompanionSyncCoordinator>();
            s_rootObject.AddComponent<MultiTankThreatCoordinator>();
            s_rootObject.AddComponent<GroupUpgradeBarrierCoordinator>();
            s_rootObject.AddComponent<RunLifecycleCoordinator>();

            Log?.LogInfo($"DLAMultiplayerRoot spawned via {trigger} in scene '{SceneManager.GetActiveScene().name}'.");
        }
    }

    [HarmonyPatch]
    internal static class RootBootstrapPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(GameManager), "Awake")]
        private static void GameManager_Awake_Postfix() => DLAMultiplayerPlugin.EnsureRootSpawned("GameManager.Awake");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MainMenu), "Start")]
        private static void MainMenu_Start_Postfix() => DLAMultiplayerPlugin.EnsureRootSpawned("MainMenu.Start");
    }
}
