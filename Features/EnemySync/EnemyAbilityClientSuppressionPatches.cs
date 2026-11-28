using DLAMultiplayer.Features.Networking;
using HarmonyLib;

namespace DLAMultiplayer.Features.EnemySync
{
    [HarmonyPatch]
    internal static class EnemyAbilityClientSuppressionPatches
    {
        private static bool AllowHostOrSinglePlayer() =>
            !NetworkSessionManager.IsMultiplayerActive || NetworkSessionManager.Instance.IsHost;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyCaster), nameof(EnemyCaster.StartCast))]
        private static bool EnemyCaster_StartCast_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(FrontalCleave), "Update")]
        private static bool FrontalCleave_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(FrontalCleave), "StartFrontalCleave")]
        private static bool FrontalCleave_Start_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(FrontalCleave), "DealDamage")]
        private static bool FrontalCleave_DealDamage_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChargeCompanion), "Update")]
        private static bool ChargeCompanion_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChargeCompanion), "BeginCharge")]
        private static bool ChargeCompanion_BeginCharge_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChargeCompanion), "Fire")]
        private static bool ChargeCompanion_Fire_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChainCompanion), "Update")]
        private static bool ChainCompanion_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChainCompanion), "CreateChain")]
        private static bool ChainCompanion_CreateChain_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChainCompanion), "ApplyChainDamage")]
        private static bool ChainCompanion_ApplyChainDamage_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyHealer), "Update")]
        private static bool EnemyHealer_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyHealer), "HealAlliesInRange")]
        private static bool EnemyHealer_HealAlliesInRange_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyEnrage), "Update")]
        private static bool EnemyEnrage_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(EnemyEnrage), "EnrageAlliesInRange")]
        private static bool EnemyEnrage_EnrageAlliesInRange_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CallForHelp), "Update")]
        private static bool CallForHelp_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CallForHelp), "HealthChanged")]
        private static bool CallForHelp_HealthChanged_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CallForHelp), "TryStartCast")]
        private static bool CallForHelp_TryStartCast_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(CallForHelp), "BeginFlee")]
        private static bool CallForHelp_BeginFlee_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SpawnAdds), "UpdateAddsConfigs")]
        private static bool SpawnAdds_UpdateAddsConfigs_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SpawnAdds), "SpawnAdd")]
        private static bool SpawnAdds_SpawnAdd_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(SummonReinforcements), "Update")]
        private static bool SummonReinforcements_Update_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(DropsPickup), "OnDeath")]
        private static bool DropsPickup_OnDeath_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameEnder), "DamageTaken")]
        private static bool GameEnder_DamageTaken_Prefix() => AllowHostOrSinglePlayer();

        [HarmonyPrefix]
        [HarmonyPatch(typeof(GameEnder), "OnDeath")]
        private static bool GameEnder_OnDeath_Prefix() => AllowHostOrSinglePlayer();
    }
}
