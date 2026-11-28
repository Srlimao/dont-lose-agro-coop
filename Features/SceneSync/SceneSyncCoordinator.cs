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

        private string _blockNoticeText;
        private float _blockNoticeUntil;
        private GUIStyle _noticeBoxStyle;
        private Texture2D _noticeBgTex;

        private void Awake() => Instance = this;

        public void ShowClientBlockNotice(string message)
        {
            _blockNoticeText = message;
            _blockNoticeUntil = Time.unscaledTime + 3f;
        }

        private void OnGUI()
        {
            if (string.IsNullOrEmpty(_blockNoticeText) || Time.unscaledTime > _blockNoticeUntil) return;
            if (_noticeBoxStyle == null || _noticeBgTex == null)
            {
                _noticeBgTex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                _noticeBgTex.SetPixel(0, 0, new Color(0.10f, 0.08f, 0.08f, 0.92f));
                _noticeBgTex.Apply();
                _noticeBoxStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 14,
                    fontStyle = FontStyle.Bold
                };
                _noticeBoxStyle.normal.background = _noticeBgTex;
                _noticeBoxStyle.normal.textColor = new Color(1.0f, 0.80f, 0.35f);
            }
            float w = 360f;
            float h = 34f;
            GUI.Box(new Rect((Screen.width - w) * 0.5f, 20f, w, h), _blockNoticeText, _noticeBoxStyle);
        }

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
