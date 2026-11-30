using System.Collections.Generic;
using UnityEngine;

namespace BPChecklist
{
    /// <summary>
    /// Sprites drawn in code, so the UI needs no image assets:
    /// a 9-sliced rounded rectangle and a small set of solid icons (white, tinted by the Image colour).
    /// </summary>
    public static class UiSprites
    {
        public enum Icon { Play, Pause, Next, Reset, Gear, Close, Check, ChevronDown, ChevronRight, List, Compact, Dot }

        /// <summary>Corner radius of the rounded sprite in texture pixels. Image.pixelsPerUnitMultiplier = RoundRadius / wanted radius.</summary>
        public const float RoundRadius = 16f;

        static Sprite rounded;
        static readonly Dictionary<Icon, Sprite> icons = new Dictionary<Icon, Sprite>();

        // ------------------------------------------------------------------ rounded rectangle

        public static Sprite Rounded
        {
            get
            {
                if (rounded != null) return rounded;

                int r = (int)RoundRadius;
                int size = r * 2 + 4;                    // 4 px flat middle that the 9-slice stretches
                float cMin = r, cMax = size - r;         // corner-circle centres lie on this square
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float fx = x + 0.5f, fy = y + 0.5f;
                        float dx = Mathf.Max(cMin - fx, 0f, fx - cMax);
                        float dy = Mathf.Max(cMin - fy, 0f, fy - cMax);
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(r - d + 0.5f) * 255f);
                        px[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                var tex = NewTexture(size, px);
                rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                                        SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                rounded.name = "BP_Rounded";
                return rounded;
            }
        }

        // ------------------------------------------------------------------ icons

        public static Sprite Get(Icon icon)
        {
            Sprite s;
            if (icons.TryGetValue(icon, out s) && s != null) return s;

            const int size = 48;   // drawn on a 48 px grid
            const int ss = 4;      // 4x4 supersampling for smooth edges
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < ss; sy++)
                    {
                        for (int sx = 0; sx < ss; sx++)
                        {
                            // u, v in -1..1; v points up (texture rows start at the bottom)
                            float u = (x + (sx + 0.5f) / ss) / size * 2f - 1f;
                            float v = (y + (sy + 0.5f) / ss) / size * 2f - 1f;
                            if (Inside(icon, u, v)) hits++;
                        }
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / (ss * ss)));
                }
            }

            var tex = NewTexture(size, px);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            s.name = "BP_Icon_" + icon;
            icons[icon] = s;
            return s;
        }

        static bool Inside(Icon icon, float u, float v)
        {
            switch (icon)
            {
                case Icon.Play:
                    return Tri(u, v, -0.42f, -0.62f, -0.42f, 0.62f, 0.66f, 0f);

                case Icon.Pause:
                    return Box(u, v, -0.52f, -0.62f, -0.16f, 0.62f) || Box(u, v, 0.16f, -0.62f, 0.52f, 0.62f);

                case Icon.Next:
                    return Tri(u, v, -0.62f, -0.58f, -0.62f, 0.58f, 0.30f, 0f) || Box(u, v, 0.36f, -0.58f, 0.58f, 0.58f);

                case Icon.Reset:
                {
                    // counter-clockwise arrow: a ring with a gap at the upper right and a head at the gap's lower end
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Atan2(v, u) * Mathf.Rad2Deg;
                    if (a < 0f) a += 360f;
                    bool ring = r > 0.40f && r < 0.62f && !(a > 20f && a < 80f);
                    float c20 = Mathf.Cos(20f * Mathf.Deg2Rad), s20 = Mathf.Sin(20f * Mathf.Deg2Rad);
                    float c55 = Mathf.Cos(55f * Mathf.Deg2Rad), s55 = Mathf.Sin(55f * Mathf.Deg2Rad);
                    bool head = Tri(u, v, 0.80f * c20, 0.80f * s20, 0.22f * c20, 0.22f * s20, 0.51f * c55, 0.51f * s55);
                    return ring || head;
                }

                case Icon.Gear:
                {
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Atan2(v, u) * Mathf.Rad2Deg + 360f;
                    float t = Mathf.Repeat(a / 45f, 1f);          // 8 teeth
                    float outer = t < 0.5f ? 0.76f : 0.58f;
                    return r < outer && r > 0.24f;
                }

                case Icon.Close:
                    return Mathf.Abs(u) < 0.62f && Mathf.Abs(v) < 0.62f
                        && (Mathf.Abs(u - v) < 0.18f || Mathf.Abs(u + v) < 0.18f);

                case Icon.Check:
                    return Seg(u, v, -0.58f, 0.02f, -0.18f, -0.40f, 0.15f) || Seg(u, v, -0.18f, -0.40f, 0.62f, 0.46f, 0.15f);

                case Icon.ChevronRight:
                    return Seg(u, v, -0.22f, 0.52f, 0.28f, 0f, 0.14f) || Seg(u, v, 0.28f, 0f, -0.22f, -0.52f, 0.14f);

                case Icon.ChevronDown:
                    return Seg(u, v, -0.52f, 0.22f, 0f, -0.28f, 0.14f) || Seg(u, v, 0f, -0.28f, 0.52f, 0.22f, 0.14f);

                case Icon.List:
                    return Box(u, v, -0.62f, 0.32f, 0.62f, 0.52f) || Box(u, v, -0.62f, -0.10f, 0.62f, 0.10f)
                        || Box(u, v, -0.62f, -0.52f, 0.62f, -0.32f);

                case Icon.Compact:
                    return Box(u, v, -0.62f, 0.02f, 0.62f, 0.52f) || Box(u, v, -0.62f, -0.52f, 0.62f, -0.32f);

                case Icon.Dot:
                    return u * u + v * v < 0.55f * 0.55f;
            }
            return false;
        }

        // ------------------------------------------------------------------ shape tests

        static bool Box(float u, float v, float x0, float y0, float x1, float y1)
        {
            return u >= x0 && u <= x1 && v >= y0 && v <= y1;
        }

        static bool Tri(float u, float v, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (u - bx) * (ay - by) - (ax - bx) * (v - by);
            float d2 = (u - cx) * (by - cy) - (bx - cx) * (v - cy);
            float d3 = (u - ax) * (cy - ay) - (cx - ax) * (v - ay);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        // within half-width w of the segment a-b (round ends)
        static bool Seg(float u, float v, float ax, float ay, float bx, float by, float w)
        {
            float vx = bx - ax, vy = by - ay;
            float len2 = vx * vx + vy * vy;
            float t = len2 > 0f ? Mathf.Clamp01(((u - ax) * vx + (v - ay) * vy) / len2) : 0f;
            float dx = u - (ax + t * vx), dy = v - (ay + t * vy);
            return dx * dx + dy * dy <= w * w;
        }

        static Texture2D NewTexture(int size, Color32[] px)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontSave;
            tex.SetPixels32(px);
            tex.Apply(false, true);   // upload and free the CPU copy
            return tex;
        }
    }
}
