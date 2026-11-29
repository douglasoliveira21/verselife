using System;
using System.Collections;
using System.Globalization;
using System.IO;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// Films the body of the game walking, drawn the old way ("Antes": one clip as recorded) and by the gait ("Depois"), side by side over a ground of one-metre squares, and measures how much a foot on the ground
    /// slides in each:
    ///   Unity.exe -batchmode -projectPath unity/UnityClient -executeMethod LifeVerse.Unity.EditorTools.EditorChecks.Play -lifeverse-editor-run OUT.log -lifeverse-locomotion C:\out\frames
    /// writes frame-0000.jpg onwards (30 a second) and prints one line per movement. "-lifeverse-video" in <c>VideoFromFrames</c> turns the frames into a film. Needs a graphics device.
    /// </summary>
    public sealed class LocomotionShots : MonoBehaviour
    {
        public const int Width = 960, Height = 540, Rate = 30;
        public string Folder;
        /// <summary>The name of a movement whose feet are printed frame by frame ("-lifeverse-locomotion-trace NAME"), to look into a slide.</summary>
        private string _trace;
        /// <summary>The first moments of a movement (starting, stopping, changing direction) are counted apart from the steady rest.</summary>
        public const float ChangingSeconds = .6f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-locomotion");
            if (index < 0 || index + 1 >= args.Length) return;
            var shots = new GameObject("Locomotion shots").AddComponent<LocomotionShots>(); shots.Folder = args[index + 1];
            var trace = Array.IndexOf(args, "-lifeverse-locomotion-trace"); if (trace >= 0 && trace + 1 < args.Length) shots._trace = args[trace + 1];
        }

        /// <summary>One movement of the film: how long, how fast ahead and to the right (m/s), how fast the body turns (degrees a second) and a turn made at once when it starts.</summary>
        private struct Part { public string Name; public float Seconds, Ahead, Side, Turning, Snap; public bool Sit; }

        private static readonly Part[] Parts =
        {
            new Part { Name = "parado", Seconds = 1.5f },
            new Part { Name = "andando", Seconds = 3f, Ahead = 3.2f },
            new Part { Name = "correndo", Seconds = 3f, Ahead = 6.4f },
            new Part { Name = "parando", Seconds = 1.5f },
            new Part { Name = "de-costas", Seconds = 2.5f, Ahead = -3.2f },
            new Part { Name = "de-lado", Seconds = 2.5f, Side = 3.2f },
            new Part { Name = "diagonal", Seconds = 2.5f, Ahead = 2.26f, Side = 2.26f },
            new Part { Name = "curva", Seconds = 3f, Ahead = 3.2f, Turning = 60f },
            new Part { Name = "giro-90", Seconds = 1.8f, Snap = 90f },
            new Part { Name = "giro-180", Seconds = 2f, Snap = 180f },
            new Part { Name = "sentado", Seconds = 2.5f, Sit = true },
        };

        private IEnumerator Start()
        {
            Time.captureFramerate = Rate; Directory.CreateDirectory(Folder);
            var cameraObject = new GameObject("Camera") { tag = "MainCamera" }; var camera = cameraObject.AddComponent<Camera>(); camera.nearClipPlane = .1f; camera.farClipPlane = 6000f; camera.fieldOfView = 38f;
            var target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "film" }; camera.targetTexture = target;
            var environment = new GameObject("Environment").AddComponent<IslandEnvironment>(); environment.Initialize(camera, -50f); environment.DayNightCycle = false; environment.Hour = 10.5f; environment.Weather = "clear";
            Ground();
            var clips = DefaultClips.Preload(); while (!clips.IsCompleted) yield return null;
            var import = BuiltInBodies.ImportAsync(); while (!import.IsCompleted) yield return null;
            AvatarView.ShowNames = true;
            // the third body is not filmed: it paces like "Depois" without holding the feet, to say what the pace alone does
            var views = new AvatarView[3]; var bodies = new SkeletalBody[3];
            for (var i = 0; i < 3; i++)
            {
                views[i] = AvatarView.Create(i + 1, i == 0 ? "Antes" : i == 1 ? "Depois" : "Medida", Color.cyan); var making = SkeletalBody.CreateAsync(views[i].transform, import.Result); while (!making.IsCompleted) yield return null;
                if (making.Result == null) { Console.WriteLine("event=locomotion_shots result=failed reason=no_body"); CheckRun.Quit(1); yield break; }
                bodies[i] = making.Result; bodies[i].Locomotion = i > 0; bodies[i].HoldFeet = i != 2; views[i].UseSkeleton(bodies[i]);
            }
            var heading = 0f; var centre = Vector3.zero; var velocity = new Vector2(); var frame = 0; var watched = new Vector3[3, 2]; var ankle = .1f;
            foreach (var part in Parts)
            {
                heading += part.Snap; var slid = new float[3, 2]; var grounded = new float[3, 2];
                for (var step = 0; step < Mathf.RoundToInt(part.Seconds * Rate); step++)
                {
                    const float dt = 1f / Rate; heading += part.Turning * dt;
                    // speed is gained and lost as in the game
                    velocity = Vector2.MoveTowards(velocity, new Vector2(part.Ahead, part.Side), AuthoritativeMovement.Acceleration * dt);
                    var turn = Quaternion.Euler(0f, heading, 0f); var moving = turn * new Vector3(velocity.y, 0f, velocity.x); centre += moving * dt;
                    for (var i = 0; i < 3; i++)
                    {
                        var at = centre + new Vector3(i == 0 ? -.85f : i == 1 ? .85f : 40f, 0f, 0f); var game = GameSpace.ToGame(at); var gameVelocity = new Vector3(moving.x, 0f, -moving.z);
                        var motion = part.Sit ? NetworkMotionState.Sit : velocity.magnitude < .05f ? NetworkMotionState.Idle : velocity.magnitude > 4f ? NetworkMotionState.Run : NetworkMotionState.Walk;
                        views[i].SetPose(game, heading, gameVelocity, motion);
                    }
                    // seen from the side and a little ahead, where a sliding foot shows
                    camera.transform.position = centre + new Vector3(4.6f, 1.5f, 3.1f); camera.transform.LookAt(centre + Vector3.up * .8f);
                    environment.Apply(dt);
                    yield return null;
                    // a foot near the ground in two frames running should not have moved over it
                    for (var i = 0; i < 3; i++)
                        for (var side = 0; side < 2; side++)
                        {
                            var foot = bodies[i].BoneOf(side == 0 ? "foot_l" : "foot_r").position;
                            if (step == 0 && part.Name == "parado") ankle = foot.y;
                            var over = new Vector2(foot.x - watched[i, side].x, foot.z - watched[i, side].z).magnitude; var when = step < ChangingSeconds * Rate ? 0 : 1;
                            if ((step > 0 || part.Name != "parado") && foot.y < ankle + .035f && watched[i, side].y < ankle + .035f) { slid[i, when] += over; grounded[i, when] += dt; }
                            if (part.Name == _trace && i > 0 && step >= 30 && step < 50) Console.WriteLine(FormattableString.Invariant($"event=locomotion_foot step={step} body={i} side={side} height={foot.y - ankle:0.000} moved_ms={over / dt:0.00} held={bodies[i].Holds(side)}"));
                            watched[i, side] = foot;
                        }
                    var picture = Read(target); File.WriteAllBytes(Path.Combine(Folder, $"frame-{frame++:0000}.jpg"), picture.EncodeToJPG(92)); Destroy(picture);
                }
                string Number(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);
                var pace = bodies[1].Pace;
                if (part.Sit) Console.WriteLine($"event=locomotion_seat hips_before_m={Number(bodies[0].BoneOf("hips").position.y)} hips_after_m={Number(bodies[1].BoneOf("hips").position.y)}");
                string Slide(int body, int when) => Number(grounded[body, when] > 0 ? slid[body, when] / grounded[body, when] : 0);
                Console.WriteLine($"event=locomotion_part name={part.Name} speed={Number(new Vector2(part.Ahead, part.Side).magnitude)} steady_before={Slide(0, 1)} steady_after={Slide(1, 1)} steady_pace_only={Slide(2, 1)} change_before={Slide(0, 0)} change_after={Slide(1, 0)} change_pace_only={Slide(2, 0)} ground_before_s={Number(grounded[0, 0] + grounded[0, 1])} ground_after_s={Number(grounded[1, 0] + grounded[1, 1])} rate={Number(pace.Rate)} stride={Number(pace.Stride)} run={Number(pace.Run)} back={bodies[1].Backwards} walk_natural={Number(bodies[1].WalkNatural)} run_natural={Number(bodies[1].RunNatural)} back_natural={Number(bodies[1].BackNatural)}");
            }
            Console.WriteLine($"event=locomotion_shots result=done frames={frame}"); CheckRun.Quit(0);
        }

        /// <summary>A flat ground of one-metre squares, so that a sliding foot is seen.</summary>
        private static void Ground()
        {
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane); plane.name = "Film ground"; plane.transform.localScale = new Vector3(30f, 1f, 30f); Destroy(plane.GetComponent<Collider>());
            var squares = new Texture2D(128, 128, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            for (var y = 0; y < 128; y++) for (var x = 0; x < 128; x++) squares.SetPixel(x, y, x < 2 || y < 2 ? new Color(.12f, .12f, .12f) : (x < 64) == (y < 64) ? new Color(.52f, .55f, .5f) : new Color(.42f, .45f, .4f));
            squares.Apply(true);
            var prototype = Resources.Load<Material>("LifeVerse/ObjectMaterial"); var material = new Material(prototype != null ? prototype : new Material(Shader.Find("HDRP/Lit")));
            material.SetColor("_BaseColor", Color.white); material.SetTexture("_BaseColorMap", squares); material.SetTextureScale("_BaseColorMap", new Vector2(150f, 150f)); material.SetFloat("_SmoothnessRemapMin", .1f); material.SetFloat("_SmoothnessRemapMax", .1f);
            plane.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private static Texture2D Read(RenderTexture source)
        {
            var before = RenderTexture.active; RenderTexture.active = source;
            var picture = new Texture2D(source.width, source.height, TextureFormat.RGB24, false); picture.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0); picture.Apply(); RenderTexture.active = before; return picture;
        }
    }
}
