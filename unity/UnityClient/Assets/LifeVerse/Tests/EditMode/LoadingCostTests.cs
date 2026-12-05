using System.Diagnostics;
using System.Threading.Tasks;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>
    /// What one picture of an object costs on the game's thread today, step by step, the way <c>WorldObjects</c> loads it: decode, mipmaps, the linear copy of a data map and the
    /// mask built from an ORM map. Measurements only (for the rendering audit and its before and after): run by name.
    /// </summary>
    public sealed class LoadingCostTests
    {
        private static byte[] Noise(int size, bool jpeg)
        {
            var source = new Texture2D(size, size, TextureFormat.RGBA32, false); var pixels = new Color32[size * size]; var random = new System.Random(7);
            for (var i = 0; i < pixels.Length; i++) { var shade = (byte)random.Next(256); pixels[i] = new Color32(shade, (byte)(255 - shade), (byte)(i % 251), 255); }
            source.SetPixels32(pixels); source.Apply(false); var bytes = jpeg ? source.EncodeToJPG(90) : source.EncodeToPNG(); Object.DestroyImmediate(source); return bytes;
        }

        [Test, Explicit("medição para a auditoria de renderização")]
        public void WhatOnePictureCostsOnTheGameThread()
        {
            foreach (var (size, jpeg) in new[] { (512, false), (1024, false), (2048, false), (2048, true) })
            {
                var bytes = Noise(size, jpeg); var clock = Stopwatch.StartNew();
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
                Assert.IsTrue(Pictures.LoadAsync(texture, bytes).GetAwaiter().GetResult()); var decode = clock.Elapsed.TotalMilliseconds;
                clock.Restart(); texture.Apply(true); var upload = clock.Elapsed.TotalMilliseconds;
                clock.Restart(); var linear = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, true, true); linear.SetPixels32(texture.GetPixels32(0)); linear.Apply(true); var copy = clock.Elapsed.TotalMilliseconds;
                clock.Restart(); var p = texture.GetPixels32(0); for (var i = 0; i < p.Length; i++) { var c = p[i]; p[i] = new Color32(c.b, c.r, 0, (byte)(255 - c.g)); }
                var mask = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, true, true); mask.SetPixels32(p); mask.Apply(true); var orm = clock.Elapsed.TotalMilliseconds;
                clock.Restart(); var squeezed = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, true, false); squeezed.SetPixels32(texture.GetPixels32(0)); squeezed.Apply(true); var prepare = clock.Elapsed.TotalMilliseconds;
                clock.Restart(); squeezed.Compress(false); var compress = clock.Elapsed.TotalMilliseconds; var compressed = Profiler.GetRuntimeMemorySizeLong(squeezed) / 1048576.0; Object.DestroyImmediate(squeezed);
                UnityEngine.Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "event=picture_more size={0} format={1} compress_prepare_ms={2:F1} compress_ms={3:F1} compressed_mb={4:F1}", size, jpeg ? "jpg" : "png", prepare, compress, compressed));
                var memory = Profiler.GetRuntimeMemorySizeLong(texture) / 1048576.0;
                UnityEngine.Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "event=picture_cost size={0} format={1} file_kb={2} decode_ms={3:F1} mipmaps_ms={4:F1} linear_copy_ms={5:F1} orm_mask_ms={6:F1} memory_mb={7:F1}",
                    size, jpeg ? "jpg" : "png", bytes.Length / 1024, decode, upload, copy, orm, memory));
                Object.DestroyImmediate(texture); Object.DestroyImmediate(linear); Object.DestroyImmediate(mask);
            }
        }
    }
}
