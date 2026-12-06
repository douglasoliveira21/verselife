using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// Photographs the weather of an island on the GPU. It looks along flat ground at eye height, toward a spot where puddles form, with the island's sky, sea and ground:
    ///   LifeVerse.exe -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -lifeverse-weather-shots C:\out\weather
    /// It writes these pictures, then the sheet weather-sheet.png (3 by 2), and exits:
    /// - weather-clear.png: dry, sunny;
    /// - weather-rain.png: rain starting;
    /// - weather-soaked.png: rain with the ground soaked and puddles;
    /// - weather-storm.png: a storm in a lightning flash;
    /// - weather-night.png: rain at night;
    /// - weather-after.png: sun after the rain, the puddles still there.
    /// </summary>
    public sealed class WeatherShots : MonoBehaviour
    {
        public const int Width = 1280, Height = 720;
        public string Prefix;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-weather-shots");
            if (index < 0 || index + 1 >= args.Length) return;
            new GameObject("Weather shots").AddComponent<WeatherShots>().Prefix = args[index + 1];
        }

        private struct Shot { public string Name; public string Weather; public float Hour, Wetness, Pitch; public bool Strike; public float Seconds; }

        private static readonly Shot[] Shots =
        {
            new Shot { Name = "clear", Weather = "clear", Hour = 13f, Wetness = 0f, Pitch = 9f, Seconds = 1f },
            new Shot { Name = "rain", Weather = "rain", Hour = 13f, Wetness = .35f, Pitch = 9f, Seconds = 8f },
            new Shot { Name = "soaked", Weather = "rain", Hour = 13f, Wetness = 1f, Pitch = 16f, Seconds = 4f },
            new Shot { Name = "storm", Weather = "storm", Hour = 16f, Wetness = 1f, Pitch = 9f, Seconds = 8f, Strike = true },
            new Shot { Name = "night", Weather = "rain", Hour = 21.5f, Wetness = 1f, Pitch = 12f, Seconds = 6f },
            new Shot { Name = "after", Weather = "clear", Hour = 17f, Wetness = 1f, Pitch = 14f, Seconds = 8f },
        };

        private IEnumerator Start()
        {
            Time.captureFramerate = 30;
            var map = WorldPreview.SampleIsland();
            var cameraObject = new GameObject("Weather Camera"); var camera = cameraObject.AddComponent<Camera>(); camera.nearClipPlane = .1f; camera.farClipPlane = 6000f; camera.fieldOfView = 55f; camera.depth = 50f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "weather" }; camera.targetTexture = target;
            var terrain = new GameObject("Terrain").AddComponent<TerrainView>(); terrain.Apply(map);
            var ocean = new GameObject("Ocean").AddComponent<OceanView>(); ocean.Camera = camera; ocean.SeaLevel = map.SeaLevel;
            var environment = new GameObject("Environment").AddComponent<IslandEnvironment>(); environment.Initialize(camera, map.SeaLevel); environment.DayNightCycle = false; environment.Ground = terrain;
            environment.IslandId = Guid.Parse("4f6a1b2c-3d4e-5f60-7182-93a4b5c6d7e8");

            // a puddle near the beach, seen from seven metres away
            Vector2 spot = new Vector2(-10f, -45f); var best = float.MaxValue; var seed = environment.IslandId.GetHashCode();
            for (var iz = -14; iz <= 0; iz++)
                for (var ix = -8; ix <= 8; ix++)
                    if (RainPuddles.Candidate(map, ix, iz, seed, out var c, out var r, out _, out _) && r > 1.3f) { var d = Vector2.Distance(c, new Vector2(-10f, -45f)); if (d < best) { best = d; spot = c; } }
            var look = GameSpace.ToUnity(spot.x, map.SampleHeight(spot.x, spot.y), spot.y); var from = look + new Vector3(-5f, 0f, -5f);
            var under = GameSpace.ToGame(from); from.y = map.SampleHeight(under.x, under.z) + 1.7f;   // eye height over the ground
            Console.WriteLine($"event=weather_shots spot={spot} camera={from} puddleFound={best < float.MaxValue}");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Prefix)));
            var sheet = new Texture2D(Width / 2 * 3, Height / 2 * 2, TextureFormat.RGB24, false);
            for (var i = 0; i < Shots.Length; i++)
            {
                var shot = Shots[i];
                environment.Hour = shot.Hour; environment.Weather = shot.Weather; environment.SetWetness(shot.Wetness);
                camera.transform.position = from; var flat = look - from; flat.y = 0f; camera.transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up) * Quaternion.Euler(shot.Pitch, 0f, 0f);
                for (var frame = 0; frame < shot.Seconds * 30f; frame++) { environment.Apply(1f / 30f); environment.SetWetness(shot.Wetness); yield return null; }
                if (shot.Strike) { environment.Strike(); environment.Apply(1f / 30f); yield return null; }
                var picture = Read(target); File.WriteAllBytes($"{Prefix}-{shot.Name}.png", picture.EncodeToPNG());
                var small = Shrink(picture, Width / 2, Height / 2); sheet.SetPixels(i % 3 * (Width / 2), (1 - i / 3) * (Height / 2), Width / 2, Height / 2, small.GetPixels()); Destroy(picture); Destroy(small);
                Console.WriteLine($"event=weather_shot name={shot.Name} rain={environment.RainAmount:F2} wet={environment.Wetness:F2} puddles={environment.Puddles.Shown} splashes={environment.Splashes} flash={environment.Flash:F2}");
            }
            sheet.Apply(); File.WriteAllBytes($"{Prefix}-sheet.png", sheet.EncodeToPNG());
            Console.WriteLine("event=weather_shots result=done"); Application.Quit(0);
        }

        private static Texture2D Read(RenderTexture source)
        {
            var before = RenderTexture.active; RenderTexture.active = source;
            var picture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false); picture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0); picture.Apply(); RenderTexture.active = before; return picture;
        }

        private static Texture2D Shrink(Texture2D source, int width, int height)
        {
            var small = new Texture2D(width, height, TextureFormat.RGB24, false);
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) small.SetPixel(x, y, source.GetPixelBilinear((x + .5f) / width, (y + .5f) / height));
            small.Apply(); return small;
        }
    }
}
