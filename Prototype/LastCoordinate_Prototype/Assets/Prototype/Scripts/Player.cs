using System.Collections.Generic;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public class WeaponHousing
    {
        public WeaponId id;
        public SpriteRenderer sr;
        public float cycle = -1f;
        public int frame;
    }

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
        public const float HurtLockoutSeconds = 0.4f;

        public const float DashDistance = 2.5f;
        public const float DashDuration = 0.12f;
        public const float DashGap = 1f;
        public const float FuelMax = 2f;
        public const float FuelPerDash = 1f;
        public const float FuelRefillSecondsPerDash = 8f;

        static readonly Color BodyColor = new Color(0.35f, 0.85f, 1f);
        static readonly Color OverdriveColor = new Color(1f, 0.85f, 0.2f);

        public readonly PlayerStats stats = new PlayerStats();
        public readonly List<Weapon> weapons = new List<Weapon>();
        public readonly Transform t;
        public readonly SpriteRenderer body;
        public readonly List<SpriteRenderer> housings = new List<SpriteRenderer>();
        public readonly List<WeaponHousing> weaponHousings = new List<WeaponHousing>();
        public readonly List<WeaponId> weaponFired = new List<WeaponId>();
        readonly Transform aimPivot;

        public Transform AimPivot => aimPivot;

        public Vector2 pos, prevPos, aimDir = Vector2.right, aimPoint;
        public float hp, hurtLockout, ultCharge, overdriveLeft, damageTaken;
        public float ultCost = BaseUltCost;
        public bool godMode;

        public float fuel = FuelMax;
        public float dashLeft, dashGapLeft;
        public int dashes;
        Vector2 dashDir;

        public int pierceBonus;
        public bool pierceCardOffered;

        public float animTime;
        public int frame;
        public string facing = "side +x";
        public readonly float[] cannonCycle = { -1f, -1f };
        public readonly int[] cannonFrame = { 0, 0 };

        public void NoteCannonFired(int side)
        {
            if (side >= 0 && side < cannonCycle.Length) cannonCycle[side] = 0f;
        }

        public void NoteWeaponFired(WeaponId id)
        {
            if (!weaponFired.Contains(id)) weaponFired.Add(id);
        }

        public bool OverdriveActive => overdriveLeft > 0f;
        public bool Dashing => dashLeft > 0f;
        public float DamageMult => stats.damageMult * (OverdriveActive ? 1.5f : 1f);
        public float FireRateMult => stats.fireRateMult * (OverdriveActive ? 1.75f : 1f);
        public float MoveSpeed => stats.moveSpeed * (OverdriveActive ? 1.3f : 1f);

        public Player(Transform parent)
        {
            t = new GameObject("Player").transform;
            t.SetParent(parent, false);
            body = Art.MakeSprite("Mech", Art.MechBody(), BodyColor, t, 20);
            aimPivot = new GameObject("Cannons").transform;
            aimPivot.SetParent(t, false);
            foreach (float side in new[] { 0.28f, -0.28f })
            {
                var housing = Art.MakeSprite("CannonHousing", Art.CannonHousing(), Color.white, aimPivot, 21);
                housing.transform.localPosition = new Vector3(0.05f + Art.CannonPodLength * 0.5f, side, 0f);
                housings.Add(housing);
            }
            hp = stats.maxHp;
            weapons.Add(new Cannons());
        }

        public Vector2 CannonMuzzle(int side) =>
            pos + (Vector2)(aimPivot.rotation * new Vector3(0.05f + Art.CannonPodLength, side == 0 ? 0.28f : -0.28f, 0f));

        public void Tick(float dt, Vector2 move, bool dashPressed, Vector2 aimWorld, GameManager gm)
        {
            prevPos = pos;
            if (move.sqrMagnitude > 1f) move.Normalize();
            if (dashPressed) TryDash(move);

            // The shove replaces walking for its 0.12 s, so it covers exactly DashDistance.
            float dashStep = Mathf.Min(dt, dashLeft);
            dashLeft -= dashStep;
            var delta = dashDir * (DashDistance / DashDuration) * dashStep + move * MoveSpeed * (dt - dashStep);
            pos = gm.ClampToArena(pos + delta, Radius);
            t.position = pos;

            dashGapLeft = Mathf.Max(0f, dashGapLeft - dt);
            fuel = Mathf.Min(FuelMax, fuel + dt / FuelRefillSecondsPerDash);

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

        public bool TryDash(Vector2 move)
        {
            if (move.sqrMagnitude < 0.01f) return false;
            if (dashGapLeft > 0f || fuel < FuelPerDash) return false;
            fuel -= FuelPerDash;
            dashGapLeft = DashGap;
            dashLeft = DashDuration;
            dashDir = move.normalized;
            dashes++;
            return true;
        }

        public bool TakeDamage(float amount)
        {
            if (hurtLockout > 0f) return false;
            hurtLockout = HurtLockoutSeconds;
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
