using System.Collections.Generic;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public enum EnemyKind { Normal, Elite, Ranged, Boss }

    public class Enemy
    {
        public EnemyKind kind;
        public Transform t;
        public SpriteRenderer sr;
        public Color color;
        public Vector2 pos;
        public float hp, maxHp, speed, radius, contactDamage;
        public float shootCooldown;
        public float flash;
        public int xp;
        public bool dead;

        public Transform barFill;
        public Transform barBg;
        public float barWidth;
        public float barHeight;
        public float barY;
    }

    public class Projectile
    {
        public Transform t;
        public Vector2 pos, vel;
        public float damage, distanceLeft, spawnRange, radius, explodeRadius;
        public int pierce;
        public bool hostile, explodeAtEnd, dead;
        public WeaponId source;
        public bool countedHit;
        public bool cfCounted;
        public bool playerGrazed;
        public HashSet<Enemy> hits;
        public HashSet<Enemy> grazed;
    }

    public class Gem
    {
        public Transform t;
        public Vector2 pos;
        public int value;
        public bool magnetized, dead;
    }

    public class Fx
    {
        public SpriteRenderer sr;
        public Color color;
        public float age, duration, startScale, endScale;
    }
}
