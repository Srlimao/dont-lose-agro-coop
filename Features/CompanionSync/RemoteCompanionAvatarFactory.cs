using System.Collections.Generic;
using System.Reflection;
using DLAMultiplayer.PluginBootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace DLAMultiplayer.Features.CompanionSync
{
    public static class RemoteCompanionAvatarFactory
    {
        private static readonly FieldInfo ConfigsField = AccessTools.Field(typeof(CompanionManager), "_configs");

        public static RemoteCompanionAvatar Create(byte ownerPlayerId, string ownerName, CompanionType type, Vector3 spawnPos, Quaternion spawnRot)
        {
            var cm = GameManager.TryGetObject<CompanionManager>();
            if (cm == null || ConfigsField == null) return null;
            if (!(ConfigsField.GetValue(cm) is List<CompanionConfig> configs)) return null;

            GameObject prefab = null;
            foreach (var cfg in configs)
            {
                if (cfg != null && cfg.Type == type && cfg.Prefab != null)
                {
                    prefab = cfg.Prefab;
                    break;
                }
            }
            if (prefab == null) return null;

            var sandbox = new GameObject("_DLARemoteCompanionSandbox");
            sandbox.SetActive(false);
            try
            {
                GameObject clone = Object.Instantiate(prefab, sandbox.transform);
                clone.name = $"RemoteCompanion_P{ownerPlayerId}_{type}";

                StripComponents(clone);

                Animator animator = clone.GetComponentInChildren<Animator>(true);
                var avatar = clone.AddComponent<RemoteCompanionAvatar>();
                avatar.Initialize(ownerPlayerId, ownerName, type, animator);

                clone.transform.SetParent(null, false);
                clone.transform.SetPositionAndRotation(spawnPos, spawnRot);
                clone.SetActive(true);

                DLAMultiplayerPlugin.Log?.LogInfo($"Spawned RemoteCompanionAvatar for P{ownerPlayerId} ({ownerName}, {type})");
                return avatar;
            }
            finally
            {
                Object.Destroy(sandbox);
            }
        }

        private static void StripComponents(GameObject clone)
        {
            var gameAsm = typeof(GameManager).Assembly;

            // Remove game MonoBehaviours first to avoid RequireComponent conflicts
            var components = clone.GetComponentsInChildren<Component>(true);
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component c = components[i];
                if (c != null && c is MonoBehaviour && c.GetType().Assembly == gameAsm)
                {
                    Object.DestroyImmediate(c);
                }
            }

            // Remove world-space UI canvases
            var canvases = clone.GetComponentsInChildren<Canvas>(true);
            for (int i = canvases.Length - 1; i >= 0; i--)
            {
                Canvas canvas = canvases[i];
                if (canvas == null) continue;
                if (canvas.gameObject != clone) Object.DestroyImmediate(canvas.gameObject);
                else Object.DestroyImmediate(canvas);
            }

            // Remove navigation, physics, colliders, and audio listeners
            components = clone.GetComponentsInChildren<Component>(true);
            for (int i = components.Length - 1; i >= 0; i--)
            {
                Component c = components[i];
                if (c == null || c is Transform) continue;
                if (c is NavMeshAgent || c is CharacterController || c is Rigidbody || c is AudioListener || c is Collider)
                {
                    Object.DestroyImmediate(c);
                }
            }
        }
    }
}
