using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public static class Art
    {
        public const int PixelsPerUnit = 16;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // Top-down mech, 16×16 at 16 pixels per unit = 1 world unit.
        static readonly string[] MechRows =
        {
            "................",
            ".....######.....",
            "....##====##....",
            "....##----##....",
            ".....######.....",
            "...##########...",
            "..##.######.##..",
            "..##.##--##.##..",
            ".....##--##.....",
            ".....######.....",
            ".....######.....",
            "....##....##....",
            "....##....##....",
            "....##....##....",
            "...###....###...",
            "....##....##...."
        };

        // Hostile body, 16×16. Spawn scales it to 0.8 world units.
        static readonly string[] EnemyRows =
        {
            "..#..........#..",
            "..##........##..",
            ".####..##..####.",
            "..###.####.###..",
            "...##########...",
            "..###.####.###..",
            "..###.#--#.###..",
            "...####..####...",
            "....########....",
            ".....######.....",
            "....###..###....",
            "....##....##....",
            "...###....###...",
            "...###....###...",
            "..####....####..",
            "...##......##..."
        };

        // Side-view housing, 10×4. At 16 pixels per unit the footprint is 0.625 × 0.25.
        static readonly string[] GunRows =
        {
            "...#####..",
            ".########.",
            ".######...",
            ".##......."
        };

        // Shell pointing +X, 8×8. Native width is 0.5, and SpawnBullet scales by size × 2.
        static readonly string[] ShotRows =
        {
            "........",
            "..=##...",
            ".=####..",
            "=##++#=.",
            "=##++##=",
            ".=####..",
            "..=##...",
            "........"
        };

        public static Sprite Mech() => PixelSprite("mech", MechRows, Gray);

        public static Sprite NormalEnemy() => PixelSprite("enemy", EnemyRows, Gray);

        public static Sprite TwinGun() => PixelSprite("gun", GunRows, Gray);

        public static Sprite CannonShot() => PixelSprite("cannon-shot", ShotRows, ShotGray);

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

        static Color32 Gray(char c)
        {
            switch (c)
            {
                case '#': return new Color32(255, 255, 255, 255);
                case '=': return new Color32(170, 176, 184, 255);
                case '-': return new Color32(36, 42, 52, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        static Color32 ShotGray(char c)
        {
            switch (c)
            {
                case '+': return new Color32(255, 255, 255, 255);
                case '#': return new Color32(236, 236, 236, 255);
                case '=': return new Color32(150, 150, 150, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        static Sprite PixelSprite(string key, string[] rowsTop, Func<char, Color32> map)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int h = rowsTop.Length;
            int w = rowsTop[0].Length;
            for (int i = 0; i < h; i++)
                if (rowsTop[i].Length != w)
                    throw new InvalidOperationException(key + " row " + i + " has " + rowsTop[i].Length + " pixels");
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                string row = rowsTop[h - 1 - y];
                for (int x = 0; x < w; x++)
                    px[y * w + x] = map(row[x]);
            }
            tex.SetPixels32(px);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), PixelsPerUnit, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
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
    }
}
