using System;
using System.Collections.Generic;
using System.Reflection;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace DLAMultiplayer.Features.EnemySync
{
    public sealed class EnemyClientReplicator
    {
        private readonly Dictionary<string, Enemy> _prefabCache = new Dictionary<string, Enemy>();

        private static readonly FieldInfo EnemyHealthCurrentField = AccessTools.Field(typeof(EnemyHealth), "_currentHealth");
        private static readonly FieldInfo EnemyHealthEventField = AccessTools.Field(typeof(EnemyHealth), "OnHealthChanged");
        private static readonly FieldInfo CompHealthCurrentField = AccessTools.Field(typeof(CompanionHealth), "_currentHealth");
        private static readonly FieldInfo CompHealthEventField = AccessTools.Field(typeof(CompanionHealth), "OnCompanionHealthChanged");

        public bool ReplicatingSpawn { get; private set; }

        public void ClearCache() => _prefabCache.Clear();

        public void InterpolateEnemies(IEnumerable<Enemy> enemies)
        {
            float t = Mathf.Clamp01(15f * Time.deltaTime);
            foreach (var enemy in enemies)
            {
                if (enemy == null || enemy.IsDead) continue;
                var nid = enemy.GetComponent<EnemyNetIdentity>();
                if (nid == null || !nid.HasNetPose) continue;
                if (Vector3.Distance(enemy.transform.position, nid.NetTargetPos) > 6f)
                {
                    enemy.transform.SetPositionAndRotation(nid.NetTargetPos, Quaternion.Euler(0f, nid.NetTargetYaw, 0f));
                }
                else
                {
                    enemy.transform.position = Vector3.Lerp(enemy.transform.position, nid.NetTargetPos, t);
                    enemy.transform.rotation = Quaternion.Slerp(enemy.transform.rotation, Quaternion.Euler(0f, nid.NetTargetYaw, 0f), t);
                }
            }
        }

        public void ApplyRemoteSpawn(EnemySpawnPacket pkt, Dictionary<uint, Enemy> byNetId, Action<Enemy, uint, string> bindEnemy)
        {
            var enemyMgr = GameManager.TryGetObject<EnemyManager>();
            if (enemyMgr == null || byNetId.ContainsKey(pkt.NetEnemyId)) return;

            Enemy prefab = FindEnemyPrefab(pkt.PrefabKey);
            if (prefab == null)
            {
                DLAMultiplayerPlugin.Log?.LogWarning($"Client could not resolve enemy prefab '{pkt.PrefabKey}'");
                return;
            }

            var anchor = new GameObject("_NetSpawnAnchor");
            anchor.transform.SetPositionAndRotation(pkt.Position, pkt.Rotation);
            ReplicatingSpawn = true;
            try
            {
                Enemy spawned = enemyMgr.SpawnEnemy(prefab, anchor.transform);
                if (spawned != null)
                {
                    if (spawned.HealthComponent != null && pkt.MaxHealth > 0) spawned.HealthComponent.MaxHealth = pkt.MaxHealth;
                    bindEnemy(spawned, pkt.NetEnemyId, pkt.PrefabKey);
                }
            }
            finally
            {
                ReplicatingSpawn = false;
                UnityEngine.Object.Destroy(anchor);
            }
        }

        public void ApplyRemoteBatch(List<EnemyStateItem> items, Dictionary<uint, Enemy> byNetId)
        {
            foreach (var item in items)
            {
                if (!byNetId.TryGetValue(item.NetEnemyId, out var enemy) || enemy == null) continue;
                var nid = enemy.GetComponent<EnemyNetIdentity>();
                if (nid != null)
                {
                    nid.NetTargetPos = item.Position;
                    nid.NetTargetYaw = item.Yaw;
                    nid.HasNetPose = true;
                }
                if (enemy.HealthComponent != null && enemy.HealthComponent.CurrentHealth != item.CurrentHealth)
                {
                    EnemyHealthCurrentField?.SetValue(enemy.HealthComponent, item.CurrentHealth);
                    if (EnemyHealthEventField?.GetValue(enemy.HealthComponent) is Action<int> cb) cb.Invoke(item.CurrentHealth);
                }
                var desiredTarget = item.TargetMode == 0 ? EnemyTargets.Player : EnemyTargets.Companion;
                if (enemy.EnemyTargetSwitcher != null && enemy.EnemyTargetSwitcher.CurrentTarget != desiredTarget)
                {
                    enemy.EnemyTargetSwitcher.SwitchTarget(desiredTarget, ignoreActiveTaunt: true);
                }
            }
        }

        public void ApplyRemoteCompanions(List<CompanionStateItem> items)
        {
            var party = GameManager.TryGetObject<Party>();
            if (party == null) return;
            foreach (var item in items)
            {
                var comp = party.GetCompanion(item.Type);
                if (comp == null) continue;
                var nav = comp.GetComponent<NavMeshAgent>();
                if (nav != null && nav.enabled) nav.enabled = false;
                comp.SetPostion(item.Position);
                comp.SetRotation(Quaternion.Euler(0f, item.Yaw, 0f));
                if (comp.Health is CompanionHealth ch && ch.CurrentHealth != item.CurrentHp)
                {
                    CompHealthCurrentField?.SetValue(ch, item.CurrentHp);
                    if (CompHealthEventField?.GetValue(ch) is Action<int> cb) cb.Invoke(item.CurrentHp);
                }
            }
        }

        private Enemy FindEnemyPrefab(string key)
        {
            string norm = EnemyNetworkCoordinator.NormalizeKey(key);
            if (_prefabCache.Count == 0)
            {
                foreach (var e in Resources.FindObjectsOfTypeAll<Enemy>())
                {
                    if (e != null && !e.gameObject.scene.IsValid())
                    {
                        _prefabCache[EnemyNetworkCoordinator.NormalizeKey(e.name)] = e;
                    }
                }
            }
            return _prefabCache.TryGetValue(norm, out var found) ? found : null;
        }
    }
}
