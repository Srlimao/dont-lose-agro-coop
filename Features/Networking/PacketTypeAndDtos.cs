using System.Collections.Generic;
using UnityEngine;

namespace DLAMultiplayer.Features.Networking
{
    public enum PacketType : byte
    {
        HandshakeHello = 1,
        HandshakeWelcome = 2,
        LobbyRosterSync = 3,
        ClientLobbyUpdate = 4,

        SceneTransitionCommand = 10,
        SceneLoadedAck = 11,

        TankTransformAnimTick = 20,
        TankCombatAction = 21,

        EnemySpawnSnapshot = 30,
        EnemyBatchStateTick = 31,
        EnemyDeathNotice = 32,
        EnemyAttackTank = 33,
        CompanionStateTick = 34,

        GroupLevelUpStart = 40,
        PlayerUpgradeReady = 41,
        GroupLevelUpRelease = 42,

        RunXpProgressSync = 50,
        TankDownedNotice = 51,
        TankReviveProgress = 52,
        TankReviveComplete = 53,
        RunEndedSummary = 54
    }

    public enum CombatActionKind : byte
    {
        Damage = 1,
        ThreatOnly = 2,
        Taunt = 3,
        Pull = 4,
        Knockdown = 5,
        Interrupt = 6,
        HealThreat = 7,
        ProtectThreat = 8,
        CompanionDamage = 9
    }

    public struct RosterPeerInfo
    {
        public byte PlayerId;
        public string PeerKey;
        public string DisplayName;
        public ShieldType ChosenShield;
        public int CurrentHp;
        public int MaxHp;
    }

    public struct SceneTransitionPacket
    {
        public int SceneBuildIndex;
        public GameMode GameMode;
        public GameDifficulty Difficulty;
        public List<CompanionType> PartyCompanions;
        public int RandomSeed;
    }

    public struct TankTransformAnimPacket
    {
        public byte PlayerId;
        public Vector3 Position;
        public float Yaw;
        public float Speed;
        public float MotionSpeed;
        public float VelocityX;
        public float VelocityZ;
        public float AttackSpeed;
        public int AttackIndex;
        public uint AnimBoolMask;
        public ShieldType ChosenShield;
        public int CurrentHp;
        public int MaxHp;
        public int CurrentAbsorb;
    }

    public struct TankCombatActionPacket
    {
        public byte PlayerId;
        public CombatActionKind Kind;
        public uint NetEnemyId;
        public int Damage;
        public float ThreatAmount;
        public string AbilityName;
        public Vector3 VectorParam;
        public float FloatParam;
    }

    public struct EnemySpawnPacket
    {
        public uint NetEnemyId;
        public string PrefabKey;
        public Vector3 Position;
        public Quaternion Rotation;
        public int MaxHealth;
    }

    public struct EnemyStateItem
    {
        public uint NetEnemyId;
        public Vector3 Position;
        public float Yaw;
        public int CurrentHealth;
        public int MaxHealth;
        public byte TargetMode; // 0 = Player/Tank, 1 = Companion
        public byte TargetTankId;
        public bool IsDead;
        public bool IsChasing;
    }

    public struct EnemyAttackTankPacket
    {
        public uint NetEnemyId;
        public byte TargetTankId;
        public int DamageAmount;
        public bool Blockable;
        public bool Dodgeable;
    }

    public struct CompanionStateItem
    {
        public byte OwnerPlayerId;
        public CompanionType Type;
        public Vector3 Position;
        public float Yaw;
        public float MoveSpeed;
        public int CurrentHp;
        public int MaxHp;
        public bool HasDied;
    }
}
