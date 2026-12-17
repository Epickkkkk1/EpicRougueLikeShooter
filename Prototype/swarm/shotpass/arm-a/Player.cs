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
        public const float HurtLockoutTime = 0.4f;

        public const float FuelCapacity = 2f;
        public const float DashCost = 1f;
        public const float DashDistance = 2.5f;
        public const float DashDuration = 0.12f;
        public const float DashGap = 1f;
        public const float FuelPerDashSeconds = 8f;

        static readonly Color BodyColor = new Color(0.35f, 0.85f, 1f);
        static readonly Color OverdriveColor = new Color(1f, 0.85f, 0.2f);

        public readonly PlayerStats stats = new PlayerStats();
        public readonly List<Weapon> weapons = new List<Weapon>();
        public readonly Transform t;
        readonly SpriteRenderer body;
        readonly Transform aimPivot;

        public Vector2 pos, prevPos, aimDir = Vector2.right, aimPoint;
        public float hp, hurtLockout, ultCharge, overdriveLeft, damageTaken;
        public float ultCost = BaseUltCost;
        public bool godMode;
        public int bonusPierce;
        public float fuel = FuelCapacity;
        public float dashGapLeft;
        public float dashTimeLeft;
        Vector2 dashDir;

        public bool OverdriveActive => overdriveLeft > 0f;
        public float DamageMult => stats.damageMult * (OverdriveActive ? 1.5f : 1f);
        public float FireRateMult => stats.fireRateMult * (OverdriveActive ? 1.75f : 1f);
        public float MoveSpeed => stats.moveSpeed * (OverdriveActive ? 1.3f : 1f);

        public Player(Transform parent)
        {
            t = new GameObject("Player").transform;
            t.SetParent(parent, false);
            body = Art.MakeSprite("Body", Art.Mech(), BodyColor, t, 20);
            aimPivot = new GameObject("Cannons").transform;
            aimPivot.SetParent(t, false);
            foreach (float side in new[] { 0.3f, -0.3f })
            {
                var cannon = Art.MakeSprite("Cannon", Art.Gun(), Color.white, aimPivot, 21);
                cannon.transform.localPosition = new Vector3(0.35f, side, 0f);
            }
            hp = stats.maxHp;
            fuel = FuelCapacity;
            weapons.Add(new Cannons());
        }

        public Vector2 CannonMuzzle(int side) =>
            pos + (Vector2)(aimPivot.rotation * new Vector3(0.65f, side == 0 ? 0.3f : -0.3f, 0f));

        public void Tick(float dt, Vector2 move, Vector2 aimWorld, GameManager gm, bool dashPressed)
        {
            fuel = Mathf.Min(FuelCapacity, fuel + dt * (DashCost / FuelPerDashSeconds));
            if (dashGapLeft > 0f) dashGapLeft = Mathf.Max(0f, dashGapLeft - dt);

            if (move.sqrMagnitude > 1f) move.Normalize();
            bool walking = move.sqrMagnitude > 0.0001f;
            if (dashTimeLeft <= 0f && dashPressed && walking && dashGapLeft <= 0f && fuel >= DashCost)
            {
                fuel -= DashCost;
                dashGapLeft = DashGap;
                dashTimeLeft = DashDuration;
                dashDir = move.normalized;
            }

            prevPos = pos;
            Vector2 delta;
            if (dashTimeLeft > 0f)
            {
                float step = Mathf.Min(dt, dashTimeLeft);
                delta = dashDir * (DashDistance / DashDuration) * step;
                dashTimeLeft -= step;
            }
            else
            {
                delta = move * MoveSpeed * dt;
            }
            pos = gm.ClampToArena(pos + delta, Radius);
            t.position = pos;

            aimPoint = aimWorld;
            var toAim = aimWorld - pos;
            if (toAim.sqrMagnitude > 0.0001f) aimDir = toAim.normalized;
            aimPivot.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg);

            foreach (var w in weapons) w.Tick(dt, this, gm);

            hurtLockout -= dt;
            overdriveLeft = Mathf.Max(0f, overdriveLeft - dt);
            var c = OverdriveActive ? OverdriveColor : BodyColor;
            if (hurtLockout > 0f && Mathf.Repeat(hurtLockout, 0.1f) < 0.05f) c = Color.white;
            body.color = c;
        }

        public bool TakeDamage(float amount)
        {
            if (hurtLockout > 0f) return false;
            hurtLockout = HurtLockoutTime;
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
