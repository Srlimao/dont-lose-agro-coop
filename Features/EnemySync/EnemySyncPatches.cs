using System;
using System.Collections.Generic;
using System.Reflection;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;
using UnityEngine;

namespace DLAMultiplayer.Features.EnemySync
{
    [HarmonyPatch]
    internal static class EnemySyncPatches
    {
        private static readonly FieldInfo EnemyHealthEnemyField = AccessTools.Field(typeof(EnemyHealth), "_enemy");
        private static readonly FieldInfo EnemyHealthAbilitiesField = AccessTools.Field(typeof(EnemyHealth), "_abilities");
        private static readonly FieldInfo EnemyHealthTargetField = AccessTools.Field(typeof(EnemyHealth), "_targetComponent");
        private static readonly FieldInfo EnemyHealthCompanionBuffsField = AccessTools.Field(typeof(EnemyHealth), "_companionBuffs");
        private static readonly FieldInfo TargetEnemyField = AccessTools.Field(typeof(Target), "_enemy");

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.SpawnEnemy))]
        private static bool EnemyManager_SpawnEnemy_Prefix(Enemy enemyPrefab, ref Enemy __result)
        {
            if (IsClientInMultiplayer() && !(EnemyNetworkCoordinator.Instance?.ClientReplicatingSpawn ?? false))
            {
                __result = null;
                DLAMultiplayerPlugin.Log?.LogWarning($"Blocked stray client-side EnemyManager.SpawnEnemy('{enemyPrefab?.name}')");
                return false;
            }
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.SpawnEnemy))]
        private static void EnemyManager_SpawnEnemy_Postfix(Enemy enemyPrefab, Enemy __result)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return;
            var coord = EnemyNetworkCoordinator.Instance;
            if (coord != null && !coord.ClientReplicatingSpawn)
            {
                coord.RegisterHostSpawn(__result, enemyPrefab != null ? enemyPrefab.name : __result.name);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyManager), "EnemyStartedDying")]
        private static void EnemyManager_EnemyStartedDying_Prefix(Enemy enemy)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                EnemyNetworkCoordinator.Instance?.NotifyHostEnemyDied(enemy);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyWaveManager), "Update")]
        private static bool EnemyWaveManager_Update_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyWaveManager), nameof(EnemyWaveManager.SpawnEnemy), new Type[0])]
        private static bool EnemyWaveManager_SpawnEnemy_NoArg_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyWaveManager), nameof(EnemyWaveManager.SpawnEnemy), new[] { typeof(Enemy), typeof(Transform) })]
        private static bool EnemyWaveManager_SpawnEnemy_Args_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SpawnEventsManager), "Update")]
        private static bool SpawnEventsManager_Update_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PullZone), "SpawnEnemies")]
        private static bool PullZone_SpawnEnemies_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PullZone), "Update")]
        private static bool PullZone_Update_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TutorialContinuousSpawner), "SpawnOne")]
        private static bool TutorialContinuousSpawner_SpawnOne_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(TutorialEnemyGroup), "SpawnMember")]
        private static bool TutorialEnemyGroup_SpawnMember_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyPack), "Update")]
        private static bool EnemyPack_Update_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PatrolPack), "Update")]
        private static bool PatrolPack_Update_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EndlessCycleManager), "Update")]
        private static bool EndlessCycleManager_Update_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(PickupManager), "OnEnemyDied")]
        private static bool PickupManager_OnEnemyDied_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(FollowTarget), "FixedUpdate")]
        private static bool FollowTarget_FixedUpdate_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(FollowTargetNavMesh), "FixedUpdate")]
        private static bool FollowTargetNavMesh_FixedUpdate_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyAutoAttack), "FixedUpdate")]
        private static bool EnemyAutoAttack_FixedUpdate_Prefix() => !IsClientInMultiplayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyHealth), "DecreaseHealth")]
        private static bool EnemyHealth_DecreaseHealth_Prefix(EnemyHealth __instance, AbilitySettings playerAttackSettings)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return true;
            if (playerAttackSettings == null) return false;

            var enemy = EnemyHealthEnemyField?.GetValue(__instance) as Enemy;
            var abilities = EnemyHealthAbilitiesField?.GetValue(__instance) as AbilityManager;
            var targetComp = EnemyHealthTargetField?.GetValue(__instance) as Target;

            if (enemy == null || enemy.IsDead || abilities == null || targetComp == null) return false;
            if (!abilities.IsCurrentImpactTarget(targetComp)) return false;

            if (EnemyNetworkCoordinator.Instance != null && EnemyNetworkCoordinator.Instance.TryGetNetId(enemy, out uint netId))
            {
                if (playerAttackSettings.AbilityType == AbilityType.Companion)
                {
                    float baseDmg = playerAttackSettings.BaseDamage;
                    if (EnemyHealthCompanionBuffsField?.GetValue(__instance) is CompanionBuffs buffs && buffs != null)
                    {
                        baseDmg *= buffs.DamageMultiplier;
                    }
                    int dmg = (int)enemy.DamageTakenCalculator.CalculateDamageTaken(baseDmg);
                    SendClientAction(CombatActionKind.CompanionDamage, netId, dmg, 0f, playerAttackSettings.AbilityName);
                }
                else
                {
                    int dmg = (int)enemy.DamageTakenCalculator.CalculateDamageTaken(playerAttackSettings.BaseDamage);
                    SendClientAction(CombatActionKind.Damage, netId, dmg, playerAttackSettings.ThreatAmount, playerAttackSettings.AbilityName);
                }
            }
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Target), nameof(Target.Taunt))]
        private static void Target_Taunt_Postfix(Target __instance)
        {
            if (!IsClientInMultiplayer()) return;
            if (TryGetNetIdFromTarget(__instance, out uint netId))
            {
                SendClientAction(CombatActionKind.Taunt, netId, 0, 0f, "Taunt");
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Target), nameof(Target.Pull))]
        private static void Target_Pull_Postfix(Target __instance, PullAttributes pullAttributes)
        {
            if (!IsClientInMultiplayer()) return;
            if (TryGetNetIdFromTarget(__instance, out uint netId))
            {
                var pkt = new TankCombatActionPacket
                {
                    PlayerId = NetworkSessionManager.Instance.LocalPlayerId,
                    Kind = CombatActionKind.Pull,
                    NetEnemyId = netId,
                    VectorParam = pullAttributes != null ? pullAttributes.PullDestination : Vector3.zero,
                    FloatParam = pullAttributes != null ? pullAttributes.PullForce : 20f
                };
                NetworkSessionManager.Instance.SendToHost(PacketBinarySerializer.WriteCombatAction(pkt), reliable: true);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Target), nameof(Target.ApplyKnockdown))]
        private static void Target_Knockdown_Postfix(Target __instance, Vector3 forceOrigin, float? durationOverride)
        {
            if (!IsClientInMultiplayer()) return;
            if (TryGetNetIdFromTarget(__instance, out uint netId))
            {
                var pkt = new TankCombatActionPacket
                {
                    PlayerId = NetworkSessionManager.Instance.LocalPlayerId,
                    Kind = CombatActionKind.Knockdown,
                    NetEnemyId = netId,
                    VectorParam = forceOrigin,
                    FloatParam = durationOverride ?? 0f
                };
                NetworkSessionManager.Instance.SendToHost(PacketBinarySerializer.WriteCombatAction(pkt), reliable: true);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(Target), nameof(Target.InterruptCasting))]
        private static void Target_Interrupt_Postfix(Target __instance)
        {
            if (!IsClientInMultiplayer()) return;
            if (TryGetNetIdFromTarget(__instance, out uint netId))
            {
                SendClientAction(CombatActionKind.Interrupt, netId, 0, 0f, "Interrupt");
            }
        }

        private static bool IsClientInMultiplayer() =>
            NetworkSessionManager.IsMultiplayerActive && !NetworkSessionManager.Instance.IsHost;

        private static bool TryGetNetIdFromTarget(Target target, out uint netId)
        {
            netId = 0;
            var enemy = TargetEnemyField?.GetValue(target) as Enemy;
            return enemy != null && EnemyNetworkCoordinator.Instance != null && EnemyNetworkCoordinator.Instance.TryGetNetId(enemy, out netId);
        }

        private static void SendClientAction(CombatActionKind kind, uint netId, int dmg, float threat, string abilityName)
        {
            var pkt = new TankCombatActionPacket
            {
                PlayerId = NetworkSessionManager.Instance.LocalPlayerId,
                Kind = kind,
                NetEnemyId = netId,
                Damage = dmg,
                ThreatAmount = threat,
                AbilityName = abilityName
            };
            NetworkSessionManager.Instance.SendToHost(PacketBinarySerializer.WriteCombatAction(pkt), reliable: true);
        }
    }
}
