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
        private const float CompanionInterval = 0.10f;
        private const int MaxBatchItems = 24;

        private readonly Dictionary<uint, Enemy> _byNetId = new Dictionary<uint, Enemy>();
        private readonly Dictionary<int, uint> _instanceToNetId = new Dictionary<int, uint>();
        private readonly EnemyClientReplicator _clientReplicator = new EnemyClientReplicator();

        private uint _nextDynamicId = 10000;
        private bool _sceneScanned;
        private float _syncAccum;
        private float _compAccum;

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
            net.OnCompanionBatchReceived += HandleRemoteCompanions;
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
                net.OnCompanionBatchReceived -= HandleRemoteCompanions;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _byNetId.Clear();
            _instanceToNetId.Clear();
            _clientReplicator.ClearCache();
            _nextDynamicId = 10000;
            _sceneScanned = false;
        }

        public bool TryGetEnemy(uint netId, out Enemy enemy) => _byNetId.TryGetValue(netId, out enemy);

        public bool TryGetNetId(Enemy enemy, out uint netId)
        {
            if (enemy != null && _instanceToNetId.TryGetValue(enemy.gameObject.GetInstanceID(), out netId)) return true;
            netId = 0;
            return false;
        }

        public void RegisterHostSpawn(Enemy enemy, string prefabName)
        {
            if (enemy == null || !_sceneScanned) return;
            uint id = ++_nextDynamicId;
            BindEnemy(enemy, id, prefabName);

            var net = NetworkSessionManager.Instance;
            if (net != null && net.IsConnectedSession && net.IsHost)
            {
                var pkt = new EnemySpawnPacket
                {
                    NetEnemyId = id,
                    PrefabKey = NormalizeKey(prefabName),
                    Position = enemy.transform.position,
                    Rotation = enemy.transform.rotation,
                    MaxHealth = enemy.HealthComponent?.MaxHealth ?? 100
                };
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

            if (!_sceneScanned)
            {
                ScanInitialSceneEnemies(enemyMgr);
                _sceneScanned = true;
            }

            if (NetworkSessionManager.Instance.IsHost) HostTick(enemyMgr);
            else _clientReplicator.InterpolateEnemies(_byNetId.Values);
        }

        private void ScanInitialSceneEnemies(EnemyManager enemyMgr)
        {
            var list = new List<Enemy>(enemyMgr.GetAllSpawnedEnemies());
            list.Sort((a, b) =>
            {
                int cx = Mathf.RoundToInt(a.transform.position.x * 10f).CompareTo(Mathf.RoundToInt(b.transform.position.x * 10f));
                if (cx != 0) return cx;
                int cz = Mathf.RoundToInt(a.transform.position.z * 10f).CompareTo(Mathf.RoundToInt(b.transform.position.z * 10f));
                return cz != 0 ? cz : string.CompareOrdinal(a.name, b.name);
            });
            uint id = 1;
            foreach (var e in list) BindEnemy(e, id++, e.name);
        }

        private void HostTick(EnemyManager enemyMgr)
        {
            _syncAccum += Time.unscaledDeltaTime;
            if (_syncAccum >= SyncInterval)
            {
                _syncAccum = 0f;
                BroadcastEnemyBatch(enemyMgr);
            }

            _compAccum += Time.unscaledDeltaTime;
            if (_compAccum >= CompanionInterval)
            {
                _compAccum = 0f;
                BroadcastCompanions();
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

        private void BroadcastCompanions()
        {
            var party = GameManager.TryGetObject<Party>();
            if (party == null || party.Companions.Count == 0) return;

            var list = new List<CompanionStateItem>(party.Companions.Count);
            foreach (var c in party.Companions)
            {
                if (c == null) continue;
                list.Add(new CompanionStateItem
                {
                    Type = c.Type,
                    Position = c.transform.position,
                    Yaw = c.transform.eulerAngles.y,
                    CurrentHp = c.Health.CurrentHealth,
                    MaxHp = c.Health.MaxHealth,
                    HasDied = c.HasDied
                });
            }
            NetworkSessionManager.Instance.Broadcast(PacketBinarySerializerExtra.WriteCompanionBatch(list), reliable: false);
        }

        private void HandleRemoteSpawn(EnemySpawnPacket pkt)
        {
            if (!NetworkSessionManager.Instance.IsHost) _clientReplicator.ApplyRemoteSpawn(pkt, _byNetId, BindEnemy);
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

        private void HandleRemoteCompanions(List<CompanionStateItem> items)
        {
            if (!NetworkSessionManager.Instance.IsHost) _clientReplicator.ApplyRemoteCompanions(items);
        }

        private void BindEnemy(Enemy enemy, uint netId, string prefabName)
        {
            _byNetId[netId] = enemy;
            _instanceToNetId[enemy.gameObject.GetInstanceID()] = netId;
            var nid = enemy.GetComponent<EnemyNetIdentity>() ?? enemy.gameObject.AddComponent<EnemyNetIdentity>();
            nid.NetEnemyId = netId;
            nid.PrefabKey = NormalizeKey(prefabName);

            if (NetworkSessionManager.IsMultiplayerActive && !NetworkSessionManager.Instance.IsHost && enemy.FollowTarget is FollowTargetNavMesh navFollow)
            {
                if (NavAgentField?.GetValue(navFollow) is NavMeshAgent agent && agent != null) agent.enabled = false;
            }
        }

        internal static string NormalizeKey(string name) => string.IsNullOrEmpty(name) ? string.Empty : name.Replace("(Clone)", "").Trim();
    }
}
