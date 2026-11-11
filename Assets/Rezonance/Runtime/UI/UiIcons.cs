// REZONANCE VN ENGINE - prototype glyphs for the choice list (UI module).
// Every tone badge and corner mark named by VNChoiceSemantics is drawn here in code, into a 64x64 alpha
// mask, so the menu reads correctly long before the art pass replaces it. Nothing in this file loads a file:
// the dictionary of keys lives in the generated semantics module and the sprite is built on first use.
using System;
using System.Collections.Generic;
using UnityEngine;
using Rezonance.VN.Core;

namespace Rezonance.VN.UI
{
    /// <summary>
    /// Procedural icons for menu options. The keys are the closed vocabulary of
    /// <see cref="VNChoiceSemantics"/>: fourteen tone badges plus "dot", and the three corner marks.
    /// A key outside the vocabulary answers null, so an unknown badge leaves the tile clean instead of
    /// painting a wrong promise next to the words.
    /// </summary>
    public static class UiIcons
    {
        /// <summary>Unit size of the drawing grid; the texture is <c>Grid * Supersample</c> pixels.</summary>
        public const int Grid = 32;

        /// <summary>Every glyph is rasterised at twice the unit grid, which is the whole antialiasing budget.</summary>
        public const int Supersample = 2;

        /// <summary>Pixel edge of a generated texture.</summary>
        public static int PixelSize => Grid * Supersample;

        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private static readonly List<Texture2D> Textures = new List<Texture2D>();

        /// <summary>Tone badge of an option: what the choice feels like. Null when the key is unknown.</summary>
        public static Sprite Tone(string badge)
        {
            return VNChoiceSemantics.IsToneBadge(badge) ? SpriteFor(badge) : null;
        }

        /// <summary>Corner mark of an option: what the choice does to the flow. Null for a plain step forward.</summary>
        public static Sprite Corner(string mark)
        {
            return VNChoiceSemantics.IsCornerMark(mark) && !string.IsNullOrEmpty(mark) ? SpriteFor(mark) : null;
        }

        /// <summary>Same answer as <see cref="Corner"/>, starting from a flow key and the legacy bool.</summary>
        public static Sprite CornerOf(string flow, bool returnsToMenu)
        {
            return Corner(VNChoiceSemantics.CornerOf(flow, returnsToMenu));
        }

        /// <summary>True when this key has a drawing routine - used by the self tests to walk the vocabulary.</summary>
        public static bool Draws(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            switch (key)
            {
                case "heart": case "door": case "go": case "halt": case "fist": case "mask": case "eye":
                case "walk": case "clock": case "scale": case "hand": case "coin": case "user": case "speech":
                case "dot": case "return": case "submenu": case "back":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Drops every generated sprite (an editor reload leaves the old ones on a dead asset).</summary>
        public static void ClearCache()
        {
            Sprites.Clear();
            for (var i = 0; i < Textures.Count; i++)
                if (Textures[i] != null) UnityEngine.Object.Destroy(Textures[i]);
            Textures.Clear();
        }

        private static Sprite SpriteFor(string key)
        {
            Sprite sprite;
            if (Sprites.TryGetValue(key, out sprite) && sprite != null) return sprite;
            var plate = new Plate();
            Draw(key, plate);
            sprite = plate.ToSprite(key);
            Sprites[key] = sprite;
            return sprite;
        }

        /// <summary>One glyph, one branch. Every routine owns the whole 32-unit grid.</summary>
        private static void Draw(string key, Plate p)
        {
            switch (key)
            {
                case "heart":
                    p.Disc(11f, 20f, 6f);
                    p.Disc(21f, 20f, 6f);
                    p.Tri(4.6f, 19f, 27.4f, 19f, 16f, 4f);
                    break;

                case "door":
                    p.Rect(8f, 3f, 24f, 28f, 2.6f);
                    p.Disc(20f, 15f, 1.8f);
                    p.Fill(5f, 2.2f, 27f, 3.4f);
                    break;

                case "go":
                    p.Tri(9f, 5f, 9f, 27f, 27f, 16f);
                    break;

                case "halt":
                    p.Octagon(16f, 16f, 13f, 3.2f);
                    break;

                case "fist":
                    p.Fill(8f, 11f, 25f, 22f);
                    p.Disc(11.5f, 22f, 3.1f);
                    p.Disc(16.5f, 22f, 3.1f);
                    p.Disc(21.5f, 22f, 3.1f);
                    p.Fill(4f, 14f, 8.5f, 21f);
                    p.Fill(11f, 5f, 22f, 11f);
                    break;

                case "mask":
                    p.RoundedBar(5f, 12f, 27f, 27f, 6f);
                    p.Cut(9f, 19.5f, 14f, 22f);
                    p.Cut(18f, 19.5f, 23f, 22f);
                    p.Cut(11f, 14f, 21f, 16.2f);
                    break;

                case "eye":
                    p.EllipseRing(16f, 16f, 13f, 8f, 2.6f);
                    p.Disc(16f, 16f, 3.6f);
                    break;

                case "walk":
                    p.Ellipse(10.5f, 9f, 4f, 6.5f);
                    p.Disc(10.5f, 17f, 2.2f);
                    p.Ellipse(21.5f, 20f, 4f, 6.5f);
                    p.Disc(21.5f, 28f, 2.2f);
                    break;

                case "clock":
                    p.Ring(16f, 16f, 12f, 2.8f);
                    p.Line(16f, 16f, 16f, 23f, 2.4f);
                    p.Line(16f, 16f, 21.5f, 13f, 2.4f);
                    break;

                case "scale":
                    p.Line(16f, 7f, 16f, 25f, 2.4f);
                    p.Line(5f, 25f, 27f, 25f, 2.4f);
                    p.Tri(1.5f, 19f, 10.5f, 19f, 6f, 12.5f);
                    p.Tri(21.5f, 19f, 30.5f, 19f, 26f, 12.5f);
                    p.Line(6f, 25f, 6f, 19.5f, 1.6f);
                    p.Line(26f, 25f, 26f, 19.5f, 1.6f);
                    p.Fill(10f, 3.4f, 22f, 6f);
                    break;

                case "hand":
                    p.Fill(9f, 12f, 24f, 22f);
                    p.Fill(9.5f, 22f, 12.5f, 29f);
                    p.Fill(13.5f, 22f, 16.5f, 30.5f);
                    p.Fill(17.5f, 22f, 20.5f, 29.5f);
                    p.Fill(21.5f, 22f, 24.5f, 27f);
                    p.Fill(4f, 13f, 9f, 19f);
                    p.Fill(12f, 4f, 21f, 12f);
                    break;

                case "coin":
                    p.Ring(16f, 16f, 12.5f, 2.8f);
                    p.Ring(16f, 16f, 6.5f, 2.4f);
                    break;

                case "user":
                    p.Disc(16f, 23f, 5.6f);
                    p.Ellipse(16f, 2f, 11f, 10.5f);
                    break;

                case "speech":
                    p.RoundedBar(4f, 12f, 28f, 28f, 5.5f);
                    p.Tri(9f, 12f, 17f, 12f, 10.5f, 4f);
                    p.CutDisc(10.5f, 20f, 1.8f);
                    p.CutDisc(16f, 20f, 1.8f);
                    p.CutDisc(21.5f, 20f, 1.8f);
                    break;

                case "dot":
                    p.Disc(16f, 16f, 4.2f);
                    break;

                case "return":
                    // The loop the answer takes: up the left side, across the top, down into the list again.
                    p.Line(8f, 7f, 8f, 22f, 3f);
                    p.Line(8f, 22f, 24f, 22f, 3f);
                    p.Line(24f, 22f, 24f, 12f, 3f);
                    p.Tri(18.5f, 13f, 29.5f, 13f, 24f, 4f);
                    break;

                case "submenu":
                    p.Rect(4f, 4f, 28f, 28f, 2.6f);
                    p.Rect(11f, 11f, 21f, 21f, 2.4f);
                    break;

                case "back":
                    p.Tri(3.5f, 16f, 15f, 26f, 15f, 6f);
                    p.Fill(13f, 13f, 29f, 19f);
                    break;
            }
        }

        /// <summary>32-unit drawing surface rasterised twice over, so a diagonal edge is not staircased.</summary>
        private sealed class Plate
        {
            private readonly bool[] on = new bool[PixelSize * PixelSize];

            public void Fill(float x0, float y0, float x1, float y1)
            {
                Box(x0, y0, x1, y1, true);
            }

            public void Cut(float x0, float y0, float x1, float y1)
            {
                Box(x0, y0, x1, y1, false);
            }

            private void Box(float x0, float y0, float x1, float y1, bool value)
            {
                var a = (int)Mathf.Floor(Mathf.Min(x0, x1) * Supersample);
                var b = (int)Mathf.Floor(Mathf.Min(y0, y1) * Supersample);
                var c = (int)Mathf.Ceil(Mathf.Max(x0, x1) * Supersample);
                var d = (int)Mathf.Ceil(Mathf.Max(y0, y1) * Supersample);
                for (var py = Math.Max(0, b); py <= Math.Min(PixelSize - 1, d); py++)
                    for (var px = Math.Max(0, a); px <= Math.Min(PixelSize - 1, c); px++)
                        on[py * PixelSize + px] = value;
            }

            /// <summary>A solid disc. The inner radius is 0: passing r here keeps only the rim's exact
            /// half-pixel and paints nothing, which is how a heart lost its lobes and "dot" went blank.</summary>
            public void Disc(float cx, float cy, float r)
            {
                Circle(cx, cy, r, 0f, true);
            }

            public void CutDisc(float cx, float cy, float r)
            {
                Circle(cx, cy, r, 0f, false);
            }

            public void Ring(float cx, float cy, float r, float w)
            {
                Circle(cx, cy, r, r - w, true);
            }

            private void Circle(float cx, float cy, float outer, float inner, bool value)
            {
                var o2 = outer * outer;
                var i2 = inner * inner;
                for (var py = 0; py < PixelSize; py++)
                {
                    var y = (py + 0.5f) / Supersample - cy;
                    for (var px = 0; px < PixelSize; px++)
                    {
                        var x = (px + 0.5f) / Supersample - cx;
                        var d2 = x * x + y * y;
                        if (d2 > o2 || d2 < i2) continue;
                        on[py * PixelSize + px] = value;
                    }
                }
            }

            public void Ellipse(float cx, float cy, float rx, float ry)
            {
                EllipseRing(cx, cy, rx, ry, 0f);
            }

            public void EllipseRing(float cx, float cy, float rx, float ry, float w)
            {
                for (var py = 0; py < PixelSize; py++)
                {
                    var y = ((py + 0.5f) / Supersample - cy) / ry;
                    for (var px = 0; px < PixelSize; px++)
                    {
                        var x = ((px + 0.5f) / Supersample - cx) / rx;
                        var d = Mathf.Sqrt(x * x + y * y);
                        // The ring is measured in units of the shorter axis, so both lids keep the same thickness.
                        if (d > 1f || (w > 0f && d < 1f - w / Mathf.Min(rx, ry))) continue;
                        on[py * PixelSize + px] = true;
                    }
                }
            }

            public void Octagon(float cx, float cy, float r, float w)
            {
                for (var py = 0; py < PixelSize; py++)
                {
                    var y = Mathf.Abs((py + 0.5f) / Supersample - cy);
                    for (var px = 0; px < PixelSize; px++)
                    {
                        var x = Mathf.Abs((px + 0.5f) / Supersample - cx);
                        var d = Mathf.Max(Mathf.Max(x, y), (x + y) * 0.7071f);
                        if (d > r || d < r - w) continue;
                        on[py * PixelSize + px] = true;
                    }
                }
            }

            public void Rect(float x0, float y0, float x1, float y1, float w)
            {
                Fill(x0, y1 - w, x1, y1);
                Fill(x0, y0, x1, y0 + w);
                Fill(x0, y0, x0 + w, y1);
                Fill(x1 - w, y0, x1, y1);
            }

            /// <summary>Rectangle with both vertical corners rounded - the shape of a bubble or a visor.</summary>
            public void RoundedBar(float x0, float y0, float x1, float y1, float r)
            {
                Fill(x0 + r, y0, x1 - r, y1);
                Fill(x0, y0 + r, x0 + r, y1 - r);
                Circle(x0 + r, y0 + r, r, 0f, true);
                Circle(x1 - r, y0 + r, r, 0f, true);
                Circle(x0 + r, y1 - r, r, 0f, true);
                Circle(x1 - r, y1 - r, r, 0f, true);
            }

            public void Line(float x0, float y0, float x1, float y1, float w)
            {
                var dx = x1 - x0;
                var dy = y1 - y0;
                var len2 = dx * dx + dy * dy;
                var half = w * 0.5f;
                var from = Mathf.Min(x0, x1) - half - 1f;
                var to = Mathf.Max(x0, x1) + half + 1f;
                var below = Mathf.Min(y0, y1) - half - 1f;
                var above = Mathf.Max(y0, y1) + half + 1f;
                for (var py = Math.Max(0, (int)Mathf.Floor(below * Supersample));
                     py <= Math.Min(PixelSize - 1, (int)Mathf.Ceil(above * Supersample)); py++)
                {
                    var y = (py + 0.5f) / Supersample;
                    for (var px = Math.Max(0, (int)Mathf.Floor(from * Supersample));
                         px <= Math.Min(PixelSize - 1, (int)Mathf.Ceil(to * Supersample)); px++)
                    {
                        var x = (px + 0.5f) / Supersample;
                        var t = len2 <= 0f ? 0f : Mathf.Clamp01(((x - x0) * dx + (y - y0) * dy) / len2);
                        var nx = x0 + dx * t - x;
                        var ny = y0 + dy * t - y;
                        if (nx * nx + ny * ny > half * half) continue;
                        on[py * PixelSize + px] = true;
                    }
                }
            }

            public void Tri(float ax, float ay, float bx, float by, float cx, float cy)
            {
                var minX = Mathf.Min(ax, Mathf.Min(bx, cx));
                var maxX = Mathf.Max(ax, Mathf.Max(bx, cx));
                var minY = Mathf.Min(ay, Mathf.Min(by, cy));
                var maxY = Mathf.Max(ay, Mathf.Max(by, cy));
                for (var py = Math.Max(0, (int)Mathf.Floor(minY * Supersample));
                     py <= Math.Min(PixelSize - 1, (int)Mathf.Ceil(maxY * Supersample)); py++)
                {
                    var y = (py + 0.5f) / Supersample;
                    for (var px = Math.Max(0, (int)Mathf.Floor(minX * Supersample));
                         px <= Math.Min(PixelSize - 1, (int)Mathf.Ceil(maxX * Supersample)); px++)
                    {
                        var x = (px + 0.5f) / Supersample;
                        if (!Inside(x, y, ax, ay, bx, by, cx, cy)) continue;
                        on[py * PixelSize + px] = true;
                    }
                }
            }

            private static bool Inside(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
            {
                var d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
                var d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
                var d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
                var anyNegative = d1 < 0f || d2 < 0f || d3 < 0f;
                var anyPositive = d1 > 0f || d2 > 0f || d3 > 0f;
                return !(anyNegative && anyPositive);
            }

            public Sprite ToSprite(string key)
            {
                var tex = new Texture2D(PixelSize, PixelSize, TextureFormat.RGBA32, false)
                {
                    name = "vn_choice_icon_" + key,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontUnloadUnusedAsset
                };
                for (var py = 0; py < PixelSize; py++)
                    for (var px = 0; px < PixelSize; px++)
                        tex.SetPixel(px, py, on[py * PixelSize + px] ? Color.white : Color.clear);
                tex.Apply(false, false);
                Textures.Add(tex);
                var sprite = Sprite.Create(tex, new Rect(0f, 0f, PixelSize, PixelSize), new Vector2(0.5f, 0.5f),
                                           100f, 0u, SpriteMeshType.FullRect, Vector4.zero);
                sprite.name = "vn_choice_icon_" + key;
                sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
                return sprite;
            }
        }
    }
}
