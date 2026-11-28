using System.Collections.Generic;
using UnityEngine;

namespace RealisticDriving
{
    /// <summary>Periodic (tileable) value-noise used for texture synthesis.</summary>
    public static class TileNoise
    {
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        public static float Hash01(int x, int y, int seed) { return Hash(x, y, seed); }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        public static float Value(float x, float y, int periodX, int periodY, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            int xa = Mod(x0, periodX), xb = Mod(x0 + 1, periodX);
            int ya = Mod(y0, periodY), yb = Mod(y0 + 1, periodY);
            float a = Hash(xa, ya, seed), b = Hash(xb, ya, seed), c = Hash(xa, yb, seed), d = Hash(xb, yb, seed);
            float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        /// <summary>Fractal noise over the unit square, periodic with period 1 in u and v.</summary>
        public static float Fbm(float u, float v, int periodX, int periodY, int octaves, int seed, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            int px = periodX, py = periodY;
            for (int o = 0; o < octaves; o++)
            {
                sum += Value(u * px, v * py, px, py, seed + o * 131) * amp;
                norm += amp;
                amp *= gain;
                px *= 2; py *= 2;
            }
            return sum / norm;
        }

        public static float Fbm(float u, float v, int period, int octaves, int seed, float gain = 0.5f)
        {
            return Fbm(u, v, period, period, octaves, seed, gain);
        }
    }

    public sealed class TextureSet
    {
        public Texture2D Albedo, Normal, Mask, Emission;
    }

    public enum FacadeStyle { GlassCurtain, ConcreteRibbon, Brick, Stone, DarkGlass, Residential }

    public sealed class RoadMarking
    {
        public float Offset;        // meters from the left edge of the texture to the line centre
        public float Width = 0.12f;
        public bool Yellow;
        public bool Dashed;
        public float DashLength = 3f;
    }

    public sealed class RoadProfile
    {
        public float Width = 7f;
        public float TileLength = 12f;
        public float GutterLeft, GutterRight;
        public readonly List<RoadMarking> Markings = new List<RoadMarking>();
        public readonly List<float> WheelTracks = new List<float>();
    }

    /// <summary>
    /// Runtime texture synthesis. Every texture is generated deterministically from noise so the
    /// project needs no imported art; results are cached for the session.
    /// </summary>
    public static class ProceduralTextures
    {
        static Texture2D _paintFlake, _tread, _smoke, _skid, _honeycomb, _soft, _leaves, _louver, _plate;
        static TextureSet _asphalt, _sidewalk, _grass, _roof, _bark, _concrete, _studioFloor, _storefront, _dirt;
        static readonly Dictionary<int, TextureSet> _facades = new Dictionary<int, TextureSet>();
        static float[] _asphaltHeight;
        static Color32[] _asphaltColor;
        const int AsphaltBaseRes = 512;
        const float AsphaltBaseMeters = 4f;

        // ------------------------------------------------------------------ helpers

        public static Texture2D Create(int w, int h, Color32[] px, bool linear, bool compress = false,
                                       TextureWrapMode wrap = TextureWrapMode.Repeat, int aniso = 4, string name = "Generated")
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, linear);
            tex.name = name;
            tex.wrapMode = wrap;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = aniso;
            tex.SetPixels32(px);
            tex.Apply(true, false);
            if (compress)
            {
                tex.Compress(true);
                tex.Apply(false, true);
            }
            else tex.Apply(false, true);
            return tex;
        }

        public static Color32[] NormalFromHeight(float[] h, int w, int hgt, float strength, bool wrap = true)
        {
            var px = new Color32[w * hgt];
            for (int y = 0; y < hgt; y++)
            {
                int ym = wrap ? (y - 1 + hgt) % hgt : Mathf.Max(0, y - 1);
                int yp = wrap ? (y + 1) % hgt : Mathf.Min(hgt - 1, y + 1);
                for (int x = 0; x < w; x++)
                {
                    int xm = wrap ? (x - 1 + w) % w : Mathf.Max(0, x - 1);
                    int xp = wrap ? (x + 1) % w : Mathf.Min(w - 1, x + 1);
                    float dx = (h[y * w + xp] - h[y * w + xm]) * strength;
                    float dy = (h[yp * w + x] - h[ym * w + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * w + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255f), (byte)((n.y * 0.5f + 0.5f) * 255f), (byte)((n.z * 0.5f + 0.5f) * 255f), 255);
                }
            }
            return px;
        }

        static byte B(float v) { return (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255); }
        static Color32 C(float r, float g, float b, float a = 1f) { return new Color32(B(r), B(g), B(b), B(a)); }
        static Color32 Mask(float metallic, float smoothness) { return new Color32(B(metallic), 0, 0, B(smoothness)); }

        static Texture2D Solid(Color32 c, bool linear)
        {
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            return Create(4, 4, px, linear);
        }

        // ------------------------------------------------------------------ small textures

        public static Texture2D PaintFlakeNormal
        {
            get
            {
                if (_paintFlake != null) return _paintFlake;
                const int R = 256;
                var h = new float[R * R];
                var rnd = new FastRandom(77);
                for (int i = 0; i < h.Length; i++) h[i] = rnd.Next01();
                // Slight blur so flakes read as tiny facets instead of pixel noise.
                var hb = new float[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                        hb[y * R + x] = (h[y * R + x] * 2f + h[y * R + (x + 1) % R] + h[((y + 1) % R) * R + x]) * 0.25f;
                _paintFlake = Create(R, R, NormalFromHeight(hb, R, R, 1.2f), true, false, TextureWrapMode.Repeat, 8, "PaintFlake");
                return _paintFlake;
            }
        }

        public static Texture2D TireTreadNormal
        {
            get
            {
                if (_tread != null) return _tread;
                const int W = 128, H = 512;
                var h = new float[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float u = x / (float)W, v = y / (float)H;
                        float groove = 0f;
                        // Four circumferential grooves.
                        float[] gx = { 0.18f, 0.39f, 0.61f, 0.82f };
                        foreach (var g in gx) groove = Mathf.Max(groove, 1f - Mathf.Clamp01(Mathf.Abs(u - g) * 40f));
                        // Lateral sipes, angled, on the shoulders.
                        float sipe = Mathf.Abs(Mathf.Repeat(v * 48f + u * 3f, 1f) - 0.5f) < 0.07f && (u < 0.16f || u > 0.84f) ? 1f : 0f;
                        h[y * W + x] = 1f - Mathf.Max(groove, sipe * 0.8f);
                    }
                _tread = Create(W, H, NormalFromHeight(h, W, H, 2.5f), true, false, TextureWrapMode.Repeat, 4, "TireTread");
                return _tread;
            }
        }

        public static Texture2D SmokeTexture
        {
            get
            {
                if (_smoke != null) return _smoke;
                const int R = 128;
                var px = new Color32[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                        float n = TileNoise.Fbm(u, v, 4, 4, 9);
                        float a = Mathf.Clamp01(1f - d) * (0.55f + 0.6f * n);
                        a = a * a * (3f - 2f * a);
                        px[y * R + x] = C(1f, 1f, 1f, a);
                    }
                _smoke = Create(R, R, px, false, false, TextureWrapMode.Clamp, 1, "Smoke");
                return _smoke;
            }
        }

        public static Texture2D SkidTexture
        {
            get
            {
                if (_skid != null) return _skid;
                const int W = 64, H = 64;
                var px = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float u = x / (float)W, v = y / (float)H;
                        float edge = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 7f);
                        float streak = 0.65f + 0.35f * TileNoise.Fbm(u * 0.25f, v, 16, 2, 4, 3);
                        px[y * W + x] = C(0.05f, 0.05f, 0.05f, edge * streak);
                    }
                _skid = Create(W, H, px, false, false, TextureWrapMode.Repeat, 2, "Skid");
                return _skid;
            }
        }

        public static Texture2D SoftDot
        {
            get
            {
                if (_soft != null) return _soft;
                const int R = 64;
                var px = new Color32[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(R * 0.5f, R * 0.5f)) / (R * 0.5f);
                        float a = Mathf.Clamp01(1f - d);
                        px[y * R + x] = C(1f, 1f, 1f, a * a);
                    }
                _soft = Create(R, R, px, false, false, TextureWrapMode.Clamp, 1, "SoftDot");
                return _soft;
            }
        }

        public static Texture2D Honeycomb
        {
            get
            {
                if (_honeycomb != null) return _honeycomb;
                const int R = 128;
                var px = new Color32[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R * 4f, v = y / (float)R * 4f * 0.866f * 2f;
                        float row = Mathf.Floor(v);
                        float uu = u + (((int)row & 1) == 1 ? 0.5f : 0f);
                        float fx = Mathf.Repeat(uu, 1f) - 0.5f, fy = Mathf.Repeat(v, 1f) - 0.5f;
                        float d = Mathf.Max(Mathf.Abs(fx) * 1.15f + Mathf.Abs(fy) * 0.55f, Mathf.Abs(fy) * 1.1f);
                        float c = d > 0.42f ? 0.16f : 0.02f;
                        px[y * R + x] = C(c, c, c * 1.05f, 1f);
                    }
                _honeycomb = Create(R, R, px, false, false, TextureWrapMode.Repeat, 4, "Honeycomb");
                return _honeycomb;
            }
        }

        public static Texture2D Louvers
        {
            get
            {
                if (_louver != null) return _louver;
                const int R = 128;
                var px = new Color32[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float f = Mathf.Repeat(x / 8f, 1f);
                        float c = f < 0.35f ? 0.015f : 0.10f + 0.05f * f;
                        px[y * R + x] = C(c, c, c, 1f);
                    }
                _louver = Create(R, R, px, false, false, TextureWrapMode.Repeat, 4, "Louvers");
                return _louver;
            }
        }

        // 5x7 bitmap font for licence plates (digits and a few letters).
        static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            {'0',"01110100011001110101110011000101110"},{'1',"00100011000010000100001000010001110"},
            {'2',"01110100010000100010001000100011111"},{'3',"11110000010000101110000010000111110"},
            {'4',"00010001100101010010111110001000010"},{'5',"11111100001111000001000011000101110"},
            {'6',"00110010001000011110100011000101110"},{'7',"11111000010001000100010000100001000"},
            {'8',"01110100011000101110100011000101110"},{'9',"01110100011000101111000010001001100"},
            {'R',"11110100011000111110101001001010001"},{'D',"11100100101000110001100011001011100"},
            {'S',"01111100001000001110000010000111110"},{'A',"01110100011000111111100011000110001"},
            {'X',"10001100010101000100010101000110001"},{'K',"10001100101010011000101001001010001"},
            {'M',"10001110111010110101100011000110001"},{'E',"11111100001000011110100001000011111"},
            {'-',"00000000000000011111000000000000000"},{' ',"00000000000000000000000000000000000"},
        };

        public static Texture2D PlateTexture(string text, bool european)
        {
            const int W = 256, H = 64;
            var px = new Color32[W * H];
            Color32 bg = european ? C(0.92f, 0.92f, 0.9f) : C(0.95f, 0.95f, 0.93f);
            Color32 ink = C(0.05f, 0.05f, 0.07f);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (x < 3 || x > W - 4 || y < 3 || y > H - 4) px[y * W + x] = ink;
            int startX = 14;
            if (european)
            {
                for (int y = 3; y < H - 3; y++)
                    for (int x = 3; x < 26; x++) px[y * W + x] = C(0.05f, 0.2f, 0.65f);
                startX = 34;
            }
            int scale = 6;
            int cx = startX;
            foreach (char ch in text.ToUpperInvariant())
            {
                string g;
                if (!Glyphs.TryGetValue(ch, out g)) g = Glyphs[' '];
                for (int gy = 0; gy < 7; gy++)
                    for (int gx = 0; gx < 5; gx++)
                        if (g[gy * 5 + gx] == '1')
                            for (int sy = 0; sy < scale; sy++)
                                for (int sx = 0; sx < scale - 2; sx++)
                                {
                                    int px0 = cx + gx * (scale - 2) + sx;
                                    int py0 = H - 11 - (gy * scale + sy);
                                    if (px0 >= 0 && px0 < W && py0 >= 0 && py0 < H) px[py0 * W + px0] = ink;
                                }
                cx += 5 * (scale - 2) + 5;
                if (cx > W - 20) break;
            }
            return Create(W, H, px, false, false, TextureWrapMode.Clamp, 2, "Plate");
        }

        // ------------------------------------------------------------------ ground surfaces

        static void EnsureAsphaltBase()
        {
            if (_asphaltHeight != null) return;
            const int R = AsphaltBaseRes;
            _asphaltHeight = new float[R * R];
            _asphaltColor = new Color32[R * R];
            var rnd = new FastRandom(11);
            for (int y = 0; y < R; y++)
                for (int x = 0; x < R; x++)
                {
                    float u = x / (float)R, v = y / (float)R;
                    float coarse = TileNoise.Fbm(u, v, 6, 3, 21);
                    float fine = TileNoise.Fbm(u, v, 96, 2, 33);
                    float grain = rnd.Next01();
                    float stone = grain > 0.93f ? 1f : grain < 0.05f ? -1f : 0f;
                    float h = fine * 0.6f + grain * 0.4f;
                    _asphaltHeight[y * R + x] = h;
                    float g = 0.30f + (coarse - 0.5f) * 0.10f + (fine - 0.5f) * 0.10f + stone * 0.08f;
                    _asphaltColor[y * R + x] = C(g, g * 0.995f, g * 1.01f, 0.18f + fine * 0.14f + (stone > 0f ? 0.1f : 0f));
                }
        }

        /// <summary>Plain tileable asphalt (4 m tile); alpha channel of the colour carries smoothness.</summary>
        public static TextureSet Asphalt
        {
            get
            {
                if (_asphalt != null) return _asphalt;
                EnsureAsphaltBase();
                const int R = AsphaltBaseRes;
                var mask = new Color32[R * R];
                var alb = new Color32[R * R];
                for (int i = 0; i < mask.Length; i++)
                {
                    var c = _asphaltColor[i];
                    mask[i] = Mask(0f, c.a / 255f);
                    alb[i] = new Color32(c.r, c.g, c.b, 255);
                }
                _asphalt = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 8, "Asphalt"),
                    Normal = Create(R, R, NormalFromHeight(_asphaltHeight, R, R, 3f), true, false, TextureWrapMode.Repeat, 8, "AsphaltN"),
                    Mask = Create(R, R, mask, true, false, TextureWrapMode.Repeat, 8, "AsphaltM"),
                };
                return _asphalt;
            }
        }

        /// <summary>
        /// Road surface with baked lane markings. U spans the road width; V tiles every TileLength meters.
        /// </summary>
        public static TextureSet Road(RoadProfile p, int resX = 1024, int resY = 1024)
        {
            EnsureAsphaltBase();
            const int R = AsphaltBaseRes;
            var alb = new Color32[resX * resY];
            var mask = new Color32[resX * resY];
            var height = new float[resX * resY];
            for (int y = 0; y < resY; y++)
            {
                float ym = (y + 0.5f) / resY * p.TileLength;
                int by = (int)(Mathf.Repeat(ym / AsphaltBaseMeters, 1f) * R) % R;
                for (int x = 0; x < resX; x++)
                {
                    float xm = (x + 0.5f) / resX * p.Width;
                    int bx = (int)(Mathf.Repeat(xm / AsphaltBaseMeters, 1f) * R) % R;
                    var basec = _asphaltColor[by * R + bx];
                    float g = basec.r / 255f;
                    float smooth = basec.a / 255f;
                    float h = _asphaltHeight[by * R + bx];

                    // Polished wheel tracks are darker and slightly smoother.
                    foreach (var wt in p.WheelTracks)
                    {
                        float d = Mathf.Abs(xm - wt);
                        float k = Mathf.Exp(-d * d / 0.08f);
                        g -= 0.035f * k;
                        smooth += 0.05f * k;
                    }
                    // Long-wave staining that tiles along V.
                    float stain = TileNoise.Fbm(xm / p.Width, ym / p.TileLength, 3, 2, 2, 55);
                    g += (stain - 0.5f) * 0.06f;

                    float r = g, gg = g, b = g * 1.01f;
                    // Concrete gutters at the curbs.
                    if (xm < p.GutterLeft || xm > p.Width - p.GutterRight)
                    {
                        float cg = 0.52f + (h - 0.5f) * 0.08f;
                        r = cg; gg = cg * 0.99f; b = cg * 0.96f;
                        smooth = 0.2f;
                        h = h * 0.3f + 0.6f;
                        float seam = Mathf.Repeat(ym, 3f) < 0.02f ? 1f : 0f;
                        if (seam > 0f) { r *= 0.6f; gg *= 0.6f; b *= 0.6f; }
                    }

                    // Paint markings (worn thermoplastic).
                    foreach (var m in p.Markings)
                    {
                        float d = Mathf.Abs(xm - m.Offset);
                        if (d > m.Width * 0.5f) continue;
                        if (m.Dashed && Mathf.Repeat(ym, p.TileLength) > m.DashLength) continue;
                        float wear = Mathf.Clamp01(0.75f + (TileNoise.Fbm(xm / p.Width, ym / p.TileLength, 40, 120, 3, 77) - 0.5f) * 1.6f);
                        Color pc = m.Yellow ? new Color(0.86f, 0.66f, 0.14f) : new Color(0.86f, 0.86f, 0.83f);
                        r = Mathf.Lerp(r, pc.r, wear); gg = Mathf.Lerp(gg, pc.g, wear); b = Mathf.Lerp(b, pc.b, wear);
                        smooth = Mathf.Lerp(smooth, 0.42f, wear);
                        h = Mathf.Lerp(h, 0.85f, wear);
                    }
                    int i = y * resX + x;
                    alb[i] = C(r, gg, b);
                    mask[i] = Mask(0f, Mathf.Clamp01(smooth));
                    height[i] = h;
                }
            }
            return new TextureSet
            {
                Albedo = Create(resX, resY, alb, false, true, TextureWrapMode.Repeat, 9, "Road"),
                Normal = Create(resX, resY, NormalFromHeight(height, resX, resY, 2.2f), true, false, TextureWrapMode.Repeat, 9, "RoadN"),
                Mask = Create(resX, resY, mask, true, false, TextureWrapMode.Repeat, 9, "RoadM"),
            };
        }

        /// <summary>Crosswalk strip: U spans the road width, V spans depth (0 = intersection side).</summary>
        public static TextureSet Crosswalk(float width, float depth, float stopLineFrom, float stopLineTo)
        {
            EnsureAsphaltBase();
            const int R = AsphaltBaseRes;
            int resX = 1024, resY = Mathf.Max(64, Mathf.RoundToInt(1024 * depth / width / 4f) * 4);
            var alb = new Color32[resX * resY];
            var mask = new Color32[resX * resY];
            var height = new float[resX * resY];
            for (int y = 0; y < resY; y++)
            {
                float ym = (y + 0.5f) / resY * depth;
                int by = (int)(Mathf.Repeat(ym / AsphaltBaseMeters, 1f) * R) % R;
                for (int x = 0; x < resX; x++)
                {
                    float xm = (x + 0.5f) / resX * width;
                    int bx = (int)(Mathf.Repeat(xm / AsphaltBaseMeters, 1f) * R) % R;
                    var basec = _asphaltColor[by * R + bx];
                    float g = basec.r / 255f, smooth = basec.a / 255f, h = _asphaltHeight[by * R + bx];
                    float r = g, gg = g, b = g * 1.01f;
                    bool paint = false;
                    // Zebra bars 0.5 m wide every 1.1 m, 3 m long.
                    if (ym > 0.4f && ym < 3.4f && Mathf.Repeat(xm, 1.1f) < 0.55f && xm > 0.6f && xm < width - 0.6f) paint = true;
                    // Stop line on the approach half.
                    if (ym > depth - 0.7f && ym < depth - 0.3f && xm > stopLineFrom && xm < stopLineTo) paint = true;
                    if (paint)
                    {
                        float wear = Mathf.Clamp01(0.7f + (TileNoise.Fbm(xm / width, ym / depth, 30, 8, 3, 91) - 0.5f) * 1.5f);
                        r = Mathf.Lerp(r, 0.86f, wear); gg = Mathf.Lerp(gg, 0.86f, wear); b = Mathf.Lerp(b, 0.83f, wear);
                        smooth = Mathf.Lerp(smooth, 0.42f, wear);
                        h = Mathf.Lerp(h, 0.85f, wear);
                    }
                    int i = y * resX + x;
                    alb[i] = C(r, gg, b);
                    mask[i] = Mask(0f, smooth);
                    height[i] = h;
                }
            }
            return new TextureSet
            {
                Albedo = Create(resX, resY, alb, false, true, TextureWrapMode.Clamp, 9, "Crosswalk"),
                Normal = Create(resX, resY, NormalFromHeight(height, resX, resY, 2.2f, false), true, false, TextureWrapMode.Clamp, 9, "CrosswalkN"),
                Mask = Create(resX, resY, mask, true, false, TextureWrapMode.Clamp, 9, "CrosswalkM"),
            };
        }

        /// <summary>Concrete paving slabs; one tile = 3 m x 3 m (2 x 2 slabs).</summary>
        public static TextureSet Sidewalk
        {
            get
            {
                if (_sidewalk != null) return _sidewalk;
                const int R = 512;
                var alb = new Color32[R * R];
                var mask = new Color32[R * R];
                var h = new float[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        int sx = (int)(u * 2f), sy = (int)(v * 2f);
                        float lu = Mathf.Repeat(u * 2f, 1f), lv = Mathf.Repeat(v * 2f, 1f);
                        float joint = Mathf.Min(Mathf.Min(lu, 1f - lu), Mathf.Min(lv, 1f - lv));
                        float slabTint = (TileNoise.Hash01(sx, sy, 5) - 0.5f) * 0.06f;
                        float n = TileNoise.Fbm(u, v, 8, 4, 41);
                        float speck = TileNoise.Fbm(u, v, 128, 1, 43);
                        float g = 0.60f + slabTint + (n - 0.5f) * 0.10f + (speck - 0.5f) * 0.05f;
                        float hh = 0.7f + n * 0.1f + speck * 0.05f;
                        if (joint < 0.006f) { g *= 0.55f; hh = 0.2f; }
                        else if (joint < 0.012f) { hh = 0.5f; }
                        int i = y * R + x;
                        alb[i] = C(g, g * 0.985f, g * 0.95f);
                        mask[i] = Mask(0f, 0.18f + speck * 0.1f);
                        h[i] = hh;
                    }
                _sidewalk = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 8, "Sidewalk"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 3f), true, false, TextureWrapMode.Repeat, 8, "SidewalkN"),
                    Mask = Create(R, R, mask, true, false, TextureWrapMode.Repeat, 8, "SidewalkM"),
                };
                return _sidewalk;
            }
        }

        public static TextureSet Concrete
        {
            get
            {
                if (_concrete != null) return _concrete;
                const int R = 256;
                var alb = new Color32[R * R];
                var h = new float[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float n = TileNoise.Fbm(u, v, 4, 5, 61);
                        float g = 0.58f + (n - 0.5f) * 0.14f;
                        alb[y * R + x] = C(g, g * 0.99f, g * 0.96f);
                        h[y * R + x] = n;
                    }
                _concrete = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 4, "Concrete"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 1.5f), true, false, TextureWrapMode.Repeat, 4, "ConcreteN"),
                };
                return _concrete;
            }
        }

        public static TextureSet Grass
        {
            get
            {
                if (_grass != null) return _grass;
                const int R = 512;
                var alb = new Color32[R * R];
                var h = new float[R * R];
                var rnd = new FastRandom(3);
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float patch = TileNoise.Fbm(u, v, 3, 3, 71);
                        float n = TileNoise.Fbm(u, v, 32, 3, 73);
                        float blade = rnd.Next01();
                        float dry = Mathf.Clamp01((patch - 0.55f) * 3f);
                        float r = Mathf.Lerp(0.20f, 0.42f, dry) + (blade - 0.5f) * 0.06f;
                        float g = Mathf.Lerp(0.34f, 0.40f, dry) + (n - 0.5f) * 0.12f + (blade - 0.5f) * 0.08f;
                        float b = Mathf.Lerp(0.10f, 0.18f, dry) + (blade - 0.5f) * 0.03f;
                        alb[y * R + x] = C(r, g, b);
                        h[y * R + x] = n * 0.5f + blade * 0.5f;
                    }
                _grass = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 8, "Grass"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 2f), true, false, TextureWrapMode.Repeat, 8, "GrassN"),
                };
                return _grass;
            }
        }

        public static TextureSet Dirt
        {
            get
            {
                if (_dirt != null) return _dirt;
                const int R = 256;
                var alb = new Color32[R * R];
                var h = new float[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float n = TileNoise.Fbm(u, v, 6, 5, 81);
                        alb[y * R + x] = C(0.36f + n * 0.1f, 0.30f + n * 0.08f, 0.22f + n * 0.05f);
                        h[y * R + x] = n;
                    }
                _dirt = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 4, "Dirt"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 2f), true, false, TextureWrapMode.Repeat, 4, "DirtN"),
                };
                return _dirt;
            }
        }

        public static TextureSet Roof
        {
            get
            {
                if (_roof != null) return _roof;
                const int R = 256;
                var alb = new Color32[R * R];
                var h = new float[R * R];
                var rnd = new FastRandom(19);
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float n = TileNoise.Fbm(u, v, 4, 3, 91);
                        float grain = rnd.Next01();
                        float g = 0.40f + (n - 0.5f) * 0.12f + (grain - 0.5f) * 0.12f;
                        alb[y * R + x] = C(g, g, g * 0.98f);
                        h[y * R + x] = grain;
                    }
                _roof = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 4, "Roof"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 1.5f), true, false, TextureWrapMode.Repeat, 4, "RoofN"),
                };
                return _roof;
            }
        }

        public static TextureSet Bark
        {
            get
            {
                if (_bark != null) return _bark;
                const int R = 256;
                var alb = new Color32[R * R];
                var h = new float[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float n = TileNoise.Fbm(u, v, 16, 2, 3, 101);
                        float ridge = 1f - Mathf.Abs(n - 0.5f) * 2f;
                        alb[y * R + x] = C(0.24f + ridge * 0.08f, 0.19f + ridge * 0.06f, 0.14f + ridge * 0.04f);
                        h[y * R + x] = ridge;
                    }
                _bark = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 4, "Bark"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 3f), true, false, TextureWrapMode.Repeat, 4, "BarkN"),
                };
                return _bark;
            }
        }

        public static TextureSet StudioFloor
        {
            get
            {
                if (_studioFloor != null) return _studioFloor;
                const int R = 512;
                var alb = new Color32[R * R];
                var mask = new Color32[R * R];
                var h = new float[R * R];
                for (int y = 0; y < R; y++)
                    for (int x = 0; x < R; x++)
                    {
                        float u = x / (float)R, v = y / (float)R;
                        float n = TileNoise.Fbm(u, v, 3, 5, 111);
                        float lu = Mathf.Repeat(u * 2f, 1f), lv = Mathf.Repeat(v * 2f, 1f);
                        bool joint = lu < 0.004f || lv < 0.004f;
                        float g = 0.12f + (n - 0.5f) * 0.05f;
                        if (joint) g *= 0.5f;
                        int i = y * R + x;
                        alb[i] = C(g, g, g * 1.02f);
                        mask[i] = Mask(0f, joint ? 0.3f : 0.82f + (n - 0.5f) * 0.12f);
                        h[i] = joint ? 0f : 1f;
                    }
                _studioFloor = new TextureSet
                {
                    Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 8, "StudioFloor"),
                    Normal = Create(R, R, NormalFromHeight(h, R, R, 1f), true, false, TextureWrapMode.Repeat, 8, "StudioFloorN"),
                    Mask = Create(R, R, mask, true, false, TextureWrapMode.Repeat, 8, "StudioFloorM"),
                };
                return _studioFloor;
            }
        }

        // ------------------------------------------------------------------ vegetation

        public static Texture2D Leaves
        {
            get
            {
                if (_leaves != null) return _leaves;
                const int R = 512;
                var px = new Color32[R * R];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(40, 60, 25, 0);
                var rnd = new FastRandom(7);
                for (int k = 0; k < 900; k++)
                {
                    float cx = rnd.Range(0.06f, 0.94f) * R, cy = rnd.Range(0.06f, 0.94f) * R;
                    // Denser towards the centre of the card.
                    float dc = Vector2.Distance(new Vector2(cx, cy), new Vector2(R * 0.5f, R * 0.5f)) / (R * 0.5f);
                    if (rnd.Next01() < dc * dc * 0.9f) continue;
                    float len = rnd.Range(9f, 17f), wid = len * rnd.Range(0.35f, 0.5f);
                    float ang = rnd.Range(0f, Mathf.PI * 2f);
                    float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                    float shade = rnd.Range(0.75f, 1.15f);
                    float hue = rnd.Range(-0.04f, 0.05f);
                    Color leaf = new Color((0.20f + hue) * shade, (0.36f + hue * 0.5f) * shade, 0.10f * shade);
                    int minX = Mathf.Max(0, (int)(cx - len)), maxX = Mathf.Min(R - 1, (int)(cx + len));
                    int minY = Mathf.Max(0, (int)(cy - len)), maxY = Mathf.Min(R - 1, (int)(cy + len));
                    for (int y = minY; y <= maxY; y++)
                        for (int x = minX; x <= maxX; x++)
                        {
                            float dx = x - cx, dy = y - cy;
                            float lx = dx * ca + dy * sa, ly = -dx * sa + dy * ca;
                            float e = (lx * lx) / (len * len) + (ly * ly) / (wid * wid);
                            if (e > 1f) continue;
                            float vein = Mathf.Abs(ly) < 0.8f ? 0.85f : 1f;
                            float edgeShade = 1f - e * 0.25f;
                            px[y * R + x] = C(leaf.r * vein * edgeShade, leaf.g * vein * edgeShade, leaf.b * edgeShade, 1f);
                        }
                }
                // Thin twigs.
                for (int k = 0; k < 40; k++)
                {
                    Vector2 a = new Vector2(R * 0.5f, R * 0.5f) + new Vector2(rnd.NextSigned(), rnd.NextSigned()) * R * 0.1f;
                    Vector2 b = a + new Vector2(rnd.NextSigned(), rnd.NextSigned()).normalized * R * rnd.Range(0.15f, 0.4f);
                    for (float t = 0; t <= 1f; t += 0.002f)
                    {
                        Vector2 p = Vector2.Lerp(a, b, t);
                        int x = (int)p.x, y = (int)p.y;
                        if (x < 1 || y < 1 || x >= R - 1 || y >= R - 1) continue;
                        if (px[y * R + x].a == 0) px[y * R + x] = C(0.22f, 0.16f, 0.1f, 1f);
                    }
                }
                _leaves = Create(R, R, px, false, false, TextureWrapMode.Clamp, 4, "Leaves");
                return _leaves;
            }
        }

        // ------------------------------------------------------------------ buildings

        public static TextureSet Facade(FacadeStyle style)
        {
            TextureSet set;
            if (_facades.TryGetValue((int)style, out set)) return set;
            const int Bays = 8, Cell = 128;
            const int R = Bays * Cell;
            var alb = new Color32[R * R];
            var mask = new Color32[R * R];
            var emi = new Color32[R * R];
            var h = new float[R * R];
            int seed = 1000 + (int)style * 37;

            Color wall, glass, frame;
            float wx0, wx1, wy0, wy1, frameW, glassSmooth, glassMetal, wallSmooth, lit;
            int mullions;
            bool curtain = false, brick = false;
            Color lightColor;
            switch (style)
            {
                case FacadeStyle.GlassCurtain:
                    wall = new Color(0.20f, 0.24f, 0.27f); glass = new Color(0.10f, 0.17f, 0.22f); frame = new Color(0.55f, 0.58f, 0.6f);
                    wx0 = 0.0f; wx1 = 1f; wy0 = 0.2f; wy1 = 1f; frameW = 0.025f; glassSmooth = 0.96f; glassMetal = 0.55f; wallSmooth = 0.85f;
                    mullions = 1; curtain = true; lit = 0.45f; lightColor = new Color(0.85f, 0.92f, 1f); break;
                case FacadeStyle.DarkGlass:
                    wall = new Color(0.06f, 0.06f, 0.07f); glass = new Color(0.05f, 0.06f, 0.07f); frame = new Color(0.12f, 0.12f, 0.13f);
                    wx0 = 0.0f; wx1 = 1f; wy0 = 0.12f; wy1 = 1f; frameW = 0.02f; glassSmooth = 0.97f; glassMetal = 0.7f; wallSmooth = 0.9f;
                    mullions = 2; curtain = true; lit = 0.35f; lightColor = new Color(1f, 0.95f, 0.85f); break;
                case FacadeStyle.ConcreteRibbon:
                    wall = new Color(0.62f, 0.61f, 0.58f); glass = new Color(0.12f, 0.15f, 0.17f); frame = new Color(0.25f, 0.26f, 0.27f);
                    wx0 = 0.0f; wx1 = 1f; wy0 = 0.32f; wy1 = 0.86f; frameW = 0.03f; glassSmooth = 0.94f; glassMetal = 0.3f; wallSmooth = 0.2f;
                    mullions = 2; lit = 0.4f; lightColor = new Color(0.95f, 0.95f, 0.9f); break;
                case FacadeStyle.Brick:
                    wall = new Color(0.47f, 0.24f, 0.17f); glass = new Color(0.10f, 0.12f, 0.13f); frame = new Color(0.85f, 0.84f, 0.80f);
                    wx0 = 0.22f; wx1 = 0.78f; wy0 = 0.22f; wy1 = 0.82f; frameW = 0.05f; glassSmooth = 0.92f; glassMetal = 0.1f; wallSmooth = 0.15f;
                    mullions = 1; brick = true; lit = 0.5f; lightColor = new Color(1f, 0.82f, 0.55f); break;
                case FacadeStyle.Residential:
                    wall = new Color(0.78f, 0.74f, 0.66f); glass = new Color(0.10f, 0.12f, 0.14f); frame = new Color(0.92f, 0.92f, 0.90f);
                    wx0 = 0.18f; wx1 = 0.82f; wy0 = 0.25f; wy1 = 0.85f; frameW = 0.04f; glassSmooth = 0.92f; glassMetal = 0.1f; wallSmooth = 0.2f;
                    mullions = 1; lit = 0.55f; lightColor = new Color(1f, 0.8f, 0.5f); break;
                default: // Stone
                    wall = new Color(0.74f, 0.69f, 0.60f); glass = new Color(0.11f, 0.14f, 0.16f); frame = new Color(0.30f, 0.30f, 0.32f);
                    wx0 = 0.3f; wx1 = 0.7f; wy0 = 0.15f; wy1 = 0.9f; frameW = 0.04f; glassSmooth = 0.94f; glassMetal = 0.2f; wallSmooth = 0.25f;
                    mullions = 0; lit = 0.45f; lightColor = new Color(1f, 0.88f, 0.7f); break;
            }

            for (int y = 0; y < R; y++)
            {
                int floor = y / Cell;
                float ly = (y % Cell) / (float)Cell;
                for (int x = 0; x < R; x++)
                {
                    int bay = x / Cell;
                    float lx = (x % Cell) / (float)Cell;
                    float u = x / (float)R, v = y / (float)R;
                    float n = TileNoise.Fbm(u, v, 8, 3, seed);
                    int i = y * R + x;
                    bool inWin = lx >= wx0 && lx <= wx1 && ly >= wy0 && ly <= wy1;
                    float winHash = TileNoise.Hash01(bay, floor, seed + 7);
                    if (inWin)
                    {
                        float ex = Mathf.Min(lx - wx0, wx1 - lx), ey = Mathf.Min(ly - wy0, wy1 - ly);
                        float edge = Mathf.Min(ex, ey);
                        bool isFrame = edge < frameW;
                        if (!isFrame && mullions > 0)
                        {
                            float span = (wx1 - wx0) / (mullions + 1);
                            for (int m = 1; m <= mullions; m++)
                                if (Mathf.Abs(lx - (wx0 + span * m)) < frameW * 0.5f) isFrame = true;
                        }
                        if (isFrame)
                        {
                            alb[i] = C(frame.r, frame.g, frame.b);
                            mask[i] = Mask(curtain ? 0.8f : 0.1f, curtain ? 0.6f : 0.35f);
                            emi[i] = C(0, 0, 0);
                            h[i] = 0.75f;
                        }
                        else
                        {
                            // Interior variation: curtains/blinds or dark rooms behind the glass.
                            float interior = winHash;
                            float blinds = interior > 0.7f ? 0.5f + 0.5f * Mathf.Repeat(ly * 30f, 1f) : 0f;
                            float gr = glass.r + interior * 0.03f + blinds * 0.05f;
                            float gg = glass.g + interior * 0.03f + blinds * 0.05f;
                            float gb = glass.b + interior * 0.02f + blinds * 0.04f;
                            float grad = (ly - wy0) / Mathf.Max(0.01f, wy1 - wy0);
                            alb[i] = C(gr * (0.9f + grad * 0.2f), gg * (0.9f + grad * 0.2f), gb * (0.9f + grad * 0.2f));
                            mask[i] = Mask(glassMetal, glassSmooth);
                            bool on = TileNoise.Hash01(bay, floor, seed + 13) < lit;
                            if (on)
                            {
                                float k = 0.55f + 0.45f * TileNoise.Hash01(bay, floor, seed + 17);
                                float roomGrad = 0.75f + 0.25f * (1f - Mathf.Abs(lx - 0.5f) * 2f) * (0.6f + 0.4f * grad);
                                float bl = blinds > 0f ? 0.55f + 0.45f * Mathf.Repeat(ly * 30f, 1f) : 1f;
                                emi[i] = C(lightColor.r * k * roomGrad * bl, lightColor.g * k * roomGrad * bl, lightColor.b * k * roomGrad * bl);
                            }
                            else emi[i] = C(0, 0, 0);
                            h[i] = 0.2f;
                        }
                    }
                    else
                    {
                        float wr = wall.r, wg = wall.g, wb = wall.b;
                        float noise = (n - 0.5f) * 0.12f;
                        float hh = 0.9f + n * 0.05f;
                        if (brick)
                        {
                            float rowH = 1f / 22f;
                            int row = Mathf.FloorToInt(ly / rowH);
                            float off = (row & 1) == 1 ? 0.5f : 0f;
                            float bx = Mathf.Repeat(lx * 6f + off, 1f);
                            float by = Mathf.Repeat(ly / rowH, 1f);
                            bool mortar = by < 0.18f || bx < 0.06f;
                            float bt = (TileNoise.Hash01(Mathf.FloorToInt(lx * 6f + off) + bay * 7, row + floor * 30, seed) - 0.5f) * 0.12f;
                            if (mortar) { wr = 0.62f; wg = 0.6f; wb = 0.56f; hh = 0.75f; }
                            else { wr += bt; wg += bt * 0.6f; wb += bt * 0.4f; }
                        }
                        else if (!curtain)
                        {
                            // Panel joints at floor lines and bay edges.
                            if (ly < 0.015f || lx < 0.008f) { wr *= 0.8f; wg *= 0.8f; wb *= 0.8f; hh = 0.7f; }
                            // Window sill shadow below each window.
                            if (lx > wx0 && lx < wx1 && ly < wy0 && ly > wy0 - 0.05f) { wr *= 0.85f; wg *= 0.85f; wb *= 0.85f; hh = 1f; }
                        }
                        alb[i] = C(wr + noise, wg + noise, wb + noise);
                        mask[i] = Mask(curtain ? 0.6f : 0f, wallSmooth + (curtain ? 0f : n * 0.08f));
                        emi[i] = C(0, 0, 0);
                        h[i] = hh;
                    }
                }
            }
            set = new TextureSet
            {
                Albedo = Create(R, R, alb, false, true, TextureWrapMode.Repeat, 8, "Facade" + style),
                Normal = Create(R, R, NormalFromHeight(h, R, R, 4f), true, false, TextureWrapMode.Repeat, 8, "FacadeN" + style),
                Mask = Create(R, R, mask, true, false, TextureWrapMode.Repeat, 8, "FacadeM" + style),
                Emission = Create(R, R, emi, false, true, TextureWrapMode.Repeat, 8, "FacadeE" + style),
            };
            _facades[(int)style] = set;
            return set;
        }

        public const int FacadeBays = 8;
        public const int FacadeFloors = 8;

        /// <summary>Ground-floor shopfronts: 4 bays wide, one storey tall.</summary>
        public static TextureSet Storefront
        {
            get
            {
                if (_storefront != null) return _storefront;
                const int W = 1024, H = 256, Bays = 4;
                var alb = new Color32[W * H];
                var mask = new Color32[W * H];
                var emi = new Color32[W * H];
                var h = new float[W * H];
                Color[] signs = { new Color(0.9f, 0.2f, 0.15f), new Color(0.1f, 0.5f, 0.9f), new Color(0.95f, 0.75f, 0.1f), new Color(0.2f, 0.75f, 0.35f) };
                for (int y = 0; y < H; y++)
                {
                    float ly = y / (float)H;
                    for (int x = 0; x < W; x++)
                    {
                        int bay = x * Bays / W;
                        float lx = Mathf.Repeat(x * Bays / (float)W, 1f);
                        int i = y * W + x;
                        float hashA = TileNoise.Hash01(bay, 0, 501);
                        bool pier = lx < 0.05f || lx > 0.95f;
                        bool sign = ly > 0.80f && ly < 0.95f && !pier;
                        bool glassZone = ly > 0.06f && ly < 0.76f && !pier;
                        bool door = glassZone && lx > 0.38f && lx < 0.62f && ly < 0.68f && hashA > 0.3f;
                        if (pier || ly >= 0.95f || ly <= 0.06f || (ly >= 0.76f && ly <= 0.80f))
                        {
                            float g = 0.30f + hashA * 0.1f;
                            alb[i] = C(g, g * 0.97f, g * 0.95f); mask[i] = Mask(0.1f, 0.4f); emi[i] = C(0, 0, 0); h[i] = 0.9f;
                        }
                        else if (sign)
                        {
                            Color sc = signs[(int)(hashA * signs.Length) % signs.Length];
                            float letters = (Mathf.Repeat(lx * 18f, 1f) < 0.6f && ly > 0.83f && ly < 0.92f && lx > 0.2f && lx < 0.8f) ? 1f : 0f;
                            Color c = letters > 0f ? Color.white : sc * 0.6f;
                            alb[i] = C(c.r, c.g, c.b); mask[i] = Mask(0f, 0.6f);
                            Color e = letters > 0f ? Color.white * 0.9f : sc * 0.35f;
                            emi[i] = C(e.r, e.g, e.b); h[i] = 0.8f;
                        }
                        else if (glassZone)
                        {
                            bool frame = door && (Mathf.Abs(lx - 0.38f) < 0.01f || Mathf.Abs(lx - 0.62f) < 0.01f || Mathf.Abs(lx - 0.5f) < 0.005f);
                            if (frame) { alb[i] = C(0.15f, 0.15f, 0.16f); mask[i] = Mask(0.8f, 0.6f); emi[i] = C(0, 0, 0); h[i] = 0.6f; continue; }
                            float shelf = Mathf.Repeat(ly * 6f, 1f) < 0.08f ? 1f : 0f;
                            float goods = TileNoise.Fbm(x / (float)W, ly, 32, 4, 2, 503 + bay);
                            Color inside = Color.Lerp(new Color(0.25f, 0.2f, 0.16f), signs[(bay + 1) % signs.Length], goods * 0.4f);
                            alb[i] = C(0.06f + inside.r * 0.12f, 0.07f + inside.g * 0.12f, 0.08f + inside.b * 0.12f);
                            mask[i] = Mask(0.2f, 0.95f);
                            bool closed = TileNoise.Hash01(bay, 3, 777) < 0.3f;
                            float pool = Mathf.Clamp01(1f - Mathf.Abs(lx - 0.5f) * 1.6f) * Mathf.Clamp01((ly - 0.06f) * 2.5f);
                            float glow = closed ? 0.04f : (0.15f + 0.85f * goods * goods) * (0.35f + 0.65f * pool) * (1f - shelf * 0.6f);
                            emi[i] = C(1f * glow * 0.9f, 0.85f * glow * 0.9f, 0.65f * glow * 0.9f);
                            h[i] = 0.3f;
                        }
                        else
                        {
                            alb[i] = C(0.2f, 0.2f, 0.21f); mask[i] = Mask(0f, 0.3f); emi[i] = C(0, 0, 0); h[i] = 0.9f;
                        }
                    }
                }
                _storefront = new TextureSet
                {
                    Albedo = Create(W, H, alb, false, true, TextureWrapMode.Repeat, 8, "Storefront"),
                    Normal = Create(W, H, NormalFromHeight(h, W, H, 4f), true, false, TextureWrapMode.Repeat, 8, "StorefrontN"),
                    Mask = Create(W, H, mask, true, false, TextureWrapMode.Repeat, 8, "StorefrontM"),
                    Emission = Create(W, H, emi, false, true, TextureWrapMode.Repeat, 8, "StorefrontE"),
                };
                return _storefront;
            }
        }
    }
}
