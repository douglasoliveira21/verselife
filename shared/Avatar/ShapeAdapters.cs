namespace LifeVerse.Shared.Avatar;

/// <summary>How a body takes one control of the shape.</summary>
public enum ShapeRoute { None, Bone, Field, BlendShape, Offset }

/// <summary>
/// What a body can do with the shape, as the compatibility page shows it: which adapter reads it, what each control moves on it, and what was not found. The same item of the inventory serves
/// every body; this is where a body says how much of it shows.
/// </summary>
public sealed class ShapeCompatibility
{
    public string Adapter = "", Detail = "";
    public readonly List<string> Bones = [], MissingBones = [], MissingLandmarks = [], BlendShapes = [];
    public readonly Dictionary<string, ShapeRoute> Routes = new(StringComparer.Ordinal);
    public int Shown => Routes.Values.Count(r => r != ShapeRoute.None);
    public int Total => Routes.Count;
}

/// <summary>
/// The adapters of the shape for bodies that are not the man of LifeVerse. A body made with blend shapes for some controls (the names artists use: "Fat", "Belly", "Breast_Size"…) moves by
/// them instead of a field, which follows the artist's own sculpt; everything else goes through the skeleton and the fields found on the mesh. A body without a skeleton takes nothing.
/// </summary>
public static class ShapeAdapters
{
    public const string LifeVerseMan = "Corpo do LifeVerse", Humanoid = "Esqueleto humano (importado)", WithBlendShapes = "Esqueleto humano com blend shapes", Simple = "Corpo simples", Static = "Malha sem esqueleto";

    /// <summary>The names of blend shapes that do what a control does when raised (compared without case, spaces, dashes or underscores).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Aliases = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["bodyFat"] = ["fat", "bodyfat", "weight", "heavy", "chubby"], ["bodyMuscle"] = ["muscle", "muscular", "bodymuscle", "muscles"], ["bodyThickness"] = ["thick", "bodythickness", "wide"],
        ["breast"] = ["breast", "breasts", "breastsize", "bust", "chestsize"], ["belly"] = ["belly", "stomach", "gut", "bellysize"], ["buttSize"] = ["butt", "buttsize", "glutes", "bottom"],
        ["loveHandles"] = ["lovehandles"], ["waist"] = ["waist", "waistwidth"], ["hips"] = ["hips", "hipwidth", "hipswidth"], ["saddleBags"] = ["saddlebags"],
        ["neckThickness"] = ["neckthickness", "neckwidth"], ["torsoMuscle"] = ["torsomuscle", "abs", "pecs"], ["legMuscle"] = ["legmuscle", "legmuscles"],
        ["thighThickness"] = ["thighs", "thighthickness", "thighsize"], ["calfThickness"] = ["calves", "calfthickness"], ["upperArmThickness"] = ["upperarm", "biceps", "armthickness"],
        ["noseWidth"] = ["nosewidth"], ["noseLength"] = ["noselength"], ["lipThickness"] = ["lipthickness", "lips", "lipsize"], ["mouthWidth"] = ["mouthwidth"], ["chinSize"] = ["chin", "chinsize"],
        ["jawWidth"] = ["jawwidth"], ["earSize"] = ["ears", "earsize"], ["eyeScale"] = ["eyesize", "eyescale"], ["cheekbones"] = ["cheekbones", "cheeks"], ["eyeOpening"] = ["eyeopen", "eyeopening"],
    };

    /// <summary>The standard bone each bone control moves (a body without it does not show the control). Height and hover move the whole body.</summary>
    public static readonly IReadOnlyDictionary<string, string?> BoneOfControl = new Dictionary<string, string?>(StringComparer.Ordinal)
    {
        ["height"] = null, ["hover"] = null, ["neckLength"] = "head", ["head"] = "head", ["torsoLength"] = "chest", ["shoulder"] = "upper_arm_l", ["torso"] = "chest",
        ["arms"] = "upper_arm_l", ["handSize"] = "hand_l", ["legs"] = "upper_leg_l", ["footSize"] = "foot_l",
    };

    /// <summary>The standard bones a humanoid body is read by (what the compatibility page lists as missing).</summary>
    public static readonly string[] StandardBones = ["hips", "spine", "chest", "neck", "head", "upper_arm_l", "lower_arm_l", "hand_l", "upper_arm_r", "lower_arm_r", "hand_r", "upper_leg_l", "lower_leg_l", "foot_l", "upper_leg_r", "lower_leg_r", "foot_r"];

    /// <summary>
    /// The compatibility of a body with the shape, from what was read on it: <paramref name="bones"/> the standard bones found, <paramref name="fields"/> whether a surface control moves
    /// some vertex of the body, <paramref name="blendShapes"/> the names of the body's blend shapes, <paramref name="lifeVerseMan"/> the man of LifeVerse, <paramref name="skinned"/> whether
    /// the body has a skeleton at all, <paramref name="landmarksMissing"/> the places of the body that could not be found.
    /// </summary>
    public static ShapeCompatibility Report(bool skinned, bool lifeVerseMan, ICollection<string> bones, Func<string, bool> fields, IReadOnlyList<string> blendShapes, IEnumerable<string>? landmarksMissing = null)
    {
        var report = new ShapeCompatibility();
        foreach (var name in blendShapes) report.BlendShapes.Add(name);
        report.Bones.AddRange(StandardBones.Where(bones.Contains)); report.MissingBones.AddRange(StandardBones.Where(b => !bones.Contains(b)));
        if (landmarksMissing != null) report.MissingLandmarks.AddRange(landmarksMissing);
        var withBlend = false;
        foreach (var p in ShapeCatalog.All)
        {
            ShapeRoute route;
            if (!skinned) route = ShapeRoute.None;
            else if (p.Effect == ShapeEffect.Offset) route = ShapeRoute.Offset;
            else if (p.Effect == ShapeEffect.Bone) route = !BoneOfControl.TryGetValue(p.Key, out var bone) || bone == null || bones.Contains(bone) ? ShapeRoute.Bone : ShapeRoute.None;
            else if (BlendShapeFor(p.Key, blendShapes) >= 0) { route = ShapeRoute.BlendShape; withBlend = true; }
            else route = fields(p.Key) ? ShapeRoute.Field : p.Effect == ShapeEffect.Both ? ShapeRoute.Bone : ShapeRoute.None;
            report.Routes[p.Key] = route;
        }
        report.Adapter = !skinned ? Static : lifeVerseMan ? LifeVerseMan : withBlend ? WithBlendShapes : Humanoid;
        report.Detail = !skinned ? "Sem esqueleto, a forma não muda este corpo; ele aparece como foi enviado."
            : lifeVerseMan ? "O corpo para o qual a forma foi feita: todos os controles agem nele."
            : withBlend ? "Os controles com blend shape do próprio corpo usam a escultura do artista para crescer; para diminuir e os demais, o esqueleto e os campos calculados na malha."
            : "Os controles agem pelo esqueleto e por campos calculados na malha a partir das marcas encontradas. O resultado depende de como o corpo foi modelado.";
        return report;
    }

    private static string Plain(string name) => new string((name ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>
    /// The blend shape of a mesh that raises a control (its index), or −1. A name ending in a side or a minus ("Fat_Neg", "BellyLess") is not taken for the raise: those lower it, and the
    /// lowering then goes through the field.
    /// </summary>
    public static int BlendShapeFor(string key, IReadOnlyList<string> names)
    {
        if (!Aliases.TryGetValue(key, out var aliases)) return -1;
        for (var i = 0; i < names.Count; i++)
        {
            var n = Plain(names[i]); foreach (var prefix in new[] { "blendshape", "shape", "body", "morph" }) if (n.StartsWith(prefix, StringComparison.Ordinal) && n.Length > prefix.Length && aliases.Any(a => n[prefix.Length..] == a)) n = n[prefix.Length..];
            if (aliases.Contains(n)) return i;
        }
        return -1;
    }
}
