using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public static class Art
    {
        public const int PixelsPerUnit = 16;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // Top-down Mech chassis. 16px at 16 pixels per unit is 1 unit across. Guns are separate.
        static readonly string[] MechRows =
        {
            "................",
            "......+##+......",
            "....########....",
            "...###+##+###...",
            "..#####..#####..",
            ".##+########+##.",
            ".##+###oo###+##.",
            "..#####oo#####..",
            "..############..",
            "..####+##+####..",
            "...##########...",
            "....###++###....",
            "....##+..+##....",
            "...###....###...",
            "...##......##...",
            "..##........##..",
        };

        // Hostile body. Spikes and eyes, not a plain circle. Scaled to 0.8 in the fight.
        static readonly string[] FoeRows =
        {
            "................",
            "......#..#......",
            ".....#.##.#.....",
            "..#..#....#..#..",
            ".##.##....##.##.",
            "..############..",
            ".####.#..#.####.",
            "####..#oo#..####",
            "####..#oo#..####",
            ".####.#..#.####.",
            "..############..",
            ".##.##....##.##.",
            "..#..#....#..#..",
            ".....#.##.#.....",
            "......#..#......",
            "................",
        };

        // Twin housing, muzzle toward +x. 10x4 at 16 pixels per unit is 0.625 by 0.25, the old stretched square.
        static readonly string[] GunRows =
        {
            "..+++..+..",
            "###++++++#",
            "###++++++#",
            "..+++..+..",
        };

        // Cannon shot. 8px so the existing size * 2 scale still draws diameter = size. Angular, not a filled circle.
        static readonly string[] ShotRows =
        {
            "...##...",
            "...##...",
            ".##++##.",
            "##++++##",
            "##++++##",
            ".##++##.",
            "...##...",
            "...##...",
        };

        public static Sprite Mech() => FromRows("mech", MechRows);
        public static Sprite NormalEnemy() => FromRows("foe", FoeRows);
        public static Sprite Gun() => FromRows("gun", GunRows);
        public static Sprite CannonShot() => FromRows("cannonshot", ShotRows);

        public static Sprite Circle(int size = 16) => Shape("circle" + size, size, (x, y) =>
        {
            float c = (size - 1) / 2f;
            float dx = x - c, dy = y - c;
            return dx * dx + dy * dy <= c * c + 0.5f;
        });

        public static Sprite Square(int size = 16) => Shape("square" + size, size, (x, y) => true);

        public static Sprite Diamond(int size = 16) => Shape("diamond" + size, size, (x, y) =>
        {
            float c = (size - 1) / 2f;
            return Mathf.Abs(x - c) + Mathf.Abs(y - c) <= c + 0.5f;
        });

        public static Sprite Checker()
        {
            const string key = "checker";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            const int size = PixelsPerUnit * 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            var dark = new Color32(28, 30, 38, 255);
            var light = new Color32(34, 37, 46, 255);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = ((x / PixelsPerUnit) + (y / PixelsPerUnit)) % 2 == 0 ? dark : light;
            tex.SetPixels32(px);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        public static SpriteRenderer MakeSprite(string name, Sprite sprite, Color color, Transform parent, int order, float scale = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }

        static Sprite Shape(string key, int size, Func<int, int, bool> fill)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = fill(x, y) ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            tex.SetPixels32(px);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        static Sprite FromRows(string key, string[] rows)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int h = rows.Length;
            int w = rows[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++)
                    px[y * w + x] = Ink(row[x]);
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        static Color32 Ink(char c) => c switch
        {
            '#' => new Color32(255, 255, 255, 255),
            '+' => new Color32(168, 174, 184, 255),
            'o' => new Color32(36, 44, 56, 255),
            _ => new Color32(0, 0, 0, 0)
        };
    }
}
