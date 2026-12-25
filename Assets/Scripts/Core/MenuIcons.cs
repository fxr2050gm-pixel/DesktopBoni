using System;
using UnityEngine;

namespace DesktopBoni.Core
{
    internal sealed class MenuIcons : IDisposable
    {
        public enum Glyph { Pause, Play, Quality, Recover, Pin, Hide, Power, Close, Settings, Chat }
        private readonly Texture2D[] textures = new Texture2D[10];

        public Texture2D Get(Glyph glyph)
        {
            int index = (int)glyph;
            if (textures[index] != null) { return textures[index]; }
            var pixels = new Color32[32 * 32];
            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 32; x++)
                {
                    int coverage = 0;
                    for (int sample = 0; sample < 4; sample++)
                    {
                        if (Ink(glyph, x + (sample % 2 == 0 ? 0.25f : 0.75f), y + (sample < 2 ? 0.25f : 0.75f))) { coverage++; }
                    }
                    pixels[(31 - y) * 32 + x] = new Color32(255, 255, 255, (byte)(coverage * 255 / 4));
                }
            }
            var texture = new Texture2D(32, 32, TextureFormat.RGBA32, false)
                { name = "Menu " + glyph, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            textures[index] = texture;
            return texture;
        }

        private static bool Line(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float t = Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / Mathf.Max(0.001f, dx * dx + dy * dy));
            return (x - ax - t * dx) * (x - ax - t * dx) + (y - ay - t * dy) * (y - ay - t * dy) < 1.25f;
        }

        private static bool Ring(float x, float y, float radius) => Mathf.Abs(Mathf.Sqrt((x - 16) * (x - 16) + (y - 16) * (y - 16)) - radius) < 1.1f;

        internal static bool Ink(Glyph glyph, float x, float y)
        {
            switch (glyph)
            {
                case Glyph.Settings:
                    float angle = Mathf.Atan2(y - 16, x - 16);
                    float radius = Mathf.Sqrt((x - 16) * (x - 16) + (y - 16) * (y - 16));
                    return Ring(x, y, 4) || Mathf.Abs(radius - (9 + 1.6f * Mathf.Cos(angle * 8))) < 1.2f;
                case Glyph.Pause: return (x > 9 && x < 13 || x > 19 && x < 23) && y > 7 && y < 25;
                case Glyph.Play: return x >= 10 && x <= 25 && Mathf.Abs(y - 16) <= (25 - x) * 0.65f;
                case Glyph.Quality:
                    return Line(x, y, 16, 5, 19, 13) || Line(x, y, 19, 13, 27, 16)
                        || Line(x, y, 27, 16, 19, 19) || Line(x, y, 19, 19, 16, 27)
                        || Line(x, y, 16, 27, 13, 19) || Line(x, y, 13, 19, 5, 16)
                        || Line(x, y, 5, 16, 13, 13) || Line(x, y, 13, 13, 16, 5);
                case Glyph.Recover: return Ring(x, y, 9) || Line(x, y, 16, 3, 16, 10) || Line(x, y, 16, 22, 16, 29)
                    || Line(x, y, 3, 16, 10, 16) || Line(x, y, 22, 16, 29, 16);
                case Glyph.Pin: return Line(x, y, 10, 6, 22, 6) || Line(x, y, 12, 6, 12, 15)
                    || Line(x, y, 20, 6, 20, 15) || Line(x, y, 12, 15, 8, 20)
                    || Line(x, y, 20, 15, 24, 20) || Line(x, y, 8, 20, 24, 20) || Line(x, y, 16, 20, 16, 28);
                case Glyph.Hide:
                    float ellipse = (x - 16) * (x - 16) / 121 + (y - 16) * (y - 16) / 49;
                    return Mathf.Abs(ellipse - 1) < 0.21f || Ring(x, y, 3) || Line(x, y, 5, 5, 27, 27);
                case Glyph.Power: return (y > 10 || Mathf.Abs(x - 16) > 6) && Ring(x, y, 10) || Line(x, y, 16, 4, 16, 16);
                case Glyph.Close: return Line(x, y, 8, 8, 24, 24) || Line(x, y, 8, 24, 24, 8);
                case Glyph.Chat:
                    return Line(x, y, 7, 6, 25, 6) || Line(x, y, 25, 6, 27, 9) || Line(x, y, 27, 9, 27, 20)
                        || Line(x, y, 27, 20, 24, 23) || Line(x, y, 24, 23, 12, 23) || Line(x, y, 12, 23, 5, 28)
                        || Line(x, y, 5, 28, 7, 21) || Line(x, y, 7, 21, 5, 18) || Line(x, y, 5, 18, 5, 9)
                        || Line(x, y, 5, 9, 7, 6) || Line(x, y, 10, 12, 22, 12) || Line(x, y, 10, 17, 19, 17);
                default: return false;
            }
        }

        public void Dispose()
        {
            foreach (Texture2D texture in textures) { if (texture != null) { UnityEngine.Object.Destroy(texture); } }
        }
    }
}
