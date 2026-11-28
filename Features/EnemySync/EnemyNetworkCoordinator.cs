using System.Collections.Generic;
using System.Reflection;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.ThreatSync;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.EnemySync
{
    public sealed class EnemyNetworkCoordinator : MonoBehaviour
    {
        public static EnemyNetworkCoordinator Instance { get; private set; }

        private const float SyncInterval = 0.05f;
        private const int MaxBatchItems = 24;

        private readonly Dictionary<uint, Enemy> _byNetId = new Dictionary<uint, Enemy>();
        private readonly Dictionary<int, uint> _instanceToNetId = new Dictionary<int, uint>();
        private readonly Queue<EnemySpawnPacket> _pendingSpawns = new Queue<EnemySpawnPacket>();
        private readonly EnemyClientReplicator _clientReplicator = new EnemyClientReplicator();

        private uint _nextDynamicId;
        private bool _sceneScanned;
        private bool _sentSceneLoadedAck;
        private float _syncAccum;

        private static readonly FieldInfo NavAgentField = AccessTools.Field(typeof(FollowTargetNavMesh), "_navMeshAgent");

        public bool ClientReplicatingSpawn => _clientReplicator.ReplicatingSpawn;

        private void Awake()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            net.OnEnemySpawnReceived += HandleRemoteSpawn;
            net.OnEnemyBatchReceived += HandleRemoteBatch;
            net.OnEnemyDeathReceived += HandleRemoteDeath;
            net.OnSceneLoadedAckReceived += HandleSceneLoadedAck;
            net.OnSceneTransitionReceived += HandleSceneTransitionStarted;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                net.OnEnemySpawnReceived -= HandleRemoteSpawn;
                net.OnEnemyBatchReceived -= HandleRemoteBatch;
                net.OnEnemyDeathReceived -= HandleRemoteDeath;
                net.OnSceneLoadedAckReceived -= HandleSceneLoadedAck;
                net.OnSceneTransitionReceived -= HandleSceneTransitionStarted;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _byNetId.Clear();
            _instanceToNetId.Clear();
            _clientReplicator.ClearCache();
            _nextDynamicId = 0;
            _sceneScanned = false;
            _sentSceneLoadedAck = false;
            if (scene.buildIndex == (int)SceneIndices.MainMenu) _pendingSpawns.Clear();
        }

        private void HandleSceneTransitionStarted(SceneTransitionPacket pkt) => _pendingSpawns.Clear();

        public bool TryGetEnemy(uint netId, out Enemy enemy) => _byNetId.TryGetValue(netId, out enemy);

        public bool TryGetNetId(Enemy enemy, out uint netId)
        {
            if (enemy != null && _instanceToNetId.TryGetValue(enemy.gameObject.GetInstanceID(), out netId)) return true;
            netId = 0;
            return false;
        }

        public void RegisterHostSpawn(Enemy enemy, string prefabName)
        {
            if (enemy == null || _instanceToNetId.ContainsKey(enemy.gameObject.GetInstanceID())) return;
            uint id = ++_nextDynamicId;
            BindEnemy(enemy, id, prefabName);

            var net = NetworkSessionManager.Instance;
            if (net != null && net.IsConnectedSession && net.IsHost)
            {
                var pkt = BuildSpawnPacket(id, enemy, prefabName);
                net.Broadcast(PacketBinarySerializer.WriteEnemySpawn(pkt), reliable: true);
            }
        }

        public void NotifyHostEnemyDied(Enemy enemy)
        {
            if (enemy == null || !NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return;
            if (_instanceToNetId.TryGetValue(enemy.gameObject.GetInstanceID(), out uint netId))
            {
                byte[] pkt = PacketBinarySerializer.Build(PacketType.EnemyDeathNotice, bw => bw.Write(netId));
                NetworkSessionManager.Instance.Broadcast(pkt, reliable: true);
            }
        }

        private void Update()
        {
            if (!NetworkSessionManager.IsMultiplayerActive) return;
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;

            var enemyMgr = GameManager.TryGetObject<EnemyManager>();
            if (enemyMgr == null) return;

            if (NetworkSessionManager.Instance.IsHost)
            {
                if (!_sceneScanned)
                {
                    foreach (var e in enemyMgr.GetAllSpawnedEnemies())
                    {
                        if (e != null && !_instanceToNetId.ContainsKey(e.gameObject.GetInstanceID()))
                        {
                            RegisterHostSpawn(e, e.name);
                        }
                    }
                    _sceneScanned = true;
                }
                HostTick(enemyMgr);
            }
            else
            {
                ClientTick();
            }
        }

        private void ClientTick()
        {
            var net = NetworkSessionManager.Instance;
            if (!_sentSceneLoadedAck && net != null)
            {
                _sentSceneLoadedAck = true;
                int buildIndex = SceneManager.GetActiveScene().buildIndex;
                byte[] ack = PacketBinarySerializer.Build(PacketType.SceneLoadedAck, bw =>
                {
                    bw.Write(net.LocalPlayerId);
                    bw.Write(buildIndex);
                });
                net.SendToHost(ack, reliable: true);
            }

            while (_pendingSpawns.Count > 0)
            {
                _clientReplicator.ApplyRemoteSpawn(_pendingSpawns.Dequeue(), _byNetId, BindEnemy);
            }

            _clientReplicator.InterpolateEnemies(_byNetId.Values);
        }

        private void HostTick(EnemyManager enemyMgr)
        {
            _syncAccum += Time.unscaledDeltaTime;
            if (_syncAccum >= SyncInterval)
            {
                _syncAccum = 0f;
                BroadcastEnemyBatch(enemyMgr);
            }
        }

        private void BroadcastEnemyBatch(EnemyManager enemyMgr)
        {
            var items = new List<EnemyStateItem>();
            var threat = MultiTankThreatCoordinator.Instance;

            foreach (var enemy in enemyMgr.GetAllSpawnedEnemies())
            {
                if (enemy == null || !_instanceToNetId.TryGetValue(enemy.gameObject.GetInstanceID(), out uint netId)) continue;
                byte targetMode = enemy.EnemyTargetSwitcher.CurrentTarget == EnemyTargets.Player ? (byte)0 : (byte)1;
                byte targetTankId = threat != null ? threat.GetActiveTankId(enemy) : (byte)0;

                items.Add(new EnemyStateItem
                {
                    NetEnemyId = netId,
                    Position = enemy.transform.position,
                    Yaw = enemy.transform.eulerAngles.y,
                    CurrentHealth = enemy.HealthComponent?.CurrentHealth ?? 0,
                    MaxHealth = enemy.HealthComponent?.MaxHealth ?? 1,
                    TargetMode = targetMode,
                    TargetTankId = targetTankId,
                    IsDead = enemy.IsDead,
                    IsChasing = enemy.FollowTarget != null && enemy.FollowTarget.IsChasing
                });
            }

            for (int start = 0; start < items.Count; start += MaxBatchItems)
            {
                int count = Mathf.Min(MaxBatchItems, items.Count - start);
                NetworkSessionManager.Instance.Broadcast(PacketBinarySerializer.WriteEnemyBatch(items, start, count), reliable: false);
            }
        }

        private void HandleSceneLoadedAck(byte playerId, int sceneBuildIndex)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsHost) return;
            if (sceneBuildIndex != SceneManager.GetActiveScene().buildIndex) return;

            foreach (var kv in _byNetId)
            {
                Enemy enemy = kv.Value;
                if (enemy == null || enemy.IsDead) continue;
                var nid = enemy.GetComponent<EnemyNetIdentity>();
                string prefabKey = nid != null && !string.IsNullOrEmpty(nid.PrefabKey) ? nid.PrefabKey : NormalizeKey(enemy.name);
                var pkt = BuildSpawnPacket(kv.Key, enemy, prefabKey);
                net.SendToPeer(playerId, PacketBinarySerializer.WriteEnemySpawn(pkt), reliable: true);
            }
        }

        private void HandleRemoteSpawn(EnemySpawnPacket pkt)
        {
            if (NetworkSessionManager.Instance.IsHost) return;
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu || GameManager.TryGetObject<EnemyManager>() == null)
            {
                _pendingSpawns.Enqueue(pkt);
                return;
            }
            _clientReplicator.ApplyRemoteSpawn(pkt, _byNetId, BindEnemy);
        }

        private void HandleRemoteBatch(List<EnemyStateItem> items)
        {
            if (!NetworkSessionManager.Instance.IsHost) _clientReplicator.ApplyRemoteBatch(items, _byNetId);
        }

        private void HandleRemoteDeath(uint netId)
        {
            if (!NetworkSessionManager.Instance.IsHost && _byNetId.TryGetValue(netId, out var enemy) && enemy != null && !enemy.IsDead)
            {
                enemy.HealthComponent?.InflictDamageNoConditions(9999999);
            }
        }

        private void BindEnemy(Enemy enemy, uint netId, string prefabName)
        {
            _byNetId[netId] = enemy;
            _instanceToNetId[enemy.gameObject.GetInstanceID()] = netId;
            var nid = enemy.GetComponent<EnemyNetIdentity>() ?? enemy.gameObject.AddComponent<EnemyNetIdentity>();
            nid.NetEnemyId = netId;
            nid.PrefabKey = NormalizeKey(prefabName);

            if (NetworkSessionManager.IsMultiplayerActive && !NetworkSessionManager.Instance.IsHost)
            {
                if (enemy.FollowTarget is FollowTargetNavMesh navFollow &&
                    NavAgentField?.GetValue(navFollow) is NavMeshAgent agent && agent != null)
                {
                    agent.enabled = false;
                }
                foreach (var ab in enemy.GetComponentsInChildren<EnemyAbility>(true))
                {
                    if (ab != null) ab.enabled = false;
                }
            }
        }

        private static EnemySpawnPacket BuildSpawnPacket(uint id, Enemy enemy, string prefabName) =>
            new EnemySpawnPacket
            {
                NetEnemyId = id,
                PrefabKey = NormalizeKey(prefabName),
                Position = enemy.transform.position,
                Rotation = enemy.transform.rotation,
                MaxHealth = enemy.HealthComponent?.MaxHealth ?? 100
            };

        internal static string NormalizeKey(string name) => string.IsNullOrEmpty(name) ? string.Empty : name.Replace("(Clone)", "").Trim();
    }
}
