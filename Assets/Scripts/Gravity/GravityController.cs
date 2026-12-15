using System;
using GravityGame.Core;
using GravityGame.Data;
using UnityEngine;

namespace GravityGame.Gravity
{
    /// <summary>
    /// 空間全体の重力の向きを管理する。シーンに1つだけ置く。
    /// 1P は「上へ反転（床→天井）」だけ、2P は「下へ反転（天井→床）」だけができる（非対称重力操作）。
    /// </summary>
    public class GravityController : MonoBehaviour
    {
        /// <summary>シーンに1つだけあるこのコントローラー。無ければ null。</summary>
        public static GravityController Instance { get; private set; }

        [Header("設定")]
        [Tooltip("重力の調整値。未設定ならデフォルト値で動く。")]
        [SerializeField] private GravityConfig config;

        /// <summary>今の重力の向き。</summary>
        public GravityDirection CurrentDirection { get; private set; } = GravityDirection.Down;

        /// <summary>重力反転のクールタイムの残り秒数。</summary>
        public float CooldownRemaining { get; private set; }

        /// <summary>重力が変わったときに呼ばれる。引数は新しい重力の向き。</summary>
        public event Action<GravityDirection> OnGravityChanged;

        /// <summary>重力の強さ。</summary>
        public float GravityStrength => config.gravityStrength;

        /// <summary>落下（上昇）スピードの上限。</summary>
        public float MaxFallSpeed => config.maxFallSpeed;

        /// <summary>反転した瞬間に与える初速。</summary>
        public float FlipImpulse => config.flipImpulse;

        /// <summary>反転のクールタイム（秒）。</summary>
        public float FlipCooldown => config.flipCooldown;

        /// <summary>今の重力（加速度）。下向きなら (0, -強さ)、上向きなら (0, +強さ)。</summary>
        public Vector2 GravityVector => new Vector2(0f, (int)CurrentDirection * GravityStrength);

        /// <summary>クールタイムの残り割合（1 = 反転した直後、0 = 反転できる）。UI のバーにそのまま使える。</summary>
        public float CooldownNormalized
        {
            get
            {
                if (FlipCooldown <= 0f)
                {
                    return 0f;
                }
                return Mathf.Clamp01(CooldownRemaining / FlipCooldown);
            }
        }

        /// <summary>今「上へ反転」できるなら true（1P 用）。</summary>
        public bool CanFlipUp => CurrentDirection == GravityDirection.Down && CooldownRemaining <= 0f;

        /// <summary>今「下へ反転」できるなら true（2P 用）。</summary>
        public bool CanFlipDown => CurrentDirection == GravityDirection.Up && CooldownRemaining <= 0f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("GravityController がシーンに2つあります。後から来た方を削除します。");
                Destroy(gameObject);
                return;
            }

            Instance = this;

            // 設定忘れでも動くように、デフォルト値の設定を作っておく
            if (config == null)
            {
                Debug.LogWarning("GravityController に GravityConfig が設定されていません。デフォルト値を使います。");
                config = ScriptableObject.CreateInstance<GravityConfig>();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            // クールタイムを減らす
            if (CooldownRemaining > 0f)
            {
                CooldownRemaining = Mathf.Max(0f, CooldownRemaining - Time.deltaTime);
            }
        }

        /// <summary>
        /// 1P 専用：重力を上向きにする（下向きのときだけ成功）。
        /// </summary>
        /// <returns>反転できたら true。</returns>
        public bool RequestFlipUp()
        {
            if (!CanFlipUp)
            {
                return false;
            }

            SetDirection(GravityDirection.Up, true);
            return true;
        }

        /// <summary>
        /// 2P 専用：重力を下向きにする（上向きのときだけ成功）。
        /// </summary>
        /// <returns>反転できたら true。</returns>
        public bool RequestFlipDown()
        {
            if (!CanFlipDown)
            {
                return false;
            }

            SetDirection(GravityDirection.Down, true);
            return true;
        }

        /// <summary>
        /// プレイヤー番号に合った反転を試す。Player1 なら上へ、Player2 なら下へ。
        /// </summary>
        /// <returns>反転できたら true。</returns>
        public bool TryFlipByPlayer(PlayerId playerId)
        {
            if (playerId == PlayerId.Player1)
            {
                return RequestFlipUp();
            }
            return RequestFlipDown();
        }

        /// <summary>
        /// 重力を最初の下向きに戻す（リトライ時など）。クールタイムもリセットする。
        /// </summary>
        public void ResetGravity()
        {
            CooldownRemaining = 0f;
            if (CurrentDirection != GravityDirection.Down)
            {
                SetDirection(GravityDirection.Down, false);
            }
        }

        /// <summary>
        /// 重力の向きを変えてイベントを発火する。
        /// </summary>
        private void SetDirection(GravityDirection newDirection, bool startCooldown)
        {
            CurrentDirection = newDirection;
            if (startCooldown)
            {
                CooldownRemaining = FlipCooldown;
            }
            OnGravityChanged?.Invoke(newDirection);
        }
    }
}
