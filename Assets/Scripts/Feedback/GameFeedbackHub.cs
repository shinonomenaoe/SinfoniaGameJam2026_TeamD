using System;
using System.Collections.Generic;
using GravityGame.Boss;
using GravityGame.Core;
using GravityGame.Enemies;
using GravityGame.Gimmicks;
using GravityGame.Gravity;
using GravityGame.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Audio;

namespace GravityGame.Feedback
{
    /// <summary>
    /// ゲーム中の出来事（重力反転・射撃・被弾・圧殺・撃破など）に合わせて、
    /// 効果音（SE）・エフェクト（VFX）・画面揺れ・ヒットストップを鳴らす。
    /// Inspector に素材を差し込むだけで演出が付く。未設定の素材は鳴らさない（エラーにならない）。
    /// </summary>
    public class GameFeedbackHub : MonoBehaviour
    {
        // PlaySe で音量の倍率を省略したときの値（等倍）
        private const float DefaultVolumeScale = 1f;

        [Header("再生に使うもの")]
        [Tooltip("SE を鳴らす AudioSource。未設定ならこのオブジェクトから探し、無ければ自動で追加する。")]
        [SerializeField] private AudioSource _seAudioSource;
        [SerializeField] private AudioMixerGroup _seMixerGroup;

        [Tooltip("画面揺れを起こす CinemachineImpulseSource（CinemachineCamera 側に CinemachineImpulseListener が必要）。未設定なら揺らさない。")]
        [SerializeField] private CinemachineImpulseSource _impulseSource;

        [Tooltip("SE 全体の音量。")]
        [Range(0f, 1f)]
        [SerializeField] private float _seVolume = 1f;

        [Header("SE（どれも任意）")]
        [Tooltip("重力反転したとき。")]
        [SerializeField] private AudioClip _gravityFlipSe;

        [Tooltip("通常弾を撃ったとき。")]
        [SerializeField] private AudioClip _normalShotSe;

        [Tooltip("溜め弾を撃ったとき。")]
        [SerializeField] private AudioClip _chargeShotSe;

        [Tooltip("プレイヤーがダメージを受けたとき。")]
        [SerializeField] private AudioClip _playerDamageSe;

        [Tooltip("敵を弾で倒したとき。")]
        [SerializeField] private AudioClip _enemyDefeatSe;

        [Tooltip("箱などで押し潰したとき。")]
        [SerializeField] private AudioClip _crushSe;

        [Tooltip("1回の落下で2体以上まとめて押し潰したとき。")]
        [SerializeField] private AudioClip _multiCrushSe;

        [Tooltip("崩れる壁が崩れたとき。")]
        [SerializeField] private AudioClip _wallCollapseSe;

        [Tooltip("ボスがダメージを受けたとき。")]
        [SerializeField] private AudioClip _bossDamageSe;

        [Tooltip("ボスを倒したとき。")]
        [SerializeField] private AudioClip _bossDefeatSe;

        [Header("VFX（どれも任意）")]
        [Tooltip("押し潰した場所に出すエフェクト。")]
        [SerializeField] private GameObject _crushVfxPrefab;

        [Tooltip("敵を弾で倒した場所に出すエフェクト。")]
        [SerializeField] private GameObject _enemyDefeatVfxPrefab;

        [Tooltip("壁が崩れた場所に出すエフェクト。")]
        [SerializeField] private GameObject _wallCollapseVfxPrefab;

        [Tooltip("ボスを倒した場所に出すエフェクト。")]
        [SerializeField] private GameObject _bossDefeatVfxPrefab;

        [Tooltip("エフェクトが自動で消えるまでの秒数。")]
        [SerializeField] private float _vfxLifeTime = 2.0f;

        [Header("画面揺れの強さ（0 で揺らさない）")]
        [Tooltip("押し潰したとき。")]
        [SerializeField] private float _crushShakeForce = 0.6f;

        [Tooltip("まとめて押し潰したとき。")]
        [SerializeField] private float _multiCrushShakeForce = 1.2f;

        [Tooltip("プレイヤーがダメージを受けたとき。")]
        [SerializeField] private float _playerDamageShakeForce = 0.4f;

        [Tooltip("壁が崩れたとき。")]
        [SerializeField] private float _wallCollapseShakeForce = 0.5f;

        [Tooltip("ボスがダメージを受けたとき。")]
        [SerializeField] private float _bossDamageShakeForce = 0.2f;

        [Tooltip("ボスを倒したとき。")]
        [SerializeField] private float _bossDefeatShakeForce = 2.0f;

        [Header("ヒットストップの長さ（実時間の秒、0 で止めない）")]
        [Tooltip("押し潰したとき。")]
        [SerializeField] private float _crushHitStop = 0.06f;

        [Tooltip("まとめて押し潰したとき。")]
        [SerializeField] private float _multiCrushHitStop = 0.12f;

        [Tooltip("プレイヤーがダメージを受けたとき。")]
        [SerializeField] private float _playerDamageHitStop = 0.05f;

        [Tooltip("ボスを倒したとき。")]
        [SerializeField] private float _bossDefeatHitStop = 0.4f;

        [Tooltip("ヒットストップ中の時間の速さ（0 で完全停止）。")]
        [Range(0f, 1f)]
        [SerializeField] private float _hitStopTimeScale = 0.05f;

        // ---- 購読中の相手（OnDisable で全部解除するために覚えておく） ----
        private GravityController _subscribedGravity;
        private InGameManager _subscribedManager;
        private readonly List<PlayerController> _subscribedPlayers = new List<PlayerController>();
        private readonly List<GravityObjectBase> _subscribedGravityObjects = new List<GravityObjectBase>();
        private readonly List<GravityCrate> _subscribedCrates = new List<GravityCrate>();
        private readonly List<BossController> _subscribedBosses = new List<BossController>();

        // 壁の OnCollapsed は「どの壁か」を教えてくれないので、壁ごとに専用の処理を作って覚えておく
        private readonly Dictionary<BreakableWall, Action> _wallCollapseHandlers =
            new Dictionary<BreakableWall, Action>();

        private bool _isSubscribed;
        private bool _hasStarted;
        private bool _hasWarnedNoImpulse;

        private void Awake()
        {
            if (_seAudioSource == null)
            {
                _seAudioSource = GetComponent<AudioSource>();
            }
            if (_seAudioSource == null)
            {
                _seAudioSource = gameObject.AddComponent<AudioSource>();
                _seAudioSource.playOnAwake = false;
            }

            if (_seMixerGroup != null)
            {
                _seAudioSource.outputAudioMixerGroup = _seMixerGroup;
            }
        }

        private void OnEnable()
        {
            // 初回は Start で購読する（ほかのスクリプトの Awake が終わってから探すため）
            if (_hasStarted)
            {
                SubscribeAll();
            }
        }

        private void Start()
        {
            SubscribeAll();
            _hasStarted = true;
        }

        private void OnDisable()
        {
            UnsubscribeAll();
        }

        // =====================================================================
        // 外から直接呼べる公開メソッド
        // =====================================================================

        /// <summary>
        /// SE を1回鳴らす。clip が null なら何もしない。
        /// </summary>
        /// <param name="clip">鳴らす音。</param>
        /// <param name="volumeScale">音量の倍率（_seVolume にかけ算する）。</param>
        public void PlaySe(AudioClip clip, float volumeScale = DefaultVolumeScale)
        {
            if (clip == null || _seAudioSource == null)
            {
                return;
            }
            _seAudioSource.PlayOneShot(clip, _seVolume * volumeScale);
        }

        /// <summary>
        /// エフェクトを出して、_vfxLifeTime 秒後に消す。prefab が null なら何もしない。
        /// </summary>
        /// <param name="prefab">出すエフェクトのプレハブ。</param>
        /// <param name="position">出す位置。</param>
        /// <returns>出したエフェクト。出さなかったら null。</returns>
        public GameObject SpawnVfx(GameObject prefab, Vector3 position)
        {
            if (prefab == null)
            {
                return null;
            }

            GameObject vfx = Instantiate(prefab, position, Quaternion.identity);
            Destroy(vfx, _vfxLifeTime);
            return vfx;
        }

        /// <summary>
        /// 画面を揺らす。_impulseSource が未設定、または force が 0 以下なら何もしない。
        /// </summary>
        /// <param name="force">揺れの強さ。</param>
        public void TriggerShake(float force)
        {
            if (force <= 0f)
            {
                return;
            }
            if (_impulseSource == null)
            {
                if (!_hasWarnedNoImpulse)
                {
                    Debug.LogWarning($"{name}: CinemachineImpulseSource が設定されていないため、画面は揺れません。");
                    _hasWarnedNoImpulse = true;
                }
                return;
            }
            _impulseSource.GenerateImpulseWithForce(force);
        }

        /// <summary>
        /// ヒットストップを起こす。HitStopManager がシーンに無ければ自動で作る。
        /// </summary>
        /// <param name="duration">止める長さ（実時間の秒）。0 以下なら何もしない。</param>
        public void TriggerHitStop(float duration)
        {
            if (duration <= 0f)
            {
                return;
            }

            if (HitStopManager.Instance == null)
            {
                GameObject managerObject = new GameObject("HitStopManager");
                managerObject.AddComponent<HitStopManager>();
            }
            HitStopManager.Instance.TriggerHitStop(duration, _hitStopTimeScale);
        }

        /// <summary>
        /// 後から生まれた重力ギミック（ボスが出した瓦礫など）の演出も鳴るように登録する。
        /// </summary>
        public void RegisterGravityObject(GravityObjectBase gravityObject)
        {
            if (gravityObject == null || _subscribedGravityObjects.Contains(gravityObject))
            {
                return;
            }

            gravityObject.OnCrushedTarget += HandleCrushedTarget;
            _subscribedGravityObjects.Add(gravityObject);

            GravityCrate crate = gravityObject as GravityCrate;
            if (crate != null)
            {
                crate.OnMultiCrush += HandleMultiCrush;
                _subscribedCrates.Add(crate);
            }

            BreakableWall wall = gravityObject as BreakableWall;
            if (wall != null && !_wallCollapseHandlers.ContainsKey(wall))
            {
                // どの壁が崩れたか分かるように、壁ごとの処理を作る
                Action handler = () => HandleWallCollapsed(wall);
                wall.OnCollapsed += handler;
                _wallCollapseHandlers.Add(wall, handler);
            }
        }

        // =====================================================================
        // 購読
        // =====================================================================

        /// <summary>シーン内の対象を探して、すべてのイベントを購読する。</summary>
        private void SubscribeAll()
        {
            if (_isSubscribed)
            {
                return;
            }
            _isSubscribed = true;

            // 重力
            _subscribedGravity = GravityController.Instance;
            if (_subscribedGravity != null)
            {
                _subscribedGravity.OnGravityChanged += HandleGravityChanged;
            }

            // チーム共有HP（被弾の演出はここから1回だけ鳴らす）
            _subscribedManager = InGameManager.Instance;
            if (_subscribedManager != null)
            {
                _subscribedManager.OnTeamDamaged += HandleTeamDamaged;
            }

            // プレイヤー（射撃だけ。被弾は上の OnTeamDamaged で受け取る）
            PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
            foreach (PlayerController player in players)
            {
                player.OnShotFired += HandleShotFired;
                _subscribedPlayers.Add(player);
            }

            // 重力ギミック（箱・瓦礫・崩れる壁）
            GravityObjectBase[] gravityObjects = FindObjectsByType<GravityObjectBase>(FindObjectsSortMode.None);
            foreach (GravityObjectBase gravityObject in gravityObjects)
            {
                RegisterGravityObject(gravityObject);
            }

            // ボス
            BossController[] bosses = FindObjectsByType<BossController>(FindObjectsSortMode.None);
            foreach (BossController boss in bosses)
            {
                boss.OnDamaged += HandleBossDamaged;
                boss.OnDefeated += HandleBossDefeated;
                boss.OnObjectSpawned += HandleBossSpawnedObject;
                _subscribedBosses.Add(boss);
            }

            // 敵（どの敵が倒れても呼ばれる static イベント）
            EnemyController.OnAnyEnemyDefeated += HandleEnemyDefeated;
            FlyingShooterEnemy.OnAnyFlyingEnemyDefeated += HandleFlyingDefeated;
            SwarmSerpentCore.OnCoreDefeated += HandleEnemyDefeated;
        }

        /// <summary>すべてのイベントの購読を解除する。</summary>
        private void UnsubscribeAll()
        {
            if (!_isSubscribed)
            {
                return;
            }
            _isSubscribed = false;

            // ※ リストに入っているのは購読したときに見つけたオブジェクト。
            //   もう Destroy されていても、C# のイベントの解除はそのまま安全にできる。
            if (_subscribedGravity != null)
            {
                _subscribedGravity.OnGravityChanged -= HandleGravityChanged;
            }
            _subscribedGravity = null;

            if (_subscribedManager != null)
            {
                _subscribedManager.OnTeamDamaged -= HandleTeamDamaged;
            }
            _subscribedManager = null;

            foreach (PlayerController player in _subscribedPlayers)
            {
                player.OnShotFired -= HandleShotFired;
            }
            _subscribedPlayers.Clear();

            foreach (GravityObjectBase gravityObject in _subscribedGravityObjects)
            {
                gravityObject.OnCrushedTarget -= HandleCrushedTarget;
            }
            _subscribedGravityObjects.Clear();

            foreach (GravityCrate crate in _subscribedCrates)
            {
                crate.OnMultiCrush -= HandleMultiCrush;
            }
            _subscribedCrates.Clear();

            foreach (KeyValuePair<BreakableWall, Action> pair in _wallCollapseHandlers)
            {
                pair.Key.OnCollapsed -= pair.Value;
            }
            _wallCollapseHandlers.Clear();

            foreach (BossController boss in _subscribedBosses)
            {
                boss.OnDamaged -= HandleBossDamaged;
                boss.OnDefeated -= HandleBossDefeated;
                boss.OnObjectSpawned -= HandleBossSpawnedObject;
            }
            _subscribedBosses.Clear();

            EnemyController.OnAnyEnemyDefeated -= HandleEnemyDefeated;
            FlyingShooterEnemy.OnAnyFlyingEnemyDefeated -= HandleFlyingDefeated;
            SwarmSerpentCore.OnCoreDefeated -= HandleEnemyDefeated;
        }

        // =====================================================================
        // イベントを受け取ったときの演出
        // =====================================================================

        private void HandleGravityChanged(GravityDirection newDirection)
        {
            PlaySe(_gravityFlipSe);
        }

        private void HandleShotFired(bool isCharged)
        {
            PlaySe(isCharged ? _chargeShotSe : _normalShotSe);
        }

        /// <summary>
        /// チーム（1P か 2P）がダメージを受けたとき。
        /// HP は共有なので、2人分の HP 変化ではなくこのイベントで1回だけ演出を鳴らす。
        /// </summary>
        private void HandleTeamDamaged(PlayerId damagedPlayer, int amount)
        {
            PlaySe(_playerDamageSe);
            TriggerShake(_playerDamageShakeForce);
            TriggerHitStop(_playerDamageHitStop);
        }

        private void HandleCrushedTarget(GameObject target)
        {
            // Fatal hits already emitted feedback inside TakeDamage.
            IDamageable victim = target != null ? target.GetComponentInParent<IDamageable>(true) : null;
            if ((victim is EnemyController || victim is FlyingShooterEnemy || victim is SwarmSerpentCore)
                && !victim.IsAlive)
            {
                return;
            }

            PlayCrushFeedback(target);
        }

        private void PlayCrushFeedback(GameObject target)
        {
            PlaySe(_crushSe);
            if (target != null)
            {
                SpawnVfx(_crushVfxPrefab, target.transform.position);
            }
            TriggerShake(_crushShakeForce);
            TriggerHitStop(_crushHitStop);
        }

        private void HandleMultiCrush(int crushCount)
        {
            PlaySe(_multiCrushSe);
            TriggerShake(_multiCrushShakeForce);
            TriggerHitStop(_multiCrushHitStop);
        }

        private void HandleWallCollapsed(BreakableWall wall)
        {
            PlaySe(_wallCollapseSe);
            if (wall != null)
            {
                SpawnVfx(_wallCollapseVfxPrefab, wall.transform.position);
            }
            TriggerShake(_wallCollapseShakeForce);
        }

        private void HandleFlyingDefeated(FlyingShooterEnemy enemy)
        {
            HandleEnemyDefeated(enemy, enemy.WasCrushed);
        }

        private void HandleEnemyDefeated(Component enemy, bool wasCrushed)
        {
            if (wasCrushed)
            {
                PlayCrushFeedback(enemy.gameObject);
                return;
            }

            PlaySe(_enemyDefeatSe);
            if (enemy != null)
            {
                SpawnVfx(_enemyDefeatVfxPrefab, enemy.transform.position);
            }
        }

        private void HandleBossDamaged(bool isCrush)
        {
            PlaySe(_bossDamageSe);
            TriggerShake(_bossDamageShakeForce);
        }

        private void HandleBossDefeated()
        {
            PlaySe(_bossDefeatSe);

            // どのボスが倒れたか分からないので、倒れているボスの位置にエフェクトを出す
            foreach (BossController boss in _subscribedBosses)
            {
                if (boss != null && !boss.IsAlive)
                {
                    SpawnVfx(_bossDefeatVfxPrefab, boss.transform.position);
                }
            }

            TriggerShake(_bossDefeatShakeForce);
            TriggerHitStop(_bossDefeatHitStop);
        }

        /// <summary>ボスが瓦礫などを出したら、その演出も鳴るように登録する。</summary>
        private void HandleBossSpawnedObject(GameObject spawned)
        {
            if (spawned == null)
            {
                return;
            }

            GravityObjectBase gravityObject = spawned.GetComponent<GravityObjectBase>();
            if (gravityObject != null)
            {
                RegisterGravityObject(gravityObject);
            }
        }
    }
}
