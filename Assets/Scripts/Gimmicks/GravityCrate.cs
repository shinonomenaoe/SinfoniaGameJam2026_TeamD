using System;
using GravityGame.Core;
using UnityEngine;

namespace GravityGame.Gimmicks
{
    /// <summary>
    /// 重力反転で落ちる（上がる）大きな箱。
    /// 1回の落下で何体潰したかを数え、2体以上まとめて潰したら OnMultiCrush を発火する。
    /// </summary>
    public class GravityCrate : GravityObjectBase
    {
        /// <summary>まとめて2体以上潰したときに呼ばれる。引数はその落下で潰した数。</summary>
        public event Action<int> OnMultiCrush;

        /// <summary>今回の落下（最後に重力反転してから）で潰した数。</summary>
        public int CurrentFallCrushCount { get; private set; }

        protected override void OnGravityFlipped(GravityDirection newDirection)
        {
            // 新しい落下が始まるので数え直す
            CurrentFallCrushCount = 0;
        }

        protected override void OnCrushed(GameObject target)
        {
            CurrentFallCrushCount++;

            // 2体目以降を潰すたびに発火する（2, 3, 4 ...）
            if (CurrentFallCrushCount >= 2)
            {
                OnMultiCrush?.Invoke(CurrentFallCrushCount);
            }
        }
    }
}
