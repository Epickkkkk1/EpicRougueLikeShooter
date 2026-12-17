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

        public Transform barBg;
        public Transform barFill;
        public float barWidth, barHeight, barY;
    }

    public class Projectile
    {
        public Transform t;
        public Vector2 pos, vel;
        public float damage, distanceLeft, travelRange, radius, explodeRadius;
        public int pierce;
        public bool hostile, explodeAtEnd, dead, connected;
        public WeaponId? weapon;
        public bool wideCounted;
        public HashSet<Enemy> hits;
        public HashSet<Enemy> passed;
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
