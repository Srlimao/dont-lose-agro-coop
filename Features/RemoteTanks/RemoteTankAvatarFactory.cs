using System.Collections.Generic;
using System.Reflection;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DLAMultiplayer.Features.RemoteTanks
{
    public static class RemoteTankAvatarFactory
    {
        private static readonly FieldInfo ShieldConfigsField = AccessTools.Field(typeof(PlayerShieldManager), "_shieldConfigs");
        private static readonly FieldInfo MassCenterField = AccessTools.Field(typeof(PlayerManager), "_massCenter");

        public static RemoteTankAvatar Create(byte playerId, string displayName, ShieldType shield)
        {
            var localPlayer = GameManager.TryGetObject<PlayerTransform>();
            if (localPlayer == null || localPlayer.Transform == null) return null;

            var sandbox = new GameObject("_DLARemoteCloneSandbox");
            sandbox.SetActive(false);

            try
            {
                GameObject clone = Object.Instantiate(localPlayer.Transform.gameObject, sandbox.transform);
                clone.name = $"RemoteTank_P{playerId}";

                var shieldVisuals = ExtractShieldVisuals(clone);
                Transform massCenter = ExtractMassCenter(clone);
                Animator animator = clone.GetComponentInChildren<Animator>(true);

                StripSinglePlayerComponents(clone);

                var avatar = clone.AddComponent<RemoteTankAvatar>();
                avatar.Initialize(playerId, displayName, shield, massCenter, animator, shieldVisuals);

                clone.transform.SetParent(null, false);
                Vector3 spawnPos = localPlayer.Transform.position + new Vector3(1.8f * playerId, 0f, 0f);
                clone.transform.SetPositionAndRotation(spawnPos, localPlayer.Transform.rotation);
                clone.SetActive(true);

                DLAMultiplayerPlugin.Log?.LogInfo($"Spawned RemoteTankAvatar for P{playerId} ({displayName}, {shield})");
                return avatar;
            }
            finally
            {
                Object.Destroy(sandbox);
            }
        }

        private static Dictionary<ShieldType, (GameObject Shield, GameObject Weapon)> ExtractShieldVisuals(GameObject clone)
        {
            var map = new Dictionary<ShieldType, (GameObject, GameObject)>();
            var shieldMgr = clone.GetComponentInChildren<PlayerShieldManager>(true);
            if (shieldMgr == null || ShieldConfigsField == null) return map;

            if (ShieldConfigsField.GetValue(shieldMgr) is List<ShieldConfiguration> configs)
            {
                foreach (var cfg in configs)
                {
                    if (cfg?.Settings == null) continue;
                    GameObject sObj = cfg.Transform != null ? cfg.Transform.gameObject : null;
                    GameObject wObj = cfg.AccompanyingWeapon != null ? cfg.AccompanyingWeapon.gameObject : null;
                    map[cfg.Settings.Type] = (sObj, wObj);
                }
            }
            return map;
        }

        private static Transform ExtractMassCenter(GameObject clone)
        {
            var pm = clone.GetComponent<PlayerManager>();
            if (pm != null && MassCenterField != null) return MassCenterField.GetValue(pm) as Transform;
            return clone.transform;
        }

        private static void StripSinglePlayerComponents(GameObject clone)
        {
            var gameAsm = typeof(GameManager).Assembly;
            var components = clone.GetComponentsInChildren<Component>(true);

            // Pass 1: remove game MonoBehaviours first (e.g. ThirdPersonController requires PlayerInput)
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component c = components[i];
                if (c != null && c is MonoBehaviour && c.GetType().Assembly == gameAsm)
                {
                    Object.DestroyImmediate(c);
                }
            }

            // Pass 2: remove engine input/physics/audio components
            components = clone.GetComponentsInChildren<Component>(true);
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component c = components[i];
                if (c == null || c is Transform) continue;
                if (c is CharacterController || c is Rigidbody || c is AudioListener || c is PlayerInput)
                {
                    Object.DestroyImmediate(c);
                }
            }
        }
    }
}
