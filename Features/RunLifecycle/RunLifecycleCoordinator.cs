using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DLAMultiplayer.Features.GroupUpgrades;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RemoteTanks;
using DLAMultiplayer.Features.ThreatSync;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.RunLifecycle
{
    public sealed class RunLifecycleCoordinator : MonoBehaviour
    {
        public const float ReviveRadius = 3.2f;
        public const float ReviveDuration = 3.0f;
        private const float ReviveDecayPerSec = 0.5f;
        private const float ReviveBroadcastInterval = 0.1f;

        public static RunLifecycleCoordinator Instance { get; private set; }
        public static bool IsRunEndedOrEnding => Instance != null && Instance._runEnded;
        internal static bool AllowReviveHeal { get; set; }

        internal bool AllowNativeGameOverPassThrough { get; private set; }
        internal bool ApplyingAuthoritativeRunEnd { get; set; }
        internal bool SuppressLocalDownedNotice { get; set; }
        internal bool ForceHostGiveUpWipe { get; set; }
        public bool IsLocalTankDowned => NetworkSessionManager.Instance != null && _downedPlayers.Contains(NetworkSessionManager.Instance.LocalPlayerId);

        private readonly HashSet<byte> _downedPlayers = new HashSet<byte>();
        private readonly Dictionary<byte, float> _reviveProgress = new Dictionary<byte, float>();
        private readonly RunLifecycleHudOverlay _hudOverlay = new RunLifecycleHudOverlay();

        private bool _runEnded;
        private float _reviveSyncAccum;
        private float _continueWaitTimer;

        private static readonly MethodInfo GameOverPlayerDiedMethod = AccessTools.Method(typeof(GameOverManager), "PlayerDied");

        private void Awake() { Instance = this; SceneManager.sceneLoaded += OnSceneLoaded; }

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            net.OnCustomPacketReceived += HandleCustomPacket;
            net.OnPeerDisconnected += HandlePeerDisconnected;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                net.OnCustomPacketReceived -= HandleCustomPacket;
                net.OnPeerDisconnected -= HandlePeerDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _downedPlayers.Clear();
            _reviveProgress.Clear();
            _runEnded = false;
            ForceHostGiveUpWipe = false;
            AllowNativeGameOverPassThrough = false;
            ApplyingAuthoritativeRunEnd = false;
            SuppressLocalDownedNotice = false;
            _continueWaitTimer = 0f;
            _reviveSyncAccum = 0f;
        }

        public void BroadcastHostXpProgress(ExperienceManager expMgr) =>
            RunProgressionSyncHelper.BroadcastHostXpProgress(expMgr, _runEnded);

        public void HandleLocalTankDowned()
        {
            if (_runEnded || SuppressLocalDownedNotice) return;
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession) return;

            byte localId = net.LocalPlayerId;
            _downedPlayers.Add(localId);

            if (net.IsHost)
            {
                net.Broadcast(RunLifecyclePackets.WriteTankDowned(0), reliable: true);
                MultiTankThreatCoordinator.Instance?.ReassignEnemiesFromDownedTank(0);
                EvaluateHostPartyWipe(ForceHostGiveUpWipe);
            }
            else
            {
                net.SendToHost(RunLifecyclePackets.WriteTankDowned(localId), reliable: true);
            }
        }

        public void BroadcastHostRunEnded(GameOverManager gameOver, GameEndedType endType)
        {
            if (_runEnded) return;
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession || !net.IsHost) return;

            _runEnded = true;
            GroupUpgradeBarrierCoordinator.Instance?.ForceReleaseBarrier();
            RunProgressionSyncHelper.BuildAndBroadcastHostRunEnded(endType);
        }

        public void NotifyClientClickedContinue() => _continueWaitTimer = 4f;

        private void Update()
        {
            if (_continueWaitTimer > 0f) _continueWaitTimer -= Time.unscaledDeltaTime;
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession || !net.IsHost || _runEnded || _downedPlayers.Count == 0) return;

            HostTickRevives(net);
        }

        private void HostTickRevives(NetworkSessionManager net)
        {
            var rt = RemoteTankManager.Instance;
            if (rt == null) return;

            _reviveSyncAccum += Time.unscaledDeltaTime;
            bool shouldBroadcast = _reviveSyncAccum >= ReviveBroadcastInterval;
            if (shouldBroadcast) _reviveSyncAccum = 0f;

            var downedSnapshot = new List<byte>(_downedPlayers);
            foreach (byte downedId in downedSnapshot)
            {
                Transform downedTransform = rt.GetTankTransform(downedId);
                byte reviverId = FindClosestLivingTankInRange(net, rt, downedId, downedTransform);

                _reviveProgress.TryGetValue(downedId, out float prog);
                prog = reviverId != 255
                    ? Mathf.Clamp01(prog + Time.deltaTime / ReviveDuration)
                    : Mathf.Clamp01(prog - Time.deltaTime * ReviveDecayPerSec);
                _reviveProgress[downedId] = prog;

                if (prog >= 1f)
                {
                    _downedPlayers.Remove(downedId);
                    _reviveProgress.Remove(downedId);
                    net.Broadcast(RunLifecyclePackets.WriteReviveComplete(downedId, reviverId), reliable: true);
                    if (downedId == 0) LocalTankReviveRestorer.ReviveLocalTank(0.5f);
                }
                else if (shouldBroadcast)
                {
                    net.Broadcast(RunLifecyclePackets.WriteReviveProgress(downedId, reviverId, prog), reliable: false);
                }
            }
        }

        private static byte FindClosestLivingTankInRange(NetworkSessionManager net, RemoteTankManager rt, byte downedId, Transform downedTransform)
        {
            if (downedTransform == null) return 255;
            float bestDistSq = ReviveRadius * ReviveRadius;
            byte bestId = 255;
            foreach (var p in net.Roster)
            {
                if (p.PlayerId == downedId || !rt.IsTankAlive(p.PlayerId)) continue;
                Transform t = rt.GetTankTransform(p.PlayerId);
                if (t == null) continue;
                float distSq = (t.position - downedTransform.position).sqrMagnitude;
                if (distSq <= bestDistSq) { bestDistSq = distSq; bestId = p.PlayerId; }
            }
            return bestId;
        }

        private void EvaluateHostPartyWipe(bool forceWipe)
        {
            var net = NetworkSessionManager.Instance;
            if (_runEnded || net == null || !net.IsHost) return;
            var rt = RemoteTankManager.Instance;

            bool allDown = forceWipe || net.Roster.Count == 0;
            if (!allDown)
            {
                allDown = true;
                foreach (var p in net.Roster)
                {
                    if (!_downedPlayers.Contains(p.PlayerId) && (rt == null || rt.IsTankAlive(p.PlayerId)))
                    {
                        allDown = false;
                        break;
                    }
                }
            }

            if (!allDown) return;
            var gameOver = GameManager.TryGetObject<GameOverManager>();
            if (gameOver == null) return;

            DLAMultiplayerPlugin.Log?.LogInfo("All party Tanks are downed — triggering Host party wipe.");
            AllowNativeGameOverPassThrough = true;
            try { GameOverPlayerDiedMethod?.Invoke(gameOver, null); }
            finally { AllowNativeGameOverPassThrough = false; }
        }

        private void HandlePeerDisconnected(byte playerId)
        {
            _downedPlayers.Remove(playerId);
            _reviveProgress.Remove(playerId);
            var net = NetworkSessionManager.Instance;
            int idx = SceneManager.GetActiveScene().buildIndex;
            if (net != null && net.IsHost && !_runEnded && idx != (int)SceneIndices.MainMenu && idx != (int)SceneIndices.Academy)
            {
                EvaluateHostPartyWipe(false);
            }
        }

        private void HandleCustomPacket(PacketType type, string peerKey, BinaryReader br)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            switch (type)
            {
                case PacketType.RunXpProgressSync: RunProgressionSyncHelper.ApplyClientXpProgress(br); break;
                case PacketType.TankDownedNotice: HandleTankDownedPacket(net, RunLifecyclePackets.ReadTankDowned(br)); break;
                case PacketType.TankReviveProgress:
                    RunLifecyclePackets.ReadReviveProgress(br, out byte pid, out _, out float prog);
                    if (!net.IsHost) _reviveProgress[pid] = prog;
                    break;
                case PacketType.TankReviveComplete:
                    RunLifecyclePackets.ReadReviveComplete(br, out byte revivedId, out _);
                    _downedPlayers.Remove(revivedId);
                    _reviveProgress.Remove(revivedId);
                    if (revivedId == net.LocalPlayerId && !_runEnded) LocalTankReviveRestorer.ReviveLocalTank(0.5f);
                    break;
                case PacketType.RunEndedSummary:
                    if (!_runEnded && !net.IsHost)
                    {
                        _runEnded = true;
                        RunProgressionSyncHelper.ApplyClientRunEnded(this, RunLifecyclePackets.ReadRunEndedSummary(br));
                    }
                    break;
            }
        }

        private void HandleTankDownedPacket(NetworkSessionManager net, byte playerId)
        {
            _downedPlayers.Add(playerId);
            if (!net.IsHost) return;
            net.Broadcast(RunLifecyclePackets.WriteTankDowned(playerId), reliable: true);
            MultiTankThreatCoordinator.Instance?.ReassignEnemiesFromDownedTank(playerId);
            EvaluateHostPartyWipe(false);
        }

        private void OnGUI()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession) return;
            int idx = SceneManager.GetActiveScene().buildIndex;
            if (idx == (int)SceneIndices.MainMenu || idx == (int)SceneIndices.Academy) return;

            _reviveProgress.TryGetValue(net.LocalPlayerId, out float localProg);
            _hudOverlay.Draw(IsLocalTankDowned, localProg, _runEnded, _continueWaitTimer > 0f, id => _reviveProgress.TryGetValue(id, out float p) ? p : 0f);
        }
    }
}
