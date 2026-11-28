using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using HarmonyLib;

namespace DLAMultiplayer.Features.ThreatSync
{
    [HarmonyPatch]
    internal static class MultiTankThreatPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(ThreatManager), "CreateTable")]
        private static void ThreatManager_CreateTable_Postfix(ThreatManager __instance, Enemy enemy)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return;
            var tables = AccessTools.Field(typeof(ThreatManager), "_tables")?.GetValue(__instance) as Dictionary<Enemy, ThreatTable>;
            if (tables != null && tables.TryGetValue(enemy, out var table))
            {
                MultiTankThreatCoordinator.Instance?.RegisterTable(enemy, table);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ThreatManager), "RemoveTable")]
        private static void ThreatManager_RemoveTable_Postfix(Enemy enemy)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                MultiTankThreatCoordinator.Instance?.UnregisterEnemy(enemy);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ThreatTable), nameof(ThreatTable.AddPlayerThreat))]
        private static void ThreatTable_AddPlayerThreat_Postfix(ThreatTable __instance, float amount)
        {
            if (NetworkSessionManager.IsMultiplayerActive && NetworkSessionManager.Instance.IsHost)
            {
                MultiTankThreatCoordinator.Instance?.RecordHostThreat(__instance, amount);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(ThreatManager), "EnemyTaunted")]
        private static void ThreatManager_EnemyTaunted_Postfix(ThreatManager __instance, Enemy enemy)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return;
            var tables = AccessTools.Field(typeof(ThreatManager), "_tables")?.GetValue(__instance) as Dictionary<Enemy, ThreatTable>;
            if (tables != null && tables.TryGetValue(enemy, out var table))
            {
                MultiTankThreatCoordinator.Instance?.RecordHostTaunt(enemy, table);
            }
        }

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ThreatManager), "SelectVictim")]
        private static bool ThreatManager_SelectVictim_Prefix(ThreatManager __instance, Enemy enemy, ThreatTable table)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || !NetworkSessionManager.Instance.IsHost) return true;
            MultiTankThreatCoordinator.Instance?.EvaluateMultiTankVictim(__instance, enemy, table);
            return false;
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerHealthManager), nameof(PlayerHealthManager.Heal))]
        private static void PlayerHealthManager_Heal_Postfix(int healAmount, AbilitySettings source)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return;
            if (healAmount <= 0 || source == null) return;
            var pkt = new TankCombatActionPacket
            {
                PlayerId = NetworkSessionManager.Instance.LocalPlayerId,
                Kind = CombatActionKind.HealThreat,
                Damage = healAmount,
                AbilityName = source.AbilityName
            };
            NetworkSessionManager.Instance.SendToHost(PacketBinarySerializer.WriteCombatAction(pkt), reliable: false);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(AbilityManager), nameof(AbilityManager.UseAbility))]
        private static void AbilityManager_UseAbility_Postfix(AbilitySettings settings, List<ITarget> targets)
        {
            if (!NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost) return;
            if (settings == null || settings.ThreatAmount <= 0f || settings.AbilityName != "Protect") return;
            var pkt = new TankCombatActionPacket
            {
                PlayerId = NetworkSessionManager.Instance.LocalPlayerId,
                Kind = CombatActionKind.ProtectThreat,
                ThreatAmount = settings.ThreatAmount,
                AbilityName = settings.AbilityName
            };
            NetworkSessionManager.Instance.SendToHost(PacketBinarySerializer.WriteCombatAction(pkt), reliable: true);
        }
    }
}
