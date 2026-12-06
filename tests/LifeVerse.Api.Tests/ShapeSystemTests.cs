using System.Numerics;
using LifeVerse.Shared.Avatar;
using Xunit;

namespace LifeVerse.Api.Tests;

/// <summary>The controls of "Editar forma" and the regions they move, on a made-up body of points (a torso, a head with a nose and ears, arms, legs and feet pointing forward).</summary>
public sealed class ShapeSystemTests
{
    /// <summary>The bone controls are done by the skeleton (SkeletalBody.ApplyShape in the game); every other control must move the surface.</summary>
    private static readonly HashSet<string> BoneKeys = ["height", "head", "shoulder", "torso", "arms", "legs", "neckLength", "torsoLength", "handSize", "footSize"];

    [Fact]
    public void Every_control_is_saved_with_the_limits_the_server_checks()
    {
        foreach (var p in ShapeCatalog.All)
        {
            var ranges = p.Body ? AvatarRules.BodyRanges : AvatarRules.FaceRanges;
            Assert.True(ranges.TryGetValue(p.Key, out var range), p.Key + " is not accepted by the server");
            Assert.Equal(range, p.Range);
        }
        Assert.Equal(AvatarRules.BodyRanges.Count + AvatarRules.FaceRanges.Count, ShapeCatalog.All.Count);
        Assert.Equal(ShapeCatalog.All.Count, ShapeCatalog.All.Select(p => p.Key).Distinct().Count());
        Assert.All(ShapeCatalog.All, p => Assert.Contains(p.Group, ShapeCatalog.Groups));
    }

    [Fact]
    public void Every_control_has_a_real_effect()
    {
        foreach (var p in ShapeCatalog.All)
        {
            if (p.Effect == ShapeEffect.Offset) { Assert.Equal("hover", p.Key); continue; }
            if (BoneKeys.Contains(p.Key)) Assert.True(p.Effect is ShapeEffect.Bone or ShapeEffect.Both, p.Key);
            else Assert.True(ShapeFields.Regions.ContainsKey(p.Key), p.Key + " moves nothing");
        }
    }

    [Fact]
    public void Shown_values_go_from_0_to_100_and_back()
    {
        var height = ShapeCatalog.Find("height")!; Assert.Equal(0f, height.Shown(.85f), 3); Assert.Equal(100f, height.Shown(1.15f), 3); Assert.Equal(1f, height.Saved(50f), 3);
        var fat = ShapeCatalog.Find("bodyFat")!; Assert.Equal(0f, fat.Strength(0f)); Assert.Equal(1f, fat.Strength(100f)); Assert.Equal(.5f, fat.Strength(50f), 3);
        var nose = ShapeCatalog.Find("noseWidth")!; Assert.Equal(-1f, nose.Strength(0f)); Assert.Equal(0f, nose.Strength(50f)); Assert.Equal(1f, nose.Strength(100f));
    }

    [Fact]
    public void The_server_accepts_the_new_controls_and_old_looks_still_read()
    {
        Assert.Null(AvatarRules.CheckSettings("{\"bodyFat\":80,\"height\":1.1,\"breast\":20}", AvatarRules.BodyRanges));
        Assert.Null(AvatarRules.CheckSettings("{\"noseWidth\":0,\"eyeScale\":1.2,\"earTip\":100}", AvatarRules.FaceRanges));
        Assert.NotNull(AvatarRules.CheckSettings("{\"bodyFat\":101}", AvatarRules.BodyRanges));
        Assert.NotNull(AvatarRules.CheckSettings("{\"noseWidth\":10}", AvatarRules.BodyRanges));
        var old = AvatarRules.ReadSettings("{\"height\":1.05,\"legs\":0.9}", AvatarRules.BodyRanges);
        Assert.Equal(1.05f, old["height"], 3); Assert.Equal(0f, old["bodyFat"]); Assert.Equal(50f, old["breast"]);
        Assert.Equal("{\"bodyFat\":40,\"height\":1.05}", AvatarRules.WriteSettings(new Dictionary<string, float>(old) { ["bodyFat"] = 40f, ["legs"] = 1f }, AvatarRules.BodyRanges));
    }

    // ---- a made-up body ----

    private sealed class Body
    {
        public readonly List<Vector3> Points = []; public readonly List<BodyPart> Owner = [];
        public readonly Dictionary<string, Vector3> Bones = new();
        public void Add(Vector3 p, BodyPart part) { Points.Add(p); Owner.Add(part); }
        public ShapeMesh Mesh()
        {
            var parts = new float[Points.Count * ShapeMesh.PartCount]; for (var i = 0; i < Owner.Count; i++) parts[i * ShapeMesh.PartCount + (int)Owner[i]] = 1f;
            return new ShapeMesh { Positions = Points.ToArray(), Parts = parts };
        }
    }

    /// <summary>A 1.8 m body standing on y = 0, looking along +z, its left side at −x; optionally scaled and turned (a model made in other units, lying another way).</summary>
    private static Body MakeBody(float scale = 1f, Matrix4x4? turn = null)
    {
        var b = new Body(); var m = turn ?? Matrix4x4.Identity;
        Vector3 T(Vector3 v) => Vector3.Transform(v * scale, m);
        void Bone(string name, float x, float y, float z) => b.Bones[name] = T(new Vector3(x, y, z));
        void Ring(Vector3 c, float r, BodyPart part, float rz = -1f) { for (var a = 0; a < 16; a++) { var t = a / 16f * MathF.Tau; b.Add(T(c + new Vector3(MathF.Cos(t) * r, 0, MathF.Sin(t) * (rz < 0 ? r : rz))), part); } }
        Bone("hips", 0, .95f, 0); Bone("spine", 0, 1.1f, 0); Bone("chest", 0, 1.3f, 0); Bone("neck", 0, 1.5f, 0); Bone("head", 0, 1.58f, 0);
        foreach (var (side, s) in new[] { ("l", -1f), ("r", 1f) })
        {
            Bone("upper_arm_" + side, .19f * s, 1.42f, 0); Bone("lower_arm_" + side, .21f * s, 1.15f, 0); Bone("hand_" + side, .22f * s, .9f, 0);
            Bone("upper_leg_" + side, .1f * s, .92f, 0); Bone("lower_leg_" + side, .1f * s, .5f, 0); Bone("foot_" + side, .1f * s, .08f, 0);
        }
        for (var y = .85f; y <= 1.48f; y += .03f) Ring(new Vector3(0, y, 0), .16f, y < 1.02f ? BodyPart.Hips : y < 1.2f ? BodyPart.Spine : BodyPart.Chest, .11f);
        for (var y = 1.48f; y < 1.56f; y += .02f) Ring(new Vector3(0, y, 0), .055f, BodyPart.Neck);
        // the head: a ball 0.24 m tall with a nose and two ears
        for (var a = 0; a < 24; a++) for (var c = 1; c < 12; c++) { var t = a / 24f * MathF.Tau; var u = c / 12f * MathF.PI; b.Add(T(new Vector3(MathF.Sin(u) * MathF.Cos(t) * .085f, 1.68f + MathF.Cos(u) * .12f, MathF.Sin(u) * MathF.Sin(t) * .1f)), BodyPart.Head); }
        for (var k = 0; k < 6; k++) b.Add(T(new Vector3((k % 3 - 1) * .008f, 1.66f + k / 3 * .01f, .125f)), BodyPart.Head);
        foreach (var s in new[] { -1f, 1f }) for (var k = 0; k < 8; k++) b.Add(T(new Vector3(s * (.098f + k % 2 * .006f), 1.67f + k * .006f, -.005f)), BodyPart.Head);
        foreach (var (side, s) in new[] { ("l", -1f), ("r", 1f) })
        {
            var left = side == "l";
            for (var y = 1.4f; y > 1.17f; y -= .03f) Ring(new Vector3(.2f * s, y, 0), .045f, left ? BodyPart.UpperArmL : BodyPart.UpperArmR);
            for (var y = 1.14f; y > .93f; y -= .03f) Ring(new Vector3(.215f * s, y, 0), .037f, left ? BodyPart.LowerArmL : BodyPart.LowerArmR);
            for (var y = .9f; y > .52f; y -= .03f) Ring(new Vector3(.1f * s, y, 0), .075f, left ? BodyPart.UpperLegL : BodyPart.UpperLegR);
            for (var y = .49f; y > .1f; y -= .03f) Ring(new Vector3(.1f * s, y, 0), .05f, left ? BodyPart.LowerLegL : BodyPart.LowerLegR);
            for (var z = 0f; z < .2f; z += .02f) for (var x = -.04f; x <= .04f; x += .02f) b.Add(T(new Vector3(.1f * s + x, .03f, z)), left ? BodyPart.FootL : BodyPart.FootR);
        }
        b.Add(T(new Vector3(0, 0, 0)), BodyPart.FootL);
        return b;
    }

    private static (ShapeMesh Mesh, BodyLandmarks Marks, Body Body) Setup(float scale = 1f, Matrix4x4? turn = null)
    {
        var body = MakeBody(scale, turn); var mesh = body.Mesh(); var marks = BodyLandmarks.Find(mesh, body.Bones);
        Assert.NotNull(marks); return (mesh, marks!, body);
    }

    [Fact]
    public void The_frame_of_the_body_is_found_from_its_bones_and_feet()
    {
        var (_, marks, _) = Setup();
        Assert.True(Vector3.Distance(marks.Up, Vector3.UnitY) < 1e-3f); Assert.True(Vector3.Distance(marks.Forward, Vector3.UnitZ) < 1e-3f); Assert.True(Vector3.Distance(marks.Right, Vector3.UnitX) < 1e-3f);
        Assert.InRange(marks.Height, 1.75f, 1.85f);
        Assert.True(marks.Has("nose") && marks.Has("ear_l") && marks.Has("ear_r") && marks.Has("eye_l") && marks.Has("mouth") && marks.Has("chin"));
        Assert.True(marks.Points["ear_l"].X < 0 && marks.Points["ear_r"].X > 0, "the left ear is on the left");
        Assert.True(marks.Points["nose"].Z > marks.Points["head_centre"].Z, "the nose is in front");
    }

    [Fact]
    public void The_belly_grows_forward_and_only_in_front()
    {
        var (mesh, marks, _) = Setup(); var field = ShapeFields.Compute("belly", mesh, marks)!;
        Assert.NotEmpty(field.Indices);
        for (var k = 0; k < field.Count; k++)
        {
            var p = mesh.Positions[field.Indices[k]]; var d = field.Deltas[k];
            Assert.True(p.Z > -.02f, "a vertex on the back moved: " + p);
            Assert.True(d.Z >= -1e-5f, "the belly moved a vertex backwards");
        }
        Assert.True(field.Deltas.Max(d => d.Z) > .05f, "the belly grows several centimetres");
    }

    [Fact]
    public void A_region_reaches_only_the_parts_it_names()
    {
        var (mesh, marks, body) = Setup();
        var hips = ShapeFields.Compute("hips", mesh, marks)!;
        Assert.DoesNotContain(hips.Indices, i => body.Owner[i] is BodyPart.LowerArmL or BodyPart.LowerArmR or BodyPart.HandL or BodyPart.HandR);
        var ears = ShapeFields.Compute("earSize", mesh, marks)!;
        Assert.All(ears.Indices, i => Assert.Equal(BodyPart.Head, body.Owner[i]));
    }

    [Fact]
    public void Sided_regions_mirror_each_other()
    {
        var (mesh, marks, _) = Setup(); var field = ShapeFields.Compute("jawWidth", mesh, marks)!;
        float left = 0, right = 0; for (var k = 0; k < field.Count; k++) { var x = mesh.Positions[field.Indices[k]].X; if (x < 0) left += field.Deltas[k].X; else right += field.Deltas[k].X; }
        Assert.True(left < 0 && right > 0, "a wider jaw moves each side outward");
        Assert.Equal(-left, right, 2);
    }

    [Fact]
    public void Fields_work_the_same_in_any_units_and_facing()
    {
        var (mesh, marks, _) = Setup(); var big = Setup(100f, Matrix4x4.CreateRotationY(MathF.PI / 2f));
        var a = ShapeFields.Compute("noseLength", mesh, marks)!; var b = ShapeFields.Compute("noseLength", big.Mesh, big.Marks)!;
        Assert.Equal(a.Indices, b.Indices);
        for (var k = 0; k < a.Count; k++) Assert.True(Vector3.Distance(Vector3.Transform(a.Deltas[k] * 100f, Matrix4x4.CreateRotationY(MathF.PI / 2f)), b.Deltas[k]) < 1e-2f);
    }

    [Fact]
    public void Applying_is_linear_and_returns_to_rest_at_the_default()
    {
        var (mesh, marks, _) = Setup(); var field = ShapeFields.Compute("thighThickness", mesh, marks)!;
        var result = new Vector3[mesh.Positions.Length];
        ShapeFields.Apply(mesh.Positions, [(field, 0f)], result); Assert.Equal(mesh.Positions, result);
        ShapeFields.Apply(mesh.Positions, [(field, 1f)], result); var i = field.Indices[field.Count / 2];
        Assert.True(Vector3.Distance(result[i], mesh.Positions[i] + field.Deltas[field.Count / 2]) < 1e-6f);
        ShapeFields.Apply(mesh.Positions, [(field, -.5f)], result);
        Assert.True(Vector3.Distance(result[i], mesh.Positions[i] - field.Deltas[field.Count / 2] * .5f) < 1e-6f);
    }

    [Fact]
    public void Every_surface_control_moves_something_on_a_whole_body()
    {
        var (mesh, marks, _) = Setup();
        foreach (var key in ShapeFields.Regions.Keys)
        {
            var field = ShapeFields.Compute(key, mesh, marks);
            Assert.True(field != null && field.Count > 0, key + " found nothing to move on a whole body");
        }
    }

    [Fact]
    public void A_body_without_a_face_says_so_and_its_face_controls_are_left_out()
    {
        var body = MakeBody(); var keep = Enumerable.Range(0, body.Points.Count).Where(i => body.Owner[i] != BodyPart.Head).ToList();
        var parts = new float[keep.Count * ShapeMesh.PartCount]; for (var k = 0; k < keep.Count; k++) parts[k * ShapeMesh.PartCount + (int)body.Owner[keep[k]]] = 1f;
        var mesh = new ShapeMesh { Positions = keep.Select(i => body.Points[i]).ToArray(), Parts = parts };
        var marks = BodyLandmarks.Find(mesh, body.Bones)!; Assert.Contains("face", marks.Missing);
        Assert.Null(ShapeFields.Compute("noseWidth", mesh, marks)); Assert.NotNull(ShapeFields.Compute("belly", mesh, marks));
    }

    [Fact]
    public void BlendShapesAreFoundByTheNamesArtistsUse()
    {
        string[] names = ["Basis", "Body_Fat", "BellyLess", "blendShape.Breast_Size", "Nose Width", "Muscular"];
        Assert.Equal(1, ShapeAdapters.BlendShapeFor("bodyFat", names)); Assert.Equal(3, ShapeAdapters.BlendShapeFor("breast", names)); Assert.Equal(4, ShapeAdapters.BlendShapeFor("noseWidth", names));
        Assert.Equal(5, ShapeAdapters.BlendShapeFor("bodyMuscle", names));
        Assert.Equal(-1, ShapeAdapters.BlendShapeFor("belly", names));   // "BellyLess" lowers it: not taken for the raise
        Assert.Equal(-1, ShapeAdapters.BlendShapeFor("height", names));
        foreach (var key in ShapeAdapters.Aliases.Keys) Assert.NotNull(ShapeCatalog.Find(key));
        foreach (var key in ShapeAdapters.BoneOfControl.Keys) Assert.NotNull(ShapeCatalog.Find(key));
        Assert.All(ShapeCatalog.All.Where(p => p.Effect is ShapeEffect.Bone or ShapeEffect.Offset), p => Assert.True(ShapeAdapters.BoneOfControl.ContainsKey(p.Key), p.Key));
    }

    [Fact]
    public void TheCompatibilityReportSaysWhatEachBodyDoes()
    {
        var all = ShapeAdapters.StandardBones.ToHashSet();
        var man = ShapeAdapters.Report(true, true, all, _ => true, []);
        Assert.Equal(ShapeAdapters.LifeVerseMan, man.Adapter); Assert.Equal(man.Total, man.Shown); Assert.Equal(ShapeCatalog.All.Count, man.Total); Assert.Empty(man.MissingBones);
        // an imported body without hands or feet, whose face could not be read, with its own fat sculpt
        var bones = all.Where(b => !b.StartsWith("hand") && !b.StartsWith("foot")).ToHashSet();
        var imported = ShapeAdapters.Report(true, false, bones, key => ShapeFields.Regions.TryGetValue(key, out var r) && !ShapeCatalog.Find(key)!.Group.Equals("Nariz"), ["Fat"], ["nose"]);
        Assert.Equal(ShapeAdapters.WithBlendShapes, imported.Adapter); Assert.Equal(ShapeRoute.BlendShape, imported.Routes["bodyFat"]);
        Assert.Equal(ShapeRoute.None, imported.Routes["handSize"]); Assert.Equal(ShapeRoute.None, imported.Routes["footSize"]); Assert.Equal(ShapeRoute.Bone, imported.Routes["legs"]); Assert.Equal(ShapeRoute.Offset, imported.Routes["hover"]);
        Assert.Equal(ShapeRoute.None, imported.Routes["noseWidth"]); Assert.Contains("hand_l", imported.MissingBones); Assert.Contains("nose", imported.MissingLandmarks);
        Assert.True(imported.Shown < imported.Total);
        var still = ShapeAdapters.Report(false, false, new HashSet<string>(), _ => false, []);
        Assert.Equal(ShapeAdapters.Static, still.Adapter); Assert.Equal(0, still.Shown);
    }
}
