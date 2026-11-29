using System;
using System.Collections;
using System.IO;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// Photographs what the person sees in first person while doing each movement, with the body of the game:
    ///   Unity.exe -batchmode -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-fp-shots C:\out\fp
    /// writes fp-sheet1.png, fp-sheet2.png (a row per movement: looking ahead, down, far down, and the body seen from the side), fp-cycle.png (four moments of walking, running and swimming,
    /// looking slightly down) and one PNG per picture, and exits. Needs a graphics device.
    /// </summary>
    public sealed class FirstPersonShots : MonoBehaviour
    {
        public const int Width = 960, Height = 540, CellWidth = 480, CellHeight = 270, RowsPerSheet = 6;
        public string Prefix;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-fp-shots");
            if (index < 0 || index + 1 >= args.Length) return;
            new GameObject("First person shots").AddComponent<FirstPersonShots>().Prefix = args[index + 1];
        }

        /// <summary>One movement: where it happens ("land", "air" or "sea"), what the body does and how it moves, ahead and to the right (m/s).</summary>
        private struct Movement { public string Name, Place; public NetworkMotionState Motion; public float Ahead, Side; }

        private static readonly Movement[] Movements =
        {
            new Movement { Name = "idle", Place = "land", Motion = NetworkMotionState.Idle },
            new Movement { Name = "walk", Place = "land", Motion = NetworkMotionState.Walk, Ahead = 3.2f },
            new Movement { Name = "back", Place = "land", Motion = NetworkMotionState.Walk, Ahead = -3.2f },
            new Movement { Name = "strafe", Place = "land", Motion = NetworkMotionState.Walk, Side = 3.2f },
            new Movement { Name = "run", Place = "land", Motion = NetworkMotionState.Run, Ahead = 6.4f },
            new Movement { Name = "jump", Place = "land", Motion = NetworkMotionState.Jump, Ahead = 2f },
            new Movement { Name = "fall", Place = "air", Motion = NetworkMotionState.Fall },
            new Movement { Name = "flyidle", Place = "air", Motion = NetworkMotionState.Fly },
            new Movement { Name = "flymove", Place = "air", Motion = NetworkMotionState.Fly, Ahead = 7.5f },
            new Movement { Name = "swimidle", Place = "sea", Motion = NetworkMotionState.Swim },
            new Movement { Name = "swim", Place = "sea", Motion = NetworkMotionState.Swim, Ahead = 3.5f },
            new Movement { Name = "sit", Place = "land", Motion = NetworkMotionState.Sit },
        };

        private static readonly float[] Pitches = { 5f, 40f, 70f };
        /// <summary>The movements photographed through their cycle, the moments of each and the frames between them.</summary>
        private static readonly string[] Cycled = { "walk", "run", "swim", "swimidle" };
        private const int Moments = 4, Between = 23;   // far enough apart for the waves to change under a swimmer
        private const float CyclePitch = 22f;

        private IEnumerator Start()
        {
            Time.captureFramerate = 30;
            var map = WorldPreview.SampleIsland();
            var cameraObject = new GameObject("Camera") { tag = "MainCamera" }; var camera = cameraObject.AddComponent<Camera>(); camera.nearClipPlane = .2f; camera.farClipPlane = 6000f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "first person" }; camera.targetTexture = target;
            var terrain = new GameObject("Terrain").AddComponent<TerrainView>(); terrain.Apply(map);
            var ocean = new GameObject("Ocean").AddComponent<OceanView>(); ocean.Camera = camera; ocean.SeaLevel = map.SeaLevel;
            var environment = new GameObject("Environment").AddComponent<IslandEnvironment>(); environment.Initialize(camera, map.SeaLevel); environment.DayNightCycle = false; environment.Hour = 13f; environment.Weather = "clear";

            var clips = DefaultClips.Preload(); while (!clips.IsCompleted) yield return null;
            var import = BuiltInBodies.ImportAsync(); while (!import.IsCompleted) yield return null;
            var view = AvatarView.Create(1, "Eu", Color.cyan); view.External = true;
            var making = SkeletalBody.CreateAsync(view.transform, import.Result); while (!making.IsCompleted) yield return null;
            if (making.Result == null) { Console.WriteLine("event=first_person_shots result=failed reason=no_body"); CheckRun.Quit(1); yield break; }
            view.UseSkeleton(making.Result);
            var follow = cameraObject.AddComponent<FollowCamera>(); follow.Camera = camera; follow.Terrain = terrain; follow.Interactive = false;

            var sheet = default(Texture2D); var row = 0; var sheets = 0; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Prefix)));
            for (var m = 0; m < Movements.Length; m++)
            {
                var movement = Movements[m];
                // heading 180 looks toward +z of the game, from the beach to the middle of the island
                const float heading = 180f; var h = heading * Mathf.Deg2Rad; var forward = new Vector3(Mathf.Sin(h), 0f, -Mathf.Cos(h)); var right = new Vector3(Mathf.Cos(h), 0f, Mathf.Sin(h));
                var velocity = forward * movement.Ahead + right * movement.Side;
                var position = movement.Place == "sea" ? new Vector3(0f, map.SeaLevel - AuthoritativeMovement.SwimFloatDepth, -150f) : new Vector3(-10f, 0f, -45f);
                if (movement.Place != "sea") position.y = map.SampleHeight(position.x, position.z) + (movement.Place == "air" ? 9f : movement.Motion == NetworkMotionState.Jump ? .7f : 0f);
                if (sheet == null) { sheet = new Texture2D(CellWidth * (Pitches.Length + 1), CellHeight * RowsPerSheet, TextureFormat.RGB24, false); sheet.SetPixels32(new Color32[sheet.width * sheet.height]); }
                for (var column = 0; column <= Pitches.Length; column++)
                {
                    var side = column == Pitches.Length;
                    follow.SetFirstPerson(!side); follow.Yaw = heading; if (!side) follow.Pitch = Pitches[column];
                    view.SetFirstPersonView(!side);
                    for (var frame = 0; frame < 45; frame++)
                    {
                        // the body travels as in the game, so a camera that lagged behind it would show here
                        var at = position + velocity * ((frame - 44) / 30f); if (movement.Place == "land" && movement.Motion != NetworkMotionState.Jump) at.y = map.SampleHeight(at.x, at.z);
                        view.SetPose(at, heading, velocity, movement.Motion); environment.Apply(1f / 30f);
                        if (!side) follow.Follow(at, new Vector2(velocity.x, velocity.z).magnitude, movement.Place == "land" && movement.Motion != NetworkMotionState.Jump, movement.Side, view.EyeOffset());
                        else
                        {
                            camera.fieldOfView = 50f; camera.nearClipPlane = .1f; var centre = GameSpace.ToUnity(at) + Vector3.up * .9f;
                            camera.transform.position = centre + Quaternion.Euler(0f, heading + 90f, 0f) * Vector3.forward * 3.4f + Vector3.up * .5f; camera.transform.LookAt(centre);
                        }
                        yield return null;
                    }
                    var picture = Read(target);   // what the last frame drew; without a window the end of a frame is never announced
                    File.WriteAllBytes($"{Prefix}-{movement.Name}-{(side ? "side" : Pitches[column].ToString("0"))}.png", picture.EncodeToPNG());
                    var small = Shrink(picture, CellWidth, CellHeight); sheet.SetPixels(column * CellWidth, (RowsPerSheet - 1 - row) * CellHeight, CellWidth, CellHeight, small.GetPixels());
                    Destroy(picture); Destroy(small);
                }
                var head = view.Skeleton.BoneOf("head").position - view.transform.position;
                Console.WriteLine($"event=first_person_shot movement={movement.Name} head={Quaternion.Inverse(view.transform.rotation) * head} sheet={sheets + 1} row={row + 1}");
                row++;
                if (row == RowsPerSheet || m == Movements.Length - 1) { sheet.Apply(); File.WriteAllBytes($"{Prefix}-sheet{++sheets}.png", sheet.EncodeToPNG()); Destroy(sheet); sheet = null; row = 0; }
            }
            var cycles = new Texture2D(CellWidth * Moments, CellHeight * Cycled.Length, TextureFormat.RGB24, false);
            for (var line = 0; line < Cycled.Length; line++)
            {
                var movement = Array.Find(Movements, m => m.Name == Cycled[line]);
                follow.SetFirstPerson(true); follow.Yaw = 180f; follow.Pitch = CyclePitch; view.SetFirstPersonView(true);
                for (var frame = 0; frame < 30 + Moments * Between; frame++)
                {
                    var velocity = new Vector3(0f, 0f, movement.Ahead);
                    var at = movement.Place == "sea" ? new Vector3(0f, map.SeaLevel - AuthoritativeMovement.SwimFloatDepth, -150f) : new Vector3(-10f, 0f, -45f);
                    at += velocity * ((frame % 30 - 15) / 30f);   // stays around the same place if (movement.Place == "land") at.y = map.SampleHeight(at.x, at.z);
                    view.SetPose(at, 180f, velocity, movement.Motion); environment.Apply(1f / 30f); follow.Follow(at, movement.Ahead, movement.Place == "land", 0f, view.EyeOffset());
                    yield return null;
                    if (frame < 30 || (frame - 30) % Between != Between - 1) continue;
                    // a line per movement, its moments from left to right
                    var moment = (frame - 30) / Between; var picture = Read(target);
                    // where the hands are as seen from the eyes (right, up, ahead), and how far over the water
                    foreach (var hand in new[] { "hand_l", "hand_r" })
                    {
                        var bone = view.Skeleton.BoneOf(hand).position; var seen = Quaternion.Inverse(camera.transform.rotation) * (bone - camera.transform.position);
                        Console.WriteLine($"event=first_person_hand movement={movement.Name} moment={moment} hand={hand} seen={seen} overSea={bone.y - map.SeaLevel:F2}");
                    } var small = Shrink(picture, CellWidth, CellHeight);
                    cycles.SetPixels(moment * CellWidth, cycles.height - (line + 1) * CellHeight, CellWidth, CellHeight, small.GetPixels()); Destroy(picture); Destroy(small);
                }
            }
            cycles.Apply(); File.WriteAllBytes($"{Prefix}-cycle.png", cycles.EncodeToPNG());
            Console.WriteLine("event=first_person_shots result=done"); CheckRun.Quit(0);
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
