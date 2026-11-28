using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DLAMultiplayer.Features.Networking
{
    public static class PacketBinarySerializerExtra
    {
        public static byte[] WriteEnemyAttack(EnemyAttackTankPacket pkt) =>
            PacketBinarySerializer.Build(PacketType.EnemyAttackTank, bw =>
            {
                bw.Write(pkt.NetEnemyId);
                bw.Write(pkt.TargetTankId);
                bw.Write(pkt.DamageAmount);
                bw.Write(pkt.Blockable);
                bw.Write(pkt.Dodgeable);
            });

        public static EnemyAttackTankPacket ReadEnemyAttack(BinaryReader br) => new EnemyAttackTankPacket
        {
            NetEnemyId = br.ReadUInt32(),
            TargetTankId = br.ReadByte(),
            DamageAmount = br.ReadInt32(),
            Blockable = br.ReadBoolean(),
            Dodgeable = br.ReadBoolean()
        };

        public static byte[] WriteCompanionBatch(List<CompanionStateItem> items) =>
            PacketBinarySerializer.Build(PacketType.CompanionStateTick, bw =>
            {
                bw.Write((byte)items.Count);
                foreach (var c in items)
                {
                    bw.Write(c.OwnerPlayerId);
                    bw.Write((byte)c.Type);
                    PacketBinarySerializer.WriteVector3(bw, c.Position);
                    bw.Write(c.Yaw);
                    bw.Write(c.MoveSpeed);
                    bw.Write(c.CurrentHp);
                    bw.Write(c.MaxHp);
                    bw.Write(c.HasDied);
                }
            });

        public static List<CompanionStateItem> ReadCompanionBatch(BinaryReader br)
        {
            int count = br.ReadByte();
            var list = new List<CompanionStateItem>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new CompanionStateItem
                {
                    OwnerPlayerId = br.ReadByte(),
                    Type = (CompanionType)br.ReadByte(),
                    Position = PacketBinarySerializer.ReadVector3(br),
                    Yaw = br.ReadSingle(),
                    MoveSpeed = br.ReadSingle(),
                    CurrentHp = br.ReadInt32(),
                    MaxHp = br.ReadInt32(),
                    HasDied = br.ReadBoolean()
                });
            }
            return list;
        }
    }
}
