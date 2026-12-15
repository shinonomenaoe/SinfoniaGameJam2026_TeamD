using GravityGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GravityGame.Input
{
    /// <summary>
    /// 1人分の入力を読み取る。Input System のキーボードとゲームパッドを直接読むので、設定なしで動く。
    /// キーボード1台で2人遊ぶことも、ゲームパッド2台で遊ぶこともできる。
    ///
    /// 【1P キーボード】移動 A/D、ジャンプ W、射撃 F か 左Shift、重力反転(↑) Q か E
    /// 【2P キーボード】移動 ←/→、ジャンプ ↑、射撃 右Shift か Enter か テンキー0、重力反転(↓) 右Ctrl か / か テンキーEnter
    /// 【ゲームパッド】  1P は1台目、2P は2台目。移動 左スティック/十字キー、ジャンプ A(×)、
    ///                   射撃 X(□) か 右トリガー、重力反転 Y(△) か LB/RB(L1/R1)
    /// </summary>
    // 他のスクリプトの Update より先に入力を読むため、実行順を早めにしている
    [DefaultExecutionOrder(-100)]
    public class LocalCoopInputHandler : MonoBehaviour
    {
        [Header("プレイヤー")]
        [Tooltip("どちらのプレイヤーの入力を読むか。")]
        [SerializeField] private PlayerId playerId = PlayerId.Player1;

        [Header("使う入力デバイス")]
        [Tooltip("キーボードを使うか。")]
        [SerializeField] private bool enableKeyboard = true;

        [Tooltip("ゲームパッドを使うか。")]
        [SerializeField] private bool enableGamepad = true;

        [Header("ゲームパッド")]
        [Tooltip("スティックをこれより小さく倒したときは無視する（0〜1）。")]
        [Range(0f, 1f)]
        [SerializeField] private float stickDeadzone = 0.25f;

        /// <summary>左右の移動入力（-1 〜 1）。</summary>
        public float MoveX { get; private set; }

        /// <summary>このフレームにジャンプボタンが押されたら true。</summary>
        public bool JumpPressedThisFrame { get; private set; }

        /// <summary>射撃ボタンを押している間 true。</summary>
        public bool FireHeld { get; private set; }

        /// <summary>このフレームに射撃ボタンが押されたら true。</summary>
        public bool FirePressedThisFrame { get; private set; }

        /// <summary>このフレームに射撃ボタンが離されたら true。</summary>
        public bool FireReleasedThisFrame { get; private set; }

        /// <summary>このフレームに重力反転ボタンが押されたら true。</summary>
        public bool GravityFlipPressedThisFrame { get; private set; }

        /// <summary>どちらのプレイヤーの入力か。</summary>
        public PlayerId PlayerId => playerId;

        /// <summary>読み取るプレイヤー番号を変更する（PlayerController とのズレ防止用）。</summary>
        public void SetPlayerId(PlayerId id)
        {
            playerId = id;
        }

        private void Update()
        {
            float moveX = 0f;
            bool jumpPressed = false;
            bool fireHeld = false;
            bool flipPressed = false;

            // ---- キーボード ----
            Keyboard keyboard = Keyboard.current;
            if (enableKeyboard && keyboard != null)
            {
                if (playerId == PlayerId.Player1)
                {
                    if (keyboard.aKey.isPressed) moveX -= 1f;
                    if (keyboard.dKey.isPressed) moveX += 1f;
                    jumpPressed = keyboard.wKey.wasPressedThisFrame;
                    fireHeld = keyboard.fKey.isPressed || keyboard.leftShiftKey.isPressed;
                    flipPressed = keyboard.qKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame;
                }
                else
                {
                    if (keyboard.leftArrowKey.isPressed) moveX -= 1f;
                    if (keyboard.rightArrowKey.isPressed) moveX += 1f;
                    jumpPressed = keyboard.upArrowKey.wasPressedThisFrame;
                    fireHeld = keyboard.rightShiftKey.isPressed
                        || keyboard.enterKey.isPressed
                        || keyboard.numpad0Key.isPressed;
                    flipPressed = keyboard.rightCtrlKey.wasPressedThisFrame
                        || keyboard.slashKey.wasPressedThisFrame
                        || keyboard.numpadEnterKey.wasPressedThisFrame;
                }
            }

            // ---- ゲームパッド（プレイヤー番号と同じ番号のパッドを使う） ----
            int padIndex = (int)playerId;
            if (enableGamepad && padIndex < Gamepad.all.Count)
            {
                Gamepad pad = Gamepad.all[padIndex];

                // スティックと十字キーのうち、大きく倒している方を使う
                float stickX = pad.leftStick.x.ReadValue();
                if (Mathf.Abs(stickX) < stickDeadzone)
                {
                    stickX = 0f;
                }
                float dpadX = pad.dpad.x.ReadValue();
                float padMoveX = Mathf.Abs(stickX) > Mathf.Abs(dpadX) ? stickX : dpadX;

                // キーボードとゲームパッドのうち、大きい入力を採用する
                if (Mathf.Abs(padMoveX) > Mathf.Abs(moveX))
                {
                    moveX = padMoveX;
                }

                jumpPressed = jumpPressed || pad.buttonSouth.wasPressedThisFrame;
                fireHeld = fireHeld || pad.buttonWest.isPressed || pad.rightTrigger.ReadValue() >= 0.5f;
                flipPressed = flipPressed
                    || pad.buttonNorth.wasPressedThisFrame
                    || pad.rightShoulder.wasPressedThisFrame
                    || pad.leftShoulder.wasPressedThisFrame;
            }

            // ---- 結果を公開プロパティに入れる ----
            MoveX = Mathf.Clamp(moveX, -1f, 1f);
            JumpPressedThisFrame = jumpPressed;
            GravityFlipPressedThisFrame = flipPressed;

            // 射撃は「押した瞬間」「離した瞬間」を、前のフレームとの差で求める
            // （キーボードとゲームパッドを混ぜても正しく判定できる）
            bool wasFireHeld = FireHeld;
            FireHeld = fireHeld;
            FirePressedThisFrame = fireHeld && !wasFireHeld;
            FireReleasedThisFrame = !fireHeld && wasFireHeld;
        }
    }
}
