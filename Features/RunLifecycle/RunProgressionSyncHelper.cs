using System;
using System.IO;
using System.Reflection;
using DLAMultiplayer.Features.GroupUpgrades;
using DLAMultiplayer.Features.Networking;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;

namespace DLAMultiplayer.Features.RunLifecycle
{
    internal static class RunProgressionSyncHelper
    {
        private static readonly FieldInfo ExpCurrentField = AccessTools.Field(typeof(ExperienceManager), "_currentLevelExp");
        private static readonly FieldInfo ExpTotalField = AccessTools.Field(typeof(ExperienceManager), "_totalExperienceGained");
        private static readonly FieldInfo ExpChangedField = AccessTools.Field(typeof(ExperienceManager), "OnExperienceChanged");
        private static readonly FieldInfo RankingField = AccessTools.Field(typeof(RankingManager), "_playerRanking");
        private static readonly MethodInfo CalcRankingMethod = AccessTools.Method(typeof(RankingManager), "CalculatePlayerRanking");
        private static readonly PropertyInfo TimeElapsedProp = AccessTools.Property(typeof(TimeManager), nameof(TimeManager.TimeElapsed));
        private static readonly FieldInfo CompTotalDmgField = AccessTools.Field(typeof(CompanionHealth), "_totalDamageTaken");
        private static readonly PropertyInfo EndlessCyclesProp = AccessTools.Property(typeof(EndlessCycleManager), nameof(EndlessCycleManager.CyclesCleared));
        private static readonly MethodInfo GameOverPlayerDiedMethod = AccessTools.Method(typeof(GameOverManager), "PlayerDied");

        public static void BroadcastHostXpProgress(ExperienceManager expMgr, bool runEnded)
        {
            var net = NetworkSessionManager.Instance;
            if (expMgr == null || net == null || !net.IsConnectedSession || !net.IsHost || runEnded) return;
            net.Broadcast(RunLifecyclePackets.WriteXpProgress(expMgr.GetCurrentExperience(), expMgr.GetToalExperienceGained()), reliable: true);
        }

        public static void ApplyClientXpProgress(BinaryReader br)
        {
            RunLifecyclePackets.ReadXpProgress(br, out int currentLevelExp, out int totalRunExp);
            if (NetworkSessionManager.Instance == null || NetworkSessionManager.Instance.IsHost) return;
            var expMgr = GameManager.TryGetObject<ExperienceManager>();
            if (expMgr == null) return;
            ExpCurrentField?.SetValue(expMgr, currentLevelExp);
            ExpTotalField?.SetValue(expMgr, totalRunExp);
            if (ExpChangedField?.GetValue(expMgr) is Action<int> cb) cb.Invoke(currentLevelExp);
        }

        public static RunEndedSummaryPacket BuildAndBroadcastHostRunEnded(GameEndedType endType)
        {
            var rankingMgr = GameManager.TryGetObject<RankingManager>();
            if (endType == GameEndedType.PlayerDied && rankingMgr != null)
            {
                CalcRankingMethod?.Invoke(rankingMgr, new object[] { endType });
            }

            var expMgr = GameManager.TryGetObject<ExperienceManager>();
            var timeMgr = GameManager.TryGetObject<TimeManager>();
            var party = GameManager.TryGetObject<Party>();
            var endless = GameManager.TryGetObject<EndlessCycleManager>();

            var pkt = new RunEndedSummaryPacket
            {
                EndType = endType,
                Ranking = rankingMgr != null ? rankingMgr.GetPlayerRanking() : PlayerRanking.None,
                TotalRunExpGained = expMgr != null ? expMgr.GetToalExperienceGained() : 0,
                TimeElapsed = timeMgr != null ? timeMgr.TimeElapsed : 0f,
                CompanionDamageTaken = party != null ? party.GetTotalDamageTaken() : 0,
                EndlessCyclesCleared = endless != null ? endless.CyclesCleared : 0
            };

            DLAMultiplayerPlugin.Log?.LogInfo($"Host broadcasting RunEndedSummary: {endType}, XP={pkt.TotalRunExpGained}, Medal={pkt.Ranking}, Time={pkt.TimeElapsed:F1}s");
            NetworkSessionManager.Instance?.Broadcast(RunLifecyclePackets.WriteRunEndedSummary(pkt), reliable: true);
            return pkt;
        }

        public static void ApplyClientRunEnded(RunLifecycleCoordinator coord, RunEndedSummaryPacket pkt)
        {
            GroupUpgradeBarrierCoordinator.Instance?.ForceReleaseBarrier();

            var expMgr = GameManager.TryGetObject<ExperienceManager>();
            if (expMgr != null) ExpTotalField?.SetValue(expMgr, pkt.TotalRunExpGained);

            var rankingMgr = GameManager.TryGetObject<RankingManager>();
            if (rankingMgr != null) RankingField?.SetValue(rankingMgr, pkt.Ranking);

            var timeMgr = GameManager.TryGetObject<TimeManager>();
            if (timeMgr != null) TimeElapsedProp?.SetValue(timeMgr, pkt.TimeElapsed);

            var party = GameManager.TryGetObject<Party>();
            if (party != null && party.Companions.Count > 0)
            {
                for (int i = 0; i < party.Companions.Count; i++)
                {
                    if (party.Companions[i]?.Health is CompanionHealth ch)
                    {
                        CompTotalDmgField?.SetValue(ch, i == 0 ? pkt.CompanionDamageTaken : 0);
                    }
                }
            }

            var endless = GameManager.TryGetObject<EndlessCycleManager>();
            if (endless != null) EndlessCyclesProp?.SetValue(endless, pkt.EndlessCyclesCleared);

            if (pkt.EndType == GameEndedType.PlayerDied)
            {
                var hpMgr = GameManager.TryGetObject<PlayerHealthManager>();
                if (hpMgr != null && hpMgr.CurrentHealth > 0)
                {
                    coord.SuppressLocalDownedNotice = true;
                    try { hpMgr.Kill(); }
                    finally { coord.SuppressLocalDownedNotice = false; }
                }
            }

            var gameOver = GameManager.TryGetObject<GameOverManager>();
            if (gameOver == null) return;
            DLAMultiplayerPlugin.Log?.LogInfo($"Client applying authoritative RunEnded: {pkt.EndType}, XP={pkt.TotalRunExpGained}, Medal={pkt.Ranking}");
            coord.ApplyingAuthoritativeRunEnd = true;
            try
            {
                if (pkt.EndType == GameEndedType.LevelCompleted) gameOver.StartEndGameLevelCompleted();
                else GameOverPlayerDiedMethod?.Invoke(gameOver, null);
            }
            finally { coord.ApplyingAuthoritativeRunEnd = false; }
        }
    }
}
