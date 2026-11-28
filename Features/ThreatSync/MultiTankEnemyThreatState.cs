using System.Collections.Generic;
using UnityEngine;

namespace DLAMultiplayer.Features.ThreatSync
{
    public sealed class MultiTankEnemyThreatState
    {
        private readonly Dictionary<byte, Queue<(float Time, float Amount)>> _tankQueues
            = new Dictionary<byte, Queue<(float Time, float Amount)>>();

        private readonly Dictionary<byte, float> _tankSums = new Dictionary<byte, float>();

        public byte ActiveTankPlayerId;
        public float TauntLockUntil;

        public void AddThreat(byte playerId, float now, float amount)
        {
            if (amount <= 0f) return;
            if (!_tankQueues.TryGetValue(playerId, out var q))
            {
                q = new Queue<(float, float)>();
                _tankQueues[playerId] = q;
                _tankSums[playerId] = 0f;
            }
            q.Enqueue((now, amount));
            _tankSums[playerId] += amount;
        }

        public void SetThreat(byte playerId, float now, float amount)
        {
            if (!_tankQueues.TryGetValue(playerId, out var q))
            {
                q = new Queue<(float, float)>();
                _tankQueues[playerId] = q;
            }
            q.Clear();
            q.Enqueue((now, amount));
            _tankSums[playerId] = amount;
        }

        public float GetEffective(byte playerId, float cutoff)
        {
            if (!_tankQueues.TryGetValue(playerId, out var q)) return 0f;
            float sum = _tankSums[playerId];
            while (q.Count > 0 && q.Peek().Time < cutoff)
            {
                sum -= q.Dequeue().Amount;
            }
            if (q.Count == 0) sum = 0f;
            sum = Mathf.Max(sum, 0f);
            _tankSums[playerId] = sum;
            return sum;
        }

        public float GetHighestAcrossAllTanks(float cutoff)
        {
            float max = 0f;
            foreach (byte id in new List<byte>(_tankQueues.Keys))
            {
                float v = GetEffective(id, cutoff);
                if (v > max) max = v;
            }
            return max;
        }
    }
}
