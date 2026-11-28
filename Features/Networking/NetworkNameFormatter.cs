using Steamworks;
using UnityEngine;

namespace DLAMultiplayer.Features.Networking
{
    internal static class NetworkNameFormatter
    {
        public static string FormatRoleTag(byte playerId) => playerId == 0 ? "Host #1" : $"Client #{playerId + 1}";

        public static string ClampName(string raw)
        {
            string trimmed = raw?.Trim() ?? string.Empty;
            return trimmed.Length > 24 ? trimmed.Substring(0, 24) : trimmed;
        }

        public static string ResolveDefaultName()
        {
            if (SteamManager.Initialized)
            {
                string persona = SteamFriends.GetPersonaName();
                if (!string.IsNullOrWhiteSpace(persona)) return ClampName(persona);
            }
            return $"Tank-{Random.Range(10, 99)}";
        }
    }
}
