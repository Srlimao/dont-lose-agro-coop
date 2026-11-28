using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.PluginBootstrap;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.GroupUpgrades
{
    public sealed class GroupUpgradeBarrierCoordinator : MonoBehaviour
    {
        public static GroupUpgradeBarrierCoordinator Instance { get; private set; }

        private uint _currentSequenceId;
        private int _requiredMask;
        private int _readyMask;
        private bool _waitingForOthers;
        private UIScreenHandle _barrierHandle;

        internal bool ApplyingNetworkLevelUp { get; private set; }

        private Texture2D _bannerBgTex;
        private GUIStyle _bannerStyle;

        private void Awake()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            net.OnGroupLevelUpStartReceived += HandleGroupLevelUpStart;
            net.OnPlayerUpgradeReadyReceived += HandlePlayerUpgradeReady;
            net.OnGroupLevelUpReleaseReceived += HandleGroupRelease;
            net.OnPeerDisconnected += HandlePeerDisconnected;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                net.OnGroupLevelUpStartReceived -= HandleGroupLevelUpStart;
                net.OnPlayerUpgradeReadyReceived -= HandlePlayerUpgradeReady;
                net.OnGroupLevelUpReleaseReceived -= HandleGroupRelease;
                net.OnPeerDisconnected -= HandlePeerDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ReleaseBarrierLocal();
            _currentSequenceId = 0;
            _requiredMask = 0;
            _readyMask = 0;
        }

        public void HostNotifyLevelUp(int newLevel)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession || !net.IsHost) return;

            if (_barrierHandle == null)
            {
                _currentSequenceId++;
                _readyMask = 0;
                _requiredMask = BuildRosterMask(net.Roster);
            }

            byte[] pkt = PacketBinarySerializer.Build(PacketType.GroupLevelUpStart, bw =>
            {
                bw.Write(_currentSequenceId);
                bw.Write(newLevel);
            });
            net.Broadcast(pkt, reliable: true);
        }

        public void EnsureBarrierPushed()
        {
            if (_barrierHandle != null || !NetworkSessionManager.IsMultiplayerActive) return;
            var screens = GameManager.TryGetObject<UIScreenStack>();
            if (screens == null) return;

            _barrierHandle = screens.Push(new UIScreenRequest
            {
                Name = "GroupUpgradeBarrier",
                PauseTime = true,
                TimeScale = 0f,
                DisablePlayerInputs = true
            });
        }

        public void NotifyLocalUpgradesFinished(string lastUpgradeName)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession) return;

            _waitingForOthers = true;
            if (net.IsHost)
            {
                MarkPlayerReady(_currentSequenceId, net.LocalPlayerId);
            }
            else
            {
                byte[] pkt = PacketBinarySerializer.Build(PacketType.PlayerUpgradeReady, bw =>
                {
                    bw.Write(_currentSequenceId);
                    bw.Write(net.LocalPlayerId);
                    bw.Write(lastUpgradeName ?? string.Empty);
                });
                net.SendToHost(pkt, reliable: true);
            }
        }

        private void HandleGroupLevelUpStart(uint seqId, int newLevel)
        {
            if (NetworkSessionManager.Instance.IsHost) return;
            _currentSequenceId = seqId;
            _waitingForOthers = false;

            var lvlMgr = GameManager.TryGetObject<PlayerLevelManager>();
            if (lvlMgr == null) return;

            ApplyingNetworkLevelUp = true;
            try
            {
                lvlMgr.LevelUp();
            }
            finally
            {
                ApplyingNetworkLevelUp = false;
            }
        }

        private void HandlePlayerUpgradeReady(uint seqId, byte playerId, string upgradeName)
        {
            if (!NetworkSessionManager.Instance.IsHost) return;
            DLAMultiplayerPlugin.Log?.LogInfo($"P{playerId + 1} finished upgrade pick ({upgradeName}) for seq {seqId}");
            MarkPlayerReady(seqId, playerId);
        }

        private void MarkPlayerReady(uint seqId, byte playerId)
        {
            if (seqId != _currentSequenceId) return;
            _readyMask |= (1 << playerId);
            CheckReleaseCondition();
        }

        private void HandlePeerDisconnected(byte playerId)
        {
            if (!NetworkSessionManager.Instance.IsHost || _currentSequenceId == 0) return;
            _requiredMask &= ~(1 << playerId);
            CheckReleaseCondition();
        }

        private void CheckReleaseCondition()
        {
            if (_requiredMask == 0 || (_readyMask & _requiredMask) != _requiredMask) return;
            uint seq = _currentSequenceId;
            byte[] pkt = PacketBinarySerializer.Build(PacketType.GroupLevelUpRelease, bw => bw.Write(seq));
            NetworkSessionManager.Instance.Broadcast(pkt, reliable: true);
            HandleGroupRelease(seq);
        }

        private void HandleGroupRelease(uint seqId)
        {
            if (seqId != _currentSequenceId) return;
            ReleaseBarrierLocal();
        }

        public void ForceReleaseBarrier() => ReleaseBarrierLocal();

        private void ReleaseBarrierLocal()
        {
            _waitingForOthers = false;
            if (_barrierHandle == null) return;
            GameManager.TryGetObject<UIScreenStack>()?.Pop(_barrierHandle);
            _barrierHandle = null;
        }

        private void OnGUI()
        {
            if (!_waitingForOthers || _barrierHandle == null) return;
            if (_bannerStyle == null || _bannerBgTex == null)
            {
                _bannerBgTex = new Texture2D(1, 1);
                _bannerBgTex.hideFlags = HideFlags.HideAndDontSave;
                _bannerBgTex.SetPixel(0, 0, new Color(0.06f, 0.08f, 0.12f, 0.92f));
                _bannerBgTex.Apply();
                _bannerStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 18,
                    fontStyle = FontStyle.Bold
                };
                _bannerStyle.normal.background = _bannerBgTex;
                _bannerStyle.normal.textColor = new Color(0.96f, 0.80f, 0.30f);
            }

            int total = NetworkSessionManager.Instance?.Roster.Count ?? 1;
            int ready = CountBits(_readyMask & _requiredMask);
            string msg = NetworkSessionManager.Instance != null && NetworkSessionManager.Instance.IsHost
                ? $"GROUP UPGRADE PAUSE — Waiting for party ({ready}/{total} ready)..."
                : "GROUP UPGRADE PAUSE — Waiting for party teammates...";
            GUI.Box(new Rect((Screen.width - 520f) * 0.5f, 52f, 520f, 44f), msg, _bannerStyle);
        }

        private static int BuildRosterMask(IReadOnlyList<RosterPeerInfo> roster)
        {
            int mask = 0;
            foreach (var p in roster) mask |= (1 << p.PlayerId);
            return mask;
        }

        private static int CountBits(int v)
        {
            int c = 0;
            while (v != 0) { c += v & 1; v >>= 1; }
            return c;
        }
    }
}
