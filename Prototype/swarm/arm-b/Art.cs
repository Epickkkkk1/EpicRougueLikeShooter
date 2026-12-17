using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public static class Art
    {
        public const int PixelsPerUnit = 16;

        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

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
    }
}
