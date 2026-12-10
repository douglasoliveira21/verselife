using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// A person's own body: a GLB with the standard humanoid skeleton, loaded with glTFast under the avatar, brought to 1.8 m and set on the ground. The game's clips
    /// (<see cref="DefaultClips"/>, the shared <see cref="SkeletonClip"/>) are sampled every frame: for each standard bone a rotation "how far it has turned from rest, in the space of
    /// the model" that is put on the bone whatever the model's own proportions and bone axes are, and moved over to Unity (glTFast mirrors x; the content is turned half a turn about
    /// the vertical not being needed, as the model already looks forward) before use. States without a clip (sitting, waving, dancing, gestures) and the time before the clips are read use the procedural pose of
    /// the simple body, laid on the skeleton (arms are brought down from the T-pose). Switching clips crosses over for a fifth of a second. Not yet: custom items on the body, the
    /// animations of the person's own files, finger bones and the look of the eyes.
    /// </summary>
    public sealed partial class SkeletalBody : MonoBehaviour
    {
        private sealed class Bone { public string Name; public Transform T; public Bone Parent; public Quaternion Rest; public int Depth; public Vector3 RestLocal; public Matrix4x4 RestInContent; }

        public const float Height = 1.8f, BlendSeconds = .2f;
        private readonly List<Bone> _bones = new List<Bone>(); private readonly Dictionary<string, Bone> _byName = new Dictionary<string, Bone>();
        private Transform _content; private Renderer[] _renderers = Array.Empty<Renderer>(); private float _unit = 1f;
        private SkeletonClip _current, _previous; private float _time, _previousTime, _blend = 1f;
        private bool _loops = true, _previousLoops = true; private string _activity, _moment, _ownState; private float _momentLeft;
        /// <summary>The state whose own animation (the person's) is on the bones now, or "" when the game's plays.</summary>
        public string OwnState => _ownState ?? "";

        /// <summary>
        /// What the person is doing, in the words of the states an animation can replace (<see cref="LifeVerse.Shared.Avatar.AnimationStates"/>), or null for what none replaces (typing, floating still in the water).
        /// A gesture counts unless the person is flying, swimming or seated, as on the simple body.
        /// </summary>
        public static string ActivityOf(NetworkMotionState motion, AvatarView.Gesture gesture, float speed)
        {
            if (gesture != AvatarView.Gesture.None && motion != NetworkMotionState.Fly && motion != NetworkMotionState.Swim && motion != NetworkMotionState.Sit) return gesture.ToString();   // the gestures are named as their states
            return motion switch
            {
                NetworkMotionState.Idle => "Idle", NetworkMotionState.Walk => "Walk", NetworkMotionState.Run => "Run", NetworkMotionState.Jump => "Jump", NetworkMotionState.Fall => "Fall",
                NetworkMotionState.Fly => speed > .5f ? "FlyMove" : "FlyIdle", NetworkMotionState.Swim => speed > .3f ? "Swim" : null, NetworkMotionState.Sit => "Sit", NetworkMotionState.Wave => "Wave", NetworkMotionState.Dance => "Dance", _ => null,
            };
        }
        private readonly HandFingers _fingers = new HandFingers();
        /// <summary>The fingers of the body, when its hands have finger bones.</summary>
        public HandFingers Fingers => _fingers;
        /// <summary>Whether the hand of a side holds something (an object worn at its point), so the fingers close on it. Set by the avatar.</summary>
        public Func<char, bool> HoldsHand;
        public int BoneCount => _bones.Count;
        public bool HasBone(string standard) => _byName.ContainsKey(standard);
        public Transform BoneOf(string standard) => _byName.TryGetValue(standard, out var bone) ? bone.T : null;
        private readonly Dictionary<string, (Transform T, Matrix4x4 Pose)> _extra = new Dictionary<string, (Transform, Matrix4x4)>();
        /// <summary>A bone of the body that is not one of the standard ones (a clavicle, a finger), by its exact name in the model; null when the body has none of that name.</summary>
        public Transform ExtraBone(string name) => name != null && _extra.TryGetValue(name, out var bone) ? bone.T : null;
        public string ClipName => Soaring ? DefaultClips.For(_prone > .5f ? "FlyMove" : "FlyIdle")?.Name ?? "" : OnChair ? DefaultClips.For("SitIdle")?.Name ?? "" : GettingUp ? DefaultClips.For("SitExit")?.Name ?? "" : InAir ? AirClipName : Walking ? GaitClipName : _current?.Name ?? "";
        public bool UsingClip => Soaring || OnChair || GettingUp || InAir || Walking || _current != null;
        public float Scale => _unit;
        public Bounds RenderBounds { get; private set; }
        /// <summary>The loader's own animation clip (glTFast legacy clips), kept only so tests can compare the two ways of moving the bones.</summary>
        public AnimationClip[] LoaderClips { get; private set; }
        public Transform Content => _content;
        /// <summary>The person's own animations for some states (Idle, Walk…), in place of the game's (the platform's "animation override").</summary>
        public readonly Dictionary<string, SkeletonClip> Overrides = new Dictionary<string, SkeletonClip>();

        /// <summary>An animation of the inventory played in the world (protocol 14): it takes the place of standing still, once or over and over, and ends when the person moves, makes a gesture or sits.</summary>
        public SkeletonClip Played { get; private set; }
        public bool PlayedLoops { get; private set; }
        private float _playedLeft; private int _playedRun;

        public void Play(SkeletonClip clip, bool loop) { Played = clip; PlayedLoops = loop; _playedLeft = clip != null ? clip.Duration : 0f; _playedRun++; }
        public void StopPlayed() => Played = null;

        /// <summary>Loads a binary glTF as the body under <paramref name="parent"/>. Null when it cannot be read or has no humanoid skeleton.</summary>
        public static async Task<SkeletalBody> CreateAsync(Transform parent, byte[] glb, bool keepLoaderClips = false)
        {
            var gltf = new GLTFast.GltfImport();
            if (!await gltf.LoadGltfBinary(glb, new Uri("file:///body.glb"))) return null;
            return await CreateAsync(parent, gltf, keepLoaderClips);
        }

        /// <summary>Makes a body from a model that was already read (so many people can share one import).</summary>
        public static async Task<SkeletalBody> CreateAsync(Transform parent, GLTFast.GltfImport gltf, bool keepLoaderClips = false)
        {
            if (gltf == null) return null;
            var holder = new GameObject("Skeletal body"); holder.transform.SetParent(parent, false);
            var body = holder.AddComponent<SkeletalBody>();
            // a glTF body looks along +Z and glTFast only mirrors x, so it already looks where the avatar goes (Unity +Z): it is not turned. (An imported object keeps its place in the world with half a
            // turn; a body also has to face forward, which in the Godot client is a second half turn, and the two cancel out.)
            var content = new GameObject("Content"); content.transform.SetParent(holder.transform, false);
            if (!await gltf.InstantiateMainSceneAsync(content.transform)) { Destroy(holder); return null; }
            if (keepLoaderClips) body.LoaderClips = gltf.GetAnimationClips();
            if (!body.Setup(content.transform)) { Destroy(holder); return null; }
            return body;
        }

        private bool Setup(Transform content)
        {
            _content = content; _renderers = content.GetComponentsInChildren<Renderer>(true);
            if (_renderers.Length == 0) return false;
            // find the standard bones by name and remember how they rest
            foreach (var transform in content.GetComponentsInChildren<Transform>(true))
            {
                var standard = BoneMapper.Map(transform.name); if (standard == null || _byName.ContainsKey(standard)) continue;
                var bone = new Bone { Name = standard, T = transform, Rest = Quaternion.Inverse(content.rotation) * transform.rotation, RestLocal = transform.localPosition };
                _bones.Add(bone); _byName[standard] = bone;
            }
            foreach (var bone in _bones)
            {
                var up = bone.T.parent; while (up != null && up != content) { foreach (var other in _bones) if (other.T == up) { bone.Parent = other; break; } if (bone.Parent != null) break; up = up.parent; }
                var depth = 0; for (var p = bone.T; p != null && p != content; p = p.parent) depth++; bone.Depth = depth;
            }
            _bones.Sort((a, b) => a.Depth.CompareTo(b.Depth));
            foreach (var required in new[] { "hips", "head", "upper_arm_l", "upper_arm_r", "upper_leg_l", "upper_leg_r" }) if (!_byName.ContainsKey(required)) return false;
            // 1.8 m tall, feet on the ground, centred: measured at rest, before any pose
            var bounds = _renderers[0].bounds; foreach (var renderer in _renderers) bounds.Encapsulate(renderer.bounds);
            _unit = bounds.size.y > 1e-4f ? Height / bounds.size.y : 1f;
            transform.localScale = Vector3.one * _unit;
            bounds = _renderers[0].bounds; foreach (var renderer in _renderers) bounds.Encapsulate(renderer.bounds);
            _content.position += transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);   // feet on the origin, centred
            foreach (var bone in _bones) { bone.RestLocal = bone.T.localPosition; bone.RestInContent = _content.worldToLocalMatrix * bone.T.localToWorldMatrix; }
            // the other bones of the rig (clavicles, fingers, toes…) by their own names, so a garment made on the same rig follows them
            foreach (var t in content.GetComponentsInChildren<Transform>(true)) if (t != content && !_byName.ContainsKey(BoneMapper.Map(t.name) ?? "") && t.GetComponent<Renderer>() == null && !_extra.ContainsKey(t.name)) _extra[t.name] = (t, _content.worldToLocalMatrix * t.localToWorldMatrix);
            _fingers.Prepare(content.GetComponentsInChildren<Transform>(true), side => _byName.TryGetValue("hand_" + side, out var hand) ? hand.T : null);
            bounds = _renderers[0].bounds; foreach (var renderer in _renderers) bounds.Encapsulate(renderer.bounds); RenderBounds = bounds;
            foreach (var renderer in _renderers) { if (renderer is SkinnedMeshRenderer skinned) { skinned.updateWhenOffscreen = true; if (skinned.sharedMesh != null) for (var sub = 0; sub < skinned.sharedMesh.subMeshCount; sub++) Triangles += (int)(skinned.sharedMesh.GetIndexCount(sub) / 3); } else if (renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) for (var sub = 0; sub < filter.sharedMesh.subMeshCount; sub++) Triangles += (int)(filter.sharedMesh.GetIndexCount(sub) / 3); }
            return true;
        }

        /// <summary>Where a standard bone of this body rests, in the space of the content (as read, before any pose or slider): what a garment made elsewhere is tied to.</summary>
        public bool RestOf(Transform bone, out Matrix4x4 inContent)
        {
            foreach (var known in _bones) if (known.T == bone) { inContent = known.RestInContent; return true; }
            foreach (var extra in _extra.Values) if (extra.T == bone) { inContent = extra.Pose; return true; }
            inContent = Matrix4x4.identity; return false;
        }

        /// <summary>Where a standard bone rests, in the space of the content (the point the shape's landmarks are measured from).</summary>
        public bool RestPoint(string standard, out Vector3 at)
        {
            if (_byName.TryGetValue(standard, out var bone)) { at = bone.RestInContent.GetColumn(3); return true; }
            at = Vector3.zero; return false;
        }

        /// <summary>The eye bones of the rig at rest, in the space of the content, by side ("l" or "r"): the face's landmarks start from them when the rig has them.</summary>
        public IEnumerable<(string Side, Vector3 At)> EyePoints()
        {
            var seen = new HashSet<string>();
            foreach (var kv in _extra)
            {
                var name = kv.Key.ToLowerInvariant(); if (!name.Contains("eye") || name.Contains("lash") || name.Contains("brow") || name.Contains("lid")) continue;
                var side = name.Contains("left") || name.Contains("_l_") || name.StartsWith("l_") || name.EndsWith("_l") || name.EndsWith(".l") ? "l"
                    : name.Contains("right") || name.Contains("_r_") || name.StartsWith("r_") || name.EndsWith("_r") || name.EndsWith(".r") ? "r" : null;
                if (side == null || !seen.Add(side)) continue;
                yield return (side, kv.Value.Pose.GetColumn(3));
            }
        }

        /// <summary>The head (and what is worn on it) shrunk to a speck where it stands, so the camera in its place sees the rest of the body. The neck stays: shrinking it pulled the top of the chest into a dome right under the eyes.</summary>
        public bool HeadHidden { get; private set; }
        private Vector3 _headWas = Vector3.one;
        private Bone TopOfHead => _byName.TryGetValue("head", out var head) ? head : null;
        /// <summary>How high the body is drawn above where its animation puts it (metres), reached gently: a swimmer's stroke keeps the head out of the water.</summary>
        public float Lift; private float _lifted;

        public void HideHead(bool hidden)
        {
            if (HeadHidden == hidden) return; var bone = TopOfHead; HeadHidden = hidden; if (bone == null) return;
            if (hidden) { _headWas = bone.T.localScale; bone.T.localScale = Vector3.one * .001f; } else bone.T.localScale = _headWas;
        }

        /// <summary>The size of the head bone (for the tests).</summary>
        public float HeadSize => TopOfHead is { } bone ? bone.T.localScale.x : 1f;

        /// <summary>How much the legs grew (metres) after <see cref="ApplyShape"/>, the body lifted by the same so the feet stay on the ground.</summary>
        public float LegExtra { get; private set; }

        /// <summary>
        /// The body sliders of the editor on a body of its own, as the Godot client does: the legs and arms stretch along the limb, the torso widens, the head grows evenly, and height and shoulders scale the
        /// whole body. Slider values are factors around 1 (the shared ranges of <c>AvatarRules</c>).
        /// </summary>
        public void ApplyShape(IReadOnlyDictionary<string, float> body, IReadOnlyDictionary<string, float> face = null)
        {
            float Get(string key) => body != null && body.TryGetValue(key, out var v) && v > 0f ? v : 1f;
            float Pull(string key) => ShapeCatalog.Find(key) is { } p ? p.Strength(ShapeCatalog.ValueOf(body, face, p)) : 0f;   // −1 to 1 around the default
            float legs = Get("legs"), arms = Get("arms"), torso = Get("torso"), head = Get("head"), height = Get("height"), shoulder = Get("shoulder");
            var hidden = HeadHidden; HideHead(false);
            foreach (var bone in _bones) { bone.T.localScale = Vector3.one; if (bone.Name != "hips") bone.T.localPosition = bone.RestLocal; }
            // lengths without stretching what hangs below: the child bone moves along the rest offset, so nothing is skewed
            void Lengthen(string child, float factor) { if (_byName.TryGetValue(child, out var c)) c.T.localPosition = c.RestLocal * factor; }
            Lengthen("head", 1f + .3f * Pull("neckLength"));
            var torsoLength = 1f + .14f * Pull("torsoLength"); Lengthen("chest", torsoLength); Lengthen("neck", torsoLength);
            foreach (var side in new[] { "l", "r" })
            {
                if (_byName.TryGetValue("hand_" + side, out var hand)) hand.T.localScale = Vector3.one * (1f + .25f * Pull("handSize"));
                if (_byName.TryGetValue("foot_" + side, out var sole)) sole.T.localScale = Vector3.one * (1f + .22f * Pull("footSize"));
            }
            transform.localScale = Vector3.one * _unit; transform.localPosition = Vector3.zero;
            var legLength = _byName.TryGetValue("upper_leg_l", out var hip) && _byName.TryGetValue("foot_l", out var foot) ? Mathf.Max(0f, hip.T.position.y - foot.T.position.y) : 0f;
            void Limb(string bone, string child, float along, float across)
            {
                if (!_byName.TryGetValue(bone, out var b) || !_byName.TryGetValue(child, out var c)) return;
                var o = c.RestLocal; var a = new Vector3(Mathf.Abs(o.x), Mathf.Abs(o.y), Mathf.Abs(o.z)); var axis = a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
                b.T.localScale = new Vector3(axis == 0 ? along : across, axis == 1 ? along : across, axis == 2 ? along : across);
            }
            foreach (var side in new[] { "l", "r" }) { Limb("upper_leg_" + side, "lower_leg_" + side, legs, 1f); Limb("upper_arm_" + side, "lower_arm_" + side, arms, 1f); }
            var above = _byName.ContainsKey("chest") ? "chest" : _byName.ContainsKey("neck") ? "neck" : null; if (above != null) Limb("spine", above, 1f, torso);
            if (_byName.TryGetValue("head", out var h)) h.T.localScale = Vector3.one * head;
            transform.localScale = new Vector3(_unit * shoulder, _unit * height, _unit * shoulder);
            LegExtra = (legs - 1f) * legLength * height; Hover = .2f * Pull("hover"); transform.localPosition = new Vector3(0f, LegExtra + Hover, 0f);
            if (hidden) HideHead(true);
            // the surface (fat, belly, the face…): fields on the meshes of the body and of the clothes bound to it
            ShapeDeformer.For(this).Set(ShapeCatalog.Strengths(body, face));
        }

        /// <summary>How far above the ground the shape's "hover" draws the body (metres; the Second Life slider of the same name).</summary>
        public float Hover { get; private set; }

        /// <summary>Shows or hides every part of the body.</summary>
        public void SetShown(bool shown) { foreach (var renderer in _renderers) if (renderer != null) renderer.enabled = shown; }

        /// <summary>The custom body keeps the person's own materials; the tints of the simple body do not apply to it.</summary>
        public void Tint(AvatarAppearance appearance) { }

        /// <summary>Triangles of the body (what a scene budgets).</summary>
        public int Triangles { get; private set; }

        /// <summary>Gives this person their own copy of the materials and tints the skin ones (names with "skin", "body", "face" or "head") to a colour.</summary>
        public int TintSkin(Color skin)
        {
            var tinted = 0; var changed = _tint != skin; _tint = skin;
            foreach (var renderer in _renderers)
            {
                var materials = renderer.materials;   // copies: other people sharing the import keep their own look
                foreach (var material in materials)
                {
                    var name = material.name.ToLowerInvariant(); if (!(name.Contains("skin") || name.Contains("body") || name.Contains("face") || name.Contains("head"))) continue;
                    if (_painted.ContainsKey(material)) { tinted++; continue; }   // its colour is in the painted picture: painted again below
                    foreach (var property in new[] { "baseColorFactor", "_BaseColor", "_Color" }) if (material.HasProperty(property)) { material.SetColor(property, skin); tinted++; break; }
                }
                renderer.materials = materials;
            }
            if (changed && _painted.Count > 0) LayersReady = RepaintAsync();
            return tinted;
        }

        // ---- moving the bones ----

        private static Quaternion ToUnity(System.Numerics.Quaternion q) => new Quaternion(q.X, -q.Y, -q.Z, q.W);   // glTFast mirrors x, which keeps x and w and flips the other two

        /// <summary>One frame: choose the clip for what the person is doing, cross over when it changed, and put the rotations on the bones.</summary>
        public void Tick(float delta, NetworkMotionState motion, AvatarView.Gesture gesture, float speed, float phase, PoseValues pose, float headPitch, bool fullClips)
        {
            if (_content == null) return;
            var activity = ActivityOf(motion, gesture, speed);
            if (Played != null && (activity != "Idle" || !PlayedLoops && (_playedLeft -= delta) <= 0f)) Played = null;   // moving, a gesture or sitting ends it; once ends at its end
            // landing and getting up are moments between two states: they play once, while the person stays still
            if (activity != _activity)
            {
                _moment = activity != "Idle" ? null : _activity == "Jump" || _activity == "Fall" ? "Landing" : _activity == "Sit" || _activity == "SitFloor" ? "StandUp" : null;
                if (_moment != null && Overrides.TryGetValue(_moment, out var once) && once != null) _momentLeft = once.Duration; else _moment = null;
                _activity = activity;
            }
            else if (_moment != null && (_momentLeft -= delta) <= 0f) _moment = null;
            _time += delta; _previousTime += delta;
            if (CanSoar(motion, gesture))
            {
                if (!Soaring) { CrossFade(); StartSoaring(); }
                _ownState = null; _current = null; _previous = null; Fade(delta);
                Soar(delta);
                _gesture = gesture; _motion = motion; _fingers.Apply(side => HandShape.For(_motion, Pointing && side == 'r' ? AvatarView.Gesture.Point : _gesture, side, HoldsHand != null && HoldsHand(side)), delta);
                return;
            }
            if (Soaring) { Soaring = false; CrossFade(); }
            if (CanFall(motion, gesture))
            {
                if (!InAir) { CrossFade(); Walking = false; StartFalling(); }
                _ownState = null; _current = null; _previous = null; Fade(delta);
                FallThrough(delta);
                _gesture = gesture; _motion = motion; _fingers.Apply(side => HandShape.For(_motion, Pointing && side == 'r' ? AvatarView.Gesture.Point : _gesture, side, HoldsHand != null && HoldsHand(side)), delta);
                return;
            }
            if (InAir) { InAir = false; CrossFade(); }
            if (CanSitOnChair(motion))
            {
                _ownState = null; _current = null; _previous = null; Fade(delta);
                SitOnChair(delta, fullClips);
                _gesture = gesture; _motion = motion; _fingers.Apply(side => HandShape.For(_motion, Pointing && side == 'r' ? AvatarView.Gesture.Point : _gesture, side, HoldsHand != null && HoldsHand(side)), delta);
                return;
            }
            if (OnChair) StartGettingUp();
            if (_gettingUp > 0f && motion == NetworkMotionState.Idle && gesture == AvatarView.Gesture.None)
            {
                _ownState = null; _current = null; _previous = null; _moment = null; Walking = false; Fade(delta);
                GetUp(delta, fullClips);
                _gesture = gesture; _motion = motion; _fingers.Apply(side => HandShape.For(_motion, Pointing && side == 'r' ? AvatarView.Gesture.Point : _gesture, side, HoldsHand != null && HoldsHand(side)), delta);
                return;
            }
            _gettingUp = 0f;   // walking off cuts it short
            if (CanWalk(motion, gesture))
            {
                if (!Walking) { CrossFade(); StartWalking(); }
                _ownState = null; _current = null; _previous = null; Fade(delta);
                Walk(delta, motion, fullClips);
                _gesture = gesture; _motion = motion; _fingers.Apply(side => HandShape.For(_motion, Pointing && side == 'r' ? AvatarView.Gesture.Point : _gesture, side, HoldsHand != null && HoldsHand(side)), delta);
                return;
            }
            if (Walking) { Walking = false; CrossFade(); }
            LandingDrop = 0f;   // only the gait gives at the knees
            // the person's own clip for this state, else the game's
            var state = _moment ?? activity; SkeletonClip wanted; var loops = true; string mine = null;
            if (Played != null && _moment == null) { wanted = Played; loops = PlayedLoops; mine = "played#" + _playedRun; }   // each play starts from the beginning
            else if (state != null && Overrides.TryGetValue(state, out var own) && own != null) { wanted = own; mine = state; loops = !LifeVerse.Shared.Avatar.AnimationStates.All.TryGetValue(state, out var repeats) || repeats; }
            else wanted = DefaultClips.For(DefaultClips.StateOf(motion, speed, gesture != AvatarView.Gesture.None));
            if (wanted != _current || !loops && mine != _ownState) { _previous = _current; _previousTime = _time; _previousLoops = _loops; _current = wanted; _loops = loops; _time = 0f; _blend = _previous == null && _current == null ? 1f : 0f; }
            _ownState = mine;
            _blend = Mathf.Min(1f, _blend + delta / BlendSeconds); Fade(delta);
            Dictionary<string, Quaternion> deltas;
            Vector3 hipsOffset = Vector3.zero;
            if (_current != null)
            {
                var now = _current.SampleDeltas(_time, _loops); deltas = new Dictionary<string, Quaternion>(now.Count);
                Dictionary<string, System.Numerics.Quaternion> before = _blend < 1f && _previous != null ? _previous.SampleDeltas(_previousTime, _previousLoops) : null;
                foreach (var pair in now)
                {
                    var q = ToUnity(pair.Value);
                    if (before != null && before.TryGetValue(pair.Key, out var b)) q = Quaternion.Slerp(ToUnity(b), q, Mathf.SmoothStep(0f, 1f, _blend));
                    deltas[pair.Key] = q;
                }
                var offset = _current.SampleHipsOffset(_time, _loops); hipsOffset = new Vector3(0f, offset.Y, 0f);
            }
            else
            {
                // seated, this body comes down by its own height: the hips end just over the surface sat on, however tall the person is
                var seated = motion == NetworkMotionState.Sit || gesture == AvatarView.Gesture.SitFloor;
                // at the wheel the car is built around the higher seat; .5 also keeps the old floating seat, to compare
                var drop = !seated ? pose.Drop : Posture == NetworkPosture.Driving || !Locomotion ? AvatarView.DrivingDrop : Mathf.Max(0f, HipsRestHeight() - SeatedHipsHeight);
                deltas = Procedural(pose, headPitch); hipsOffset = new Vector3(0f, -drop / Mathf.Max(_unit, 1e-4f), 0f);
            }
            _lifted = Mathf.MoveTowards(_lifted, Lift, delta * 1.5f); hipsOffset.y += _lifted / Mathf.Max(_unit, 1e-4f);
            Apply(deltas, hipsOffset); _gesture = gesture; _motion = motion; _fingers.Apply(side => HandShape.For(_motion, Pointing && side == 'r' ? AvatarView.Gesture.Point : _gesture, side, HoldsHand != null && HoldsHand(side)), delta);
        }

        private AvatarView.Gesture _gesture; private NetworkMotionState _motion;

        /// <summary>How high the hip joint is over a seat with the person on it (metres).</summary>
        public const float SeatedHipsHeight = .11f;
        private float HipsRestHeight()
        {
            if (!_byName.TryGetValue("hips", out var hips) || hips.T.parent == null) return .95f;
            var root = transform.parent != null ? transform.parent : transform; return Vector3.Dot(hips.T.parent.TransformPoint(hips.RestLocal) - root.position, root.up);
        }

        // between the gait and the single clips the pose on the bones crosses over, as between two clips
        private readonly Dictionary<string, Quaternion> _shown = new Dictionary<string, Quaternion>(), _from = new Dictionary<string, Quaternion>(); private Vector3 _shownHips, _fromHips; private float _crossing = 1f;
        private void CrossFade() { _from.Clear(); foreach (var pair in _shown) _from[pair.Key] = pair.Value; _fromHips = _shownHips; _crossing = _from.Count > 0 ? 0f : 1f; }
        private void Fade(float delta) => _crossing = Mathf.Min(1f, _crossing + delta / BlendSeconds);

        /// <summary>The pose of the simple body as rotations in the space of the content: the arms are brought down from the T-pose first.</summary>
        private Dictionary<string, Quaternion> Procedural(PoseValues p, float headPitch)
        {
            Quaternion X(float degrees) => Quaternion.AngleAxis(degrees, Vector3.right); Quaternion Z(float degrees) => Quaternion.AngleAxis(degrees, Vector3.forward);
            var local = new Dictionary<string, Quaternion>
            {
                ["hips"] = X(p.Pitch), ["head"] = X(-headPitch * Mathf.Rad2Deg),
                ["upper_arm_l"] = X(p.ArmL) * Z(p.ArmSideL) * Z(82f), ["upper_arm_r"] = X(p.ArmR) * Z(p.ArmSideR) * Z(-82f),
                ["upper_leg_l"] = X(p.LegL), ["upper_leg_r"] = X(p.LegR),
            };
            // global = parent's global * own local; the bones with no pose of their own carry their parent's
            var global = new Dictionary<string, Quaternion>(); var result = new Dictionary<string, Quaternion>();
            foreach (var bone in _bones)
            {
                var parent = bone.Parent != null && global.TryGetValue(bone.Parent.Name, out var g) ? g : Quaternion.identity;
                var own = local.TryGetValue(bone.Name, out var l) ? l : Quaternion.identity; var total = parent * own; global[bone.Name] = total; result[bone.Name] = total;
            }
            return result;
        }

        private void Apply(Dictionary<string, Quaternion> deltas, Vector3 hipsOffset)
        {
            if (_crossing < 1f)
            {
                var eased = Mathf.SmoothStep(0f, 1f, _crossing); var keys = new List<string>(deltas.Keys);
                foreach (var key in keys) if (_from.TryGetValue(key, out var before)) deltas[key] = Quaternion.Slerp(before, deltas[key], eased);
                hipsOffset = Vector3.Lerp(_fromHips, hipsOffset, eased);
            }
            foreach (var pair in deltas) _shown[pair.Key] = pair.Value; _shownHips = hipsOffset;
            Place(deltas, hipsOffset);
        }

        /// <summary>The rotations on the bones as they are, with nothing crossed over.</summary>
        private void Place(Dictionary<string, Quaternion> deltas, Vector3 hipsOffset)
        {
            var frame = _content.rotation;
            foreach (var bone in _bones)
                if (deltas.TryGetValue(bone.Name, out var delta)) bone.T.rotation = frame * (delta * bone.Rest);
            if (_byName.TryGetValue("hips", out var hips) && hips.T.parent != null)
                hips.T.localPosition = hips.RestLocal + hips.T.parent.InverseTransformVector(_content.up * hipsOffset.y * _unit);
        }

        /// <summary>Puts the pose of a clip at a time on the bones now (tests compare it with the loader's own playback).</summary>
        public void ApplyClipAt(SkeletonClip clip, float time)
        {
            var now = clip.SampleDeltas(time); var deltas = new Dictionary<string, Quaternion>(now.Count); foreach (var pair in now) deltas[pair.Key] = ToUnity(pair.Value);
            Place(deltas, Vector3.zero);
        }

        /// <summary>The rotation of a standard bone in the space of the content (tests).</summary>
        public Quaternion ContentRotationOf(string standard) => Quaternion.Inverse(_content.rotation) * _byName[standard].T.rotation;
    }
}
