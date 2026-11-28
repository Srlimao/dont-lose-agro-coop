using System.Collections.Generic;
using DLAMultiplayer.Features.Networking;
using UnityEngine;

namespace DLAMultiplayer.Features.CompanionSync
{
    public sealed class RemoteCompanionAvatar : MonoBehaviour
    {
        public byte OwnerPlayerId { get; private set; }
        public string OwnerDisplayName { get; private set; } = "Tank";
        public CompanionType Type { get; private set; }
        public int CurrentHp { get; private set; } = 100;
        public int MaxHp { get; private set; } = 100;
        public bool HasDied { get; private set; }

        private Animator _animator;
        private bool _hasSpeedParam;
        private bool _hasMotionSpeedParam;
        private bool _hasDeadParam;
        private int _deadParamHash;

        private Vector3 _targetPos;
        private float _targetYaw;
        private bool _hasTargetPose;

        private static readonly int AnimSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimMotionSpeed = Animator.StringToHash("MotionSpeed");

        private static GUIStyle _labelStyle;
        private static GUIStyle _shadowStyle;
        private static Texture2D _whiteTex;

        public void Initialize(byte ownerPlayerId, string ownerName, CompanionType type, Animator animator)
        {
            OwnerPlayerId = ownerPlayerId;
            if (!string.IsNullOrWhiteSpace(ownerName)) OwnerDisplayName = ownerName;
            Type = type;
            _animator = animator;
            CacheAnimatorParams();
        }

        public void ApplyState(CompanionStateItem item, string ownerName)
        {
            if (!string.IsNullOrWhiteSpace(ownerName)) OwnerDisplayName = ownerName;
            _targetPos = item.Position;
            _targetYaw = item.Yaw;
            if (!_hasTargetPose || Vector3.Distance(transform.position, _targetPos) > 8f)
            {
                transform.SetPositionAndRotation(_targetPos, Quaternion.Euler(0f, _targetYaw, 0f));
                _hasTargetPose = true;
            }

            CurrentHp = item.CurrentHp;
            MaxHp = item.MaxHp > 0 ? item.MaxHp : 100;
            HasDied = item.HasDied;

            if (_animator == null) return;
            if (_hasSpeedParam) _animator.SetFloat(AnimSpeed, item.MoveSpeed);
            if (_hasMotionSpeedParam) _animator.SetFloat(AnimMotionSpeed, item.MoveSpeed > 0.1f ? 1f : 0f);
            if (_hasDeadParam) _animator.SetBool(_deadParamHash, item.HasDied);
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
            Vector3 screen = cam.WorldToScreenPoint(transform.position + Vector3.up * 2.15f);
            if (screen.z <= 0f) return;

            EnsureGuiAssets();
            float sx = screen.x;
            float sy = Screen.height - screen.y;

            string text = $"{OwnerDisplayName}'s {Type}";
            var rect = new Rect(sx - 95f, sy - 24f, 190f, 18f);
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, _shadowStyle);
            GUI.Label(rect, text, _labelStyle);

            float barW = 72f;
            float barH = 6f;
            float bx = sx - barW * 0.5f;
            float by = sy - 7f;

            GUI.color = new Color(0.08f, 0.08f, 0.08f, 0.85f);
            GUI.DrawTexture(new Rect(bx - 1f, by - 1f, barW + 2f, barH + 2f), _whiteTex);

            float frac = MaxHp > 0 ? Mathf.Clamp01((float)CurrentHp / MaxHp) : 0f;
            GUI.color = HasDied ? Color.gray : new Color(0.35f, 0.90f, 0.55f, 1f);
            GUI.DrawTexture(new Rect(bx, by, barW * frac, barH), _whiteTex);
            GUI.color = Color.white;
        }

        private void CacheAnimatorParams()
        {
            if (_animator == null) return;
            foreach (var p in _animator.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Float)
                {
                    if (p.name == "Speed") _hasSpeedParam = true;
                    else if (p.name == "MotionSpeed") _hasMotionSpeedParam = true;
                }
                else if (p.type == AnimatorControllerParameterType.Bool && (p.name == "Dead" || p.name == "IsDead"))
                {
                    _hasDeadParam = true;
                    _deadParamHash = p.nameHash;
                }
            }
        }

        private static void EnsureGuiAssets()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_labelStyle != null) return;

            _labelStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 10, fontStyle = FontStyle.Bold };
            _labelStyle.normal.textColor = new Color(0.75f, 0.96f, 0.82f);

            _shadowStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 10, fontStyle = FontStyle.Bold };
            _shadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
        }
    }
}
