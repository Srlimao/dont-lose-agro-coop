using System.IO;
using DLAMultiplayer.Features.Networking;

namespace DLAMultiplayer.Features.RunLifecycle
{
    public struct RunEndedSummaryPacket
    {
        public GameEndedType EndType;
        public PlayerRanking Ranking;
        public int TotalRunExpGained;
        public float TimeElapsed;
        public int CompanionDamageTaken;
        public int EndlessCyclesCleared;
    }

    public static class RunLifecyclePackets
    {
        public static byte[] WriteXpProgress(int currentLevelExp, int totalRunExp) =>
            PacketBinarySerializer.Build(PacketType.RunXpProgressSync, bw =>
            {
                bw.Write(currentLevelExp);
                bw.Write(totalRunExp);
            });

        public static void ReadXpProgress(BinaryReader br, out int currentLevelExp, out int totalRunExp)
        {
            currentLevelExp = br.ReadInt32();
            totalRunExp = br.ReadInt32();
        }

        public static byte[] WriteTankDowned(byte playerId) =>
            PacketBinarySerializer.Build(PacketType.TankDownedNotice, bw => bw.Write(playerId));

        public static byte ReadTankDowned(BinaryReader br) => br.ReadByte();

        public static byte[] WriteReviveProgress(byte downedId, byte reviverId, float progress01) =>
            PacketBinarySerializer.Build(PacketType.TankReviveProgress, bw =>
            {
                bw.Write(downedId);
                bw.Write(reviverId);
                bw.Write(progress01);
            });

        public static void ReadReviveProgress(BinaryReader br, out byte downedId, out byte reviverId, out float progress01)
        {
            downedId = br.ReadByte();
            reviverId = br.ReadByte();
            progress01 = br.ReadSingle();
        }

        public static byte[] WriteReviveComplete(byte downedId, byte reviverId) =>
            PacketBinarySerializer.Build(PacketType.TankReviveComplete, bw =>
            {
                bw.Write(downedId);
                bw.Write(reviverId);
            });

        public static void ReadReviveComplete(BinaryReader br, out byte downedId, out byte reviverId)
        {
            downedId = br.ReadByte();
            reviverId = br.ReadByte();
        }

        public static byte[] WriteRunEndedSummary(RunEndedSummaryPacket pkt) =>
            PacketBinarySerializer.Build(PacketType.RunEndedSummary, bw =>
            {
                bw.Write((byte)pkt.EndType);
                bw.Write((byte)pkt.Ranking);
                bw.Write(pkt.TotalRunExpGained);
                bw.Write(pkt.TimeElapsed);
                bw.Write(pkt.CompanionDamageTaken);
                bw.Write(pkt.EndlessCyclesCleared);
            });

        public static RunEndedSummaryPacket ReadRunEndedSummary(BinaryReader br) => new RunEndedSummaryPacket
        {
            EndType = (GameEndedType)br.ReadByte(),
            Ranking = (PlayerRanking)br.ReadByte(),
            TotalRunExpGained = br.ReadInt32(),
            TimeElapsed = br.ReadSingle(),
            CompanionDamageTaken = br.ReadInt32(),
            EndlessCyclesCleared = br.ReadInt32()
        };
    }
}
