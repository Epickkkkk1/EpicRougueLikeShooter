using System.Collections.Generic;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public class PlayerStats
    {
        public float maxHp = 100f;
        public float moveSpeed = 5f;
        public float damageMult = 1f;
        public float fireRateMult = 1f;
        public float pickupRadius = 2.5f;
    }

    public class Player
    {
        public const float Radius = 0.4f;
        public const float BaseUltCost = 100f;
        public const float UltCostGrowth = 50f;
        public const float OverdriveDuration = 8f;
        public const int MaxWeapons = 4;

        static readonly Color BodyColor = new Color(0.35f, 0.85f, 1f);
        static readonly Color OverdriveColor = new Color(1f, 0.85f, 0.2f);

        public readonly PlayerStats stats = new PlayerStats();
        public readonly List<Weapon> weapons = new List<Weapon>();
        public readonly Transform t;
        readonly SpriteRenderer body;
        readonly Transform aimPivot;

        public Vector2 pos, aimDir = Vector2.right, aimPoint;
        public float hp, invulnerable, ultCharge, overdriveLeft, damageTaken;
        public float ultCost = BaseUltCost;
        public bool godMode;

        public bool OverdriveActive => overdriveLeft > 0f;
        public float DamageMult => stats.damageMult * (OverdriveActive ? 1.5f : 1f);
        public float FireRateMult => stats.fireRateMult * (OverdriveActive ? 1.75f : 1f);
        public float MoveSpeed => stats.moveSpeed * (OverdriveActive ? 1.3f : 1f);

        public Player(Transform parent)
        {
            t = new GameObject("Player").transform;
            t.SetParent(parent, false);
            body = Art.MakeSprite("Body", Art.Circle(), BodyColor, t, 20);
            aimPivot = new GameObject("Cannons").transform;
            aimPivot.SetParent(t, false);
            foreach (float side in new[] { 0.3f, -0.3f })
            {
                var cannon = Art.MakeSprite("Cannon", Art.Square(4), new Color(0.75f, 0.8f, 0.85f), aimPivot, 21);
                cannon.transform.localPosition = new Vector3(0.35f, side, 0f);
                cannon.transform.localScale = new Vector3(2.5f, 1f, 1f);
            }
            hp = stats.maxHp;
            weapons.Add(new Cannons());
        }

        public Vector2 CannonMuzzle(int side) =>
            pos + (Vector2)(aimPivot.rotation * new Vector3(0.65f, side == 0 ? 0.3f : -0.3f, 0f));

        public void Tick(float dt, Vector2 move, Vector2 aimWorld, GameManager gm)
        {
            if (move.sqrMagnitude > 1f) move.Normalize();
            pos = gm.ClampToArena(pos + move * MoveSpeed * dt, Radius);
            t.position = pos;

            aimPoint = aimWorld;
            var toAim = aimWorld - pos;
            if (toAim.sqrMagnitude > 0.0001f) aimDir = toAim.normalized;
            aimPivot.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg);

            foreach (var w in weapons) w.Tick(dt, this, gm);

            invulnerable -= dt;
            overdriveLeft = Mathf.Max(0f, overdriveLeft - dt);
            var c = OverdriveActive ? OverdriveColor : BodyColor;
            if (invulnerable > 0f && Mathf.Repeat(invulnerable, 0.1f) < 0.05f) c = Color.white;
            body.color = c;
        }

        public bool TakeDamage(float amount)
        {
            if (invulnerable > 0f) return false;
            invulnerable = 0.4f;
            damageTaken += amount;
            if (godMode) return false;
            hp -= amount;
            return true;
        }

        public bool TryUltimate()
        {
            if (ultCharge < ultCost || OverdriveActive) return false;
            ultCharge = 0f;
            ultCost += UltCostGrowth;
            overdriveLeft = OverdriveDuration;
            return true;
        }
    }
}
