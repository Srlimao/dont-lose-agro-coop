using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DLAMultiplayer.Features.RemoteTanks
{
    public sealed class LocalTankStateBroadcaster : MonoBehaviour
    {
        private const float SendInterval = 0.05f;

        private float _accum;
        private Animator _cachedAnimator;
        private AnimatorControllerParameter[] _cachedBoolParams = new AnimatorControllerParameter[0];

        private static readonly int AnimSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimMotionSpeed = Animator.StringToHash("MotionSpeed");
        private static readonly int AnimVelX = Animator.StringToHash("VelocityX");
        private static readonly int AnimVelZ = Animator.StringToHash("VelocityZ");
        private static readonly int AnimAtkSpeed = Animator.StringToHash("AttackSpeed");
        private static readonly int AnimAtkIdx = Animator.StringToHash("AttackIndex");

        private GUIStyle _nameStyle;
        private GUIStyle _roleHostStyle;
        private GUIStyle _roleClientStyle;
        private GUIStyle _shadowStyle;

        private void Awake() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _cachedAnimator = null;
            _cachedBoolParams = new AnimatorControllerParameter[0];
        }

        private void Update()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsConnectedSession) return;
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;

            _accum += Time.unscaledDeltaTime;
            if (_accum < SendInterval) return;
            _accum = 0f;

            var pt = GameManager.TryGetObject<PlayerTransform>();
            if (pt == null || pt.Transform == null) return;

            EnsureAnimator(pt.Transform);

            var hpMgr = GameManager.TryGetObject<PlayerHealthManager>();
            var absPool = GameManager.TryGetObject<PlayerAbsorbPool>();
            var gsp = GameManager.TryGetObject<GameSettingsProvider>();

            var shield = gsp != null ? gsp.GetChosenShield() : ShieldType.Crusader;
            int hp = hpMgr != null ? hpMgr.CurrentHealth : 100;
            int maxHp = hpMgr != null ? hpMgr.MaxHealth : 100;
            int absorb = absPool != null ? absPool.CurrentAbsorb : 0;

            net.UpdateLocalVitalStats(shield, hp, maxHp);

            var pkt = new TankTransformAnimPacket
            {
                PlayerId = net.LocalPlayerId,
                Position = pt.Transform.position,
                Yaw = pt.Transform.eulerAngles.y,
                Speed = _cachedAnimator != null ? _cachedAnimator.GetFloat(AnimSpeed) : 0f,
                MotionSpeed = _cachedAnimator != null ? _cachedAnimator.GetFloat(AnimMotionSpeed) : 0f,
                VelocityX = _cachedAnimator != null ? _cachedAnimator.GetFloat(AnimVelX) : 0f,
                VelocityZ = _cachedAnimator != null ? _cachedAnimator.GetFloat(AnimVelZ) : 0f,
                AttackSpeed = _cachedAnimator != null ? _cachedAnimator.GetFloat(AnimAtkSpeed) : 1f,
                AttackIndex = _cachedAnimator != null ? _cachedAnimator.GetInteger(AnimAtkIdx) : 0,
                AnimBoolMask = PackBoolMask(),
                ChosenShield = shield,
                CurrentHp = hp,
                MaxHp = maxHp,
                CurrentAbsorb = absorb
            };

            net.Broadcast(PacketBinarySerializer.WriteTankTick(pkt), reliable: false);
        }

        private void OnGUI()
        {
            var net = NetworkSessionManager.Instance;
            if (net == null || !net.IsRunning) return;
            if (SceneManager.GetActiveScene().buildIndex == (int)SceneIndices.MainMenu) return;

            var pt = GameManager.TryGetObject<PlayerTransform>();
            Camera cam = Camera.main;
            if (pt == null || pt.Transform == null || cam == null) return;

            Vector3 anchor = (pt.MassCenter != null ? pt.MassCenter.position : pt.Transform.position) + Vector3.up * 1.15f;
            Vector3 screen = cam.WorldToScreenPoint(anchor);
            if (screen.z <= 0f) return;

            EnsureLabelStyles();
            float sx = screen.x;
            float sy = Screen.height - screen.y;
            var shield = GameManager.TryGetObject<GameSettingsProvider>()?.GetChosenShield() ?? ShieldType.Crusader;

            string roleText = NetworkSessionManager.FormatRoleTag(net.LocalPlayerId);
            DrawShadowLabel(new Rect(sx - 90f, sy - 42f, 180f, 18f), roleText, net.LocalPlayerId == 0 ? _roleHostStyle : _roleClientStyle);
            DrawShadowLabel(new Rect(sx - 100f, sy - 26f, 200f, 18f), $"{net.LocalDisplayName} [{shield}]", _nameStyle);
        }

        private void EnsureAnimator(Transform playerRoot)
        {
            if (_cachedAnimator != null) return;
            _cachedAnimator = playerRoot.GetComponentInChildren<Animator>();
            if (_cachedAnimator == null) return;

            var list = new List<AnimatorControllerParameter>();
            foreach (var p in _cachedAnimator.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Bool) list.Add(p);
            }
            _cachedBoolParams = list.ToArray();
        }

        private uint PackBoolMask()
        {
            if (_cachedAnimator == null) return 0u;
            uint mask = 0u;
            int count = Mathf.Min(_cachedBoolParams.Length, 32);
            for (int i = 0; i < count; i++)
            {
                if (_cachedAnimator.GetBool(_cachedBoolParams[i].nameHash)) mask |= (1u << i);
            }
            return mask;
        }

        private void DrawShadowLabel(Rect r, string text, GUIStyle style)
        {
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, _shadowStyle);
            GUI.Label(r, text, style);
        }

        private void EnsureLabelStyles()
        {
            if (_nameStyle != null) return;
            _nameStyle = CreateCenterStyle(Color.white);
            _roleHostStyle = CreateCenterStyle(new Color(0.98f, 0.80f, 0.30f));
            _roleClientStyle = CreateCenterStyle(new Color(0.42f, 0.84f, 1.0f));
            _shadowStyle = CreateCenterStyle(new Color(0f, 0f, 0f, 0.85f));
        }

        private static GUIStyle CreateCenterStyle(Color color)
        {
            var s = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11, fontStyle = FontStyle.Bold };
            s.normal.textColor = color;
            return s;
        }
    }
}
