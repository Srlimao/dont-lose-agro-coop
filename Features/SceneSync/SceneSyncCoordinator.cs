using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.PluginBootstrap;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.SceneSync
{
    public sealed class SceneSyncCoordinator : MonoBehaviour
    {
        public static SceneSyncCoordinator Instance { get; private set; }
        internal bool ApplyingRemoteSceneLoad { get; private set; }

        private void Awake() => Instance = this;

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net != null) net.OnSceneTransitionReceived += HandleRemoteSceneTransition;
        }

        private void OnDestroy()
        {
            if (NetworkSessionManager.Instance != null)
            {
                NetworkSessionManager.Instance.OnSceneTransitionReceived -= HandleRemoteSceneTransition;
            }
            if (Instance == this) Instance = null;
        }

        public void BroadcastHostSceneLoad(int sceneBuildIndex)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession || !net.IsHost || ApplyingRemoteSceneLoad) return;

            var gsp = GameManager.TryGetObject<GameSettingsProvider>();
            var pkt = new SceneTransitionPacket
            {
                SceneBuildIndex = sceneBuildIndex,
                GameMode = gsp?.GameSettings.ChosenGameMode ?? GameMode.DungeonCrawl,
                Difficulty = gsp?.GameSettings.ChosenDifficulty ?? GameDifficulty.DungeonCrawl101,
                PartyCompanions = gsp != null ? new List<CompanionType>(gsp.GameSettings.ChosenParty) : new List<CompanionType>(),
                RandomSeed = UnityEngine.Random.Range(1, int.MaxValue)
            };

            UnityEngine.Random.InitState(pkt.RandomSeed);
            DLAMultiplayerPlugin.Log?.LogInfo($"Host broadcasting scene transition -> {sceneBuildIndex} ({pkt.GameMode}/{pkt.Difficulty})");
            net.Broadcast(PacketBinarySerializer.WriteSceneTransition(pkt), reliable: true);
        }

        private void HandleRemoteSceneTransition(SceneTransitionPacket pkt)
        {
            if (NetworkSessionManager.Instance.IsHost) return;

            var gsp = GameManager.TryGetObject<GameSettingsProvider>();
            if (gsp != null)
            {
                gsp.UnlockDifficulty(pkt.Difficulty);
                gsp.ChangeGameMode(pkt.GameMode);
                gsp.ChangeChosenDifficulty(pkt.Difficulty);

                if (pkt.PartyCompanions != null && pkt.PartyCompanions.Count > 0)
                {
                    foreach (var comp in pkt.PartyCompanions) gsp.UnlockCompanion(comp);
                    gsp.SetParty(pkt.PartyCompanions.ToArray());
                }
            }

            UnityEngine.Random.InitState(pkt.RandomSeed);
            DLAMultiplayerPlugin.Log?.LogInfo($"Client syncing scene transition -> {pkt.SceneBuildIndex} ({pkt.GameMode}/{pkt.Difficulty})");

            ApplyingRemoteSceneLoad = true;
            try
            {
                SceneManager.LoadScene(pkt.SceneBuildIndex);
            }
            finally
            {
                ApplyingRemoteSceneLoad = false;
            }
        }
    }
}
