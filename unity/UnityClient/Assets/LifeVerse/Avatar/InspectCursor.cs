using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The magnifier of the ALT camera. It is drawn by the game (no image file), sharp at the size of the screen: 32 pixels at 1080p, 48 at 1440p, 64 at 4K. While ALT is held
    /// it is the cursor of the system; once the camera turns, the cursor is held still and hidden by the system, so the same magnifier is drawn where ALT went down.
    /// The look follows the interface: a light ring with a thin cyan line inside, clear glass with a hint of cyan, a dark edge so it reads over the sky and over snow.
    /// </summary>
    public sealed class InspectCursor : MonoBehaviour
    {
        public Texture2D Texture { get; private set; }
        /// <summary>The point of the cursor: the middle of the lens (pixels from the top left of the picture).</summary>
        public Vector2 Hotspot { get; private set; }
        /// <summary>The magnifier is the cursor now.</summary>
        public bool Showing { get; private set; }
        /// <summary>The cursor is held by the camera and the magnifier is drawn at <see cref="PinnedAt"/> (screen pixels, from the bottom left).</summary>
        public bool Pinned { get; private set; }
        public Vector2 PinnedAt { get; private set; }

        private void Awake() => enabled = false;   // OnGUI only runs while the magnifier is pinned

        /// <summary>The size of the magnifier for a screen this tall.</summary>
        public static int SizeFor(int screenHeight) => screenHeight >= 2000 ? 64 : screenHeight >= 1300 ? 48 : 32;

        public void Show()
        {
            var size = SizeFor(Screen.height);
            if (Texture == null || Texture.width != size) { if (Texture != null) Destroy(Texture); Texture = Make(size); Hotspot = new Vector2(Mathf.Round(size * LensX), Mathf.Round(size * (1f - LensY))); }
            UnityEngine.Cursor.SetCursor(Texture, Hotspot, CursorMode.Auto); Showing = true;
        }

        public void Pin(Vector2 screen) { PinnedAt = screen; Pinned = true; enabled = true; }

        /// <summary>The cursor is free again: the magnifier is the system's cursor once more (it was never taken away), so nothing more is drawn.</summary>
        public void Unpin() { Pinned = false; enabled = false; }

        public void Hide()
        {
            if (Showing) UnityEngine.Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            Showing = false; Pinned = false; enabled = false;
        }

        private void OnGUI()
        {
            if (!Pinned || Texture == null || Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(new Rect(PinnedAt.x - Hotspot.x, Screen.height - PinnedAt.y - Hotspot.y, Texture.width, Texture.height), Texture);
        }

        private void OnDestroy() { if (Showing) UnityEngine.Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); if (Texture != null) Destroy(Texture); }

        // ---- the drawing ----

        /// <summary>Where the middle of the lens is, as a part of the picture (from the left and from the bottom).</summary>
        public const float LensX = .40f, LensY = .60f;
        private static readonly Color Edge = new Color(.063f, .09f, .118f, .92f);     // #10171E
        private static readonly Color Ring = new Color(.945f, .961f, .976f, 1f);       // #F1F5F9
        private static readonly Color Accent = new Color(.07f, .949f, .878f, 1f);      // #12F2E0
        private static readonly Color Handle = new Color(.79f, .83f, .86f, 1f);

        /// <summary>The magnifier as a picture of <paramref name="size"/> pixels, smoothed (16 samples a pixel).</summary>
        public static Texture2D Make(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Lupa", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size]; float s = size;
            var c = new Vector2(LensX * s, LensY * s); var radius = .25f * s; var ring = .07f * s; var outline = .035f * s;
            var dir = new Vector2(.7071f, -.7071f); var h0 = c + dir * (radius + ring * .3f); var h1 = new Vector2(.92f * s, .08f * s); var half = .062f * s;
            const int n = 4;
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    for (var sy = 0; sy < n; sy++)
                        for (var sx = 0; sx < n; sx++)
                        {
                            var p = new Vector2(x + (sx + .5f) / n, y + (sy + .5f) / n); var d = Vector2.Distance(p, c); var hd = Segment(p, h0, h1);
                            var col = new Color(0f, 0f, 0f, 0f);
                            if (Mathf.Abs(d - radius) < ring * .5f + outline || hd < half + outline) col = Over(col, Edge);
                            if (d < radius - ring * .5f) col = Over(col, new Color(.36f, .86f, .84f, .2f));   // the glass
                            if (d < radius - ring * .5f && Vector2.Distance(p, c + new Vector2(-.09f, .09f) * s) < .055f * s) col = Over(col, new Color(1f, 1f, 1f, .55f));   // a glint on the glass
                            if (hd < half) col = Over(col, Handle);
                            if (Mathf.Abs(d - radius) < ring * .5f) col = Over(col, Ring);
                            if (Mathf.Abs(d - (radius - ring * .5f)) < Mathf.Max(.6f, .012f * s)) col = Over(col, Accent);
                            r += col.r * col.a; g += col.g * col.a; b += col.b * col.a; a += col.a;
                        }
                    var count = n * n; var alpha = a / count;
                    pixels[y * size + x] = alpha > 0f ? (Color32)new Color(r / a, g / a, b / a, alpha) : new Color32(0, 0, 0, 0);
                }
            texture.SetPixels32(pixels); texture.Apply(false, false); return texture;
        }

        private static Color Over(Color under, Color over)
        {
            var a = over.a + under.a * (1f - over.a); if (a <= 0f) return new Color(0f, 0f, 0f, 0f);
            return new Color((over.r * over.a + under.r * under.a * (1f - over.a)) / a, (over.g * over.a + under.g * under.a * (1f - over.a)) / a, (over.b * over.a + under.b * under.a * (1f - over.a)) / a, a);
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); return Vector2.Distance(p, a + ab * t);
        }
    }
}
