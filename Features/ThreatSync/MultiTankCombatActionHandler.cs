using System.Reflection;
using DLAMultiplayer.Features.EnemySync;
using DLAMultiplayer.Features.Networking;
using HarmonyLib;
using UnityEngine;

namespace DLAMultiplayer.Features.ThreatSync
{
    internal static class MultiTankCombatActionHandler
    {
        private static readonly FieldInfo ThreatSettingsField = AccessTools.Field(typeof(ThreatManager), "_settings");
        private static readonly FieldInfo PlayerMultField = AccessTools.Field(typeof(ThreatManager), "_playerMultiplier");
        private static readonly MethodInfo UpdateDamageAmountMethod = AccessTools.Method(typeof(PlayerDamageReductionManager), "UpdateDamageAmount");

        public static void HandleClientCombatAction(MultiTankThreatCoordinator coord, TankCombatActionPacket pkt, float cutoff)
        {
            if (NetworkSessionManager.Instance == null || !NetworkSessionManager.Instance.IsHost) return;

            var tm = GameManager.TryGetObject<ThreatManager>();
            float playerMult = tm != null && PlayerMultField != null ? (float)PlayerMultField.GetValue(tm) : 1f;
            var settings = tm != null ? ThreatSettingsField?.GetValue(tm) as ThreatSettings : null;

            if (pkt.Kind == CombatActionKind.HealThreat || pkt.Kind == CombatActionKind.ProtectThreat)
            {
                ApplyGlobalTankThreat(coord, pkt, playerMult, settings);
                return;
            }

            if (EnemyNetworkCoordinator.Instance == null || !EnemyNetworkCoordinator.Instance.TryGetEnemy(pkt.NetEnemyId, out var enemy) || enemy == null || enemy.IsDead) return;
            var state = coord.GetOrCreateState(enemy);

            switch (pkt.Kind)
            {
                case CombatActionKind.Damage:
                    enemy.FollowTarget?.StartChase();
                    if (pkt.Damage > 0) enemy.HealthComponent?.InflictDamageNoConditions(pkt.Damage);
                    float dmgThreat = (pkt.Damage * (settings?.DamageThreatCoefficient ?? 1f) + pkt.ThreatAmount) * playerMult;
                    state.AddThreat(pkt.PlayerId, Time.time, dmgThreat);
                    break;
                case CombatActionKind.CompanionDamage:
                    enemy.FollowTarget?.StartChase();
                    if (pkt.Damage > 0) enemy.HealthComponent?.InflictDamageNoConditions(pkt.Damage);
                    break;
                case CombatActionKind.Taunt:
                    enemy.FollowTarget?.StartChase();
                    state.ActiveTankPlayerId = pkt.PlayerId;
                    state.TauntLockUntil = Time.time + 3f;
                    state.SetThreat(pkt.PlayerId, Time.time, Mathf.Max(state.GetHighestAcrossAllTanks(cutoff), 100f));
                    enemy.EnemyTargetSwitcher?.SwitchTarget(EnemyTargets.Player, ignoreActiveTaunt: true);
                    MultiTankThreatCoordinator.RefreshEnemyFollowTransform(enemy);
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

        private static void ApplyGlobalTankThreat(MultiTankThreatCoordinator coord, TankCombatActionPacket pkt, float playerMult, ThreatSettings settings)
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
                coord.GetOrCreateState(e).AddThreat(pkt.PlayerId, Time.time, perEnemy);
            }
        }

        public static void HandleClientIncomingAttack(EnemyAttackTankPacket pkt)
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
                UpdateDamageAmountMethod?.Invoke(dmgMgr, new object[] { enemy, EnemyTargets.Player, data });
            }
            else if (hpMgr != null)
            {
                hpMgr.UpdateHealthAmount(new PlayerDamageTakenEventArgs { DamageTaken = pkt.DamageAmount });
            }
        }
    }
}
