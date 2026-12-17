using UnityEngine;

namespace GravityGame.Boss
{
    public sealed class BossPatternArt : ScriptableObject
    {
        public BossPatternBullet GravityWell;
        public BossPatternBullet GravityExplosion;
        public BossPatternBullet LockOnMarker;
        public BossPatternBullet AirStrikeRocket;
        public BossPatternBullet ShutterNormal;
        public BossPatternBullet ShutterWeak;
        public BossPatternBullet ChainMine;
        public BossPatternBullet MineExplosion;
        public BossPatternBullet ReplayTrail;
        public BossPatternBullet ReplayBullet;

        public bool Ready => GravityWell && GravityExplosion && LockOnMarker && AirStrikeRocket &&
            ShutterNormal && ShutterWeak && ChainMine && MineExplosion && ReplayTrail && ReplayBullet;
    }
}
