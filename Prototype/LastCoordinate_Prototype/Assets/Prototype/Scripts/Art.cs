using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public static class Art
    {
        public const int PixelsPerUnit = 16;
        public const float CannonPodLength = 1.05f;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // Grey levels for the hand-drawn stills: '.' is clear, '1'..'5' run from outline to highlight.
        // The stills are grey so the renderer tint gives the hue and the hurt flash still reads as white.
        static readonly float[] Shades = { 0f, 0.22f, 0.42f, 0.62f, 0.82f, 1f };

        // Mech, 16 x 16 px = 1 unit across: head with visor, shoulder plates, arms, legs and feet.
        static readonly string[] MechRows =
        {
            ".....111111.....",
            ".....133331.....",
            ".....145541.....",
            ".11111222211111.",
            "1333314444133331",
            "1344313553134431",
            "1233213333123321",
            ".11111322311111.",
            ".131.133331.131.",
            ".131.122221.131.",
            ".11113222231111.",
            "....131..131....",
            "....131..131....",
            "....131..131....",
            "...1331..1331...",
            "...1111..1111...",
        };

        // Normal enemy, 16 x 16 px drawn at scale 0.8: horned crawler with eyes, teeth and legs.
        static readonly string[] NormalEnemyRows =
        {
            "..1..........1..",
            "..11..1111..11..",
            "...1113333111...",
            "..133333333331..",
            ".13344444444331.",
            ".13455444455431.",
            "1344514444154431",
            "1344444444444431",
            "1334111111114331",
            "1334151551514331",
            ".13341111114331.",
            ".12333333333321.",
            "..122333333221..",
            "...1122222211...",
            "..1.1.1111.1.1..",
            ".1..1......1..1.",
        };

        // One cannon housing, 10 x 4 px = 0.625 x 0.25 units, barrel toward +x (the aim).
        static readonly string[] CannonHousingRows =
        {
            ".11111....",
            "1444213331",
            "1333212221",
            ".11111....",
        };

        // Cannon shot, 8 x 8 px = 0.5 units, drawn at size * 2 so draw size 0.35 is 0.35 across.
        // Bright face toward +x; the shot is turned to its flight direction.
        static readonly string[] CannonShotRows =
        {
            "..2222..",
            ".233442.",
            "23445542",
            "23455552",
            "23455552",
            "23445542",
            ".233442.",
            "..2222..",
        };

        static readonly string[] SolidRows =
        {
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
            "1111111111111111",
        };

        public const int FrameCount = 8;

        public const float FramesPerSecond = 12f;

        // Generator autocannon is 50px wide and the live pod is CannonPodLength, so these housings share that scale.
        public static float WeaponPixelsPerUnit => 50f / CannonPodLength;

        // Rule A: the live still's canvas at 16 pixels per unit. Frame 0 is the sprite the still checks compare.
        // Eight PNGs, one cell each. A strip of those cells is the same pictures; the game does not load the strip.
        public static Sprite MechBody() => BodyFrame("mech_side_0.png", MechRows);
        public static Sprite MechSide(int frame) => frame <= 0 ? MechBody() : BodyFrame($"mech_side_{frame}.png", MechRows);
        public static Sprite MechFront() => BodyFrame("mech_front.png", MechRows);
        public static Sprite MechBack() => BodyFrame("mech_back.png", MechRows);

        public static Sprite NormalEnemy() => BodyFrame("hostile_side_0.png", NormalEnemyRows);
        public static Sprite NormalSide(int frame) => frame <= 0 ? NormalEnemy() : BodyFrame($"hostile_side_{frame}.png", NormalEnemyRows);
        public static Sprite HostileFront() => BodyFrame("hostile_front.png", NormalEnemyRows);
        public static Sprite HostileBack() => BodyFrame("hostile_back.png", NormalEnemyRows);

        public static Sprite EliteBody() => BodyFrame("elite_side_0.png", SolidRows);
        public static Sprite EliteSide(int frame) => frame <= 0 ? EliteBody() : BodyFrame($"elite_side_{frame}.png", SolidRows);
        public static Sprite EliteFront() => BodyFrame("elite_front.png", SolidRows);
        public static Sprite EliteBack() => BodyFrame("elite_back.png", SolidRows);

        public static Sprite RangedBody() => BodyFrame("ranged_side_0.png", SolidRows);
        public static Sprite RangedSide(int frame) => frame <= 0 ? RangedBody() : BodyFrame($"ranged_side_{frame}.png", SolidRows);
        public static Sprite RangedFront() => BodyFrame("ranged_front.png", SolidRows);
        public static Sprite RangedBack() => BodyFrame("ranged_back.png", SolidRows);

        public static Sprite CannonHousing()
        {
            const string key = "cannon-pod";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var path = Path.Combine(Application.streamingAssetsPath, "cannon-pod.png");
            if (!File.Exists(path)) return Pixels("cannon-housing", CannonHousingRows);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return Pixels("cannon-housing", CannonHousingRows);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            float ppu = tex.width / CannonPodLength;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite CannonFire(int frame)
        {
            if (frame <= 0) return CannonHousing();
            return PodFrame($"cannon_fire_{frame}.png");
        }

        public static Sprite CannonShot() => BodyFrame("cannon_shot_0.png", CannonShotRows);
        public static Sprite CannonShotFrame(int frame) => frame <= 0 ? CannonShot() : BodyFrame($"cannon_shot_{frame}.png", CannonShotRows);

        // Sniper, minigun, and rocket housings. The bolter housing waits on the 116x56 / 72x36 choice.
        public static Sprite WeaponHousing(WeaponId id) => WeaponFire(id, 0);

        public static Sprite WeaponFire(WeaponId id, int frame)
        {
            string name = HousingName(id);
            if (name == null) return null;
            string file = $"{name}_fire_{Mathf.Max(0, frame)}.png";
            return LoadWeapon(file);
        }

        public static Sprite WeaponShot(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Cannons: return CannonShot();
                case WeaponId.Sniper: return BodyFrame("sniper_shot_0.png", CannonShotRows);
                case WeaponId.Minigun: return BodyFrame("minigun_shot_0.png", CannonShotRows);
                case WeaponId.Bolter: return BodyFrame("bolter_shot_0.png", CannonShotRows);
                case WeaponId.Rocket: return BodyFrame("rocket_shot_0.png", CannonShotRows);
                default: return null;
            }
        }

        public static Sprite WeaponShotFrame(WeaponId id, int frame)
        {
            if (frame <= 0) return WeaponShot(id);
            switch (id)
            {
                case WeaponId.Cannons: return CannonShotFrame(frame);
                case WeaponId.Sniper: return BodyFrame($"sniper_shot_{frame}.png", CannonShotRows);
                case WeaponId.Minigun: return BodyFrame($"minigun_shot_{frame}.png", CannonShotRows);
                case WeaponId.Bolter: return BodyFrame($"bolter_shot_{frame}.png", CannonShotRows);
                case WeaponId.Rocket: return BodyFrame($"rocket_shot_{frame}.png", CannonShotRows);
                default: return null;
            }
        }

        static string HousingName(WeaponId id)
        {
            switch (id)
            {
                case WeaponId.Sniper: return "sniper";
                case WeaponId.Minigun: return "minigun";
                case WeaponId.Rocket: return "rocket";
                default: return null;
            }
        }

        static Sprite LoadWeapon(string file)
        {
            string key = "weapon/" + file;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var sprite = LoadFrame(file, WeaponPixelsPerUnit);
            if (sprite == null) return null;
            Cache[key] = sprite;
            return sprite;
        }

        // Drawn width stays 2.5. The side still's opaque body is about 1.79 against the old circle.
        public static Sprite BossFront() => BossStill("boss_front.png");
        public static Sprite BossSide() => BossStill("boss_side.png");
        public static Sprite BossBack() => BossStill("boss_back.png");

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

        // Ground mark for a Brand: faint fill with a solid rim. size px across.
        public static Sprite Disc(int size = 32)
        {
            string key = "disc" + size;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var tex = NewTexture(size, size);
            var px = new Color32[size * size];
            float c = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                byte a = d > c + 0.5f ? (byte)0 : d > c - 1.5f ? (byte)255 : (byte)70;
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
            return Finish(key, tex, px, size, size, new Vector2(0.5f, 0.5f));
        }

        // Ground mark for a Fan: a wedge of the given angle, apex at the pivot, pointing toward +x.
        // radius px long, so the world length is radius / PixelsPerUnit * scale.
        public static Sprite Wedge(int radius = 64, float degrees = 80f)
        {
            string key = $"wedge{radius}_{degrees:0}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            float half = degrees * 0.5f * Mathf.Deg2Rad;
            int w = radius;
            int h = 2 * Mathf.CeilToInt(radius * Mathf.Sin(half)) + 2;
            var tex = NewTexture(w, h);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = x + 0.5f, dy = y + 0.5f - h * 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(Mathf.Abs(dy), dx);
                byte a;
                if (r > radius || ang > half) a = 0;
                else if (r > radius - 1.5f || (half - ang) * r < 1.5f) a = 255;
                else a = 60;
                px[y * w + x] = new Color32(255, 255, 255, a);
            }
            return Finish(key, tex, px, w, h, new Vector2(0f, 0.5f));
        }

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

        static Sprite BodyFrame(string file, string[] fallback)
        {
            string key = "frame/" + file;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var sprite = LoadFrame(file, PixelsPerUnit);
            if (sprite != null)
            {
                Cache[key] = sprite;
                return sprite;
            }
            return Pixels(key, fallback);
        }

        static Sprite PodFrame(string file)
        {
            string key = "pod/" + file;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var path = Path.Combine(Application.streamingAssetsPath, "frames", file);
            if (!File.Exists(path)) return CannonHousing();
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return CannonHousing();
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            float ppu = tex.width / CannonPodLength;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        static Sprite BossStill(string file)
        {
            string key = "boss/" + file;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var path = Path.Combine(Application.streamingAssetsPath, "frames", file);
            if (!File.Exists(path)) return Circle();
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return Circle();
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            // One unit wide before the body's 2.5 scale, so every facing draws 2.5 across.
            float ppu = tex.width;
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        static Sprite LoadFrame(string file, float ppu)
        {
            var path = Path.Combine(Application.streamingAssetsPath, "frames", file);
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(path))) return null;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
        }

        static Sprite Pixels(string key, string[] rows)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int h = rows.Length, w = rows[0].Length;
            var tex = NewTexture(w, h);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                // Rows are written top-down; texture rows run bottom-up.
                string row = rows[h - 1 - y];
                for (int x = 0; x < w; x++)
                {
                    char c = row[x];
                    if (c == '.') { px[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    byte v = (byte)Mathf.RoundToInt(Shades[c - '0'] * 255f);
                    px[y * w + x] = new Color32(v, v, v, 255);
                }
            }
            return Finish(key, tex, px, w, h, new Vector2(0.5f, 0.5f));
        }

        static Sprite Shape(string key, int size, Func<int, int, bool> fill)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var tex = NewTexture(size, size);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = fill(x, y) ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            return Finish(key, tex, px, size, size, new Vector2(0.5f, 0.5f));
        }

        static Texture2D NewTexture(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        static Sprite Finish(string key, Texture2D tex, Color32[] px, int w, int h, Vector2 pivot)
        {
            tex.SetPixels32(px);
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, PixelsPerUnit, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }
    }
}
