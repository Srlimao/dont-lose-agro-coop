using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.CompanionSync
{
    public sealed class CompanionSyncCoordinator : MonoBehaviour
    {
        public static CompanionSyncCoordinator Instance { get; private set; }

        private const float SyncInterval = 0.10f;

        private readonly Dictionary<(byte OwnerId, CompanionType Type), RemoteCompanionAvatar> _avatars =
            new Dictionary<(byte, CompanionType), RemoteCompanionAvatar>();
        private readonly Dictionary<int, Vector3> _lastLocalPos = new Dictionary<int, Vector3>();
        private float _accum;

        private void Awake()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            net.OnCompanionBatchReceived += HandleRemoteCompanionBatch;
            net.OnPeerDisconnected += HandlePeerDisconnected;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                net.OnCompanionBatchReceived -= HandleRemoteCompanionBatch;
                net.OnPeerDisconnected -= HandlePeerDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ClearAllAvatars();
            _lastLocalPos.Clear();
        }

        private void Update()
        {
            var net = NetworkSessionManager.Instance;
            if (!NetworkSessionManager.IsMultiplayerActive || net == null)
            {
                if (_avatars.Count > 0) ClearAllAvatars();
                return;
            }
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;

            _accum += Time.unscaledDeltaTime;
            if (_accum < SyncInterval) return;
            float dt = _accum;
            _accum = 0f;

            BroadcastLocalCompanions(net, dt);
        }

        private void BroadcastLocalCompanions(NetworkSessionManager net, float dt)
        {
            var party = GameManager.TryGetObject<Party>();
            if (party == null || party.Companions.Count == 0) return;

            var list = new List<CompanionStateItem>(party.Companions.Count);
            foreach (var c in party.Companions)
            {
                if (c == null) continue;
                int id = c.gameObject.GetInstanceID();
                Vector3 pos = c.transform.position;
                float speed = ResolveMoveSpeed(c, id, pos, dt);
                _lastLocalPos[id] = pos;

                list.Add(new CompanionStateItem
                {
                    OwnerPlayerId = net.LocalPlayerId,
                    Type = c.Type,
                    Position = pos,
                    Yaw = c.transform.eulerAngles.y,
                    MoveSpeed = speed,
                    CurrentHp = c.Health != null ? c.Health.CurrentHealth : 0,
                    MaxHp = c.Health != null ? c.Health.MaxHealth : 1,
                    HasDied = c.HasDied
                });
            }

            if (list.Count > 0)
            {
                net.Broadcast(PacketBinarySerializerExtra.WriteCompanionBatch(list), reliable: false);
            }
        }

        private float ResolveMoveSpeed(Companion c, int id, Vector3 pos, float dt)
        {
            var agent = c.GetComponent<NavMeshAgent>() ?? c.GetComponentInChildren<NavMeshAgent>();
            if (agent != null && agent.enabled) return agent.velocity.magnitude;
            if (_lastLocalPos.TryGetValue(id, out var prev) && dt > 0.001f)
            {
                return Vector3.Distance(prev, pos) / dt;
            }
            return 0f;
        }

        private void HandleRemoteCompanionBatch(List<CompanionStateItem> items)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession) return;
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;
            if (GameManager.TryGetObject<CompanionManager>() == null) return;

            foreach (var item in items)
            {
                if (item.OwnerPlayerId == net.LocalPlayerId) continue;

                string ownerName = ResolveOwnerName(net, item.OwnerPlayerId);
                var key = (item.OwnerPlayerId, item.Type);
                if (!_avatars.TryGetValue(key, out var avatar) || avatar == null)
                {
                    avatar = RemoteCompanionAvatarFactory.Create(
                        item.OwnerPlayerId, ownerName, item.Type, item.Position, Quaternion.Euler(0f, item.Yaw, 0f));
                    if (avatar == null) continue;
                    _avatars[key] = avatar;
                }
                avatar.ApplyState(item, ownerName);
            }
        }

        private static string ResolveOwnerName(NetworkSessionManager net, byte playerId)
        {
            foreach (var p in net.Roster)
            {
                if (p.PlayerId == playerId) return p.DisplayName;
            }
            return $"Tank {playerId + 1}";
        }

        private void HandlePeerDisconnected(byte playerId)
        {
            var toRemove = new List<(byte, CompanionType)>();
            foreach (var kv in _avatars)
            {
                if (kv.Key.OwnerId == playerId) toRemove.Add(kv.Key);
            }
            foreach (var key in toRemove)
            {
                if (_avatars.TryGetValue(key, out var av) && av != null) Destroy(av.gameObject);
                _avatars.Remove(key);
            }
        }

        private void ClearAllAvatars()
        {
            foreach (var kv in _avatars)
            {
                if (kv.Value != null) Destroy(kv.Value.gameObject);
            }
            _avatars.Clear();
        }
    }
}
