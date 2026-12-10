using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>The angles of one instant of the body (degrees): how far each limb swings, the arms out to the side, how the body leans and how far it sinks (sitting).</summary>
    public struct PoseValues { public float LegL, LegR, ArmL, ArmR, ArmSideL, ArmSideR, Pitch, Drop, Yaw; }

    /// <summary>
    /// A person in the world. By default a simple procedural body (torso, head, arms and legs hinged at the shoulders and hips) dressed from the appearance the server sends
    /// (skin, hair, beard, eyes, shirt, trousers and shoes tints, hat, glasses and backpack, and the height and shoulder sliders); with a custom GLB body the person's own
    /// skeleton is drawn instead (<see cref="SkeletalBody"/>) and the game's clips move it. The origin is at the feet, as in the game. Positions go through
    /// <see cref="GameSpace"/>; the body faces the way the server says (yaw = atan2(vx, -vz), the same angle as a Unity heading). A remote body follows the snapshots smoothly;
    /// the local player's is placed by <see cref="LocalPlayer"/>. The limbs swing by motion state and gesture; the head leans as far as the person looks (<see cref="HeadLook"/>);
    /// <see cref="Detail"/> says how much is drawn (hidden when far, the simple body when a little far).
    /// </summary>
    public sealed class AvatarView : MonoBehaviour
    {
        public int PeerId; public string DisplayName = "";
        /// <summary>When true something else (the local player's prediction) places the body.</summary>
        public bool External;
        public NetworkMotionState Motion { get; private set; }
        public Vector3 GamePosition { get; private set; }
        public float Speed { get; private set; }
        public float Heading { get; private set; }   // degrees about the vertical, the Unity heading of the body
        public AvatarAppearance Appearance { get; private set; } = new AvatarAppearance();
        public SkeletalBody Skeleton { get; private set; }
        private System.Func<Vector3, float?> _ground;
        /// <summary>The height of the ground under a point of the world, for the feet of a custom body (terrain and solid things). Null: flat, at the feet of the body.</summary>
        public System.Func<Vector3, float?> Ground { get => _ground; set { _ground = value; if (Skeleton != null) Skeleton.Ground = value; } }
        public AvatarDetail Detail { get; private set; } = AvatarDetail.Full;
        /// <summary>A reduced avatar is posed once every this many frames (1 high, 2 normal, 3 low), as in the Godot client.</summary>
        public static int AnimationDivisor = 2; private float _poseDelta;
        /// <summary>The head leans up (positive) or down (negative) this far, radians, as the person looks (already within what a head can do).</summary>
        public float HeadPitch { get; private set; }

        /// <summary>The short gestures the network carries besides wave and dance (the numbers are those of <c>ExtraGestures.States</c>).</summary>
        public enum Gesture { None, Applaud, Point, Greet, Laugh, SitFloor }
        /// <summary>How far the simple body comes down to sit: its legs reach straight ahead on the surface it sits on (its hips are .94 above its feet).</summary>
        public const float SeatedDrop = .83f;
        public Gesture ActiveGesture { get; private set; }
        private float _gestureLeft;
        private TextMesh _tag;
        public bool Visible { get; private set; } = true;
        public Transform NameTag => _tag != null ? _tag.transform : null;
        /// <summary>The names over the other avatars and over one's own (Configurações › Avatar).</summary>
        public static bool ShowNames = true, ShowOwnName = true;
        /// <summary>The interface draws the name plates (UI.NamePlates), so the plain 3D name stays hidden; it still says where and whether a name shows.</summary>
        public static bool PlatesDrawn;
        public bool NameShown => _tag != null && _tag.gameObject.activeSelf;
        public bool Speaking { get; private set; }
        /// <summary>Somebody is talking: their name is lit green while their voice is heard (or sent, for oneself).</summary>
        public void SetSpeaking(bool speaking) { if (Speaking == speaking) return; Speaking = speaking; if (_tag != null) _tag.color = speaking ? new Color(.2f, 1f, .6f) : Color.white; }

        /// <summary>Plays one of the extra gestures for a few seconds (the island told everybody who can see this person).</summary>
        public void PlayGesture(int id, float seconds = 2.5f)
        {
            if (id < 0 || id >= System.Enum.GetValues(typeof(Gesture)).Length - 1) return;
            ActiveGesture = (Gesture)(id + 1); _gestureLeft = seconds;
        }

        public void StopGesture() { ActiveGesture = Gesture.None; _gestureLeft = 0f; }

        /// <summary>The animation of the inventory this avatar plays in the world (kept here so a body made again keeps playing it), and what is told when it ends by itself (true if it was over and over).</summary>
        public LifeVerse.Shared.Avatar.SkeletonClip Played { get; private set; } public bool PlayedLoops { get; private set; }
        public System.Action<bool> PlayedEnded;
        public void PlayAnimation(LifeVerse.Shared.Avatar.SkeletonClip clip, bool loop) { StopGesture(); Played = clip; PlayedLoops = loop; Skeleton?.Play(clip, loop); }
        public void StopPlayed() { Played = null; Skeleton?.StopPlayed(); }

        /// <summary>Shows or hides the body and the name.</summary>
        public void SetVisible(bool visible)
        {
            Visible = visible; foreach (var renderer in GetComponentsInChildren<Renderer>(true)) renderer.enabled = visible;
            if (visible) ApplyDetail();
        }

        /// <summary>The camera of the person who owns this body is inside its head: the whole body is still drawn (looking down shows chest, arms, hands, legs and what is worn),
        /// except the head and what it carries, as the Godot client does. Only this computer's drawing changes.</summary>
        public bool FirstPersonView { get; private set; }

        public void SetFirstPersonView(bool on)
        {
            if (FirstPersonView == on) return; FirstPersonView = on; if (Skeleton != null) Skeleton.HideHead(on);
            if (Visible) SetVisible(true); else ApplyDetail();
        }

        /// <summary>How far above the head bone of a skeleton, and above the middle of the simple head, the eyes are (metres).</summary>
        public const float EyesAboveHeadBone = .08f, EyesAboveHead = .03f;
        /// <summary>How much a swimming body is drawn higher, so the head stays out of the water: the stroke of a custom body, and the simple body lying flat.</summary>
        public const float SkeletonSwimLift = .45f, SimpleSwimLift = .85f;

        /// <summary>Where the eyes of this body are now, from its feet (world directions), as the animation has the head: what the first person camera follows. Null without a body.</summary>
        public Vector3? EyeOffset()
        {
            var custom = Skeleton != null && Detail >= AvatarDetail.Reduced;
            var head = custom ? Skeleton.BoneOf("head") : _head;
            return head == null ? (Vector3?)null : head.position - transform.position + Vector3.up * (custom ? EyesAboveHeadBone : EyesAboveHead);
        }

        /// <summary>Whether the head of the body is drawn (it is not, from inside it).</summary>
        public bool HeadShown => _head != null && (Skeleton != null && Detail >= AvatarDetail.Reduced ? !Skeleton.HeadHidden : _head.GetComponent<Renderer>().enabled);

        private Transform _body, _head, _leftArm, _rightArm, _leftLeg, _rightLeg, _hairRoot, _extras;
        private Material _skin, _shirt, _trousers, _shoes, _hairMaterial;
        private Vector3 _targetGame, _velocityGame; private float _targetYaw, _sinceSnapshot; private bool _placed;
        private float _phase, _swing, _bodyPitch, _sitDrop, _lift;
        private readonly System.Collections.Generic.List<GameObject> _dressing = new System.Collections.Generic.List<GameObject>();

        public Transform LeftLeg => _leftLeg;
        public Transform LeftLegPart => _leftLeg;
        public Transform RightLegPart => _rightLeg;
        public Transform LeftArmPart => _leftArm;
        public Transform RightArm => _rightArm;
        public Transform Torso => _body;
        public Transform Head => _head;
        public Vector3 TargetGame => _targetGame;
        public int Dressing => _dressing.Count;

        public static AvatarView Create(int peerId, string name, Color color)
        {
            var root = new GameObject("Avatar " + name); var view = root.AddComponent<AvatarView>(); view.PeerId = peerId; view.DisplayName = name; view.Build(color); root.AddComponent<AvatarSounds>(); root.AddComponent<AvatarAttachments>(); return view;
        }

        private static Material Surface(Color color, float smoothness = .3f)
        {
            var prototype = Resources.Load<Material>("LifeVerse/ObjectMaterial"); var material = new Material(prototype != null ? prototype : new Material(Shader.Find("HDRP/Lit")));
            material.SetColor("_BaseColor", color); material.SetFloat("_SmoothnessRemapMin", smoothness); material.SetFloat("_SmoothnessRemapMax", smoothness); material.SetFloat("_MetallicRemapMax", 0f); return material;
        }

        private static Transform Part(Transform parent, PrimitiveType shape, string name, Vector3 centre, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(shape); part.name = name; var collider = part.GetComponent<Collider>(); if (collider != null) { if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider); }
            part.transform.SetParent(parent, false); part.transform.localPosition = centre; part.transform.localScale = scale; part.GetComponent<MeshRenderer>().sharedMaterial = material; return part.transform;
        }

        private Transform Limb(Transform parent, string name, Vector3 joint, float length, float thickness, Material material, Material tip = null)
        {
            var pivot = new GameObject(name).transform; pivot.SetParent(parent, false); pivot.localPosition = joint;
            Part(pivot, PrimitiveType.Capsule, name + " mesh", new Vector3(0, -length / 2f, 0), new Vector3(thickness, length / 2f, thickness), material);
            if (tip != null) Part(pivot, PrimitiveType.Cube, name + " tip", new Vector3(0, -length + (name.EndsWith("Leg") ? .035f : .02f), name.EndsWith("Leg") ? .04f : 0f), name.EndsWith("Leg") ? new Vector3(thickness * 1.1f, .07f, .26f) : new Vector3(thickness * 1.1f, .08f, thickness * 1.1f), tip);
            return pivot;
        }

        private void Build(Color color)
        {
            _skin = Surface(new Color(.86f, .68f, .55f)); _shirt = Surface(color); _trousers = Surface(color * .45f + new Color(.1f, .1f, .12f) * .5f); _shoes = Surface(new Color(.9f, .9f, .92f)); _hairMaterial = Surface(new Color(.17f, .1f, .08f), .5f);
            _body = new GameObject("Body").transform; _body.SetParent(transform, false);
            Part(_body, PrimitiveType.Cube, "Torso", new Vector3(0, 1.22f, 0), new Vector3(.42f, .56f, .22f), _shirt);
            _head = Part(_body, PrimitiveType.Sphere, "Head", new Vector3(0, 1.67f, 0), new Vector3(.26f, .28f, .26f), _skin);
            Part(_head, PrimitiveType.Cube, "Nose", new Vector3(0, -.05f, .5f), new Vector3(.12f, .14f, .25f), _skin);
            _leftArm = Limb(_body, "LeftArm", new Vector3(-.29f, 1.46f, 0), .56f, .09f, _shirt, _skin); _rightArm = Limb(_body, "RightArm", new Vector3(.29f, 1.46f, 0), .56f, .09f, _shirt, _skin);
            _leftLeg = Limb(_body, "LeftLeg", new Vector3(-.11f, .94f, 0), .94f, .11f, _trousers, _shoes); _rightLeg = Limb(_body, "RightLeg", new Vector3(.11f, .94f, 0), .94f, .11f, _trousers, _shoes);
            _extras = new GameObject("Dressing").transform; _extras.SetParent(_body, false);
            var tag = new GameObject("NameTag"); tag.transform.SetParent(transform, false); tag.transform.localPosition = new Vector3(0f, 2.05f, 0f);
            _tag = tag.AddComponent<TextMesh>(); _tag.text = DisplayName; _tag.fontSize = 64; _tag.characterSize = .035f; _tag.anchor = TextAnchor.LowerCenter; _tag.alignment = TextAlignment.Center; _tag.color = Color.white;
            _tag.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); tag.GetComponent<MeshRenderer>().sharedMaterial = _tag.font.material; tag.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ---- appearance ----

        /// <summary>Dresses the body as the server describes the person (skin, hair, beard, eyes, clothes' tints, hat, glasses, backpack, sliders) and, with a custom body, remembers which one.</summary>
        public void ApplyAppearance(AvatarAppearance appearance)
        {
            Appearance = appearance ?? new AvatarAppearance(); var a = Appearance; var worn = GetComponent<AvatarAttachments>(); if (worn != null) worn.Apply(AttachmentData.ParseArray(a.AttachmentsJson));
            if (!string.IsNullOrEmpty(a.DisplayName) && a.DisplayName != "Resident") { DisplayName = a.DisplayName; if (_tag != null) _tag.text = DisplayName; }
            _skin.SetColor("_BaseColor", a.Skin); _shirt.SetColor("_BaseColor", a.Tint("top", new Color(.23f, .68f, .76f))); _trousers.SetColor("_BaseColor", a.Tint("bottom", new Color(.15f, .23f, .34f))); _shoes.SetColor("_BaseColor", a.Tint("shoes", new Color(.9f, .91f, .93f)));
            _hairMaterial.SetColor("_BaseColor", a.Hair);
            // the sliders: height scales the whole body, shoulders its width, arms and legs their length, the head its size
            var height = a.Height * (a.BaseModel == "human_b" ? 1.04f : 1f);
            _body.localScale = new Vector3(a.Shoulder * (a.BaseModel == "human_b" ? 1.06f : 1f), height, a.Shoulder * (a.BaseModel == "human_b" ? 1.06f : 1f));
            float Slider(string key) => a.Body.TryGetValue(key, out var v) ? v : 1f;
            float Feature(string key) => a.Face.TryGetValue(key, out var v) ? v : 1f;
            _leftArm.localScale = _rightArm.localScale = new Vector3(1f, Slider("arms"), 1f); _leftLeg.localScale = _rightLeg.localScale = new Vector3(1f, Slider("legs"), 1f); _head.localScale = Vector3.Scale(new Vector3(.26f * Feature("headWidth"), .28f, .26f), Vector3.one * Slider("head"));
            var nose = _head.Find("Nose"); if (nose != null) nose.localScale = new Vector3(.12f, .14f, .25f) * Feature("noseSize");
            // clothes the catalog draws differently: shorts and skirts show the legs, a dress covers them
            var bottom = a.Item("bottom", "pants_basic"); _leftLeg.GetChild(0).GetComponent<MeshRenderer>().sharedMaterial = _rightLeg.GetChild(0).GetComponent<MeshRenderer>().sharedMaterial = bottom == "pants_basic" ? _trousers : _skin;
            foreach (var piece in _dressing) if (piece != null) { if (Application.isPlaying) Destroy(piece); else DestroyImmediate(piece); }
            _dressing.Clear();
            AddHair(a); AddFace(a); AddWorn(a, bottom); if (FirstPersonView) ApplyDetail();
            if (Skeleton != null) Skeleton.Tint(a);
            ApplyDetail();
        }

        private GameObject Dress(Transform parent, PrimitiveType shape, string name, Vector3 centre, Vector3 scale, Material material)
        {
            var part = Part(parent, shape, name, centre, scale, material).gameObject; _dressing.Add(part); return part;
        }

        private void AddHair(AvatarAppearance a)
        {
            var hides = a.Item("hat", "none") == "beanie_basic"; if (a.HairStyle == "bald" || hides) return;
            switch (a.HairStyle)
            {
                case "short": Dress(_head, PrimitiveType.Sphere, "Hair", new Vector3(0, .12f, -.06f), new Vector3(1.08f, .8f, 1.06f), _hairMaterial); break;
                case "bob": Dress(_head, PrimitiveType.Sphere, "Hair", new Vector3(0, .0f, -.1f), new Vector3(1.2f, 1.15f, 1.2f), _hairMaterial); break;
                case "long": Dress(_head, PrimitiveType.Sphere, "Hair", new Vector3(0, .0f, -.1f), new Vector3(1.15f, 1.1f, 1.12f), _hairMaterial); Dress(_head, PrimitiveType.Cube, "Hair back", new Vector3(0, -.9f, -.55f), new Vector3(1.0f, 2.2f, .35f), _hairMaterial); break;
                case "ponytail": Dress(_head, PrimitiveType.Sphere, "Hair", new Vector3(0, .12f, -.06f), new Vector3(1.08f, .8f, 1.06f), _hairMaterial); Dress(_head, PrimitiveType.Capsule, "Ponytail", new Vector3(0, -.25f, -.7f), new Vector3(.3f, .9f, .3f), _hairMaterial); break;
                case "mohawk": Dress(_head, PrimitiveType.Cube, "Mohawk", new Vector3(0, .6f, -.05f), new Vector3(.18f, .5f, 1.1f), _hairMaterial); break;
            }
        }

        private void AddFace(AvatarAppearance a)
        {
            var eyes = Surface(a.Eyes, .8f); var spacing = a.Face.TryGetValue("eyeSpacing", out var sp) ? sp : 1f; var size = a.Face.TryGetValue("eyeScale", out var sc) ? sc : 1f;
            foreach (var side in new[] { -1f, 1f }) Dress(_head, PrimitiveType.Sphere, "Eye", new Vector3(side * .22f * spacing, .12f, .43f), Vector3.one * .16f * size, eyes);
            // mouth, jaw and brows follow their sliders
            float Feature(string key) => a.Face.TryGetValue(key, out var v) ? v : 1f;
            Dress(_head, PrimitiveType.Cube, "Mouth", new Vector3(0, -.22f, .455f), new Vector3(.3f * Feature("mouthWidth"), .045f, .06f), Surface(new Color(.48f, .23f, .23f)));
            Dress(_head, PrimitiveType.Sphere, "Jaw", new Vector3(0, -.27f, .1f), new Vector3(.74f * Feature("jawWidth"), .38f, .72f), _skin);
            var brow = Surface(new Color(.23f, .16f, .12f));
            foreach (var side in new[] { -1f, 1f }) Dress(_head, PrimitiveType.Cube, "Brow", new Vector3(side * .22f * spacing, .27f * Feature("browHeight"), .43f), new Vector3(.2f, .035f, .06f), brow);
            if (a.BeardStyle != "none")
            {
                var length = a.BeardStyle == "full" ? .5f : a.BeardStyle == "short" ? .3f : .12f; Dress(_head, PrimitiveType.Sphere, "Beard", new Vector3(0, -.3f - length * .2f, .18f), new Vector3(.8f, .35f + length, .7f), _hairMaterial);
            }
        }

        private void AddWorn(AvatarAppearance a, string bottom)
        {
            switch (a.Item("hat", "none"))
            {
                case "cap_basic": Dress(_head, PrimitiveType.Sphere, "Cap", new Vector3(0, .35f, 0), new Vector3(1.1f, .55f, 1.1f), Surface(a.Tint("hat", Color.gray))); Dress(_head, PrimitiveType.Cube, "Cap brim", new Vector3(0, .22f, .62f), new Vector3(.9f, .08f, .5f), Surface(a.Tint("hat", Color.gray))); break;
                case "hat_basic": Dress(_head, PrimitiveType.Cylinder, "Hat brim", new Vector3(0, .42f, 0), new Vector3(1.7f, .03f, 1.7f), Surface(a.Tint("hat", Color.gray))); Dress(_head, PrimitiveType.Cylinder, "Hat top", new Vector3(0, .62f, 0), new Vector3(.95f, .22f, .95f), Surface(a.Tint("hat", Color.gray))); break;
                case "beanie_basic": Dress(_head, PrimitiveType.Sphere, "Beanie", new Vector3(0, .25f, 0), new Vector3(1.12f, .85f, 1.12f), Surface(a.Tint("hat", Color.gray))); break;
            }
            if (a.Item("glasses", "none") != "none" || a.Item("accessory", "none").StartsWith("glasses"))
            {
                var frame = Surface(a.Tint("glasses", Color.black), .8f); foreach (var side in new[] { -1f, 1f }) Dress(_head, PrimitiveType.Cylinder, "Lens", new Vector3(side * .22f, .12f, .5f), new Vector3(.3f, .02f, .3f), frame).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            if (a.Item("back", "none") == "backpack_basic") Dress(_body, PrimitiveType.Cube, "Backpack", new Vector3(0, 1.22f, -.2f), new Vector3(.32f, .42f, .18f), Surface(a.Tint("back", new Color(.5f, .25f, .15f))));
            if (a.Item("neck", "none") == "scarf_basic") Dress(_body, PrimitiveType.Cylinder, "Scarf", new Vector3(0, 1.5f, 0), new Vector3(.24f, .05f, .24f), Surface(a.Tint("neck", Color.red)));
            if (a.Item("top", "tee_basic") == "dress_basic" || bottom == "skirt_basic") Dress(_body, PrimitiveType.Cylinder, "Skirt", new Vector3(0, .78f, 0), new Vector3(.45f, .16f, .3f), bottom == "skirt_basic" ? _trousers : _shirt);
            if (a.Item("jacket", "none") == "coat_long") Dress(_body, PrimitiveType.Cube, "Coat", new Vector3(0, .98f, 0), new Vector3(.46f, .95f, .26f), Surface(a.Tint("jacket", Color.gray)));
        }

        // ---- the custom body ----

        /// <summary>Takes the person's own skeleton in place of the procedural body (null goes back to the procedural one).</summary>
        public void UseSkeleton(SkeletalBody skeleton)
        {
            Skeleton = skeleton; if (skeleton != null && Played != null) skeleton.Play(Played, PlayedLoops); if (skeleton != null) { skeleton.Ground = _ground; skeleton.HoldsHand = side => { var worn = GetComponent<AvatarAttachments>(); return worn != null && worn.HoldsHand(side); }; skeleton.HideHead(FirstPersonView); } ApplyDetail();
        }

        /// <summary>How much is drawn and moved: hidden, the simple body, or the custom body (Reduced and Full draw it; Full adds the custom clips and items).</summary>
        public void SetDetail(AvatarDetail detail) { Detail = detail; ApplyDetail(); }

        private void ApplyDetail()
        {
            if (_body == null) return;
            var shown = Visible && Detail != AvatarDetail.Hidden; var custom = Skeleton != null && Detail >= AvatarDetail.Reduced;
            foreach (var renderer in _body.GetComponentsInChildren<Renderer>(true)) renderer.enabled = shown && !custom;
            if (FirstPersonView && _head != null) foreach (var renderer in _head.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            if (Skeleton != null) Skeleton.SetShown(shown && custom);
            if (_tag != null) _tag.GetComponent<MeshRenderer>().enabled = shown && !FirstPersonView;
        }

        // ---- snapshots ----

        /// <summary>A snapshot of the server: where this person is (game space), how fast, which way and what they are doing.</summary>
        public void ApplySnapshot(PlayerSnapshot snapshot)
        {
            _targetGame = new Vector3(snapshot.X, snapshot.Y, snapshot.Z); _velocityGame = new Vector3(snapshot.VelocityX, snapshot.VelocityY, snapshot.VelocityZ);
            _targetYaw = snapshot.Yaw * Mathf.Rad2Deg; _sinceSnapshot = 0f; Motion = snapshot.Motion; Posture = snapshot.Posture;
            if (!_placed) { _placed = true; GamePosition = _targetGame; Heading = _targetYaw; ApplyTransform(); }
        }

        /// <summary>Where this person starts (the spawn message), before the first snapshot.</summary>
        public void PlaceAt(Vector3 game) { _targetGame = game; GamePosition = game; _placed = true; _airborne = false; _wasFlying = false; EndLanding(); ApplyTransform(); }

        /// <summary>The local player places the body: position, heading (degrees), velocity and motion, all from the prediction.</summary>
        public void SetPose(Vector3 game, float headingDegrees, Vector3 velocityGame, NetworkMotionState motion, NetworkPosture posture = NetworkPosture.Standing)
        {
            GamePosition = game; _targetGame = game; Heading = _targetYaw = headingDegrees; _velocityGame = velocityGame; Motion = motion; Posture = posture; ApplyTransform();
        }

        /// <summary>How the body is held (standing, crouched, seated, at the wheel), as the island says.</summary>
        public NetworkPosture Posture { get; private set; }
        /// <summary>How far the simple body comes down at the wheel (the car is built around this).</summary>
        public const float DrivingDrop = .5f;
        private float TagHeight => Posture == NetworkPosture.Crouching ? 1.55f : Posture == NetworkPosture.SeatedGround ? 1.35f : 2.05f;

        /// <summary>The head leans as far as the person looks (radians, up positive); a head never bends farther than <see cref="HeadLook.MaxPitch"/>.</summary>
        public void ApplyHeadLook(float pitch) { HeadPitch = HeadLook.Drawn(pitch); }

        private void ApplyTransform()
        {
            transform.position = GameSpace.ToUnity(GamePosition); transform.rotation = Quaternion.Euler(0f, Heading, 0f);
        }

        /// <summary>How near (metres) the camera may come to the name before it hides: one's own only from inside it (first person hides it by itself), the others' sooner.</summary>
        public const float OwnNameNear = .25f, NameNear = .9f;
        /// <summary>The camera the player looks through (set by the game when the world opens); the names measure from it. Without it, Camera.main.</summary>
        public static Camera Viewer;

        /// <summary>The name turns to face the camera and hides far away. One's own hides in first person; in third person it stays even when the camera is pulled in close
        /// (the ground behind, looking up from below), where the distance alone used to take it away.</summary>
        private void LateUpdate()
        {
            if (_tag == null) return;
            var camera = Viewer != null && Viewer.isActiveAndEnabled ? Viewer : Camera.main; var near = External ? OwnNameNear : NameNear;
            var show = Visible && (External ? ShowOwnName && !FirstPersonView : ShowNames) && camera != null && Detail != AvatarDetail.Hidden && (camera.transform.position - _tag.transform.position).sqrMagnitude > near * near;
            if (show) { var away = camera.transform.position - _tag.transform.position; show = away.sqrMagnitude < 45f * 45f; if (show) _tag.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up); } // TextMesh is read from its back, so it looks at the camera, not away from it
            _tag.gameObject.SetActive(show); if (show) _tag.GetComponent<MeshRenderer>().enabled = !PlatesDrawn;   // the interface draws the plate over it
        }

        private void Update() => Tick(Time.deltaTime);

        /// <summary>How often the skeleton of another person with reduced detail is posed: every n frames on screen, and off screen.</summary>
        public static int ReducedEvery = 2, OffScreenEvery = 8;
        /// <summary>Skeleton poses done and skipped by all bodies since the game started (for the panel).</summary>
        public static long SkeletonTicks, SkeletonSkips;
        private float _skeletonOwed; private int _skeletonFrame; private Renderer _seenBy;
        private bool OnScreen()
        {
            if (_seenBy == null) _seenBy = GetComponentInChildren<SkinnedMeshRenderer>();
            return _seenBy == null || _seenBy.isVisible;
        }

        // ---- jumping, falling and landing ----

        /// <summary>The landing under way (None when it is over), how much of its crouch is on now and how fast the last fall was; <see cref="Landings"/> counts them.</summary>
        public Airtime.Landing Landing { get; private set; }
        public float LandingWeight { get; private set; }
        public float LandingSpeed { get; private set; }
        public int Landings { get; private set; }
        /// <summary>How many jumps (leaving the ground going up) were seen; the sounds count them.</summary>
        public int Jumps { get; private set; }
        /// <summary>The speed of the body in the game's axes (m/s), as the island last told it.</summary>
        public Vector3 GameVelocity => _velocityGame;
        /// <summary>Whether landings raise dust (off for a body drawn only to compare).</summary>
        public bool Dust = true;
        /// <summary>How far the head is down for the landing now (metres), for a view that should not dip.</summary>
        public float LandingDrop => Skeleton != null && Skeleton.Locomotion ? Skeleton.LandingDrop : Airtime.Depth(Landing) * LandingWeight;
        private bool _airborne, _jumped; private float _fallSpeed, _highest, _landingTime; private Vector3 _lastAt;

        private bool Airborne => Motion == NetworkMotionState.Jump || Motion == NetworkMotionState.Fall;

        private bool _wasFlying;
        private void TrackAir(float delta)
        {
            // coming down to the ground at the end of a flight: the island lands the person, the knees give a little however fast the descent was
            if (Motion == NetworkMotionState.Fly) _wasFlying = true;
            else if (_wasFlying)
            {
                _wasFlying = false;
                if (Motion == NetworkMotionState.Idle || Motion == NetworkMotionState.Walk || Motion == NetworkMotionState.Run) { Landing = Airtime.Landing.Soft; LandingSpeed = 0f; _landingTime = 0f; Landings++; }
            }
            if ((GamePosition - _lastAt).sqrMagnitude > 25f) { _highest = GamePosition.y; _fallSpeed = 0f; }   // put somewhere else: that was no fall
            _lastAt = GamePosition;
            if (Airborne)
            {
                if (!_airborne) { _airborne = true; _jumped = _velocityGame.y > 1f; if (_jumped) Jumps++; _fallSpeed = 0f; _highest = GamePosition.y; EndLanding(); }
                _fallSpeed = Mathf.Max(_fallSpeed, -_velocityGame.y); _highest = Mathf.Max(_highest, GamePosition.y);
            }
            else if (_airborne)
            {
                _airborne = false;
                if (Motion == NetworkMotionState.Idle || Motion == NetworkMotionState.Walk || Motion == NetworkMotionState.Run || Motion == NetworkMotionState.Typing)
                {
                    // the speed seen in the air, or what the height lost gives: the snapshots may miss the fastest moment
                    var speed = Mathf.Max(_fallSpeed, Mathf.Sqrt(2f * Airtime.Gravity * Mathf.Max(0f, _highest - GamePosition.y))); var kind = Airtime.Classify(speed);
                    if (kind != Airtime.Landing.None)
                    {
                        Landing = kind; LandingSpeed = speed; _landingTime = 0f; Landings++;
                        if (Dust && Visible && Detail != AvatarDetail.Hidden) { var dust = GetComponent<LandingDust>(); if (dust == null) dust = gameObject.AddComponent<LandingDust>(); dust.Raise(kind); }
                    }
                }
            }
            if (Landing == Airtime.Landing.None) return;
            var moving = Speed > 1f; _landingTime += delta / Airtime.Seconds(Landing, moving);   // the part of the landing gone by
            if (_landingTime >= 1f) EndLanding();
            else LandingWeight = Airtime.Envelope(_landingTime) * (moving ? Airtime.MovingShare : 1f);
        }

        private void EndLanding() { Landing = Airtime.Landing.None; LandingWeight = 0f; }

        private float HeightOverGround()
        {
            var ground = _ground?.Invoke(transform.position); return ground.HasValue ? Mathf.Max(0f, transform.position.y - ground.Value) : 100f;
        }

        /// <summary>One frame of smoothing and posing (also called by tests with a chosen step).</summary>
        public void Tick(float delta)
        {
            if (!External && _placed)
            {
                _sinceSnapshot += delta;
                var goal = _targetGame + _velocityGame * Mathf.Min(_sinceSnapshot, .2f);
                if ((goal - GamePosition).sqrMagnitude > 25f) { GamePosition = goal; _airborne = false; EndLanding(); } else GamePosition = Vector3.Lerp(GamePosition, goal, 1f - Mathf.Exp(-14f * delta));
                Heading = Mathf.LerpAngle(Heading, _targetYaw, 1f - Mathf.Exp(-12f * delta));   // the island says where the body faces, moving or not
                ApplyTransform();
            }
            Speed = new Vector2(_velocityGame.x, _velocityGame.z).magnitude;
            TrackAir(delta);
            if (Detail == AvatarDetail.Hidden) { if (_beam != null) _beam.Show(default, default, false); return; }   // nobody sees it: not even posed
            _poseDelta += delta;
            if (Detail == AvatarDetail.Reduced && AnimationDivisor > 1 && Time.frameCount % AnimationDivisor != 0) return;   // "Qualidade das animações": a reduced avatar is posed every few frames
            Pose(_poseDelta); _poseDelta = 0f;
        }

        private static float Ease(float current, float target, float delta, float rate = 12f) => Mathf.Lerp(current, target, 1f - Mathf.Exp(-rate * delta));

        /// <summary>The pose of a motion state (and of a gesture) at a point of the walk cycle. A positive turn about x swings a hanging limb backward and leans the body forward;
        /// negative swings it forward and up; about z a positive turn lifts the right arm out sideways.</summary>
        public static PoseValues Evaluate(NetworkMotionState motion, Gesture gesture, float phase, float swing, float speed)
        {
            var running = motion == NetworkMotionState.Run; var p = new PoseValues();
            p.LegL = Mathf.Sin(phase) * swing; p.LegR = -p.LegL; p.ArmL = -p.LegL * .9f; p.ArmR = p.LegL * .9f;
            switch (motion)
            {
                case NetworkMotionState.Idle: p.ArmL = p.ArmR = Mathf.Sin(phase * .6f) * 3f; p.LegL = p.LegR = 0f; p.ArmSideL = -4f; p.ArmSideR = 4f; break;
                case NetworkMotionState.Jump: p.LegL = -25f; p.LegR = 15f; p.ArmL = p.ArmR = -150f; p.ArmSideL = -10f; p.ArmSideR = 10f; break;
                case NetworkMotionState.Fall: p.LegL = -10f; p.LegR = 10f; p.ArmL = p.ArmR = -120f; p.ArmSideL = -35f; p.ArmSideR = 35f; break;
                case NetworkMotionState.Fly: p.Pitch = Mathf.Clamp01(speed / 3f) * 70f; p.LegL = 8f; p.LegR = -8f; p.ArmL = p.ArmR = 20f; break;
                case NetworkMotionState.Swim: p.Pitch = 75f; p.LegL = Mathf.Sin(phase * 2f) * 25f; p.LegR = -p.LegL; p.ArmL = -(Mathf.Sin(phase) * 70f + 120f); p.ArmR = -(-Mathf.Sin(phase) * 70f + 120f); break;
                case NetworkMotionState.Sit: p.LegL = p.LegR = -85f; p.ArmL = p.ArmR = -35f; p.Drop = SeatedDrop; break;
                case NetworkMotionState.Wave: p.LegL = p.LegR = 0f; p.ArmL = 0f; p.ArmR = 0f; p.ArmSideL = -4f; p.ArmSideR = 140f + Mathf.Sin(phase * 3f) * 22f; break;
                case NetworkMotionState.Dance: p.LegL = Mathf.Sin(phase) * 30f; p.LegR = -p.LegL; p.ArmL = -(120f + Mathf.Sin(phase) * 40f); p.ArmR = -(120f - Mathf.Sin(phase) * 40f); p.Drop = Mathf.Abs(Mathf.Sin(phase)) * .08f; break;
                case NetworkMotionState.Typing: p.LegL = p.LegR = 0f; p.ArmL = p.ArmR = -70f; p.ArmSideL = -6f; p.ArmSideR = 6f; break;
            }
            if (gesture != Gesture.None && motion != NetworkMotionState.Fly && motion != NetworkMotionState.Swim && motion != NetworkMotionState.Sit)
            {
                p = new PoseValues { ArmSideL = -4f, ArmSideR = 4f };
                switch (gesture)
                {
                    case Gesture.Applaud: p.ArmL = p.ArmR = -75f; p.ArmSideL = 12f + Mathf.Sin(phase * 6f) * 14f; p.ArmSideR = -p.ArmSideL; break;
                    case Gesture.Point: p.ArmR = -95f; break;
                    case Gesture.Greet: p.Pitch = 38f; p.ArmL = p.ArmR = 8f; break;
                    case Gesture.Laugh: p.Pitch = -12f; p.ArmL = p.ArmR = -50f; p.Drop = Mathf.Abs(Mathf.Sin(phase * 8f)) * .04f; break;
                    case Gesture.SitFloor: p.LegL = p.LegR = -85f; p.ArmL = p.ArmR = -35f; p.Drop = SeatedDrop; break;
                }
            }
            return p;
        }

        /// <summary>The state whose animation the person may have swapped ("Idle", "Walk", "Run", "Sit", "Dance", "Wave", "Greet", "Laugh"), or null.</summary>
        public static string StateOf(NetworkMotionState motion, Gesture gesture) => gesture switch
        {
            Gesture.Greet => "Greet", Gesture.Laugh => "Laugh",
            _ => motion switch { NetworkMotionState.Idle => "Idle", NetworkMotionState.Walk => "Walk", NetworkMotionState.Run => "Run", NetworkMotionState.Sit => "Sit", NetworkMotionState.Dance => "Dance", NetworkMotionState.Wave => "Wave", _ => null },
        };

        /// <summary>
        /// The alternatives of the game's own library ("builtin:…" in the appearance), as the Godot client draws them on the simple body: a relaxed or alert stand, a happy or tired walk, a sprint, a relaxed seat,
        /// a groove or a spin, a big wave, a bow and a doubled-up laugh. Unknown names keep the pose as it is.
        /// </summary>
        public static PoseValues Vary(PoseValues p, string variant, float phase)
        {
            var s = Mathf.Sin(phase);
            switch (variant)
            {
                case "Idle@relaxed": p.ArmSideL = -9f + s * 2f; p.ArmSideR = 9f - s * 2f; p.Pitch = s * 2f; break;
                case "Idle@alert": p.Pitch = 5f; p.ArmL = p.ArmR = -28f; p.ArmSideL = -6f; p.ArmSideR = 6f; break;
                case "Walk@happy": p.LegL *= 1.3f; p.LegR *= 1.3f; p.ArmL *= 1.5f; p.ArmR *= 1.5f; p.Pitch = -3f; p.Drop = -Mathf.Abs(s) * .04f; break;
                case "Walk@tired": p.LegL *= .6f; p.LegR *= .6f; p.ArmL *= .3f; p.ArmR *= .3f; p.Pitch = 14f; break;
                case "Run@sprint": p.LegL *= 1.35f; p.LegR *= 1.35f; p.ArmL *= 1.4f; p.ArmR *= 1.4f; p.Pitch = 17f; break;
                case "Sit@relaxed": p.Pitch = 11f; p.ArmL = p.ArmR = -28f; break;
                case "Dance@groove": p.Yaw = s * 14f; p.ArmL = -(100f + s * 50f); p.ArmR = -(100f - s * 50f); p.LegL = s * 17f; p.LegR = -p.LegL; break;
                case "Dance@spin": p.Yaw = Mathf.Repeat(phase * 57.3f * .65f, 360f); p.ArmSideL = -138f; p.ArmSideR = 138f; p.ArmL = p.ArmR = 0f; break;
                case "Wave@big": p.ArmSideR = 150f + s * 15f; p.ArmR = 0f; p.Pitch = s * 3f; break;
                case "Greet@bow": p.Pitch = 54f * Mathf.Abs(Mathf.Sin(phase * .5f)); p.ArmL = p.ArmR = 17f; break;
                case "Laugh@doubled": p.Pitch = 20f + Mathf.Abs(Mathf.Sin(phase * 8f)) * 5f; p.ArmL = p.ArmR = -20f; break;
            }
            return p;
        }

        private void Pose(float delta)
        {
            var motion = Motion; var running = motion == NetworkMotionState.Run; var walking = motion == NetworkMotionState.Walk || running;
            if (Speed > .8f && ActiveGesture != Gesture.None) StopGesture();
            if (ActiveGesture != Gesture.None) { _gestureLeft -= delta; if (_gestureLeft <= 0f) ActiveGesture = Gesture.None; }
            _phase += delta * (walking ? Mathf.Clamp(Speed, 1f, 7f) * 1.9f : motion == NetworkMotionState.Swim ? 4f : motion == NetworkMotionState.Dance ? 6f : 1.6f);
            var amplitude = walking ? Mathf.Clamp01(Speed / 6.4f) * (running ? 62f : 42f) : 0f; _swing = Ease(_swing, amplitude, delta);
            var pose = Evaluate(motion, ActiveGesture, _phase, _swing, Speed);
            var state = StateOf(motion, ActiveGesture); if (state != null && Appearance.AnimationOverrides.TryGetValue(state, out var source) && source.StartsWith(AnimationStates.BuiltinPrefix, System.StringComparison.Ordinal)) pose = Vary(pose, state + "@" + source.Substring(AnimationStates.BuiltinPrefix.Length), _phase);
            var swimming = motion == NetworkMotionState.Swim;
            if (Skeleton != null) Skeleton.Lift = swimming && Speed > .3f ? SkeletonSwimLift : 0f;   // treading water already holds the head up
            if (Posture == NetworkPosture.Crouching) { pose.Drop = .32f; pose.Pitch = 22f; if (walking) { pose.LegL = pose.LegL * .6f - 35f; pose.LegR = pose.LegR * .6f - 35f; } else pose.LegL = pose.LegR = -40f; }
            else if (Posture == NetworkPosture.Driving) pose.Drop = DrivingDrop;
            if (_tag != null) _tag.transform.localPosition = new Vector3(0f, Mathf.MoveTowards(_tag.transform.localPosition.y, TagHeight, delta * 3f), 0f);
            if (Skeleton != null) { Skeleton.Posture = Posture; Skeleton.VerticalSpeed = _velocityGame.y; Skeleton.Jumped = _jumped; Skeleton.HeightOverGround = Airborne || motion == NetworkMotionState.Fly ? HeightOverGround() : 0f; Skeleton.Landing = Landing; Skeleton.LandingWeight = LandingWeight; }
            if (Skeleton != null && Detail >= AvatarDetail.Reduced)
            {
                // the bodies of others with less detail are posed less often (every other frame; off screen a few times a second): where they are and what they do keep coming every frame
                _skeletonOwed += delta; var every = External || Detail >= AvatarDetail.Full ? 1 : OnScreen() ? ReducedEvery : OffScreenEvery;
                if (++_skeletonFrame >= every) { _skeletonFrame = 0; Skeleton.Tick(_skeletonOwed, motion, ActiveGesture, Speed, _phase, pose, HeadPitch, Detail >= AvatarDetail.Full); _skeletonOwed = 0f; SkeletonTicks++;
                    if (Played != null && Skeleton.Played == null) { var loops = PlayedLoops; Played = null; PlayedEnded?.Invoke(loops); } } else SkeletonSkips++;
                Aim(delta); return;
            }
            pose.Drop += Airtime.Depth(Landing) * LandingWeight; pose.Pitch += Airtime.Bend(Landing) * LandingWeight * .5f;
            _bodyPitch = Ease(_bodyPitch, pose.Pitch, delta); _sitDrop = Ease(_sitDrop, pose.Drop, delta);
            _lift = Ease(_lift, swimming ? SimpleSwimLift : 0f, delta, 8f);
            _body.localRotation = Quaternion.Euler(_bodyPitch, pose.Yaw, 0f); _body.localPosition = new Vector3(0f, _lift - _sitDrop, 0f);
            _head.localRotation = Quaternion.Euler(-HeadPitch * Mathf.Rad2Deg, 0f, 0f);
            _leftLeg.localRotation = Quaternion.Euler(pose.LegL, 0f, 0f); _rightLeg.localRotation = Quaternion.Euler(pose.LegR, 0f, 0f);
            _leftArm.localRotation = Quaternion.Euler(pose.ArmL, 0f, pose.ArmSideL); _rightArm.localRotation = Quaternion.Euler(pose.ArmR, 0f, pose.ArmSideR);
            Aim(delta);
        }

        // ---- pointing at what is being edited ----

        /// <summary>How long the arm takes to come up to the object and to go back down (seconds).</summary>
        public const float AimSeconds = .3f;
        /// <summary>The object this person is editing (Unity space, its centre), or null: the right arm points at it and a stream of dots goes from the hand to it (<see cref="EditBeam"/>).</summary>
        public Vector3? EditTarget { get; set; }
        /// <summary>How far the arm is raised towards the object: 0 the animation's own pose, 1 pointing.</summary>
        public float AimWeight { get; private set; }
        public EditBeam Beam => _beam;
        private EditBeam _beam; private Vector3 _aimAt;

        /// <summary>The tip of the right hand (Unity space): the bone of a skeleton, the end of the arm of the simple body.</summary>
        public Vector3 HandTip => Skeleton != null && Detail >= AvatarDetail.Reduced && Skeleton.HandTip is { } tip ? tip : _rightArm.position + _rightArm.rotation * Vector3.down * (.56f * _rightArm.localScale.y);

        // after the body is posed: only the right arm is turned, so the legs, the walk and the rest keep their animation
        private void Aim(float delta)
        {
            var editing = EditTarget.HasValue; if (editing) _aimAt = EditTarget.Value;
            AimWeight = Mathf.MoveTowards(AimWeight, editing ? 1f : 0f, delta / AimSeconds);
            var eased = Mathf.SmoothStep(0f, 1f, AimWeight);
            if (Skeleton != null && Detail >= AvatarDetail.Reduced) Skeleton.AimRightArm(_aimAt, eased);
            else if (eased > 0f)
            {
                var toward = _aimAt - _rightArm.position;
                if (toward.sqrMagnitude > 1e-6f) { var aimed = Quaternion.FromToRotation(_rightArm.rotation * Vector3.down, toward.normalized) * _rightArm.rotation; _rightArm.rotation = Quaternion.Slerp(_rightArm.rotation, aimed, eased); }
            }
            var show = editing && AimWeight >= 1f && Visible && Detail != AvatarDetail.Hidden;
            if (show && _beam == null) { var host = new GameObject("Edit beam"); host.transform.SetParent(transform, false); _beam = host.AddComponent<EditBeam>(); }
            if (_beam != null) _beam.Show(HandTip, _aimAt, show);
        }
    }
}
