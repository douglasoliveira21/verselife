using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The picture work done away from the game's thread (LIRSS): shrinking, mipmaps, the ORM turn and the BC1/BC3 compression, checked against what the graphics card shows.</summary>
    public sealed class PictureWorkTests
    {
        private static byte[] Gradient(int w, int h, byte alpha = 255)
        {
            var rgba = new byte[w * h * 4];
            for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) { var i = (y * w + x) * 4; rgba[i] = (byte)(x * 255 / Mathf.Max(1, w - 1)); rgba[i + 1] = (byte)(y * 255 / Mathf.Max(1, h - 1)); rgba[i + 2] = 90; rgba[i + 3] = alpha; }
            return rgba;
        }

        [Test]
        public void APictureIsShrunkGivenItsLevelsAndASmallCopy()
        {
            var ready = PictureWork.Prepare(Gradient(4096, 1024), 4096, 1024, 2048, false, true);
            Assert.AreEqual(2048, ready.Width); Assert.AreEqual(512, ready.Height); Assert.AreEqual(12, ready.Levels, "2048 down to 1");
            Assert.AreEqual(PictureWork.Packing.Bc1, ready.Packing, "nothing transparent: BC1");
            Assert.AreEqual(256, ready.LevelWidths[ready.SmallLevel]); Assert.AreEqual(3, ready.SmallLevel);
            Assert.AreEqual(2048 / 4 * (512 / 4) * 8, ready.Offsets[1], "eight bytes a block");
            Assert.AreEqual(PictureWork.Packing.Bc3, PictureWork.Prepare(Gradient(64, 64, 128), 64, 64, 2048, false, true).Packing, "transparent: BC3");
            Assert.AreEqual(PictureWork.Packing.Rgba32, PictureWork.Prepare(Gradient(30, 30), 30, 30, 2048, false, true).Packing, "sides not multiples of four stay as they are");
            Assert.AreEqual(PictureWork.Packing.Rgba32, PictureWork.Prepare(Gradient(64, 64), 64, 64, 2048, false, false).Packing);
        }

        [Test]
        public void TheGraphicsCardShowsTheCompressedPictureCloseToTheOriginal()
        {
            foreach (var alpha in new[] { false, true })
            {
                var source = Gradient(64, 64, alpha ? (byte)160 : (byte)255); var ready = PictureWork.Prepare((byte[])source.Clone(), 64, 64, 2048, false, true);
                var texture = new Texture2D(64, 64, alpha ? TextureFormat.DXT5 : TextureFormat.DXT1, ready.Levels, false);
                try
                {
                    texture.LoadRawTextureData(ready.Data); texture.Apply(false, false); var shown = texture.GetPixels32(0); var worst = 0;
                    for (var i = 0; i < shown.Length; i++) { worst = Mathf.Max(worst, Mathf.Abs(shown[i].r - source[i * 4]), Mathf.Abs(shown[i].g - source[i * 4 + 1]), Mathf.Abs(shown[i].b - source[i * 4 + 2])); if (alpha) worst = Mathf.Max(worst, Mathf.Abs(shown[i].a - source[i * 4 + 3])); }
                    Assert.Less(worst, 24, "BC" + (alpha ? 3 : 1) + ": no colour more than a little off");
                }
                finally { Object.DestroyImmediate(texture); }
            }
        }

        [Test]
        public void TheOrmMapBecomesTheMaskAndOtherFormatsAreRead()
        {
            var orm = new byte[] { 10, 200, 30, 255 }; PictureWork.OrmToMask(orm); CollectionAssert.AreEqual(new byte[] { 30, 10, 0, 55 }, orm, "metal, occlusion, nothing, smoothness");
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 255 }, PictureWork.ToRgba(new byte[] { 1, 2, 3 }, 1, 1, "RGB24"));
            CollectionAssert.AreEqual(new byte[] { 2, 3, 4, 1 }, PictureWork.ToRgba(new byte[] { 1, 2, 3, 4 }, 1, 1, "ARGB32"));
            Assert.IsNull(PictureWork.ToRgba(new byte[8], 1, 1, "RGBAHalf"));
            CollectionAssert.AreEqual(new byte[] { 5, 5, 5, 5, 1, 1, 1, 1 }, PictureWork.Flip(new byte[] { 1, 1, 1, 1, 5, 5, 5, 5 }, 1, 2));
        }
    }
}
