using System;
using GravityGame.Core;
using UnityEngine;

namespace GravityGame.Gravity
{
    /// <summary>
    /// GravityController の重力に従って動くようにするコンポーネント。
    /// プレイヤー・箱・瓦礫・崩れる壁など、重力反転で動くものに付ける。
    /// Unity 標準の重力は切って（gravityScale = 0）、このスクリプトで重力をかける。
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class GravityBody2D : MonoBehaviour
    {
        // GravityController がシーンに無いときに使う値
        private const float FallbackGravityStrength = 12f;
        private const float FallbackMaxFallSpeed = 14f;

        [Header("重力")]
        [Tooltip("重力を受けるかどうか。崩れる前の壁などは false にする。")]
        [SerializeField] private bool isGravityEnabled = true;

        [Tooltip("このオブジェクトだけの重力の倍率。1 で普通。")]
        [SerializeField] private float gravityMultiplier = 1f;

        /// <summary>重力反転が起きたときに呼ばれる（GravityController のイベントを中継する）。</summary>
        public event Action<GravityDirection> OnGravityFlipped;

        private Rigidbody2D rb;
        private bool isSubscribed;

        /// <summary>重力を受けているなら true。</summary>
        public bool IsGravityEnabled => isGravityEnabled;

        /// <summary>このオブジェクトだけの重力の倍率。</summary>
        public float GravityMultiplier
        {
            get => gravityMultiplier;
            set => gravityMultiplier = value;
        }

        /// <summary>今の重力の向き（GravityController が無ければ下向き）。</summary>
        public GravityDirection CurrentDirection
        {
            get
            {
                if (GravityController.Instance == null)
                {
                    return GravityDirection.Down;
                }
                return GravityController.Instance.CurrentDirection;
            }
        }

        /// <summary>今の「頭上」の向き。重力が下なら上（Vector2.up）、重力が上なら下（Vector2.down）。</summary>
        public Vector2 GravityUpDirection
        {
            get
            {
                if (CurrentDirection == GravityDirection.Down)
                {
                    return Vector2.up;
                }
                return Vector2.down;
            }
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f; // Unity 標準の重力は使わない
        }

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Start()
        {
            // OnEnable の時点で GravityController がまだ準備できていなかった場合に備えて、もう一度試す
            TrySubscribe();
        }

        private void OnDisable()
        {
            if (isSubscribed && GravityController.Instance != null)
            {
                GravityController.Instance.OnGravityChanged -= HandleGravityChanged;
            }
            isSubscribed = false;
        }

        private void FixedUpdate()
        {
            // 重力オフ、または物理で動かない状態（Kinematic など）なら何もしない
            if (!isGravityEnabled || rb.bodyType != RigidbodyType2D.Dynamic)
            {
                return;
            }

            Vector2 gravity;
            float maxFallSpeed;
            if (GravityController.Instance != null)
            {
                gravity = GravityController.Instance.GravityVector;
                maxFallSpeed = GravityController.Instance.MaxFallSpeed;
            }
            else
            {
                gravity = Vector2.down * FallbackGravityStrength;
                maxFallSpeed = FallbackMaxFallSpeed;
            }

            // 重力で加速する
            Vector2 velocity = rb.linearVelocity;
            velocity += gravity * gravityMultiplier * Time.fixedDeltaTime;

            // 上下のスピードが速くなりすぎないように制限する
            velocity.y = Mathf.Clamp(velocity.y, -maxFallSpeed, maxFallSpeed);

            rb.linearVelocity = velocity;
        }

        /// <summary>
        /// 重力を受けるかどうかを切り替える。
        /// </summary>
        public void SetGravityEnabled(bool enabled)
        {
            isGravityEnabled = enabled;
        }

        /// <summary>
        /// 今の重力の向きに進んでいるスピードを返す。
        /// 正の値なら「落ちている（重力の方向へ動いている）」、負の値なら「頭上へ動いている」。
        /// </summary>
        public float GetSpeedAlongGravity()
        {
            Vector2 gravityDirection = -GravityUpDirection;
            return Vector2.Dot(rb.linearVelocity, gravityDirection);
        }

        /// <summary>
        /// GravityController のイベントを購読する（二重に購読しないようにフラグで管理）。
        /// </summary>
        private void TrySubscribe()
        {
            if (isSubscribed || GravityController.Instance == null)
            {
                return;
            }

            GravityController.Instance.OnGravityChanged += HandleGravityChanged;
            isSubscribed = true;
        }

        /// <summary>
        /// 重力が反転したときの処理。新しい重力の方向へ軽く押して、床・天井から離れやすくする。
        /// </summary>
        private void HandleGravityChanged(GravityDirection newDirection)
        {
            if (isGravityEnabled && rb.bodyType == RigidbodyType2D.Dynamic && GravityController.Instance != null)
            {
                Vector2 newGravityDirection = new Vector2(0f, (int)newDirection);
                rb.linearVelocity += newGravityDirection * GravityController.Instance.FlipImpulse;
            }

            OnGravityFlipped?.Invoke(newDirection);
        }
    }
}
