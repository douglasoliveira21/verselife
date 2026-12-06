using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// Photographs the man of LifeVerse with the shape at its ends, from the front and the side, on the GPU:
    ///   Unity.exe -batchmode -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-shape-shots C:\out\shape
    /// writes shape-sheet.png (a row per shape: front, side, face) and one PNG per picture, prints how tall and wide the body came out for each shape, and exits.
    /// </summary>
    public sealed class ShapeShots : MonoBehaviour
    {
        public const int Width = 512, Height = 640;
        public string Prefix;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-shape-shots");
            if (index < 0 || index + 1 >= args.Length) return;
            new GameObject("Shape shots").AddComponent<ShapeShots>().Prefix = args[index + 1];
        }

        /// <summary>The shapes photographed: a name and the numbers of the editor (0 to 100) by control; the rest stays at the default.</summary>
        private static readonly (string Name, (string Key, float Shown)[] Values)[] Shapes =
        {
            ("padrao", new (string, float)[0]),
            ("cheio", new[] { ("bodyFat", 100f), ("belly", 100f), ("breast", 100f), ("buttSize", 100f), ("loveHandles", 100f), ("saddleBags", 100f), ("neckThickness", 100f) }),
            ("barriga", new[] { ("belly", 100f) }),
            ("gordura", new[] { ("bodyFat", 100f) }),
            ("quadris", new[] { ("loveHandles", 100f), ("saddleBags", 100f), ("buttSize", 100f) }),
            ("magro", new[] { ("bodyFat", 0f), ("bodyThickness", 0f), ("bodyMuscle", 0f), ("thighThickness", 0f), ("calfThickness", 0f), ("upperArmThickness", 0f) }),
            ("musculoso", new[] { ("bodyMuscle", 100f), ("torsoMuscle", 100f), ("legMuscle", 100f), ("upperArmThickness", 100f), ("shoulder", 100f), ("torso", 100f) }),
            ("proporcoes", new[] { ("neckLength", 100f), ("torsoLength", 100f), ("handSize", 100f), ("footSize", 100f), ("legs", 100f), ("arms", 100f), ("hover", 100f) }),
            ("rosto-alto", new[] { ("noseWidth", 100f), ("noseLength", 100f), ("lipThickness", 100f), ("mouthWidth", 100f), ("chinSize", 100f), ("jawWidth", 100f), ("earSize", 100f), ("eyeScale", 100f), ("cheekbones", 100f) }),
            ("rosto-baixo", new[] { ("noseWidth", 0f), ("noseLength", 0f), ("lipThickness", 0f), ("mouthWidth", 0f), ("chinSize", 0f), ("jawWidth", 0f), ("earSize", 0f), ("eyeScale", 0f), ("cheekbones", 0f) }),
        };

        private IEnumerator Start()
        {
            Time.captureFramerate = 30;
            var cameraObject = new GameObject("Camera") { tag = "MainCamera" }; var camera = cameraObject.AddComponent<Camera>(); camera.nearClipPlane = .05f; camera.farClipPlane = 200f; camera.fieldOfView = 30f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "shape" }; camera.targetTexture = target;
            var environment = new GameObject("Environment").AddComponent<IslandEnvironment>(); environment.Initialize(camera, -50f); environment.DayNightCycle = false; environment.Hour = 11f; environment.Weather = "clear";
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = Vector3.one * 2f;

            var import = BuiltInBodies.ImportAsync(); while (!import.IsCompleted) yield return null;
            var view = AvatarView.Create(1, "Eu", Color.cyan); view.External = true;
            var making = SkeletalBody.CreateAsync(view.transform, import.Result); while (!making.IsCompleted) yield return null;
            if (making.Result == null) { Console.WriteLine("event=shape_shots result=failed reason=no_body"); CheckRun.Quit(1); yield break; }
            view.UseSkeleton(making.Result); var body = making.Result; body.TintSkin(new Color(.86f, .66f, .52f));

            // the compatibility page of this body, as the editor shows it
            var report = ShapeDeformer.For(body).Compatibility(true); var silent = new List<string>(); foreach (var kv in report.Routes) if (kv.Value == ShapeRoute.None) silent.Add(kv.Key);
            Console.WriteLine($"event=shape_compat adapter=\"{report.Adapter}\" shown={report.Shown} total={report.Total} missing_bones={report.MissingBones.Count} missing_marks={report.MissingLandmarks.Count} silent={string.Join(",", silent)}");
            var columns = new[] { "frente", "perfil", "rosto" };
            var sheet = new Texture2D(Width / 2 * columns.Length, Height / 2 * Shapes.Length, TextureFormat.RGB24, false); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Prefix)));
            for (var s = 0; s < Shapes.Length; s++)
            {
                var (name, values) = Shapes[s]; var bodyShape = new Dictionary<string, float>(); var face = new Dictionary<string, float>();
                foreach (var (key, shown) in values) { var p = ShapeCatalog.Find(key); if (p == null) continue; (p.Body ? bodyShape : face)[key] = p.Saved(shown); }
                body.ApplyShape(bodyShape, face); var deformer = ShapeDeformer.For(body); deformer.ApplyNow();
                for (var column = 0; column < columns.Length; column++)
                {
                    for (var frame = 0; frame < 20; frame++)
                    {
                        view.SetPose(Vector3.zero, 180f, Vector3.zero, NetworkMotionState.Idle); environment.Apply(1f / 30f);
                        var head = body.BoneOf("head") != null ? body.BoneOf("head").position : view.transform.position + Vector3.up * 1.6f;
                        var look = view.transform.forward; var centre = column == 2 ? head + Vector3.up * .08f : view.transform.position + Vector3.up * (.95f + body.Hover);
                        var away = column == 0 ? look : column == 1 ? Quaternion.Euler(0f, 90f, 0f) * look : Quaternion.Euler(0f, 25f, 0f) * look;
                        camera.transform.position = centre + away * (column == 2 ? 1.1f : 5.4f) + Vector3.up * .05f; camera.transform.LookAt(centre);
                        yield return null;
                    }
                    var picture = Read(target); File.WriteAllBytes($"{Prefix}-{name}-{columns[column]}.png", picture.EncodeToPNG());
                    var small = Shrink(picture, Width / 2, Height / 2); sheet.SetPixels(column * Width / 2, sheet.height - (s + 1) * Height / 2, Width / 2, Height / 2, small.GetPixels()); Destroy(picture); Destroy(small);
                }
                var bounds = new Bounds(view.transform.position, Vector3.zero); foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>()) bounds.Encapsulate(r.bounds);
                Console.WriteLine($"event=shape_shot shape={name} height={bounds.size.y:F3} width={bounds.size.x:F3} depth={bounds.size.z:F3} copies={deformer.Copies} rewrites={deformer.Rewrites}");
            }
            sheet.Apply(); File.WriteAllBytes($"{Prefix}-sheet.png", sheet.EncodeToPNG());
            Console.WriteLine("event=shape_shots result=done"); CheckRun.Quit(0);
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
