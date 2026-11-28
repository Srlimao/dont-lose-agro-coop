using System.Reflection;
using HarmonyLib;
using StarterAssets;
using UnityEngine;

namespace DLAMultiplayer.Features.RunLifecycle
{
    internal static class LocalTankReviveRestorer
    {
        private static readonly FieldInfo HealthMgrDiedField = AccessTools.Field(typeof(PlayerHealthManager), "_hasDied");
        private static readonly FieldInfo ControllerDiedField = AccessTools.Field(typeof(ThirdPersonController), "_playerDied");
        private static readonly FieldInfo AttackDiedField = AccessTools.Field(typeof(PlayerAttack), "_playerDied");
        private static readonly FieldInfo HudHealthDiedField = AccessTools.Field(typeof(PlayerHealth), "_hasDied");
        private static readonly MethodInfo HudUpdateHealthMethod = AccessTools.Method(typeof(PlayerHealth), "UpdateHealth");
        private static readonly FieldInfo OverheadDiedField = AccessTools.Field(typeof(PlayerOverheadHealthBar), "_hasDied");
        private static readonly MethodInfo OverheadHealthChangedMethod = AccessTools.Method(typeof(PlayerOverheadHealthBar), "HealthChanged");
        private static readonly MethodInfo ConditionStateChangedMethod = AccessTools.Method(typeof(AbilityConditionManager), "EvaluatorStateChanged");

        private static readonly int AnimDeath = Animator.StringToHash("Death");

        public static void ReviveLocalTank(float healFraction = 0.5f)
        {
            var hpMgr = GameManager.TryGetObject<PlayerHealthManager>();
            if (hpMgr == null) return;

            HealthMgrDiedField?.SetValue(hpMgr, false);

            int healAmount = Mathf.Max(1, Mathf.RoundToInt(hpMgr.MaxHealth * Mathf.Clamp01(healFraction)));
            RunLifecycleCoordinator.AllowReviveHeal = true;
            try
            {
                hpMgr.Heal(healAmount);
            }
            finally
            {
                RunLifecycleCoordinator.AllowReviveHeal = false;
            }

            var pt = GameManager.TryGetObject<PlayerTransform>();
            var anim = pt != null && pt.Transform != null ? pt.Transform.GetComponentInChildren<Animator>() : null;
            if (anim != null) anim.SetBool(AnimDeath, false);

            var controller = GameManager.TryGetObject<ThirdPersonController>();
            if (controller != null) ControllerDiedField?.SetValue(controller, false);

            if (GameManager.TryGetObject<IPlayerAttack>() is PlayerAttack attack)
            {
                AttackDiedField?.SetValue(attack, false);
            }

            var hudHealth = Object.FindObjectOfType<PlayerHealth>();
            if (hudHealth != null)
            {
                HudHealthDiedField?.SetValue(hudHealth, false);
                HudUpdateHealthMethod?.Invoke(hudHealth, new object[] { hpMgr.CurrentHealth });
            }

            var overhead = Object.FindObjectOfType<PlayerOverheadHealthBar>();
            if (overhead != null)
            {
                OverheadDiedField?.SetValue(overhead, false);
                OverheadHealthChangedMethod?.Invoke(overhead, new object[] { hpMgr.CurrentHealth });
            }

            var condMgr = GameManager.TryGetObject<AbilityConditionManager>();
            if (condMgr != null)
            {
                ConditionStateChangedMethod?.Invoke(condMgr, new object[] { AbilityConditionType.RequiresPlayerAlive, true });
            }
        }
    }
}
