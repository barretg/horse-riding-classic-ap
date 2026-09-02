using UnityEngine;

namespace HorseRidingClassic.Archipelago
{
    /// <summary>
    /// The red cross that replaces an NPC's exclamation point while their unlock
    /// item is still missing.
    /// </summary>
    /// <remarks>
    /// Drawn in code rather than shipped as a file. It is two diagonal bands and
    /// an outline, which is less work to generate than to package, and it means
    /// the marker cannot go missing if someone tidies the plugin folder. The
    /// texture is built once and reused by every NPC.
    /// </remarks>
    public static class LockedSprite
    {
        const int Size = 128;

        /// <summary>Half-width of the cross bands, in pixels.</summary>
        const float Thickness = 11f;

        /// <summary>How far the outline extends past the fill.</summary>
        const float Outline = 4f;

        /// <summary>Distance from the edge the arms stop at, so it reads as an X.</summary>
        const float Margin = 22f;

        static readonly Color Fill = new Color(0.85f, 0.11f, 0.13f, 1f);
        static readonly Color Edge = new Color(0.25f, 0.02f, 0.03f, 1f);

        static Texture2D texture;

        public static Texture2D Texture
        {
            get
            {
                if (texture == null)
                {
                    texture = Build();
                }

                return texture;
            }
        }

        /// <summary>
        /// A cross sized to stand in for <paramref name="original"/>.
        /// </summary>
        /// <remarks>
        /// Pixels-per-unit is scaled by the width ratio and the pivot is copied
        /// as a fraction, so the cross lands in the same place and at the same
        /// on-screen size as whatever it replaces, whatever that was.
        /// </remarks>
        public static Sprite For(Sprite original)
        {
            var source = Texture;
            var rect = new Rect(0f, 0f, source.width, source.height);

            var pivot = new Vector2(0.5f, 0.5f);
            var pixelsPerUnit = 100f;

            if (original != null && original.rect.width > 0f)
            {
                pixelsPerUnit = original.pixelsPerUnit * (source.width / original.rect.width);

                var originalPivot = original.pivot;
                pivot = new Vector2(
                    originalPivot.x / original.rect.width,
                    originalPivot.y / original.rect.height);
            }

            return Sprite.Create(source, rect, pivot, pixelsPerUnit);
        }

        static Texture2D Build()
        {
            var built = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = "ArchipelagoLockedMarker",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color32[Size * Size];
            var clear = new Color32(0, 0, 0, 0);
            var fill = (Color32)Fill;
            var edge = (Color32)Edge;

            for (var y = 0; y < Size; y++)
            {
                for (var x = 0; x < Size; x++)
                {
                    var distance = CrossDistance(x + 0.5f, y + 0.5f);
                    pixels[y * Size + x] =
                        distance <= Thickness ? fill
                        : distance <= Thickness + Outline ? edge
                        : clear;
                }
            }

            built.SetPixels32(pixels);
            built.Apply(false, false);
            return built;
        }

        /// <summary>
        /// Distance from a point to the nearer of the two arms, treating each arm
        /// as a line segment. Comparing that against a radius is what gives the
        /// cross square ends and a clean join in the middle.
        /// </summary>
        static float CrossDistance(float x, float y)
        {
            var low = Margin;
            var high = Size - Margin;

            var first = SegmentDistance(x, y, low, low, high, high);
            var second = SegmentDistance(x, y, low, high, high, low);
            return Mathf.Min(first, second);
        }

        static float SegmentDistance(
            float px, float py, float ax, float ay, float bx, float by)
        {
            var dx = bx - ax;
            var dy = by - ay;
            var lengthSquared = dx * dx + dy * dy;
            if (lengthSquared <= 0f)
            {
                return Mathf.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay));
            }

            var t = Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / lengthSquared);
            var nx = ax + t * dx - px;
            var ny = ay + t * dy - py;
            return Mathf.Sqrt(nx * nx + ny * ny);
        }
    }
}
