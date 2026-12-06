using System.Numerics;

namespace LifeVerse.Shared.Avatar;

/// <summary>The parts of a body the surface of a mesh is tied to, by the standard bones (the weights of the skin, each bone counted for the standard bone it hangs from).</summary>
public enum BodyPart { Hips, Spine, Chest, Neck, Head, UpperArmL, LowerArmL, HandL, UpperArmR, LowerArmR, HandR, UpperLegL, LowerLegL, FootL, UpperLegR, LowerLegR, FootR }

/// <summary>
/// A mesh as the shape sees it: where each vertex rests (in the mesh's own space, the bind pose) and how much of it belongs to each part of the body. <see cref="Parts"/> holds
/// <see cref="BodyPart"/> count weights per vertex (0 to 1, adding up to 1 or less); a mesh without a skeleton passes null and every region reaches it by place only.
/// </summary>
public sealed class ShapeMesh
{
    public required Vector3[] Positions;
    public float[]? Parts;
    public static readonly int PartCount = Enum.GetValues(typeof(BodyPart)).Length;
    public float Part(int vertex, BodyPart part) => Parts == null ? 1f : Parts[vertex * PartCount + (int)part];
}

/// <summary>
/// The frame and the landmarks of a body, found from its bones and from its surface: which way is up, right and forward, how tall it is (the unit every amount is measured in), where
/// each standard bone rests, and on the head the points of the face (nose tip, eyes, mouth, chin, jaw, ears, brows, forehead, cheeks) found on the mesh itself. The same landmarks are
/// used for the clothes worn on the body, so a garment moves with the region under it.
/// </summary>
public sealed class BodyLandmarks
{
    public Vector3 Origin, Right, Up, Forward; public float Height = 1f, HeadHeight = .13f, HeadWidth = .1f;
    /// <summary>Points in the frame of the body, in units of its height (x right, y up, z forward; 0 on the ground between the feet).</summary>
    public readonly Dictionary<string, Vector3> Points = new(StringComparer.Ordinal);
    /// <summary>What could not be found (a face without a nose tip, a body without feet…): the regions anchored there are left out.</summary>
    public readonly List<string> Missing = [];

    public Vector3 ToLocal(Vector3 mesh) { var d = mesh - Origin; return new Vector3(Vector3.Dot(d, Right), Vector3.Dot(d, Up), Vector3.Dot(d, Forward)) / Height; }
    public Vector3 ToMeshDirection(Vector3 local) => (Right * local.X + Up * local.Y + Forward * local.Z) * Height;
    public bool Has(string name) => Points.ContainsKey(name);

    private static readonly (string Name, BodyPart Part)[] BonePoints =
    [
        ("hips", BodyPart.Hips), ("spine", BodyPart.Spine), ("chest", BodyPart.Chest), ("neck", BodyPart.Neck), ("head", BodyPart.Head),
        ("upper_arm_l", BodyPart.UpperArmL), ("lower_arm_l", BodyPart.LowerArmL), ("hand_l", BodyPart.HandL), ("upper_arm_r", BodyPart.UpperArmR), ("lower_arm_r", BodyPart.LowerArmR), ("hand_r", BodyPart.HandR),
        ("upper_leg_l", BodyPart.UpperLegL), ("lower_leg_l", BodyPart.LowerLegL), ("foot_l", BodyPart.FootL), ("upper_leg_r", BodyPart.UpperLegR), ("lower_leg_r", BodyPart.LowerLegR), ("foot_r", BodyPart.FootR),
    ];

    /// <summary>
    /// Finds the frame and the landmarks of a body mesh. <paramref name="bones"/> are where the standard bones rest in the space of the mesh (from the bind poses); <paramref name="extra"/> may add
    /// "eye_l" and "eye_r" when the rig has eye bones. Null when the body has no head or no feet and hips to stand on.
    /// </summary>
    public static BodyLandmarks? Find(ShapeMesh body, IReadOnlyDictionary<string, Vector3> bones, IReadOnlyDictionary<string, Vector3>? extra = null)
    {
        if (!bones.TryGetValue("head", out var head) || !bones.TryGetValue("hips", out var hips)) return null;
        var p = body.Positions; if (p.Length == 0) return null;
        var feet = bones.TryGetValue("foot_l", out var fl) && bones.TryGetValue("foot_r", out var fr) ? (fl + fr) / 2f : hips;
        var up = Vector3.Normalize(head - feet); if (!float.IsFinite(up.X) || (head - feet).Length() < 1e-6f) return null;
        var across = bones.TryGetValue("upper_arm_r", out var ar) && bones.TryGetValue("upper_arm_l", out var al) ? ar - al : bones.TryGetValue("upper_leg_r", out var lr) && bones.TryGetValue("upper_leg_l", out var ll) ? lr - ll : Vector3.UnitX;
        var right = Vector3.Normalize(across - up * Vector3.Dot(across, up)); if (!float.IsFinite(right.X)) return null;
        var forward = Vector3.Cross(right, up);
        // the toes point forward: the vertices of the feet lie ahead of the ankles
        float toes = 0f; int counted = 0;
        for (var i = 0; i < p.Length; i++) { var w = body.Parts == null ? 0f : body.Part(i, BodyPart.FootL) + body.Part(i, BodyPart.FootR); if (w < .5f) continue; toes += Vector3.Dot(p[i] - feet, forward); counted++; }
        if (counted > 0 && toes < 0f) forward = -forward;
        else if (counted == 0 && body.Parts == null) { /* no skin: the face (the vertices of the head) is taken to be where it sticks out most */ }
        // height and the ground: from the surface
        float low = float.MaxValue, high = float.MinValue; for (var i = 0; i < p.Length; i++) { var y = Vector3.Dot(p[i], up); low = Math.Min(low, y); high = Math.Max(high, y); }
        var height = high - low; if (height < 1e-6f) return null;
        var origin = feet - up * (Vector3.Dot(feet, up) - low);
        var result = new BodyLandmarks { Origin = origin, Right = right, Up = up, Forward = forward, Height = height };
        foreach (var (name, _) in BonePoints) if (bones.TryGetValue(name, out var at)) result.Points[name] = result.ToLocal(at); else result.Missing.Add(name);
        result.FindFace(body, extra);
        return result;
    }

    private void FindFace(ShapeMesh body, IReadOnlyDictionary<string, Vector3>? extra)
    {
        if (!Points.TryGetValue("head", out var headBone)) return;
        var neckY = Points.TryGetValue("neck", out var neck) ? neck.Y : headBone.Y - .04f;
        // the head: the vertices that mostly belong to it, above the neck
        var head = new List<Vector3>(); var p = body.Positions;
        for (var i = 0; i < p.Length; i++)
        {
            var l = ToLocal(p[i]); if (l.Y < neckY) continue;
            if (body.Parts != null ? body.Part(i, BodyPart.Head) >= .5f : Math.Abs(l.X - headBone.X) < .08f && l.Y > headBone.Y - .03f) head.Add(l);
        }
        if (head.Count < 30) { Missing.Add("face"); return; }
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (var v in head) { minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X); minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y); minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z); }
        var cx = (minX + maxX) / 2f; var h = maxY - minY; var w = maxX - minX; HeadHeight = h; HeadWidth = w;
        // the nose: the vertex that sticks out most in the middle of the face, in the middle band of the head
        Vector3? nose = null; foreach (var v in head) if (Math.Abs(v.X - cx) < .1f * w && v.Y > minY + .25f * h && v.Y < minY + .65f * h && (nose == null || v.Z > nose.Value.Z)) nose = v;
        if (nose == null) { Missing.Add("nose"); return; }
        var n = nose.Value; var chin = minY;
        float FrontAt(float y, float x, float half) { var best = float.MinValue; foreach (var v in head) if (Math.Abs(v.Y - y) < .04f * h && Math.Abs(v.X - x) < half) best = Math.Max(best, v.Z); return best == float.MinValue ? n.Z - .1f * h : best; }
        Points["head_centre"] = new Vector3(cx, minY + h / 2f, (minZ + maxZ) / 2f); Points["head_bottom"] = new Vector3(cx, minY, (minZ + maxZ) / 2f); Points["head_top"] = new Vector3(cx, maxY, (minZ + maxZ) / 2f);
        Points["nose"] = n; Points["nose_bridge"] = new Vector3(cx, n.Y + .13f * h, FrontAt(n.Y + .13f * h, cx, .05f * w));
        // the eyes: from the eye bones when the rig has them, otherwise where a face usually has them
        foreach (var side in new[] { "l", "r" })
        {
            var sign = side == "l" ? -1f : 1f;
            var eye = extra != null && extra.TryGetValue("eye_" + side, out var bone) ? ToLocal(bone) : new Vector3(cx + sign * .17f * w, n.Y + .2f * h, n.Z - .14f * h);
            eye.Z = Math.Max(eye.Z, FrontAt(eye.Y, eye.X, .04f * w) - .04f * h);
            Points["eye_" + side] = eye; Points["brow_" + side] = new Vector3(eye.X, eye.Y + .08f * h, FrontAt(eye.Y + .08f * h, eye.X, .05f * w));
            Points["cheek_" + side] = new Vector3(eye.X + sign * .03f * w, eye.Y - .1f * h, FrontAt(eye.Y - .1f * h, eye.X + sign * .03f * w, .05f * w) - .03f * h);
        }
        var eyeY = (Points["eye_l"].Y + Points["eye_r"].Y) / 2f;
        var mouthY = n.Y - .15f * h; Points["mouth"] = new Vector3(cx, mouthY, FrontAt(mouthY, cx, .06f * w));
        var chinY = chin + .07f * h; Points["chin"] = new Vector3(cx, chinY, FrontAt(chinY, cx, .08f * w));
        var foreheadY = eyeY + .24f * h; Points["forehead"] = new Vector3(cx, foreheadY, FrontAt(foreheadY, cx, .12f * w));
        foreach (var side in new[] { "l", "r" })
        {
            var sign = side == "l" ? -1f : 1f;
            Points["mouth_corner_" + side] = new Vector3(cx + sign * .1f * w, mouthY, Points["mouth"].Z - .04f * h);
            Points["jaw_" + side] = new Vector3(cx + sign * .3f * w, mouthY - .04f * h, (minZ + maxZ) / 2f + .05f * h);
            Points["jaw_side_" + side] = new Vector3(cx + sign * .16f * w, chin + .12f * h, Points["chin"].Z - .08f * h);
            // the ear: the vertices farthest to the side between the eyes and the nose
            Vector3? ear = null; foreach (var v in head) if (v.Y > n.Y - .05f * h && v.Y < eyeY + .05f * h && (ear == null || sign * (v.X - cx) > sign * (ear.Value.X - cx))) ear = v;
            if (ear is { } e) { Points["ear_" + side] = new Vector3(e.X - sign * .03f * w, e.Y, e.Z); Points["ear_top_" + side] = new Vector3(e.X - sign * .02f * w, e.Y + .1f * h, e.Z - .02f * h); }
            else Missing.Add("ear_" + side);
        }
        Points["skull"] = new Vector3(cx, maxY - .18f * h, (minZ + maxZ) / 2f);
    }
}

/// <summary>
/// The regions each control of the shape moves, and the displacement it gives every vertex at full strength. A region is a soft ellipsoid around a landmark, a soft band along a limb, or
/// a whole part; it reaches only the vertices tied to the parts it names (a weight of the skin), so an arm resting on the hip does not grow with the hip. The answer is linear in the
/// strength of the control: the vertex rests at <c>base + Σ strength × displacement</c>. Normals, UVs and weights are not touched.
/// </summary>
public static class ShapeFields
{
    public enum Op { Move, Scale, Inflate, Tilt }
    public enum Where { Sphere, Band, Whole }

    /// <summary>
    /// One region of one control. Offsets, radii and amounts are in units of the body's height, or of the head's height when <see cref="Face"/>. A sided region is made twice, once for each
    /// side, with x pointing outward from the middle of the body. <see cref="Facing"/> keeps the region to the side of the anchor it points to (the belly only in front).
    /// </summary>
    public sealed record Region(string Anchor, Where Shape, Op Op, Vector3 Amount, Vector3 Radius = default, Vector3 Offset = default, BodyPart[]? Parts = null, bool Sided = false, bool Face = false,
        string? To = null, float From = 0f, float Until = 1f, Vector3 Facing = default, Vector3 Pivot = default);

    private static readonly BodyPart[] Torso = [BodyPart.Hips, BodyPart.Spine, BodyPart.Chest];
    private static readonly BodyPart[] Head = [BodyPart.Head];
    // the trunk with the top of the thighs: the regions of the belly and the hips fade out on the thighs instead of stopping at the line where the skin changes bone (a ledge in the photographs)
    private static readonly BodyPart[] Trunk = [BodyPart.Hips, BodyPart.Spine, BodyPart.Chest, BodyPart.UpperLegL, BodyPart.UpperLegR];
    private static readonly BodyPart[] UpperArms = [BodyPart.UpperArmL, BodyPart.UpperArmR];
    private static readonly BodyPart[] Forearms = [BodyPart.LowerArmL, BodyPart.LowerArmR];
    private static readonly BodyPart[] Thighs = [BodyPart.UpperLegL, BodyPart.UpperLegR];
    private static readonly BodyPart[] Calves = [BodyPart.LowerLegL, BodyPart.LowerLegR];

    private static Region Ball(string anchor, Op op, Vector3 amount, Vector3 radius, Vector3 offset = default, BodyPart[]? parts = null, bool sided = false, Vector3 facing = default) => new(anchor, Where.Sphere, op, amount, radius, offset, parts, sided, false, Facing: facing);
    private static Region FaceBall(string anchor, Op op, Vector3 amount, Vector3 radius, Vector3 offset = default, bool sided = false, Vector3 pivot = default) => new(anchor, Where.Sphere, op, amount, radius, offset, Head, sided, true, Pivot: pivot);
    private static Region Limb(string from, string to, float amount, float radius, BodyPart[] parts, float start = 0f, float end = 1f, Vector3 facing = default) => new(from, Where.Band, Op.Inflate, new Vector3(amount, 0, 0), new Vector3(radius, 0, 0), default, parts, true, false, to, start, end, facing);
    private static Vector3 V(float x, float y, float z) => new(x, y, z);

    /// <summary>The regions of every control that moves the surface (the bone controls are the skeleton's: height, lengths, the size of head, hands and feet).</summary>
    public static readonly IReadOnlyDictionary<string, Region[]> Regions = new Dictionary<string, Region[]>(StringComparer.Ordinal)
    {
        // ---- body ----
        ["bodyThickness"] = [new("hips", Where.Band, Op.Inflate, V(.13f, 0, 0), V(.2f, 0, 0), default, Torso, false, false, "neck", -.05f, 1f), Limb("upper_arm", "lower_arm", .1f, .07f, UpperArms), Limb("lower_arm", "hand", .08f, .06f, Forearms), Limb("upper_leg", "lower_leg", .1f, .1f, Thighs), Limb("lower_leg", "foot", .08f, .08f, Calves, 0f, .8f)],
        ["bodyFat"] = [new("hips", Where.Band, Op.Inflate, V(.16f, 0, 0), V(.2f, 0, 0), default, Trunk, false, false, "chest", -.45f, 1.1f), Ball("spine", Op.Move, V(0, -.003f, .014f), V(.15f, .14f, .15f), V(0, -.005f, .06f), Trunk, facing: V(0, 0, 1)),
            Ball("hips", Op.Move, V(.022f, 0, 0), V(.07f, .07f, .09f), V(.12f, .07f, 0), Torso, true), Limb("upper_arm", "lower_arm", .2f, .07f, UpperArms), Limb("upper_leg", "lower_leg", .18f, .1f, Thighs), Limb("lower_leg", "foot", .08f, .08f, Calves, 0f, .7f),
            new("neck", Where.Band, Op.Inflate, V(.15f, 0, 0), V(.06f, 0, 0), default, [BodyPart.Neck], false, false, "head", 0f, .6f)],
        ["bodyMuscle"] = [Limb("upper_arm", "lower_arm", .16f, .07f, UpperArms), Limb("lower_arm", "hand", .1f, .06f, Forearms, 0f, .7f), Limb("upper_leg", "lower_leg", .08f, .1f, Thighs), Limb("lower_leg", "foot", .1f, .08f, Calves, .1f, .6f),
            Ball("upper_arm", Op.Move, V(.012f, .006f, 0), V(.06f, .06f, .07f), V(-.01f, 0, 0), [BodyPart.UpperArmL, BodyPart.UpperArmR, BodyPart.Chest], true), Ball("chest", Op.Move, V(0, 0, .012f), V(.1f, .06f, .08f), V(.05f, 0, .07f), Torso, true, V(0, 0, 1))],
        ["neckThickness"] = [new("neck", Where.Band, Op.Inflate, V(.22f, 0, 0), V(.06f, 0, 0), default, [BodyPart.Neck], false, false, "head", -.1f, .7f)],
        // ---- torso ----
        ["shoulderHeight"] = [Ball("upper_arm", Op.Move, V(0, .018f, 0), V(.08f, .05f, .08f), V(-.04f, .02f, 0), [BodyPart.Chest, BodyPart.Neck, BodyPart.UpperArmL, BodyPart.UpperArmR], true)],
        ["breast"] = [Ball("chest", Op.Scale, V(.25f, .25f, .45f), V(.075f, .07f, .07f), V(.085f, -.035f, .075f), Torso, true, V(0, 0, 1)), Ball("chest", Op.Move, V(0, -.004f, .02f), V(.08f, .075f, .08f), V(.085f, -.035f, .075f), Torso, true, V(0, 0, 1))],
        ["belly"] = [Ball("spine", Op.Move, V(0, 0, .04f), V(.14f, .12f, .12f), V(0, -.004f, .09f), Trunk, facing: V(0, 0, 1))],
        ["torsoMuscle"] = [Ball("chest", Op.Move, V(0, 0, .016f), V(.07f, .055f, .06f), V(.055f, .005f, .08f), Torso, true, V(0, 0, 1)), Ball("spine", Op.Move, V(0, 0, .008f), V(.08f, .1f, .06f), V(0, 0, .09f), Torso, facing: V(0, 0, 1))],
        ["loveHandles"] = [Ball("hips", Op.Move, V(.024f, 0, -.004f), V(.07f, .06f, .09f), V(.13f, .075f, -.01f), Trunk, true)],
        ["waist"] = [Ball("spine", Op.Scale, V(.2f, 0, .14f), V(.2f, .075f, .2f), V(0, -.035f, 0), Torso)],
        ["hips"] = [Ball("hips", Op.Scale, V(.2f, 0, .08f), V(.26f, .1f, .22f), V(0, -.02f, 0), [BodyPart.Hips, BodyPart.Spine, BodyPart.UpperLegL, BodyPart.UpperLegR])],
        // ---- arms ----
        ["upperArmThickness"] = [Limb("upper_arm", "lower_arm", .25f, .07f, UpperArms, .05f, 1f)],
        ["forearmThickness"] = [Limb("lower_arm", "hand", .25f, .06f, Forearms, 0f, .85f)],
        ["wristWidth"] = [Limb("lower_arm", "hand", .3f, .05f, [BodyPart.LowerArmL, BodyPart.LowerArmR, BodyPart.HandL, BodyPart.HandR], .7f, 1.05f)],
        // ---- legs ----
        ["thighThickness"] = [Limb("upper_leg", "lower_leg", .2f, .1f, [BodyPart.UpperLegL, BodyPart.UpperLegR, BodyPart.Hips], .05f, .95f)],
        ["legMuscle"] = [Limb("upper_leg", "lower_leg", .1f, .1f, Thighs, .15f, .85f, V(0, 0, 1)), Limb("lower_leg", "foot", .16f, .08f, Calves, .1f, .55f, V(0, 0, -1))],
        ["calfThickness"] = [Limb("lower_leg", "foot", .22f, .08f, Calves, 0f, .75f)],
        ["buttSize"] = [Ball("upper_leg", Op.Move, V(0, .005f, -.03f), V(.09f, .085f, .08f), V(-.01f, .02f, -.06f), [BodyPart.Hips, BodyPart.UpperLegL, BodyPart.UpperLegR], true, V(0, 0, -1))],
        ["saddleBags"] = [Ball("upper_leg", Op.Move, V(.024f, 0, 0), V(.07f, .09f, .09f), V(.06f, -.07f, 0), [BodyPart.Hips, BodyPart.UpperLegL, BodyPart.UpperLegR], true)],
        ["kneeAngle"] = [Ball("lower_leg", Op.Move, V(.03f, 0, 0), V(.08f, .12f, .09f), default, [BodyPart.UpperLegL, BodyPart.UpperLegR, BodyPart.LowerLegL, BodyPart.LowerLegR], true)],
        ["footWidth"] = [new("foot", Where.Whole, Op.Scale, V(.3f, 0, 0), default, default, [BodyPart.FootL, BodyPart.FootR], true)],
        // ---- head (amounts in head heights) ----
        ["headWidth"] = [new("head_centre", Where.Whole, Op.Scale, V(.12f, 0, .04f), default, default, Head, false, true)],
        ["headStretch"] = [new("head_bottom", Where.Whole, Op.Scale, V(0, .14f, 0), default, default, Head, false, true)],
        ["headShape"] = [FaceBall("skull", Op.Scale, V(.12f, 0, .08f), V(.75f, .4f, .8f))],
        ["foreheadAngle"] = [FaceBall("forehead", Op.Move, V(0, .01f, -.06f), V(.45f, .2f, .3f), V(0, .06f, 0))],
        ["browHeight"] = [FaceBall("brow", Op.Move, V(0, .035f, 0), V(.16f, .07f, .12f), default, true)],
        ["browSize"] = [FaceBall("brow", Op.Move, V(0, .005f, .03f), V(.17f, .07f, .12f), default, true)],
        ["cheekbones"] = [FaceBall("cheek", Op.Move, V(.015f, .02f, .025f), V(.14f, .1f, .14f), default, true)],
        ["eyeScale"] = [FaceBall("eye", Op.Scale, V(.3f, .3f, .2f), V(.13f, .1f, .13f), default, true)],
        ["eyeSpacing"] = [FaceBall("eye", Op.Move, V(.03f, 0, 0), V(.14f, .11f, .15f), default, true)],
        ["eyeDepth"] = [FaceBall("eye", Op.Move, V(0, 0, -.03f), V(.13f, .1f, .14f), default, true)],
        ["eyeOpening"] = [FaceBall("eye", Op.Scale, V(0, .35f, 0), V(.12f, .075f, .12f), default, true)],
        ["eyeAngle"] = [FaceBall("eye", Op.Tilt, V(.25f, 0, 0), V(.14f, .09f, .13f), default, true)],
        ["eyeHeight"] = [FaceBall("eye", Op.Move, V(0, .03f, 0), V(.15f, .12f, .15f), default, true)],
        ["earSize"] = [FaceBall("ear", Op.Scale, V(.3f, .35f, .35f), V(.12f, .2f, .2f), default, true)],
        ["earAngle"] = [FaceBall("ear", Op.Tilt, V(0, 0, .45f), V(.12f, .2f, .2f), default, true)],
        ["earTip"] = [FaceBall("ear_top", Op.Move, V(-.01f, .06f, -.02f), V(.08f, .09f, .1f), default, true)],
        ["earHeight"] = [FaceBall("ear", Op.Move, V(0, .04f, 0), V(.12f, .2f, .2f), default, true)],
        ["noseSize"] = [FaceBall("nose", Op.Scale, V(.3f, .3f, .3f), V(.14f, .16f, .14f), V(0, .03f, -.08f))],
        ["noseWidth"] = [FaceBall("nose", Op.Scale, V(.4f, 0, 0), V(.14f, .08f, .12f), V(0, -.03f, -.05f))],
        ["noseLength"] = [FaceBall("nose", Op.Move, V(0, 0, .05f), V(.09f, .12f, .1f))],
        ["noseBridge"] = [FaceBall("nose_bridge", Op.Move, V(0, 0, .03f), V(.07f, .1f, .08f))],
        ["noseTip"] = [FaceBall("nose", Op.Scale, V(.45f, .4f, .2f), V(.07f, .06f, .07f), V(0, 0, -.02f))],
        ["noseHeight"] = [FaceBall("nose", Op.Move, V(0, .03f, 0), V(.09f, .07f, .08f))],
        ["mouthWidth"] = [FaceBall("mouth", Op.Scale, V(.3f, 0, 0), V(.22f, .08f, .1f))],
        ["lipThickness"] = [FaceBall("mouth", Op.Scale, V(0, .4f, .2f), V(.17f, .075f, .09f))],
        ["mouthHeight"] = [FaceBall("mouth", Op.Move, V(0, .03f, 0), V(.2f, .1f, .12f))],
        ["lipPout"] = [FaceBall("mouth", Op.Move, V(0, 0, .03f), V(.16f, .075f, .09f))],
        ["mouthCorners"] = [FaceBall("mouth_corner", Op.Move, V(0, .022f, 0), V(.07f, .05f, .08f), default, true)],
        ["chinSize"] = [FaceBall("chin", Op.Scale, V(.3f, .3f, .3f), V(.19f, .11f, .13f), V(0, 0, -.05f))],
        ["chinDepth"] = [FaceBall("chin", Op.Move, V(0, 0, .045f), V(.19f, .11f, .13f))],
        ["jawWidth"] = [FaceBall("jaw", Op.Move, V(.035f, 0, 0), V(.16f, .16f, .22f), default, true)],
        ["jawAngle"] = [FaceBall("jaw", Op.Move, V(.02f, -.025f, 0), V(.12f, .1f, .15f), V(0, -.05f, 0), true)],
        ["jawShape"] = [FaceBall("jaw_side", Op.Move, V(.03f, 0, 0), V(.12f, .1f, .12f), default, true)],
    };

    /// <summary>One control on one mesh: the vertices it moves and how far each goes at full strength (in the space of the mesh).</summary>
    public sealed class Field
    {
        public int[] Indices = []; public Vector3[] Deltas = [];
        public int Count => Indices.Length;
    }

    /// <summary>
    /// The displacement of every vertex of a mesh for one control, found with the landmarks of the body it is worn on (for the body itself, its own). Null when the control has no region
    /// (a bone control) or when none of its regions could be placed on this body; an empty field when the regions were placed but reach no vertex of this mesh.
    /// </summary>
    public static Field? Compute(string key, ShapeMesh mesh, BodyLandmarks body, Func<Vector3, Vector3>? toBody = null, Func<Vector3, Vector3>? fromBodyDirection = null)
    {
        if (!Regions.TryGetValue(key, out var regions)) return null;
        var p = mesh.Positions; var deltas = new Dictionary<int, Vector3>(); var placed = false;
        var local = new Vector3[p.Length]; for (var i = 0; i < p.Length; i++) local[i] = body.ToLocal(toBody != null ? toBody(p[i]) : p[i]);
        foreach (var region in regions)
            foreach (var side in region.Sided ? new[] { "l", "r" } : new[] { "" })
            {
                var outward = side == "l" ? -1f : 1f;
                var anchorName = side.Length == 0 ? region.Anchor : region.Anchor + "_" + side;
                // a sided region on a bone of the middle (the chest, the hips) starts from that bone and is mirrored by its offset
                if (!body.Points.TryGetValue(anchorName, out var anchor) && (side.Length == 0 || !body.Points.TryGetValue(region.Anchor, out anchor))) continue;
                Vector3 to = default; if (region.To != null && !body.Points.TryGetValue(side.Length == 0 ? region.To : region.To + "_" + side, out to)) continue;
                placed = true;
                var unit = region.Face ? body.HeadHeight : 1f;
                Vector3 Side(Vector3 v) => new(v.X * outward, v.Y, v.Z);
                var centre = anchor + Side(region.Offset) * unit; var radius = region.Radius * unit;
                var parts = region.Parts; if (parts != null && side.Length > 0) parts = parts.Where(x => !x.ToString().EndsWith(side == "l" ? "R" : "L", StringComparison.Ordinal)).ToArray();
                for (var i = 0; i < p.Length; i++)
                {
                    var weight = 1f;
                    if (parts != null && mesh.Parts != null) { var sum = 0f; foreach (var part in parts) sum += mesh.Part(i, part); weight = Math.Min(1f, sum); if (weight <= 1e-3f) continue; }
                    var v = local[i]; Vector3 d;
                    switch (region.Shape)
                    {
                        case Where.Sphere:
                        {
                            var q = (v - centre) / new Vector3(Math.Max(radius.X, 1e-5f), Math.Max(radius.Y, 1e-5f), Math.Max(radius.Z, 1e-5f)); var r2 = q.LengthSquared(); if (r2 >= 1f) continue;
                            weight *= (1f - r2) * (1f - r2);
                            if (region.Facing != default) { var f = Vector3.Dot(v - anchor, region.Facing); weight *= Smooth(f / .03f); if (weight <= 1e-4f) continue; }
                            d = Displace(region.Op, region.Op == Op.Move ? Side(region.Amount) : region.Amount, v, centre + Side(region.Pivot) * unit, unit, outward);
                            break;
                        }
                        case Where.Band:
                        {
                            var axis = to - anchor; var len2 = axis.LengthSquared(); if (len2 < 1e-10f) continue;
                            var t = Vector3.Dot(v - anchor, axis) / len2; var soft = Math.Max(.15f, .055f * unit / MathF.Sqrt(len2));   // the ends fade over at least 5.5% of the body (10 cm on the man), however short the band
                            var wt = Smooth((t - (region.From - soft)) / soft) * Smooth(((region.Until + soft) - t) / soft); if (wt <= 0f) continue;
                            var nearest = anchor + axis * Math.Clamp(t, 0f, 1f); var off = v - nearest; var dist = off.Length() / Math.Max(radius.X, 1e-5f); if (dist >= 1.6f) continue;
                            weight *= wt * (dist <= 1f ? 1f : 1f - Smooth((dist - 1f) / .6f));
                            if (region.Facing != default) { var f = Vector3.Dot(off, region.Facing); weight *= Smooth(f / .02f); if (weight <= 1e-4f) continue; }
                            // outward from the axis only: past the ends of the band (below the hips, beyond a knee) the part along the axis would push the skin down or up into a ledge
                            // and as a layer of the same thickness all round (as fat and muscle lie on a body): growing in proportion to the distance would deepen the creases the model already has
                            var across = v - (anchor + axis * t); var reach = across.Length(); d = reach > 1e-6f ? across / reach * (region.Amount.X * radius.X * LayerFactor) : Vector3.Zero;
                            break;
                        }
                        default:
                            d = Displace(region.Op, region.Op == Op.Move ? Side(region.Amount) : region.Amount, v, centre, unit, outward);
                            break;
                    }
                    var move = d * weight; if (move.LengthSquared() < 1e-14f) continue;
                    var inMesh = body.ToMeshDirection(move); if (fromBodyDirection != null) inMesh = fromBodyDirection(inMesh);
                    deltas[i] = deltas.TryGetValue(i, out var had) ? had + inMesh : inMesh;
                }
            }
        if (!placed) return null;
        var keys = deltas.Keys.OrderBy(k => k).ToArray();
        return new Field { Indices = keys, Deltas = keys.Select(k => deltas[k]).ToArray() };
    }

    /// <summary>The thickness of a band at full strength, as a part of its radius times its amount (about what the old growth in proportion gave at the surface of a limb).</summary>
    private const float LayerFactor = .7f;

    private static Vector3 Displace(Op op, Vector3 amount, Vector3 v, Vector3 centre, float unit, float outward) => op switch
    {
        Op.Move => amount * unit,
        Op.Scale => (v - centre) * amount,
        // the outer side goes up (x→y) and the back goes out (z→x), around the centre of the region
        Op.Tilt => new Vector3(amount.Z * -(v.Z - centre.Z) * outward, amount.X * (v.X - centre.X) * outward, 0f),
        _ => Vector3.Zero,
    };

    private static float Smooth(float x) { var t = Math.Clamp(x, 0f, 1f); return t * t * (3f - 2f * t); }

    /// <summary>Applies the fields of a shape to the resting vertices: <c>result = base + Σ strength × field</c>. <paramref name="result"/> has the length of <paramref name="rest"/>.</summary>
    public static void Apply(Vector3[] rest, IEnumerable<(Field Field, float Strength)> fields, Vector3[] result)
    {
        Array.Copy(rest, result, rest.Length);
        foreach (var (field, strength) in fields)
        {
            if (Math.Abs(strength) < 1e-5f) continue;
            for (var k = 0; k < field.Indices.Length; k++) result[field.Indices[k]] += field.Deltas[k] * strength;
        }
    }
}
