using UnityEngine;

namespace LastCoordinate.Prototype
{
    public enum WeaponId { Cannons, Sniper, Minigun, Bolter, Rocket }

    public abstract class Weapon
    {
        public const int MaxLevel = 5;

        public static readonly WeaponId[] SharpshooterPool =
            { WeaponId.Sniper, WeaponId.Minigun, WeaponId.Bolter, WeaponId.Rocket };

        public int level = 1;
        float cooldownLeft = 0.3f;

        public abstract WeaponId Id { get; }
        public abstract string Name { get; }
        public abstract string Summary { get; }
        public abstract string Stats(int lvl, int pierceBonus = 0);
        protected abstract float Cooldown(int lvl);
        protected abstract void Fire(Player p, GameManager gm);

        public void Tick(float dt, Player p, GameManager gm)
        {
            cooldownLeft -= dt * p.FireRateMult;
            if (cooldownLeft > 0f) return;
            Fire(p, gm);
            cooldownLeft = Mathf.Max(0f, cooldownLeft + Cooldown(level));
        }

        public static Weapon Create(WeaponId id) => id switch
        {
            WeaponId.Cannons => new Cannons(),
            WeaponId.Sniper => new Sniper(),
            WeaponId.Minigun => new Minigun(),
            WeaponId.Bolter => new Bolter(),
            _ => new RocketLauncher()
        };

        public static string DisplayName(WeaponId id) => id switch
        {
            WeaponId.Cannons => "Twin Cannons",
            WeaponId.Sniper => "Sniper",
            WeaponId.Minigun => "Minigun",
            WeaponId.Bolter => "Bolt Rifle",
            _ => "Rocket Launcher"
        };

        public static float HitRadiusOf(WeaponId id) => id switch
        {
            WeaponId.Cannons => Cannons.HitRadius,
            WeaponId.Sniper => Sniper.HitRadius,
            WeaponId.Minigun => Minigun.HitRadius,
            WeaponId.Bolter => Bolter.HitRadius,
            _ => RocketLauncher.HitRadius
        };

        public static string TravelLabel(WeaponId id) => id switch
        {
            WeaponId.Cannons => $"{Cannons.TravelRange:0.#}",
            WeaponId.Sniper => $"{Sniper.TravelRange:0.#}",
            WeaponId.Minigun => $"{Minigun.TravelRange:0.#}",
            WeaponId.Bolter => $"{Bolter.TravelRange:0.#}",
            _ => $"{RocketLauncher.MinDetonationRange:0}-{RocketLauncher.MaxDetonationRange:0}*"
        };

        protected static float Decay(float baseValue, float perLevel, int lvl) => baseValue * Mathf.Pow(perLevel, lvl - 1);
    }

    // Two cannons alternate, so each one fires every 2 s at level 1.
    public class Cannons : Weapon
    {
        public const float TravelRange = 16.5f;
        public const float DrawSize = 0.35f;
        public const float HitRadius = 0.175f;

        int side;
        static float Damage(int l) => 10f + 4f * (l - 1);
        static int Pierce(int l) => l >= 3 ? 1 : 0;

        public override WeaponId Id => WeaponId.Cannons;
        public override string Name => "Twin Cannons";
        public override string Summary => "Default weapon. Alternating shots toward the cursor.";
        public override string Stats(int l, int pierceBonus = 0) =>
            $"{Damage(l):0} dmg, {1f / Cooldown(l):0.0} shots/s, pierce {Pierce(l) + pierceBonus}, travel range {TravelRange:0.#}{(l >= Weapon.MaxLevel ? ", both cannons fire together" : "")}";
        protected override float Cooldown(int l) => Decay(1f, 0.88f, l);

        protected override void Fire(Player p, GameManager gm)
        {
            var color = new Color(1f, 0.95f, 0.5f);
            int pierce = Pierce(level) + p.pierceBonus;
            if (level >= MaxLevel)
            {
                gm.SpawnBullet(p.CannonMuzzle(0), p.aimDir, 14f, Damage(level) * p.DamageMult, TravelRange, pierce, HitRadius, color, DrawSize, source: Id, sprite: Art.CannonShot());
                gm.SpawnBullet(p.CannonMuzzle(1), p.aimDir, 14f, Damage(level) * p.DamageMult, TravelRange, pierce, HitRadius, color, DrawSize, source: Id, sprite: Art.CannonShot());
                p.NoteCannonFired(0);
                p.NoteCannonFired(1);
                return;
            }
            gm.SpawnBullet(p.CannonMuzzle(side), p.aimDir, 14f, Damage(level) * p.DamageMult, TravelRange, pierce, HitRadius, color, DrawSize, source: Id, sprite: Art.CannonShot());
            p.NoteCannonFired(side);
            side = 1 - side;
        }
    }

    public class Sniper : Weapon
    {
        public const float TravelRange = 24f;
        public const float DrawSize = 0.3f;
        public const float HitRadius = 0.15f;

        static float Damage(int l) => 45f + 20f * (l - 1);
        static int Pierce(int l) => 2 + l;

        public override WeaponId Id => WeaponId.Sniper;
        public override string Name => "Sniper";
        public override string Summary => "Huge damage, long range, slow. Pierces lines of enemies.";
        public override string Stats(int l, int pierceBonus = 0) =>
            $"{Damage(l):0} dmg, {1f / Cooldown(l):0.00} shots/s, pierce {Pierce(l) + pierceBonus}, travel range {TravelRange:0.#}";
        protected override float Cooldown(int l) => Decay(1.8f, 0.9f, l);

        protected override void Fire(Player p, GameManager gm)
        {
            gm.SpawnBullet(p.pos + p.aimDir * 0.6f, p.aimDir, 32f, Damage(level) * p.DamageMult, TravelRange, Pierce(level) + p.pierceBonus, HitRadius, new Color(0.7f, 1f, 1f), DrawSize, source: Id, sprite: Art.WeaponShot(Id));
            p.NoteWeaponFired(Id);
        }
    }

    public class Minigun : Weapon
    {
        public const float TravelRange = 13.5f;
        public const float DrawSize = 0.22f;
        public const float HitRadius = 0.11f;

        static float Damage(int l) => 4f + 1.2f * (l - 1);

        public override WeaponId Id => WeaponId.Minigun;
        public override string Name => "Minigun";
        public override string Summary => "Very fast fire, low damage, short range, some spread.";
        public override string Stats(int l, int pierceBonus = 0) =>
            $"{Damage(l):0.0} dmg, {1f / Cooldown(l):0.0} shots/s{(pierceBonus > 0 ? $", pierce {pierceBonus}" : "")}, travel range {TravelRange:0.#}";
        protected override float Cooldown(int l) => Decay(0.13f, 0.9f, l);

        protected override void Fire(Player p, GameManager gm)
        {
            float spread = Random.Range(-10f, 10f);
            var dir = (Vector2)(Quaternion.Euler(0f, 0f, spread) * p.aimDir);
            gm.SpawnBullet(p.pos + dir * 0.6f, dir, 18f, Damage(level) * p.DamageMult, TravelRange, p.pierceBonus, HitRadius, new Color(1f, 0.8f, 0.4f), DrawSize, source: Id, sprite: Art.WeaponShot(Id));
            p.NoteWeaponFired(Id);
        }
    }

    public class Bolter : Weapon
    {
        public const float TravelRange = 18f;
        public const float DrawSize = 0.4f;
        public const float HitRadius = 0.2f;

        static float Damage(int l) => 16f + 6f * (l - 1);
        static float Blast(int l) => 0.8f + 0.1f * (l - 1);

        public override WeaponId Id => WeaponId.Bolter;
        public override string Name => "Bolt Rifle";
        public override string Summary => "Mid-range explosive rounds. Solid damage.";
        public override string Stats(int l, int pierceBonus = 0) =>
            $"{Damage(l):0} dmg, {1f / Cooldown(l):0.0} shots/s, blast {Blast(l):0.0}, travel range {TravelRange:0.#}";
        protected override float Cooldown(int l) => Decay(0.55f, 0.92f, l);

        protected override void Fire(Player p, GameManager gm)
        {
            gm.SpawnBullet(p.pos + p.aimDir * 0.6f, p.aimDir, 15f, Damage(level) * p.DamageMult, TravelRange, 0, HitRadius, new Color(1f, 0.5f, 0.3f), DrawSize, Blast(level), source: Id, sprite: Art.WeaponShot(Id));
            p.NoteWeaponFired(Id);
        }
    }

    public class RocketLauncher : Weapon
    {
        public const float MinDetonationRange = 2f;
        public const float MaxDetonationRange = 14f;
        public const float DrawSize = 0.55f;
        public const float HitRadius = 0.275f;
        const float MuzzleOffset = 0.6f;

        static float Damage(int l) => 40f + 15f * (l - 1);
        static float Blast(int l) => 2f + 0.3f * (l - 1);

        public override WeaponId Id => WeaponId.Rocket;
        public override string Name => "Rocket Launcher";
        public override string Summary => "Fires a rocket that explodes at the cursor.";
        public override string Stats(int l, int pierceBonus = 0) =>
            $"{Damage(l):0} dmg, every {Cooldown(l):0.0}s, blast {Blast(l):0.0}, detonation range {MinDetonationRange:0}-{MaxDetonationRange:0}";
        protected override float Cooldown(int l) => Decay(3f, 0.88f, l);

        protected override void Fire(Player p, GameManager gm)
        {
            float detonationRange = Mathf.Clamp(Vector2.Distance(p.pos, p.aimPoint), MinDetonationRange, MaxDetonationRange);
            // Detonation range is measured from the mech; the rocket starts at the muzzle.
            gm.SpawnBullet(p.pos + p.aimDir * MuzzleOffset, p.aimDir, 11f, Damage(level) * p.DamageMult, detonationRange - MuzzleOffset, 0, HitRadius, new Color(1f, 0.35f, 0.2f), DrawSize, Blast(level), explodeAtEnd: true, source: Id, sprite: Art.WeaponShot(Id));
            p.NoteWeaponFired(Id);
        }
    }
}
