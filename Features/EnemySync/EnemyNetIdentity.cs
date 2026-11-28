using UnityEngine;

namespace DLAMultiplayer.Features.EnemySync
{
    public sealed class EnemyNetIdentity : MonoBehaviour
    {
        public uint NetEnemyId;
        public string PrefabKey;
        public Vector3 NetTargetPos;
        public float NetTargetYaw;
        public bool HasNetPose;
    }
}
