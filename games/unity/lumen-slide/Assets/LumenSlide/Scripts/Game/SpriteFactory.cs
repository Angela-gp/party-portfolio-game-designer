// Спрайты генерируются кодом: проекту не нужны картинки.
using UnityEngine;

namespace LumenSlide.Game
{
    public static class SpriteFactory
    {
        const int Size = 64;
        static Sprite square, circle, glow, ring, crack;
        static Material material;

        public static Material SpriteMaterial
        {
            get
            {
                if (material == null)
                {
                    var shader = Shader.Find("Sprites/Default");
                    if (shader != null) material = new Material(shader);
                }
                return material;
            }
        }

        public static Sprite Square => square != null ? square : (square = Make((x, y) => RoundedRect(x, y, 12f)));
        public static Sprite Circle => circle != null ? circle : (circle = Make((x, y) => Disk(x, y, 0.5f)));
        public static Sprite Glow => glow != null ? glow : (glow = Make(GlowAlpha));
        public static Sprite Ring => ring != null ? ring : (ring = Make((x, y) => Mathf.Clamp01(Disk(x, y, 0.5f) - Disk(x, y, 0.36f))));
        public static Sprite Crack => crack != null ? crack : (crack = Make(CrackAlpha));

        delegate float AlphaFn(float x, float y);

        static Sprite Make(AlphaFn fn)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float a = Mathf.Clamp01(fn((x + 0.5f) / Size, (y + 0.5f) / Size));
                    px[y * Size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
        }

        static float RoundedRect(float x, float y, float radiusPx)
        {
            float r = radiusPx / Size;
            float dx = Mathf.Max(Mathf.Abs(x - 0.5f) - (0.5f - r), 0f);
            float dy = Mathf.Max(Mathf.Abs(y - 0.5f) - (0.5f - r), 0f);
            float d = Mathf.Sqrt(dx * dx + dy * dy) - r;
            return Mathf.Clamp01(0.5f - d * Size);
        }

        static float Disk(float x, float y, float radius)
        {
            float d = Mathf.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f)) - radius;
            return Mathf.Clamp01(0.5f - d * Size);
        }

        static float GlowAlpha(float x, float y)
        {
            float d = Mathf.Sqrt((x - 0.5f) * (x - 0.5f) + (y - 0.5f) * (y - 0.5f)) * 2f;
            float k = Mathf.Clamp01(1f - d);
            return k * k;
        }

        static float Line(float x, float y, float x0, float y0, float x1, float y1, float width)
        {
            float vx = x1 - x0, vy = y1 - y0;
            float t = Mathf.Clamp01(((x - x0) * vx + (y - y0) * vy) / (vx * vx + vy * vy));
            float px = x0 + vx * t - x, py = y0 + vy * t - y;
            float d = Mathf.Sqrt(px * px + py * py);
            return Mathf.Clamp01((width - d) * Size);
        }

        static float CrackAlpha(float x, float y)
        {
            float a = 0f;
            a = Mathf.Max(a, Line(x, y, 0.15f, 0.2f, 0.45f, 0.5f, 0.025f));
            a = Mathf.Max(a, Line(x, y, 0.45f, 0.5f, 0.85f, 0.4f, 0.025f));
            a = Mathf.Max(a, Line(x, y, 0.45f, 0.5f, 0.55f, 0.85f, 0.025f));
            a = Mathf.Max(a, Line(x, y, 0.55f, 0.85f, 0.3f, 0.95f, 0.02f));
            a = Mathf.Max(a, Line(x, y, 0.85f, 0.4f, 0.95f, 0.15f, 0.02f));
            return a;
        }

        public static SpriteRenderer Add(Transform parent, string name, Sprite sprite, Color color, Vector3 localPos, float scale, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            if (SpriteMaterial != null) sr.sharedMaterial = SpriteMaterial;
            return sr;
        }
    }
}
