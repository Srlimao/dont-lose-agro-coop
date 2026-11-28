using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using UnityEngine;

namespace DLAMultiplayer.Features.RemoteTanks
{
    public sealed class RemoteTankAvatar : MonoBehaviour
    {
        public byte PlayerId { get; private set; }
        public string DisplayName { get; private set; }
        public ShieldType ChosenShield { get; private set; }
        public int CurrentHp { get; private set; } = 100;
        public int MaxHp { get; private set; } = 100;
        public int CurrentAbsorb { get; private set; }
        public bool IsDead => CurrentHp <= 0;
        public Transform MassCenter { get; private set; }

        private Animator _animator;
        private AnimatorControllerParameter[] _boolParams = new AnimatorControllerParameter[0];
        private Dictionary<ShieldType, (GameObject Shield, GameObject Weapon)> _shieldVisuals;

        private Vector3 _targetPos;
        private float _targetYaw;
        private bool _hasTargetPose;

        private static readonly int AnimSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimMotionSpeed = Animator.StringToHash("MotionSpeed");
        private static readonly int AnimVelX = Animator.StringToHash("VelocityX");
        private static readonly int AnimVelZ = Animator.StringToHash("VelocityZ");
        private static readonly int AnimAtkSpeed = Animator.StringToHash("AttackSpeed");
        private static readonly int AnimAtkIdx = Animator.StringToHash("AttackIndex");

        private static GUIStyle _nameStyle;
        private static GUIStyle _roleHostStyle;
        private static GUIStyle _roleClientStyle;
        private static GUIStyle _shadowStyle;
        private static Texture2D _whiteTex;

        public void Initialize(
            byte playerId,
            string displayName,
            ShieldType shield,
            Transform massCenter,
            Animator animator,
            Dictionary<ShieldType, (GameObject Shield, GameObject Weapon)> shieldVisuals)
        {
            PlayerId = playerId;
            DisplayName = displayName;
            MassCenter = massCenter != null ? massCenter : transform;
            _animator = animator;
            _shieldVisuals = shieldVisuals;
            CacheBoolParams();
            ApplyShieldVisual(shield);
        }

        public void ApplyRosterInfo(string name, ShieldType shield, int hp, int maxHp)
        {
            if (!string.IsNullOrWhiteSpace(name)) DisplayName = name;
            CurrentHp = hp;
            MaxHp = maxHp > 0 ? maxHp : 100;
            ApplyShieldVisual(shield);
        }

        public void ApplyNetworkTick(TankTransformAnimPacket pkt)
        {
            _targetPos = pkt.Position;
            _targetYaw = pkt.Yaw;
            if (!_hasTargetPose || Vector3.Distance(transform.position, _targetPos) > 8f)
            {
                transform.SetPositionAndRotation(_targetPos, Quaternion.Euler(0f, _targetYaw, 0f));
                _hasTargetPose = true;
            }

            CurrentHp = pkt.CurrentHp;
            MaxHp = pkt.MaxHp > 0 ? pkt.MaxHp : 100;
            CurrentAbsorb = pkt.CurrentAbsorb;
            if (pkt.ChosenShield != ChosenShield) ApplyShieldVisual(pkt.ChosenShield);

            if (_animator == null) return;
            _animator.SetFloat(AnimSpeed, pkt.Speed);
            _animator.SetFloat(AnimMotionSpeed, pkt.MotionSpeed);
            _animator.SetFloat(AnimVelX, pkt.VelocityX);
            _animator.SetFloat(AnimVelZ, pkt.VelocityZ);
            _animator.SetFloat(AnimAtkSpeed, pkt.AttackSpeed);
            _animator.SetInteger(AnimAtkIdx, pkt.AttackIndex);

            int count = Mathf.Min(_boolParams.Length, 32);
            for (int i = 0; i < count; i++)
            {
                bool val = (pkt.AnimBoolMask & (1u << i)) != 0;
                _animator.SetBool(_boolParams[i].nameHash, val);
            }
        }

        private void Update()
        {
            if (!_hasTargetPose) return;
            float t = Mathf.Clamp01(15f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, _targetPos, t);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _targetYaw, 0f), t);
        }

        private void OnGUI()
        {
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 world = (MassCenter != null ? MassCenter.position : transform.position) + Vector3.up * 1.15f;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0f) return;

            EnsureGuiAssets();
            float sx = screen.x;
            float sy = Screen.height - screen.y;

            string roleText = NetworkSessionManager.FormatRoleTag(PlayerId);
            DrawShadowLabel(new Rect(sx - 90f, sy - 48f, 180f, 18f), roleText, PlayerId == 0 ? _roleHostStyle : _roleClientStyle);
            DrawShadowLabel(new Rect(sx - 100f, sy - 32f, 200f, 18f), $"{DisplayName} [{ChosenShield}]", _nameStyle);

            float barW = 92f;
            float barH = 8f;
            float bx = sx - barW * 0.5f;
            float by = sy - 14f;

            GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
            GUI.DrawTexture(new Rect(bx - 1f, by - 1f, barW + 2f, barH + 2f), _whiteTex);

            float frac = MaxHp > 0 ? Mathf.Clamp01((float)CurrentHp / MaxHp) : 0f;
            GUI.color = IsDead ? Color.gray : new Color(0.20f, 0.85f, 0.35f, 1f);
            GUI.DrawTexture(new Rect(bx, by, barW * frac, barH), _whiteTex);

            if (CurrentAbsorb > 0 && MaxHp > 0)
            {
                float absFrac = Mathf.Clamp01((float)CurrentAbsorb / MaxHp);
                GUI.color = new Color(0.35f, 0.85f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(bx, by - 3f, barW * absFrac, 3f), _whiteTex);
            }
            GUI.color = Color.white;
        }

        private void CacheBoolParams()
        {
            if (_animator == null) return;
            var list = new List<AnimatorControllerParameter>();
            foreach (var p in _animator.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Bool) list.Add(p);
            }
            _boolParams = list.ToArray();
        }

        private void ApplyShieldVisual(ShieldType shield)
        {
            ChosenShield = shield;
            if (_shieldVisuals == null) return;
            foreach (var kv in _shieldVisuals)
            {
                bool active = kv.Key == shield;
                if (kv.Value.Shield != null) kv.Value.Shield.SetActive(active);
                if (kv.Value.Weapon != null) kv.Value.Weapon.SetActive(active);
            }
        }

        private static void DrawShadowLabel(Rect r, string text, GUIStyle style)
        {
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, _shadowStyle);
            GUI.Label(r, text, style);
        }

        private static void EnsureGuiAssets()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1);
                _whiteTex.hideFlags = HideFlags.HideAndDontSave;
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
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
