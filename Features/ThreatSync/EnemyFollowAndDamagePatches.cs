using System;
using System.Collections;
using System.Reflection;
using DLAMultiplayer.Features.EnemySync;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.Features.RemoteTanks;
using HarmonyLib;
using UnityEngine;

namespace DLAMultiplayer.Features.ThreatSync
{
    [HarmonyPatch]
    internal static class EnemyFollowAndDamagePatches
    {
        private static bool _insideMultiCleaveDispatch;

        private static readonly FieldInfo FollowEnemyField = AccessTools.Field(typeof(BaseEnemyFollow), "_enemy");
        private static readonly FieldInfo PackMembersField = AccessTools.Field(typeof(EnemyPack), "_members");
        private static readonly Type PackMemberType = AccessTools.Inner(typeof(EnemyPack), "PackMember");
        private static readonly FieldInfo PackMemberEnemyField = AccessTools.Field(PackMemberType, "Enemy");
        private static readonly FieldInfo DamageEnemyField = AccessTools.Field(typeof(DamageInflictor), "_enemy");
        private static readonly PropertyInfo DamageModProp = AccessTools.Property(typeof(DamageInflictor), "DamageToPlayerModifier");
        private static readonly FieldInfo CleaveEnemyField = AccessTools.Field(typeof(FrontalCleave), "_enemy");

        [HarmonyPostfix]
        [HarmonyPatch(typeof(FollowTarget), "SetTargetFollowSettings")]
        private static void FollowTarget_SetTarget_Postfix(FollowTarget __instance, EnemyTargets newTarget)
        {
            if (newTarget == EnemyTargets.Player && NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                MultiTankThreatCoordinator.RefreshEnemyFollowTransform(FollowEnemyField?.GetValue(__instance) as Enemy);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(FollowTargetNavMesh), "SetTargetFollowSettings")]
        private static void FollowTargetNavMesh_SetTarget_Postfix(FollowTargetNavMesh __instance, EnemyTargets newTarget)
        {
            if (newTarget == EnemyTargets.Player && NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                MultiTankThreatCoordinator.RefreshEnemyFollowTransform(FollowEnemyField?.GetValue(__instance) as Enemy);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EnemyPack), "AnyMemberSensesTarget")]
        private static void EnemyPack_AnyMemberSensesTarget_Postfix(EnemyPack __instance, ref bool __result)
        {
            if (__result || !NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return;
            var rt = RemoteTankManager.Instance;
            if (rt == null || rt.Avatars.Count == 0) return;
            if (!(PackMembersField?.GetValue(__instance) is IList members)) return;

            foreach (object m in members)
            {
                var enemy = PackMemberEnemyField?.GetValue(m) as Enemy;
                if (enemy == null || enemy.IsDead) continue;
                float range = enemy.EnemySettings.aggroRange;
                if (range <= 0f) continue;

                foreach (var av in rt.Avatars.Values)
                {
                    if (av == null || av.IsDead) continue;
                    if ((av.transform.position - enemy.transform.position).sqrMagnitude <= range * range)
                    {
                        __result = true;
                        return;
                    }
                }
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DamageInflictor), "InflictAutoAttackDamage")]
        private static bool DamageInflictor_AutoAttack_Prefix(DamageInflictor __instance, Enemy enemy, EnemyTargets targets)
        {
            if (targets != EnemyTargets.Player || !NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return true;
            byte tankId = MultiTankThreatCoordinator.Instance?.GetActiveTankId(enemy) ?? 0;
            if (tankId == 0) return true;

            float mod = DamageModProp != null ? (float)DamageModProp.GetValue(__instance) : 1f;
            int dmg = (int)(enemy.EnemySettings.autoAttackDamagePlayer * mod * enemy.EnrageHandler.DamageMultiplier);
            DispatchAttackToClient(enemy, tankId, dmg, blockable: true, dodgeable: true);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DamageInflictor), nameof(DamageInflictor.InflictCustomDamage))]
        private static bool DamageInflictor_CustomDamage_Prefix(Enemy enemy, EnemyTargets targets, EnemyDamageData damageData)
        {
            if (_insideMultiCleaveDispatch || targets != EnemyTargets.Player) return true;
            if (!NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return true;

            byte tankId = MultiTankThreatCoordinator.Instance?.GetActiveTankId(enemy) ?? 0;
            if (tankId == 0) return true;

            float mod = DamageModProp != null ? (float)DamageModProp.GetValue(enemy.DamageInflictor) : 1f;
            int scaled = (int)(damageData.DamageAmount * enemy.EnrageHandler.DamageMultiplier * mod);
            DispatchAttackToClient(enemy, tankId, scaled, damageData.Blockable, damageData.Dodgeable);
            return false;
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(FrontalCleave), "DealDamage")]
        private static bool FrontalCleave_DealDamage_Prefix(FrontalCleave __instance)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return true;
            var enemy = CleaveEnemyField?.GetValue(__instance) as Enemy;
            var rt = RemoteTankManager.Instance;
            var net = NetworkSessionManager.Instance;
            if (enemy == null || rt == null || net == null) return true;

            if (enemy.Caster != null && enemy.Caster.CurrentCastTag == __instance.Tag) enemy.Caster.CompleteCast();

            _insideMultiCleaveDispatch = true;
            try
            {
                foreach (var p in net.Roster)
                {
                    if (!rt.IsTankAlive(p.PlayerId)) continue;
                    Transform t = rt.GetTankTransform(p.PlayerId);
                    if (t == null || !IsInsideCone(enemy.transform, t.position, __instance.Settings.Range, __instance.Settings.Angle)) continue;

                    if (p.PlayerId == 0)
                    {
                        enemy.DamageInflictor.InflictCustomDamage(enemy, EnemyTargets.Player, new EnemyDamageData
                        {
                            DamageAmount = __instance.Settings.Damage,
                            Blockable = false,
                            Dodgeable = false
                        });
                    }
                    else
                    {
                        float mod = DamageModProp != null ? (float)DamageModProp.GetValue(enemy.DamageInflictor) : 1f;
                        int dmg = (int)(__instance.Settings.Damage * enemy.EnrageHandler.DamageMultiplier * mod);
                        DispatchAttackToClient(enemy, p.PlayerId, dmg, blockable: false, dodgeable: false);
                    }
                }
            }
            finally { _insideMultiCleaveDispatch = false; }

            return false;
        }

        private static bool IsInsideCone(Transform origin, Vector3 targetPos, float range, float angle)
        {
            Vector3 to = targetPos - origin.position;
            if (to.magnitude > range) return false;
            float deg = Vector3.Angle(origin.forward, to);
            return angle > 0f ? deg <= angle * 0.5f : deg >= 180f - Mathf.Abs(angle) * 0.5f;
        }

        private static void DispatchAttackToClient(Enemy enemy, byte tankId, int dmg, bool blockable, bool dodgeable)
        {
            uint netId = 0;
            EnemyNetworkCoordinator.Instance?.TryGetNetId(enemy, out netId);
            var pkt = new EnemyAttackTankPacket
            {
                NetEnemyId = netId,
                TargetTankId = tankId,
                DamageAmount = dmg,
                Blockable = blockable,
                Dodgeable = dodgeable
            };
            NetworkSessionManager.Instance.SendToPeer(tankId, PacketBinarySerializerExtra.WriteEnemyAttack(pkt), reliable: true);
        }
    }
}
