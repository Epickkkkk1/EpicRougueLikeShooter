using System;
using System.Collections.Generic;

namespace LastCoordinate.Prototype
{
    public class UpgradeOption
    {
        public string title;
        public string description;
        public int weight;
        public Action<Player> apply;
    }

    public static class Upgrades
    {
        public const string PierceTitle = "Pierce";

        public static List<UpgradeOption> Roll(Player p, Random rng, int count = 3)
        {
            var pool = new List<UpgradeOption>();

            foreach (var id in Weapon.SharpshooterPool)
            {
                var owned = p.weapons.Find(w => w.Id == id);
                if (owned == null)
                {
                    if (p.weapons.Count >= Player.MaxWeapons) continue;
                    var preview = Weapon.Create(id);
                    pool.Add(new UpgradeOption
                    {
                        title = "NEW: " + preview.Name,
                        description = preview.Summary + "\n" + preview.Stats(1, p.pierceBonus),
                        weight = 3,
                        apply = pl => pl.weapons.Add(Weapon.Create(id))
                    });
                }
                else if (owned.level < Weapon.MaxLevel)
                {
                    pool.Add(LevelUp(owned, p.pierceBonus, 3));
                }
            }

            var cannons = p.weapons.Find(w => w.Id == WeaponId.Cannons);
            if (cannons != null && cannons.level < Weapon.MaxLevel) pool.Add(LevelUp(cannons, p.pierceBonus, 2));

            if (!p.pierceCardOffered) pool.Add(PierceCard());
            pool.Add(Passive("Damage +15%", "All weapons deal more damage.", 2, pl => pl.stats.damageMult += 0.15f));
            pool.Add(Passive("Fire Rate +12%", "All weapons fire faster.", 2, pl => pl.stats.fireRateMult += 0.12f));
            pool.Add(Passive("Move Speed +8%", "Run faster.", 2, pl => pl.stats.moveSpeed *= 1.08f));
            pool.Add(Passive("Max HP +20", "Also heals 20.", 2, pl => { pl.stats.maxHp += 20f; pl.hp += 20f; }));
            pool.Add(Passive("Magnet +35%", "Pick up XP from further away.", 1, pl => pl.stats.pickupRadius *= 1.35f));
            if (p.hp < p.stats.maxHp * 0.7f)
                pool.Add(Passive("Field Repair", "Heal 40% of max HP.", 2, pl => pl.hp = Math.Min(pl.stats.maxHp, pl.hp + pl.stats.maxHp * 0.4f)));

            var picks = new List<UpgradeOption>();
            while (picks.Count < count && pool.Count > 0)
            {
                int total = 0;
                foreach (var o in pool) total += o.weight;
                int roll = rng.Next(total);
                for (int i = 0; i < pool.Count; i++)
                {
                    roll -= pool[i].weight;
                    if (roll >= 0) continue;
                    picks.Add(pool[i]);
                    pool.RemoveAt(i);
                    break;
                }
            }

            // The Pierce card is offered at most once per run, whether or not it is picked.
            if (picks.Exists(o => o.title == PierceTitle)) p.pierceCardOffered = true;
            return picks;
        }

        public static UpgradeOption PierceCard() => Passive(PierceTitle,
            "+1 Pierce on Twin Cannons, Minigun and Sniper: each shot hits one more body.\nBolt Rifle and rockets are unchanged.",
            2, pl => pl.pierceBonus = 1);

        static UpgradeOption LevelUp(Weapon w, int pierceBonus, int weight) => new UpgradeOption
        {
            title = $"{w.Name} Lv {w.level + 1}",
            description = "Now: " + w.Stats(w.level, pierceBonus) + "\nNext: " + w.Stats(w.level + 1, pierceBonus),
            weight = weight,
            apply = _ => w.level++
        };

        static UpgradeOption Passive(string title, string description, int weight, Action<Player> apply) =>
            new UpgradeOption { title = title, description = description, weight = weight, apply = apply };
    }
}
