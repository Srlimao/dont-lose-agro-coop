using System.Collections.Generic;
using System.Reflection;
using DLAMultiplayer.Features.EnemySync;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RemoteTanks;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.ThreatSync
{
    public sealed class MultiTankThreatCoordinator : MonoBehaviour
    {
        public static MultiTankThreatCoordinator Instance { get; private set; }

        private readonly Dictionary<Enemy, MultiTankEnemyThreatState> _states = new Dictionary<Enemy, MultiTankEnemyThreatState>();
        private readonly Dictionary<ThreatTable, Enemy> _tableToEnemy = new Dictionary<ThreatTable, Enemy>();

        private static readonly FieldInfo ThreatSettingsField = AccessTools.Field(typeof(ThreatManager), "_settings");
        private static readonly FieldInfo PlayerMultField = AccessTools.Field(typeof(ThreatManager), "_playerMultiplier");
        private static readonly FieldInfo WindowSecField = AccessTools.Field(typeof(ThreatManager), "_windowSeconds");
        private static readonly FieldInfo FollowTargetField = AccessTools.Field(typeof(FollowTarget), "_currentTargetTransform");
        private static readonly FieldInfo NavTargetField = AccessTools.Field(typeof(FollowTargetNavMesh), "_currentTargetTransform");

        private void Awake()
        {
            Instance = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void Start()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null) return;
            net.OnTankCombatActionReceived += HandleClientCombatAction;
            net.OnEnemyAttackTankReceived += HandleClientIncomingAttack;
            net.OnPeerDisconnected += HandlePeerDisconnected;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                net.OnTankCombatActionReceived -= HandleClientCombatAction;
                net.OnEnemyAttackTankReceived -= HandleClientIncomingAttack;
                net.OnPeerDisconnected -= HandlePeerDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _states.Clear();
            _tableToEnemy.Clear();
        }

        public void RegisterTable(Enemy enemy, ThreatTable table)
        {
            if (enemy == null || table == null) return;
            _tableToEnemy[table] = enemy;
            if (!_states.ContainsKey(enemy)) _states[enemy] = new MultiTankEnemyThreatState();
        }

        public void UnregisterEnemy(Enemy enemy)
        {
            if (enemy != null) _states.Remove(enemy);
        }

        public MultiTankEnemyThreatState GetOrCreateState(Enemy enemy)
        {
            if (!_states.TryGetValue(enemy, out var state))
            {
                state = new MultiTankEnemyThreatState();
                _states[enemy] = state;
            }
            return state;
        }

        public byte GetActiveTankId(Enemy enemy) =>
            enemy != null && _states.TryGetValue(enemy, out var s) ? s.ActiveTankPlayerId : (byte)0;

        public Transform GetTargetTankTransform(Enemy enemy)
        {
            byte tankId = GetActiveTankId(enemy);
            var rt = RemoteTankManager.Instance;
            Transform t = rt != null ? rt.GetTankTransform(tankId) : null;
            return t != null ? t : GameManager.TryGetObject<PlayerTransform>()?.Transform;
        }

        public void RecordHostThreat(ThreatTable table, float amount)
        {
            if (!_tableToEnemy.TryGetValue(table, out var enemy) || enemy == null) return;
            GetOrCreateState(enemy).AddThreat(0, Time.time, amount);
        }

        public void RecordHostTaunt(Enemy enemy, ThreatTable table)
        {
            if (enemy == null || table == null) return;
            var state = GetOrCreateState(enemy);
            state.ActiveTankPlayerId = 0;
            state.TauntLockUntil = Time.time + 3f;
            float highest = Mathf.Max(table.GetHighestEffective(), state.GetHighestAcrossAllTanks(GetCutoff()));
            state.SetThreat(0, Time.time, highest);
            RefreshEnemyFollowTransform(enemy);
        }

        public void EvaluateMultiTankVictim(ThreatManager tm, Enemy enemy, ThreatTable table)
        {
            if (enemy == null || enemy.IsDead || !enemy.FollowTarget.IsChasing) return;
            var state = GetOrCreateState(enemy);
            if (Time.time < state.TauntLockUntil || enemy.Tauntable.IsTaunted) return;

            var rt = RemoteTankManager.Instance;
            var party = GameManager.TryGetObject<Party>();
            var settings = ThreatSettingsField?.GetValue(tm) as ThreatSettings;
            float cutoff = GetCutoff();

            // Pick best Tank among 0..3
            byte bestTankId = 255;
            float bestTankThreat = -1f;
            var net = NetworkSessionManager.Instance;
            if (net != null)
            {
                foreach (var p in net.Roster)
                {
                    if (rt != null && !rt.IsTankAlive(p.PlayerId)) continue;
                    float eff = state.GetEffective(p.PlayerId, cutoff);
                    if (eff > bestTankThreat)
                    {
                        bestTankThreat = eff;
                        bestTankId = p.PlayerId;
                    }
                }
            }

            // Pick best Companion
            Companion bestComp = null;
            float bestCompThreat = -1f;
            foreach (var c in table.Companions)
            {
                if (c == null || c.HasDied) continue;
                float eff = table.GetCompanionEffective(c);
                if (eff > bestCompThreat)
                {
                    bestCompThreat = eff;
                    bestComp = c;
                }
            }

            if (bestTankThreat <= 0f && bestCompThreat <= 0f) return;

            bool tankWins = bestTankId != 255 && (bestComp == null || bestTankThreat >= bestCompThreat);
            var switcher = enemy.EnemyTargetSwitcher;
            bool incumbentAlive = switcher.CurrentTarget == EnemyTargets.Player
                ? (rt == null || rt.IsTankAlive(state.ActiveTankPlayerId))
                : (switcher.CurrentCompanionTarget != null && !switcher.CurrentCompanionTarget.HasDied);

            if (incumbentAlive && settings != null)
            {
                float incThreat = switcher.CurrentTarget == EnemyTargets.Player
                    ? state.GetEffective(state.ActiveTankPlayerId, cutoff)
                    : table.GetCompanionEffective(switcher.CurrentCompanionTarget);
                Vector3 challPos = tankWins
                    ? (GetTankTransformSafe(bestTankId)?.position ?? Vector3.zero)
                    : bestComp.Position.position;
                float dist = enemy.TargetComponent.GetDistanceFrom(challPos);
                float pullFactor = dist <= settings.MeleeRangeDistance ? settings.MeleeThreatFactor : settings.RangedThreatFactor;
                float challThreat = tankWins ? bestTankThreat : bestCompThreat;

                if (challThreat <= incThreat * pullFactor) return;
            }

            if (tankWins)
            {
                state.ActiveTankPlayerId = bestTankId;
                switcher.SwitchTarget(EnemyTargets.Player);
                RefreshEnemyFollowTransform(enemy);
            }
            else if (bestComp != null)
            {
                switcher.SwitchTargetToCompanion(bestComp);
            }
        }

        private void HandleClientCombatAction(TankCombatActionPacket pkt)
        {
            if (!NetworkSessionManager.Instance.IsHost) return;
            var tm = GameManager.TryGetObject<ThreatManager>();
            float playerMult = tm != null && PlayerMultField != null ? (float)PlayerMultField.GetValue(tm) : 1f;
            var settings = tm != null ? ThreatSettingsField?.GetValue(tm) as ThreatSettings : null;

            if (pkt.Kind == CombatActionKind.HealThreat || pkt.Kind == CombatActionKind.ProtectThreat)
            {
                ApplyGlobalTankThreat(pkt, playerMult, settings);
                return;
            }

            if (EnemyNetworkCoordinator.Instance == null || !EnemyNetworkCoordinator.Instance.TryGetEnemy(pkt.NetEnemyId, out var enemy) || enemy == null || enemy.IsDead) return;
            var state = GetOrCreateState(enemy);

            switch (pkt.Kind)
            {
                case CombatActionKind.Damage:
                    enemy.FollowTarget?.StartChase();
                    if (pkt.Damage > 0) enemy.HealthComponent?.InflictDamageNoConditions(pkt.Damage);
                    float dmgThreat = (pkt.Damage * (settings?.DamageThreatCoefficient ?? 1f) + pkt.ThreatAmount) * playerMult;
                    state.AddThreat(pkt.PlayerId, Time.time, dmgThreat);
                    break;
                case CombatActionKind.Taunt:
                    enemy.FollowTarget?.StartChase();
                    state.ActiveTankPlayerId = pkt.PlayerId;
                    state.TauntLockUntil = Time.time + 3f;
                    state.SetThreat(pkt.PlayerId, Time.time, Mathf.Max(state.GetHighestAcrossAllTanks(GetCutoff()), 100f));
                    enemy.EnemyTargetSwitcher?.SwitchTarget(EnemyTargets.Player, ignoreActiveTaunt: true);
                    RefreshEnemyFollowTransform(enemy);
                    break;
                case CombatActionKind.Pull:
                    enemy.FollowTarget?.StartPull(new PullAttributes
                    {
                        PullDestination = pkt.VectorParam,
                        PullForce = pkt.FloatParam > 0f ? pkt.FloatParam : 20f,
                        StopsAttacksDuration = 0.75f
                    });
                    enemy.Caster?.InterruptCast();
                    break;
                case CombatActionKind.Knockdown:
                    enemy.KnockdownComponent?.Apply(null, pkt.VectorParam, pkt.FloatParam > 0f ? pkt.FloatParam : null);
                    enemy.Caster?.InterruptCast();
                    break;
                case CombatActionKind.Interrupt:
                    enemy.Caster?.InterruptCast();
                    break;
            }
        }

        private void ApplyGlobalTankThreat(TankCombatActionPacket pkt, float playerMult, ThreatSettings settings)
        {
            var em = GameManager.TryGetObject<EnemyManager>();
            if (em == null || em.ChasingEnemies.Count == 0) return;

            float perEnemy = pkt.Kind == CombatActionKind.HealThreat
                ? (pkt.Damage * (settings?.HealingThreatCoefficient ?? 0.5f) / em.ChasingEnemies.Count) * playerMult
                : pkt.ThreatAmount * playerMult;

            foreach (var e in em.ChasingEnemies)
            {
                if (e == null || e.IsDead) continue;
                if (pkt.Kind == CombatActionKind.ProtectThreat && e.EnemyTargetSwitcher.CurrentTarget != EnemyTargets.Companion) continue;
                GetOrCreateState(e).AddThreat(pkt.PlayerId, Time.time, perEnemy);
            }
        }

        private void HandleClientIncomingAttack(EnemyAttackTankPacket pkt)
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || net.IsHost || pkt.TargetTankId != net.LocalPlayerId) return;

            var dmgMgr = GameManager.TryGetObject<PlayerDamageReductionManager>();
            var hpMgr = GameManager.TryGetObject<PlayerHealthManager>();
            Enemy enemy = null;
            EnemyNetworkCoordinator.Instance?.TryGetEnemy(pkt.NetEnemyId, out enemy);

            if (dmgMgr != null && enemy != null)
            {
                var data = new EnemyDamageData
                {
                    DamageAmount = pkt.DamageAmount,
                    Blockable = pkt.Blockable,
                    Dodgeable = pkt.Dodgeable,
                    Reflectable = true
                };
                AccessTools.Method(typeof(PlayerDamageReductionManager), "UpdateDamageAmount")
                    ?.Invoke(dmgMgr, new object[] { enemy, EnemyTargets.Player, data });
            }
            else if (hpMgr != null)
            {
                hpMgr.UpdateHealthAmount(new PlayerDamageTakenEventArgs { DamageTaken = pkt.DamageAmount });
            }
        }

        private void HandlePeerDisconnected(byte playerId)
        {
            foreach (var kv in _states)
            {
                if (kv.Value.ActiveTankPlayerId == playerId) kv.Value.ActiveTankPlayerId = 0;
            }
        }

        public static void RefreshEnemyFollowTransform(Enemy enemy)
        {
            if (enemy == null || Instance == null) return;
            Transform t = Instance.GetTargetTankTransform(enemy);
            if (t == null) return;
            if (enemy.FollowTarget is FollowTarget ft) FollowTargetField?.SetValue(ft, t);
            else if (enemy.FollowTarget is FollowTargetNavMesh nav) NavTargetField?.SetValue(nav, t);
        }

        private static Transform GetTankTransformSafe(byte tankId) =>
            RemoteTankManager.Instance != null ? RemoteTankManager.Instance.GetTankTransform(tankId) : null;

        private float GetCutoff()
        {
            var tm = GameManager.TryGetObject<ThreatManager>();
            float win = tm != null && WindowSecField != null ? (float)WindowSecField.GetValue(tm) : 10f;
            return Time.time - win;
        }
    }
}
