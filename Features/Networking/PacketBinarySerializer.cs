using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DLAMultiplayer.Features.Networking
{
    public static class PacketBinarySerializer
    {
        public static byte[] Build(PacketType type, Action<BinaryWriter> writeBody)
        {
            using var ms = new MemoryStream(128);
            using var bw = new BinaryWriter(ms);
            bw.Write((byte)type);
            writeBody?.Invoke(bw);
            return ms.ToArray();
        }

        public static PacketType ReadType(byte[] data, out BinaryReader reader, out MemoryStream stream)
        {
            stream = new MemoryStream(data, writable: false);
            reader = new BinaryReader(stream);
            return (PacketType)reader.ReadByte();
        }

        public static void WriteVector3(BinaryWriter bw, Vector3 v)
        {
            bw.Write(v.x);
            bw.Write(v.y);
            bw.Write(v.z);
        }

        public static Vector3 ReadVector3(BinaryReader br) =>
            new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());

        public static void WriteQuaternion(BinaryWriter bw, Quaternion q)
        {
            bw.Write(q.x);
            bw.Write(q.y);
            bw.Write(q.z);
            bw.Write(q.w);
        }

        public static Quaternion ReadQuaternion(BinaryReader br) =>
            new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());

        public static byte[] WriteRosterSync(List<RosterPeerInfo> peers) => Build(PacketType.LobbyRosterSync, bw =>
        {
            bw.Write((byte)peers.Count);
            foreach (var p in peers)
            {
                bw.Write(p.PlayerId);
                bw.Write(p.PeerKey ?? string.Empty);
                bw.Write(p.DisplayName ?? "Tank");
                bw.Write((byte)p.ChosenShield);
                bw.Write(p.CurrentHp);
                bw.Write(p.MaxHp);
            }
        });

        public static List<RosterPeerInfo> ReadRosterSync(BinaryReader br)
        {
            int count = br.ReadByte();
            var list = new List<RosterPeerInfo>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new RosterPeerInfo
                {
                    PlayerId = br.ReadByte(),
                    PeerKey = br.ReadString(),
                    DisplayName = br.ReadString(),
                    ChosenShield = (ShieldType)br.ReadByte(),
                    CurrentHp = br.ReadInt32(),
                    MaxHp = br.ReadInt32()
                });
            }
            return list;
        }

        public static byte[] WriteSceneTransition(SceneTransitionPacket pkt) => Build(PacketType.SceneTransitionCommand, bw =>
        {
            bw.Write(pkt.SceneBuildIndex);
            bw.Write((byte)pkt.GameMode);
            bw.Write((byte)pkt.Difficulty);
            bw.Write(pkt.RandomSeed);
            var party = pkt.PartyCompanions ?? new List<CompanionType>();
            bw.Write((byte)party.Count);
            foreach (var c in party) bw.Write((byte)c);
        });

        public static SceneTransitionPacket ReadSceneTransition(BinaryReader br)
        {
            var pkt = new SceneTransitionPacket
            {
                SceneBuildIndex = br.ReadInt32(),
                GameMode = (GameMode)br.ReadByte(),
                Difficulty = (GameDifficulty)br.ReadByte(),
                RandomSeed = br.ReadInt32(),
                PartyCompanions = new List<CompanionType>()
            };
            int count = br.ReadByte();
            for (int i = 0; i < count; i++) pkt.PartyCompanions.Add((CompanionType)br.ReadByte());
            return pkt;
        }

        public static byte[] WriteTankTick(TankTransformAnimPacket pkt) => Build(PacketType.TankTransformAnimTick, bw =>
        {
            bw.Write(pkt.PlayerId);
            WriteVector3(bw, pkt.Position);
            bw.Write(pkt.Yaw);
            bw.Write(pkt.Speed);
            bw.Write(pkt.MotionSpeed);
            bw.Write(pkt.VelocityX);
            bw.Write(pkt.VelocityZ);
            bw.Write(pkt.AttackSpeed);
            bw.Write(pkt.AttackIndex);
            bw.Write(pkt.AnimBoolMask);
            bw.Write((byte)pkt.ChosenShield);
            bw.Write(pkt.CurrentHp);
            bw.Write(pkt.MaxHp);
            bw.Write(pkt.CurrentAbsorb);
        });

        public static TankTransformAnimPacket ReadTankTick(BinaryReader br) => new TankTransformAnimPacket
        {
            PlayerId = br.ReadByte(),
            Position = ReadVector3(br),
            Yaw = br.ReadSingle(),
            Speed = br.ReadSingle(),
            MotionSpeed = br.ReadSingle(),
            VelocityX = br.ReadSingle(),
            VelocityZ = br.ReadSingle(),
            AttackSpeed = br.ReadSingle(),
            AttackIndex = br.ReadInt32(),
            AnimBoolMask = br.ReadUInt32(),
            ChosenShield = (ShieldType)br.ReadByte(),
            CurrentHp = br.ReadInt32(),
            MaxHp = br.ReadInt32(),
            CurrentAbsorb = br.ReadInt32()
        };

        public static byte[] WriteCombatAction(TankCombatActionPacket pkt) => Build(PacketType.TankCombatAction, bw =>
        {
            bw.Write(pkt.PlayerId);
            bw.Write((byte)pkt.Kind);
            bw.Write(pkt.NetEnemyId);
            bw.Write(pkt.Damage);
            bw.Write(pkt.ThreatAmount);
            bw.Write(pkt.AbilityName ?? string.Empty);
            WriteVector3(bw, pkt.VectorParam);
            bw.Write(pkt.FloatParam);
        });

        public static TankCombatActionPacket ReadCombatAction(BinaryReader br) => new TankCombatActionPacket
        {
            PlayerId = br.ReadByte(),
            Kind = (CombatActionKind)br.ReadByte(),
            NetEnemyId = br.ReadUInt32(),
            Damage = br.ReadInt32(),
            ThreatAmount = br.ReadSingle(),
            AbilityName = br.ReadString(),
            VectorParam = ReadVector3(br),
            FloatParam = br.ReadSingle()
        };

        public static byte[] WriteEnemySpawn(EnemySpawnPacket pkt) => Build(PacketType.EnemySpawnSnapshot, bw =>
        {
            bw.Write(pkt.NetEnemyId);
            bw.Write(pkt.PrefabKey ?? string.Empty);
            WriteVector3(bw, pkt.Position);
            WriteQuaternion(bw, pkt.Rotation);
            bw.Write(pkt.MaxHealth);
        });

        public static EnemySpawnPacket ReadEnemySpawn(BinaryReader br) => new EnemySpawnPacket
        {
            NetEnemyId = br.ReadUInt32(),
            PrefabKey = br.ReadString(),
            Position = ReadVector3(br),
            Rotation = ReadQuaternion(br),
            MaxHealth = br.ReadInt32()
        };

        public static byte[] WriteEnemyBatch(List<EnemyStateItem> items, int start, int count) => Build(PacketType.EnemyBatchStateTick, bw =>
        {
            bw.Write((byte)count);
            for (int i = 0; i < count; i++)
            {
                var item = items[start + i];
                bw.Write(item.NetEnemyId);
                WriteVector3(bw, item.Position);
                bw.Write(item.Yaw);
                bw.Write(item.CurrentHealth);
                bw.Write(item.MaxHealth);
                bw.Write(item.TargetMode);
                bw.Write(item.TargetTankId);
                bw.Write(item.IsDead);
                bw.Write(item.IsChasing);
            }
        });

        public static List<EnemyStateItem> ReadEnemyBatch(BinaryReader br)
        {
            int count = br.ReadByte();
            var list = new List<EnemyStateItem>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new EnemyStateItem
                {
                    NetEnemyId = br.ReadUInt32(),
                    Position = ReadVector3(br),
                    Yaw = br.ReadSingle(),
                    CurrentHealth = br.ReadInt32(),
                    MaxHealth = br.ReadInt32(),
                    TargetMode = br.ReadByte(),
                    TargetTankId = br.ReadByte(),
                    IsDead = br.ReadBoolean(),
                    IsChasing = br.ReadBoolean()
                });
            }
            return list;
        }
    }
}
