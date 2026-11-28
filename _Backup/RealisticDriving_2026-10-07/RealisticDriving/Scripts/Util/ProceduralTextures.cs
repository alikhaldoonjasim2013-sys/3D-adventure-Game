using UnityEngine;

namespace RealisticDriving
{
    /// <summary>
    /// Generates tileable PBR textures at runtime so the project needs no imported texture assets.
    /// </summary>
    public static class ProceduralTextures
    {
        // ------------------------------------------------------------------ noise

        public static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        static float Lattice(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            return Hash(x, y, seed);
        }

        /// <summary>Periodic value noise; x,y in lattice units, wraps every 'period' cells.</summary>
        public static float ValueNoise(float x, float y, int period, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Lattice(xi, yi, period, seed), b = Lattice(xi + 1, yi, period, seed);
            float c = Lattice(xi, yi + 1, period, seed), d = Lattice(xi + 1, yi + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Tileable fractal noise over u,v in [0,1).</summary>
        public static float Fbm(float u, float v, int baseFreq, int octaves, int seed, float gain = 0.5f)
        {
            float sum = 0, amp = 1, norm = 0;
            int f = baseFreq;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(u * f, v * f, f, seed + o * 101) * amp;
                norm += amp;
                amp *= gain;
                f *= 2;
            }
            return sum / norm;
        }

        // ------------------------------------------------------------------ helpers

        static Texture2D NewTexture(int size, bool linear, string name, bool mipmaps = true)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, mipmaps, linear)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8
            };
            return t;
        }

        /// <summary>Builds a tangent-space normal map from a height field (wrapping).</summary>
        public static Texture2D NormalFromHeight(float[] h, int size, float strength, string name)
        {
            var tex = NewTexture(size, true, name);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                int yu = (y + 1) % size, yd = (y - 1 + size) % size;
                for (int x = 0; x < size; x++)
                {
                    int xr = (x + 1) % size, xl = (x - 1 + size) % size;
                    float dx = (h[y * size + xr] - h[y * size + xl]) * strength;
                    float dy = (h[yu * size + x] - h[yd * size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    px[y * size + x] = new Color32((byte)((n.x * 0.5f + 0.5f) * 255), (byte)((n.y * 0.5f + 0.5f) * 255), (byte)((n.z * 0.5f + 0.5f) * 255), 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        static Color32 C(float r, float g, float b, float a = 1f)
        {
            return new Color32((byte)(Mathf.Clamp01(r) * 255), (byte)(Mathf.Clamp01(g) * 255), (byte)(Mathf.Clamp01(b) * 255), (byte)(Mathf.Clamp01(a) * 255));
        }

        // ------------------------------------------------------------------ surfaces

        /// <summary>Asphalt with aggregate, fine grain, stains. One tile = ~6 m.</summary>
        public static void Asphalt(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = NewTexture(size, false, "Asphalt_Albedo");
            var px = new Color32[size * size];
            var h = new float[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float grain = Fbm(u, v, 128, 3, 11);
                    float macro = Fbm(u, v, 4, 4, 23);
                    float stain = Mathf.SmoothStep(0.55f, 0.8f, Fbm(u, v, 8, 3, 37));
                    float s = Hash(x, y, 5);
                    float speckle = s > 0.965f ? (s - 0.965f) / 0.035f : 0f;
                    float dark = s < 0.03f ? 1f : 0f;
                    float l = 0.085f + grain * 0.07f + macro * 0.035f + speckle * 0.16f - dark * 0.035f - stain * 0.025f;
                    px[y * size + x] = C(l * 1.02f, l, l * 0.97f);
                    h[y * size + x] = grain * 0.8f + speckle * 0.6f - dark * 0.4f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true, false);
            normal = NormalFromHeight(h, size, 2.2f, "Asphalt_Normal");
        }

        /// <summary>Concrete sidewalk slabs; one tile = 3 m (2x2 slabs).</summary>
        public static void Concrete(int size, out Texture2D albedo, out Texture2D normal)
        {
            albedo = NewTexture(size, false, "Concrete_Albedo");
            var px = new Color32[size * size];
            var h = new float[size * size];
            int joint = Mathf.Max(2, size / 160);
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float n = Fbm(u, v, 16, 4, 71);
                    float fine = Fbm(u, v, 128, 2, 73);
                    int lx = x % (size / 2), ly = y % (size / 2);
                    bool isJoint = lx < joint || ly < joint;
                    float slabTone = Hash(x / (size / 2), y / (size / 2), 9) * 0.04f;
                    float l = 0.52f + n * 0.12f + fine * 0.05f + slabTone;
                    if (isJoint) l *= 0.55f;
                    px[y * size + x] = C(l, l * 0.99f, l * 0.96f);
                    h[y * size + x] = (isJoint ? -0.6f : 0f) + fine * 0.3f + n * 0.2f;
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true, false);
            normal = NormalFromHeight(h, size, 1.6f, "Concrete_Normal");
        }

        public static Texture2D Grass(int size)
        {
            var tex = NewTexture(size, false, "Grass_Albedo");
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float n = Fbm(u, v, 8, 4, 91);
                    float blades = Fbm(u, v, 128, 2, 93);
                    float dry = Mathf.SmoothStep(0.6f, 0.8f, Fbm(u, v, 4, 3, 97));
                    Color c = Color.Lerp(new Color(0.11f, 0.20f, 0.06f), new Color(0.22f, 0.32f, 0.10f), n * 0.6f + blades * 0.4f);
                    c = Color.Lerp(c, new Color(0.33f, 0.30f, 0.16f), dry * 0.5f);
                    px[y * size + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        public static Texture2D Gravel(int size)
        {
            var tex = NewTexture(size, false, "Roof_Albedo");
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float n = Fbm(u, v, 64, 3, 131);
                    float m = Fbm(u, v, 4, 3, 137);
                    float l = 0.3f + n * 0.18f + m * 0.08f;
                    px[y * size + x] = C(l, l * 0.98f, l * 0.95f);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        // ------------------------------------------------------------------ building facades

        public const int FacadeBays = 4;
        public const int FacadeFloors = 4;
        public const float FacadeBayWidth = 3.2f;
        public const float FacadeFloorHeight = 3.6f;

        /// <summary>
        /// Facade texture: RGB albedo, A = smoothness. Emission map holds randomly lit windows (used at night).
        /// One tile covers FacadeBays x FacadeFloors.
        /// </summary>
        public static void Facade(int style, int seed, int size, out Texture2D albedo, out Texture2D emission)
        {
            albedo = NewTexture(size, false, "Facade_" + style);
            emission = NewTexture(size, false, "FacadeEmission_" + style);
            var px = new Color32[size * size];
            var ex = new Color32[size * size];
            int cellW = size / FacadeBays;
            int cellH = size / FacadeFloors;

            Color wall, frame, glassA, glassB;
            float winL, winR, winB, winT; // window rect in cell fraction
            float wallSmooth = 0.15f;
            switch (style)
            {
                case 0: // glass curtain wall
                    wall = new Color(0.20f, 0.22f, 0.24f); frame = new Color(0.55f, 0.57f, 0.6f);
                    glassA = new Color(0.10f, 0.17f, 0.22f); glassB = new Color(0.24f, 0.33f, 0.40f);
                    winL = 0.03f; winR = 0.97f; winB = 0.16f; winT = 0.97f; wallSmooth = 0.5f;
                    break;
                case 1: // concrete ribbon windows
                    wall = new Color(0.62f, 0.60f, 0.56f); frame = new Color(0.25f, 0.25f, 0.26f);
                    glassA = new Color(0.08f, 0.10f, 0.12f); glassB = new Color(0.22f, 0.26f, 0.30f);
                    winL = 0.0f; winR = 1.0f; winB = 0.35f; winT = 0.85f;
                    break;
                case 2: // brick with punched windows
                    wall = new Color(0.42f, 0.20f, 0.14f); frame = new Color(0.85f, 0.84f, 0.80f);
                    glassA = new Color(0.07f, 0.08f, 0.09f); glassB = new Color(0.20f, 0.22f, 0.24f);
                    winL = 0.22f; winR = 0.78f; winB = 0.25f; winT = 0.85f; wallSmooth = 0.1f;
                    break;
                case 3: // dark modern panels
                    wall = new Color(0.12f, 0.12f, 0.13f); frame = new Color(0.08f, 0.08f, 0.08f);
                    glassA = new Color(0.09f, 0.12f, 0.14f); glassB = new Color(0.30f, 0.34f, 0.36f);
                    winL = 0.12f; winR = 0.62f; winB = 0.1f; winT = 0.92f; wallSmooth = 0.35f;
                    break;
                default: // limestone with tall windows
                    wall = new Color(0.72f, 0.67f, 0.58f); frame = new Color(0.30f, 0.28f, 0.25f);
                    glassA = new Color(0.08f, 0.09f, 0.10f); glassB = new Color(0.25f, 0.27f, 0.29f);
                    winL = 0.25f; winR = 0.75f; winB = 0.18f; winT = 0.88f;
                    break;
            }

            int frameW = Mathf.Max(1, size / 256);
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                int cy = y / cellH;
                float fy = (y % cellH) / (float)cellH;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    int cx = x / cellW;
                    float fx = (x % cellW) / (float)cellW;
                    float grime = Fbm(u, v, 8, 3, seed + 7) * 0.12f + Mathf.Pow(1f - v, 3f) * 0.04f;
                    Color col;
                    float smooth;
                    Color emit = Color.black;

                    bool inWin = fx >= winL && fx <= winR && fy >= winB && fy <= winT;
                    if (inWin)
                    {
                        int wx = Mathf.RoundToInt((fx - winL) * cellW), wy = Mathf.RoundToInt((fy - winB) * cellH);
                        int ww = Mathf.RoundToInt((winR - winL) * cellW), wh = Mathf.RoundToInt((winT - winB) * cellH);
                        bool isFrame = wx < frameW || wy < frameW || wx > ww - frameW || wy > wh - frameW
                                       || (style != 1 && Mathf.Abs(wx - ww / 2) < frameW * 0.6f && style != 0);
                        if (style == 1 && (x % (cellW / 2)) < frameW) isFrame = true;
                        if (isFrame)
                        {
                            col = frame; smooth = 0.45f;
                        }
                        else
                        {
                            float r = Hash(cx, cy, seed);
                            // sky reflection gradient + per window variation (blinds, tint)
                            float grad = Mathf.Clamp01(1f - (fy - winB) / (winT - winB));
                            col = Color.Lerp(glassA, glassB, grad * 0.6f + r * 0.4f);
                            bool blinds = Hash(cx, cy, seed + 3) > 0.7f && (fy - winB) / (winT - winB) > 0.55f;
                            if (blinds) col = Color.Lerp(col, new Color(0.55f, 0.53f, 0.48f), 0.55f);
                            smooth = 0.93f;
                            if (Hash(cx, cy, seed + 1) > 0.55f)
                            {
                                float warm = Hash(cx, cy, seed + 2);
                                Color light = warm > 0.3f ? new Color(1f, 0.82f, 0.55f) : new Color(0.75f, 0.85f, 1f);
                                float falloff = 0.7f + 0.3f * Mathf.Sin(fx * Mathf.PI);
                                emit = light * falloff * (blinds ? 0.6f : 1f);
                            }
                        }
                    }
                    else
                    {
                        col = wall;
                        smooth = wallSmooth;
                        if (style == 2)
                        {
                            // brick courses
                            int by = y / Mathf.Max(2, size / 128);
                            int bx = (x + (by % 2) * (size / 64)) / Mathf.Max(2, size / 32);
                            bool mortar = (y % Mathf.Max(2, size / 128)) == 0 || ((x + (by % 2) * (size / 64)) % Mathf.Max(2, size / 32)) == 0;
                            float tone = Hash(bx, by, seed) * 0.12f;
                            col = mortar ? new Color(0.55f, 0.52f, 0.48f) : wall * (0.9f + tone * 2f);
                            if (fy > winT && fy < winT + 0.05f && fx > winL - 0.03f && fx < winR + 0.03f) col = frame; // lintel
                            if (fy < winB && fy > winB - 0.04f && fx > winL - 0.04f && fx < winR + 0.04f) col = frame; // sill
                        }
                        else if (style == 0 || style == 3)
                        {
                            if (fy < 0.02f) col *= 0.7f; // floor slab line
                        }
                        else
                        {
                            float n = Fbm(u, v, 32, 2, seed + 13);
                            col *= 0.92f + n * 0.16f;
                            if (fy < 0.03f) col *= 0.8f;
                        }
                    }
                    col *= 1f - grime;
                    px[y * size + x] = C(col.r, col.g, col.b, smooth);
                    ex[y * size + x] = C(emit.r, emit.g, emit.b);
                }
            }
            albedo.SetPixels32(px);
            albedo.Apply(true, false);
            emission.SetPixels32(ex);
            emission.Apply(true, false);
        }

        // ------------------------------------------------------------------ misc

        public static Texture2D SoftParticle(int size = 128)
        {
            var tex = NewTexture(size, false, "SoftParticle");
            tex.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float n = ValueNoise(x / 12f, y / 12f, 1024, 3) * 0.5f + ValueNoise(x / 5f, y / 5f, 1024, 4) * 0.5f;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (0.6f + 0.4f * n);
                    px[y * size + x] = C(1, 1, 1, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        static Sprite roundedSprite;

        /// <summary>White rounded-rectangle sprite with 9-slice borders for UI panels.</summary>
        public static Sprite RoundedRect()
        {
            if (roundedSprite != null) return roundedSprite;
            const int size = 64, radius = 14;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "UI_Rounded", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(radius - d + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            roundedSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
            return roundedSprite;
        }

        static Sprite circleSprite;

        public static Sprite Circle()
        {
            if (circleSprite != null) return circleSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "UI_Circle", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(size / 2f - d) * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            circleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return circleSprite;
        }

        static Sprite triangleSprite;

        public static Sprite Triangle()
        {
            if (triangleSprite != null) return triangleSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "UI_Triangle", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fy = (y + 0.5f) / size;
                    float half = (1f - fy) * 0.5f;
                    float fx = Mathf.Abs((x + 0.5f) / size - 0.5f);
                    float a = Mathf.Clamp01((half - fx) * size);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            triangleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return triangleSprite;
        }
    }
}
