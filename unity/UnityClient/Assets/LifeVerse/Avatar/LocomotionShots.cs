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
    /// writes frame-0000.jpg onwards (30 a second) and prints one line per movement. With "-lifeverse-locomotion-air" it films jumps and falls instead, the heights and speeds coming from the island's own physics; with "-lifeverse-locomotion-posture", crouching and sitting; with "-lifeverse-locomotion-flight", flying.
    /// "-lifeverse-video" in <c>VideoFromFrames</c> turns the frames into a film. Needs a graphics device.
    /// </summary>
    public sealed class LocomotionShots : MonoBehaviour
    {
        public const int Width = 960, Height = 540, Rate = 30;
        public string Folder;
        /// <summary>The name of a movement whose feet are printed frame by frame ("-lifeverse-locomotion-trace NAME"), to look into a slide.</summary>
        private string _trace;
        private bool _air, _posture, _flight;
        /// <summary>The first moments of a movement (starting, stopping, changing direction) are counted apart from the steady rest.</summary>
        public const float ChangingSeconds = .6f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            var args = Environment.GetCommandLineArgs(); var index = Array.IndexOf(args, "-lifeverse-locomotion");
            if (index < 0 || index + 1 >= args.Length) return;
            var shots = new GameObject("Locomotion shots").AddComponent<LocomotionShots>(); shots.Folder = args[index + 1];
            shots._air = Array.IndexOf(args, "-lifeverse-locomotion-air") >= 0; shots._posture = Array.IndexOf(args, "-lifeverse-locomotion-posture") >= 0; shots._flight = Array.IndexOf(args, "-lifeverse-locomotion-flight") >= 0;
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
            AvatarView.ShowNames = true; AvatarView.ShowOwnName = true;
            // the third body is not filmed: it paces like "Depois" without holding the feet, to say what the pace alone does
            var views = new AvatarView[3]; var bodies = new SkeletalBody[3];
            for (var i = 0; i < 3; i++)
            {
                views[i] = AvatarView.Create(i + 1, i == 0 ? "Antes" : i == 1 ? "Depois" : "Medida", Color.cyan); var making = SkeletalBody.CreateAsync(views[i].transform, import.Result); while (!making.IsCompleted) yield return null;
                if (making.Result == null) { Console.WriteLine("event=locomotion_shots result=failed reason=no_body"); CheckRun.Quit(1); yield break; }
                views[i].External = true;   // placed by the film, as one's own body is placed by the game: nothing smooths or guesses between two poses
                bodies[i] = making.Result; bodies[i].Locomotion = i > 0; bodies[i].HoldFeet = i != 2; views[i].UseSkeleton(bodies[i]);
            }
            if (_air) { yield return Jumps(camera, target, environment, views, bodies); yield break; }
            if (_posture) { yield return Postures(camera, target, environment, views, bodies); yield break; }
            if (_flight) { yield return Flights(camera, target, environment, views, bodies); yield break; }
            var heading = 0f; var centre = Vector3.zero; var velocity = new Vector2(); var frame = 0; var watched = new Vector3[3, 2]; var ankle = .1f;
            foreach (var part in Parts)
            {
                heading += part.Snap; var slid = new float[3, 2]; var grounded = new float[3, 2];
                for (var step = 0; step < Mathf.RoundToInt(part.Seconds * Rate); step++)
                {
                    const float dt = 1f / Rate; heading += part.Turning * dt;
                    // speed is gained and lost as in the game
                    var aim = new Vector2(part.Ahead, part.Side); velocity = Vector2.MoveTowards(velocity, aim, (aim.magnitude > velocity.magnitude ? AuthoritativeMovement.Acceleration : AuthoritativeMovement.Deceleration) * dt);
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
                            if (part.Name == _trace && i > 0 && step < 50) Console.WriteLine(FormattableString.Invariant($"event=locomotion_foot step={step} body={i} side={side} height={foot.y - ankle:0.000} moved_ms={over / dt:0.00} held={bodies[i].Holds(side)} speed={velocity.magnitude:0.00} move={bodies[i].Pace.Move:0.00}"));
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

        /// <summary>One jump or fall of the film: how long, from how high, whether running, and when the jump key is pressed (seconds; negative: not at all).</summary>
        private struct Leap { public string Name; public float Seconds, Height, JumpAt; public bool Running; }

        private static readonly Leap[] Leaps =
        {
            new Leap { Name = "pulo-parado", Seconds = 2.4f, JumpAt = .5f },
            new Leap { Name = "pulo-correndo", Seconds = 2.6f, JumpAt = .6f, Running = true },
            new Leap { Name = "queda-2m", Seconds = 2.2f, Height = 2.5f, JumpAt = -1f },
            new Leap { Name = "queda-12m", Seconds = 3.4f, Height = 12f, JumpAt = -1f },
        };

        private IEnumerator Jumps(Camera camera, RenderTexture target, IslandEnvironment environment, AvatarView[] views, SkeletalBody[] bodies)
        {
            const float dt = 1f / Rate; var frame = 0; views[0].Dust = false; views[2].gameObject.SetActive(false);
            foreach (var view in views) view.Ground = point => 0f;
            foreach (var leap in Leaps)
            {
                var state = new AuthoritativePlayerState { Y = leap.Height, VelocityZ = leap.Running ? -AuthoritativeMovement.RunSpeed : 0f };
                for (var i = 0; i < 2; i++) views[i].PlaceAt(new Vector3(i == 0 ? -.85f : .85f, state.Y, 0f));
                var lowBefore = 10f; var lowAfter = 10f; var airSeconds = 0f; var landed = Airtime.Landing.None; var speed = 0f; var landings = views[1].Landings; var pressed = false;
                for (var step = 0; step < Mathf.RoundToInt(leap.Seconds * Rate); step++)
                {
                    var motion = NetworkMotionState.Idle;
                    for (var tick = 0; tick < 2; tick++)
                    {
                        var jump = !pressed && leap.JumpAt >= 0f && step * dt >= leap.JumpAt; if (jump) pressed = true;
                        var flags = (leap.Running ? InputFlags.Run : InputFlags.None) | (jump ? InputFlags.Jump : InputFlags.None);
                        motion = AuthoritativeMovement.Step(state, new MovementInput(0, 0f, leap.Running ? -1f : 0f, flags), dt * .5f);
                    }
                    for (var i = 0; i < 2; i++) views[i].SetPose(new Vector3(state.X + (i == 0 ? -.85f : .85f), state.Y, state.Z), 0f, new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ), motion);
                    var centre = GameSpace.ToUnity(state.X, state.Y, state.Z); var look = new Vector3(centre.x, centre.y * .6f + .85f, centre.z);
                    camera.transform.position = look + new Vector3(4.6f, .7f, 3.1f) * (1f + centre.y * .13f); camera.transform.LookAt(look);
                    environment.Apply(dt);
                    yield return null;
                    if (motion == NetworkMotionState.Jump || motion == NetworkMotionState.Fall) airSeconds += dt;
                    if (views[1].Landings != landings) { landings = views[1].Landings; landed = views[1].Landing; speed = views[1].LandingSpeed; }
                    if (landed != Airtime.Landing.None) { lowBefore = Mathf.Min(lowBefore, bodies[0].BoneOf("hips").position.y - views[0].transform.position.y); lowAfter = Mathf.Min(lowAfter, bodies[1].BoneOf("hips").position.y - views[1].transform.position.y); }
                    var picture = Read(target); File.WriteAllBytes(Path.Combine(Folder, $"frame-{frame++:0000}.jpg"), picture.EncodeToJPG(92)); Destroy(picture);
                }
                var dust = views[1].GetComponent<LandingDust>();
                Console.WriteLine(FormattableString.Invariant($"event=locomotion_air name={leap.Name} air_s={airSeconds:0.00} landing={landed} impact_ms={speed:0.00} hips_lowest_before_m={lowBefore:0.000} hips_lowest_after_m={lowAfter:0.000} dust={(dust != null ? dust.LastCount : 0)} puffs={(dust != null ? dust.Puffs : 0)} first_frame={frame - Mathf.RoundToInt(leap.Seconds * Rate)}"));
            }
            Console.WriteLine($"event=locomotion_shots result=done frames={frame}"); CheckRun.Quit(0);
        }

        /// <summary>One moment of the crouching and sitting film: how long, the posture, the speed ahead (m/s, negative backward) and whether it is on the chair (0.45 m high).</summary>
        private struct Hold { public string Name; public float Seconds, Ahead; public NetworkPosture Posture; public bool Chair; }

        private static readonly Hold[] Holds_ =
        {
            new Hold { Name = "parado", Seconds = 1.2f },
            new Hold { Name = "agachar", Seconds = 1.5f, Posture = NetworkPosture.Crouching },
            new Hold { Name = "agachado-andando", Seconds = 3f, Ahead = 1.4f, Posture = NetworkPosture.Crouching },
            new Hold { Name = "agachado-de-costas", Seconds = 2.2f, Ahead = -1.4f, Posture = NetworkPosture.Crouching },
            new Hold { Name = "levantar", Seconds = 1.2f },
            new Hold { Name = "sentar-na-cadeira", Seconds = 2.8f, Posture = NetworkPosture.SeatedObject, Chair = true },
            new Hold { Name = "levantar-da-cadeira", Seconds = 1.8f },
            new Hold { Name = "sentar-no-chao", Seconds = 2.2f, Posture = NetworkPosture.SeatedGround },
            new Hold { Name = "levantar-do-chao", Seconds = 1.5f },
        };

        private IEnumerator Postures(Camera camera, RenderTexture target, IslandEnvironment environment, AvatarView[] views, SkeletalBody[] bodies)
        {
            const float dt = 1f / Rate, seat = .45f; var frame = 0; views[2].gameObject.SetActive(false);
            var chairs = new GameObject[2];
            var prototype = Resources.Load<Material>("LifeVerse/ObjectMaterial"); var wood = new Material(prototype != null ? prototype : new Material(Shader.Find("HDRP/Lit"))); wood.SetColor("_BaseColor", new Color(.45f, .28f, .14f));
            for (var i = 0; i < 2; i++)
            {
                views[i].Ground = point => 0f;
                chairs[i] = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(chairs[i].GetComponent<Collider>()); chairs[i].transform.localScale = new Vector3(.7f, seat, .42f); chairs[i].GetComponent<MeshRenderer>().sharedMaterial = wood; chairs[i].SetActive(false);
            }
            var centre = Vector3.zero; var speed = 0f;
            foreach (var hold in Holds_)
            {
                if (hold.Name == "levantar-da-cadeira") centre += Vector3.forward * .6f;   // the island puts the person back where they stood, off the seat
                if (hold.Chair) for (var i = 0; i < 2; i++) { chairs[i].SetActive(true); chairs[i].transform.position = centre + new Vector3(i == 0 ? -.85f : .85f, seat * .5f, -.04f); }
                var slid = 0f; var grounded = 0f; var before = new Vector3[2];
                for (var step = 0; step < Mathf.RoundToInt(hold.Seconds * Rate); step++)
                {
                    speed = Mathf.MoveTowards(speed, hold.Ahead, AuthoritativeMovement.Acceleration * dt); centre += Vector3.forward * speed * dt;
                    var seated = hold.Posture == NetworkPosture.SeatedObject || hold.Posture == NetworkPosture.SeatedGround;
                    var motion = seated ? NetworkMotionState.Sit : Mathf.Abs(speed) < .05f ? NetworkMotionState.Idle : NetworkMotionState.Walk;
                    for (var i = 0; i < 2; i++)
                    {
                        var at = centre + new Vector3(i == 0 ? -.85f : .85f, hold.Chair ? seat : 0f, 0f);
                        // going backward the island still says the body faces ahead (first person); drawn the old way it simply walks
                        views[i].SetPose(GameSpace.ToGame(at), 0f, new Vector3(0f, 0f, -speed), motion, hold.Posture);
                    }
                    camera.transform.position = centre + new Vector3(4.4f, 1.35f, 2.3f); camera.transform.LookAt(centre + Vector3.up * .7f);
                    environment.Apply(dt);
                    yield return null;
                    for (var side = 0; side < 2; side++)
                    {
                        var foot = bodies[1].BoneOf(side == 0 ? "foot_l" : "foot_r").position;
                        if (step > 18 && foot.y < .15f && before[side].y < .15f) { slid += new Vector2(foot.x - before[side].x, foot.z - before[side].z).magnitude; grounded += dt; }
                        before[side] = foot;
                    }
                    var picture = Read(target); File.WriteAllBytes(Path.Combine(Folder, $"frame-{frame++:0000}.jpg"), picture.EncodeToJPG(92)); Destroy(picture);
                }
                Console.WriteLine(FormattableString.Invariant($"event=locomotion_posture name={hold.Name} hips_before_m={bodies[0].BoneOf("hips").position.y:0.000} hips_after_m={bodies[1].BoneOf("hips").position.y:0.000} head_after_m={bodies[1].BoneOf("head").position.y:0.000} slide_ms={(grounded > 0f ? slid / grounded : 0f):0.000} clip={bodies[1].ClipName} first_frame={frame - Mathf.RoundToInt(hold.Seconds * Rate)}"));
                if (hold.Name == "levantar-da-cadeira") foreach (var chair in chairs) chair.SetActive(false);
            }
            Console.WriteLine($"event=locomotion_shots result=done frames={frame}"); CheckRun.Quit(0);
        }

        /// <summary>One moment of the flight film: how long, the keys held (ahead and right -1 to 1, up, down, fast), how fast the heading turns (degrees a second) and whether the flight key is pressed when it starts.</summary>
        private struct Wing { public string Name; public float Seconds, Ahead, Right, Turning; public bool Up, Down, Fast, Toggle; }

        private static readonly Wing[] Wings =
        {
            new Wing { Name = "no-chao", Seconds = .8f },
            new Wing { Name = "decolar", Seconds = 1f, Toggle = true, Up = true },
            new Wing { Name = "pairar", Seconds = 1.8f },
            new Wing { Name = "frente", Seconds = 2f, Ahead = 1f },
            new Wing { Name = "rapido", Seconds = 2.2f, Ahead = 1f, Fast = true },
            new Wing { Name = "curva", Seconds = 2.4f, Ahead = 1f, Fast = true, Turning = 70f },
            new Wing { Name = "frear", Seconds = 1.4f },
            new Wing { Name = "de-costas", Seconds = 1.6f, Ahead = -1f },
            new Wing { Name = "de-lado", Seconds = 1.6f, Right = 1f },
            new Wing { Name = "subir", Seconds = 1.4f, Up = true },
            new Wing { Name = "descer", Seconds = .8f, Down = true },
            new Wing { Name = "soltar-o-voo", Seconds = 2.6f, Toggle = true },
            new Wing { Name = "voar-de-novo", Seconds = 1.2f, Toggle = true, Up = true },
            new Wing { Name = "pousar", Seconds = 2.2f, Down = true },
        };

        private IEnumerator Flights(Camera camera, RenderTexture target, IslandEnvironment environment, AvatarView[] views, SkeletalBody[] bodies)
        {
            const float dt = 1f / Rate; var frame = 0; views[0].Dust = false; views[2].gameObject.SetActive(false);
            foreach (var view in views) view.Ground = point => 0f;
            var state = new AuthoritativePlayerState(); var heading = 0f; var look = new Vector3(0f, .9f, 0f);
            for (var i = 0; i < 2; i++) views[i].PlaceAt(new Vector3(i == 0 ? -1.3f : 1.3f, 0f, 0f));
            foreach (var wing in Wings)
            {
                var top = 0f; var fastest = 0f;
                for (var step = 0; step < Mathf.RoundToInt(wing.Seconds * Rate); step++)
                {
                    heading += wing.Turning * dt; var h = heading * Mathf.Deg2Rad;
                    var x = Mathf.Sin(h) * wing.Ahead + Mathf.Cos(h) * wing.Right; var z = -Mathf.Cos(h) * wing.Ahead + Mathf.Sin(h) * wing.Right;
                    var motion = NetworkMotionState.Idle;
                    for (var tick = 0; tick < 2; tick++)
                    {
                        var flags = (wing.Up ? InputFlags.Jump : InputFlags.None) | (wing.Down ? InputFlags.Descend : InputFlags.None) | (wing.Fast ? InputFlags.Run : InputFlags.None) | (wing.Toggle && step == 0 && tick == 0 ? InputFlags.Fly : InputFlags.None);
                        motion = AuthoritativeMovement.Step(state, new MovementInput(0, x, z, flags), dt * .5f);
                    }
                    var velocity = new Vector3(state.VelocityX, state.VelocityY, state.VelocityZ);
                    // side by side across the heading, so that neither hides the other in a turn
                    var across = Quaternion.Euler(0f, heading, 0f) * Vector3.right;
                    for (var i = 0; i < 2; i++)
                    {
                        var offset = GameSpace.ToGame(across * (i == 0 ? -1.3f : 1.3f));
                        views[i].SetPose(new Vector3(state.X, state.Y, state.Z) + offset, heading, velocity, motion);
                    }
                    var centre = GameSpace.ToUnity(state.X, state.Y, state.Z);
                    // from the side and a little ahead of the way they face, easing after them
                    var wanted = centre + Vector3.up * .9f; look = Vector3.Lerp(look, wanted, 1f - Mathf.Exp(-9f * dt)); if ((look - wanted).magnitude > 3f) look = wanted + (look - wanted).normalized * 3f;
                    camera.transform.position = look + Quaternion.Euler(0f, heading, 0f) * new Vector3(6.2f, 1.1f, 2.4f); camera.transform.LookAt(look);
                    environment.Apply(dt);
                    yield return null;
                    top = Mathf.Max(top, state.Y); fastest = Mathf.Max(fastest, new Vector2(state.VelocityX, state.VelocityZ).magnitude);
                    var picture = Read(target); File.WriteAllBytes(Path.Combine(Folder, $"frame-{frame++:0000}.jpg"), picture.EncodeToJPG(92)); Destroy(picture);
                }
                var pose = bodies[1].FlightPose;
                Console.WriteLine(FormattableString.Invariant($"event=locomotion_flight name={wing.Name} speed_ms={fastest:0.00} height_m={state.Y:0.00} prone={(bodies[1].Soaring ? pose.Prone : 0f):0.00} pitch={(bodies[1].Soaring ? pose.Pitch : 0f):0.0} roll={(bodies[1].Soaring ? pose.Roll : 0f):0.0} arms_ahead={(bodies[1].Soaring ? pose.ArmsAhead : 0f):0.00} landing={views[1].Landing} clip={bodies[1].ClipName} first_frame={frame - Mathf.RoundToInt(wing.Seconds * Rate)}"));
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
