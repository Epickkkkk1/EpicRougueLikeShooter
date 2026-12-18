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
        public float hp, maxHp, speed, radius, contactDamage, scale;
        public float shootCooldown;
        public float flash;
        public int xp;
        public bool dead;
        public Vector2 facingVel;
        public float animTime;
        public int frame;
        public string facing = "side +x";
        public SpriteRenderer barBack, barFill;
        public float barWidth;
    }

    public class Projectile
    {
        public Transform t;
        public Vector2 pos, vel, origin;
        public float damage, distanceLeft, radius, explodeRadius;
        public int pierce;
        public bool hostile, explodeAtEnd, dead, expired, hitAny, wouldHitAtDrawnRadius, fan;
        public WeaponId? source;
        public HashSet<Enemy> hits, closePasses;
        public float age;
        public int frame;
    }

    public class ShotStats
    {
        public int shots, hits, bodies, closePasses, expiries, inViewExpiries;
        public float BodiesPerShot => shots > 0 ? (float)bodies / shots : 0f;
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
