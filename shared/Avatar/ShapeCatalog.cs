using System.Globalization;

namespace LifeVerse.Shared.Avatar;

/// <summary>How a parameter of the shape changes the body: by the size of the bones, by moving the surface of a region, or both.</summary>
public enum ShapeEffect { Bone, Surface, Both, Offset }

/// <summary>
/// One control of "Editar forma". <see cref="Key"/> is the name it is saved under (in <c>bodySettingsJson</c> when <see cref="Body"/>, otherwise in <c>faceSettingsJson</c>), with the limits of
/// <see cref="Range"/>. The 14 controls the game had before keep their keys and their factors around 1; the new ones go from 0 to 100 like the Second Life sliders. <see cref="Shown"/> turns any of
/// them into the 0 to 100 the editor shows.
/// </summary>
public sealed record ShapeParameter(string Key, string Group, string Label, string SecondLife, AvatarRules.Range Range, ShapeEffect Effect, bool Body, string Low = "", string High = "")
{
    /// <summary>The value the editor shows (0 to 100) for a saved value.</summary>
    public float Shown(float value) => Range.Max - Range.Min <= 0f ? 0f : Math.Clamp((value - Range.Min) / (Range.Max - Range.Min), 0f, 1f) * 100f;

    /// <summary>The saved value for what the editor shows (0 to 100).</summary>
    public float Saved(float shown) => Range.Min + Math.Clamp(shown, 0f, 100f) / 100f * (Range.Max - Range.Min);

    /// <summary>How far from the default, from −1 (the lowest) through 0 (the default) to 1 (the highest): what the effects are scaled by.</summary>
    public float Strength(float value)
    {
        var v = Math.Clamp(value, Range.Min, Range.Max);
        if (v >= Range.Default) return Range.Max - Range.Default <= 0f ? 0f : (v - Range.Default) / (Range.Max - Range.Default);
        return Range.Default - Range.Min <= 0f ? 0f : (v - Range.Default) / (Range.Default - Range.Min);
    }
}

/// <summary>
/// The controls of the shape, grouped as the Edit Shape of Second Life (Corpo, Cabeça, Olhos, Orelhas, Nariz, Boca, Queixo, Tronco, Braços, Pernas). Every one of them changes the body
/// (the bones, the surface of a region, or where the body floats): there is no control that only changes a number. A body that cannot do one (a simple body made of shapes, an imported
/// body where a region was not found) says so through its adapter, and the editor shows it as "sem efeito neste corpo".
/// </summary>
public static class ShapeCatalog
{
    public static readonly string[] Groups = ["Corpo", "Cabeça", "Olhos", "Orelhas", "Nariz", "Boca", "Queixo", "Tronco", "Braços", "Pernas"];

    private static AvatarRules.Range Pct(float @default = 50f) => new(0f, 100f, @default);
    private static ShapeParameter B(string key, string group, string label, string sl, ShapeEffect effect, string low, string high, float @default = 50f) => new(key, group, label, sl, Pct(@default), effect, true, low, high);
    private static ShapeParameter F(string key, string group, string label, string sl, ShapeEffect effect, string low, string high, float @default = 50f) => new(key, group, label, sl, Pct(@default), effect, false, low, high);
    private static ShapeParameter OldB(string key, string group, string label, string sl, ShapeEffect effect, string low, string high) => new(key, group, label, sl, AvatarRules.BodyRanges[key], effect, true, low, high);
    private static ShapeParameter OldF(string key, string group, string label, string sl, ShapeEffect effect, string low, string high) => new(key, group, label, sl, AvatarRules.FaceRanges[key], effect, false, low, high);

    public static readonly IReadOnlyList<ShapeParameter> All =
    [
        // Corpo (Body)
        OldB("height", "Corpo", "Altura", "Height", ShapeEffect.Bone, "Baixo", "Alto"),
        B("bodyThickness", "Corpo", "Espessura do corpo", "Body Thickness", ShapeEffect.Surface, "Fino", "Encorpado"),
        B("bodyFat", "Corpo", "Gordura", "Body Fat", ShapeEffect.Surface, "Pouca", "Muita", 0),
        B("bodyMuscle", "Corpo", "Músculos", "Body Muscle", ShapeEffect.Surface, "Pouco", "Muito"),
        B("neckLength", "Corpo", "Comprimento do pescoço", "Neck Length", ShapeEffect.Bone, "Curto", "Longo"),
        B("neckThickness", "Corpo", "Espessura do pescoço", "Neck Thickness", ShapeEffect.Surface, "Fino", "Grosso"),
        B("hover", "Corpo", "Altura sobre o chão", "Hover", ShapeEffect.Offset, "Mais baixo", "Mais alto"),
        // Cabeça (Head)
        OldB("head", "Cabeça", "Tamanho da cabeça", "Head Size", ShapeEffect.Bone, "Pequena", "Grande"),
        F("headStretch", "Cabeça", "Esticar a cabeça", "Head Stretch", ShapeEffect.Surface, "Achatada", "Alongada"),
        OldF("headWidth", "Cabeça", "Largura da cabeça", "Head Width", ShapeEffect.Surface, "Estreita", "Larga"),
        F("headShape", "Cabeça", "Formato da cabeça", "Head Shape", ShapeEffect.Surface, "Redonda", "Quadrada"),
        F("foreheadAngle", "Cabeça", "Inclinação da testa", "Forehead Angle", ShapeEffect.Surface, "Reta", "Inclinada"),
        OldF("browHeight", "Cabeça", "Altura da sobrancelha", "Brow Height", ShapeEffect.Surface, "Baixa", "Alta"),
        F("browSize", "Cabeça", "Projeção da sobrancelha", "Brow Size", ShapeEffect.Surface, "Pouca", "Muita"),
        F("cheekbones", "Cabeça", "Maçãs do rosto", "Cheek Bones", ShapeEffect.Surface, "Baixas", "Altas"),
        // Olhos (Eyes)
        OldF("eyeScale", "Olhos", "Tamanho dos olhos", "Eye Size", ShapeEffect.Surface, "Pequenos", "Grandes"),
        OldF("eyeSpacing", "Olhos", "Distância entre os olhos", "Eye Spacing", ShapeEffect.Surface, "Juntos", "Separados"),
        F("eyeDepth", "Olhos", "Profundidade dos olhos", "Eye Depth", ShapeEffect.Surface, "Saltados", "Fundos"),
        F("eyeOpening", "Olhos", "Abertura dos olhos", "Eye Opening", ShapeEffect.Surface, "Estreitos", "Abertos"),
        F("eyeAngle", "Olhos", "Inclinação dos olhos", "Eye Angle", ShapeEffect.Surface, "Para baixo", "Para cima"),
        F("eyeHeight", "Olhos", "Altura dos olhos", "Eye Height", ShapeEffect.Surface, "Baixos", "Altos"),
        // Orelhas (Ears)
        F("earSize", "Orelhas", "Tamanho das orelhas", "Ear Size", ShapeEffect.Surface, "Pequenas", "Grandes"),
        F("earAngle", "Orelhas", "Ângulo das orelhas", "Ear Angle", ShapeEffect.Surface, "Rentes", "De abano"),
        F("earTip", "Orelhas", "Ponta das orelhas", "Attached Earlobes / Ear Tips", ShapeEffect.Surface, "Redonda", "Pontuda"),
        F("earHeight", "Orelhas", "Posição das orelhas", "Ear Position", ShapeEffect.Surface, "Baixas", "Altas"),
        // Nariz (Nose)
        OldF("noseSize", "Nariz", "Tamanho do nariz", "Nose Size", ShapeEffect.Surface, "Pequeno", "Grande"),
        F("noseWidth", "Nariz", "Largura do nariz", "Nose Width", ShapeEffect.Surface, "Fino", "Largo"),
        F("noseLength", "Nariz", "Projeção do nariz", "Nostril / Nose Length", ShapeEffect.Surface, "Curto", "Comprido"),
        F("noseBridge", "Nariz", "Ponte do nariz", "Bridge", ShapeEffect.Surface, "Baixa", "Alta"),
        F("noseTip", "Nariz", "Ponta do nariz", "Nose Tip Shape", ShapeEffect.Surface, "Fina", "Arredondada"),
        F("noseHeight", "Nariz", "Posição do nariz", "Upturned / Nose Position", ShapeEffect.Surface, "Para baixo", "Para cima"),
        // Boca (Mouth)
        OldF("mouthWidth", "Boca", "Largura da boca", "Lip Width", ShapeEffect.Surface, "Estreita", "Larga"),
        F("lipThickness", "Boca", "Volume dos lábios", "Lip Fullness", ShapeEffect.Surface, "Finos", "Cheios"),
        F("mouthHeight", "Boca", "Posição da boca", "Mouth Position", ShapeEffect.Surface, "Baixa", "Alta"),
        F("lipPout", "Boca", "Projeção dos lábios", "Lip Shape / Pout", ShapeEffect.Surface, "Para dentro", "Para fora"),
        F("mouthCorners", "Boca", "Cantos da boca", "Mouth Corner", ShapeEffect.Surface, "Para baixo", "Para cima"),
        // Queixo (Chin)
        F("chinSize", "Queixo", "Tamanho do queixo", "Chin Size", ShapeEffect.Surface, "Pequeno", "Grande"),
        F("chinDepth", "Queixo", "Projeção do queixo", "Chin Depth", ShapeEffect.Surface, "Para trás", "Para frente"),
        OldF("jawWidth", "Queixo", "Largura da mandíbula", "Jaw Width", ShapeEffect.Surface, "Estreita", "Larga"),
        F("jawAngle", "Queixo", "Ângulo da mandíbula", "Jaw Angle", ShapeEffect.Surface, "Suave", "Marcado"),
        F("jawShape", "Queixo", "Formato do queixo", "Jaw Shape", ShapeEffect.Surface, "Pontudo", "Quadrado"),
        // Tronco (Torso)
        B("torsoLength", "Tronco", "Comprimento do tronco", "Torso Length", ShapeEffect.Bone, "Curto", "Longo"),
        OldB("shoulder", "Tronco", "Largura dos ombros", "Shoulders", ShapeEffect.Bone, "Estreitos", "Largos"),
        B("shoulderHeight", "Tronco", "Altura dos ombros", "Shoulder Height", ShapeEffect.Surface, "Caídos", "Erguidos"),
        OldB("torso", "Tronco", "Largura do peito", "Chest", ShapeEffect.Bone, "Estreito", "Largo"),
        B("breast", "Tronco", "Seios", "Breast Size", ShapeEffect.Surface, "Pequenos", "Grandes"),
        B("belly", "Tronco", "Barriga", "Belly Size", ShapeEffect.Surface, "Reta", "Grande", 0),
        B("torsoMuscle", "Tronco", "Músculos do tronco", "Torso Muscles", ShapeEffect.Surface, "Poucos", "Muitos"),
        B("loveHandles", "Tronco", "Pneuzinhos", "Love Handles", ShapeEffect.Surface, "Nenhum", "Muitos", 0),
        B("waist", "Tronco", "Cintura", "Waist", ShapeEffect.Surface, "Fina", "Larga"),
        OldB("hips", "Tronco", "Largura do quadril", "Hip Width", ShapeEffect.Surface, "Estreito", "Largo"),
        // Braços (Arms)
        OldB("arms", "Braços", "Comprimento dos braços", "Arm Length", ShapeEffect.Bone, "Curtos", "Longos"),
        B("upperArmThickness", "Braços", "Espessura do braço", "Upper Arm Thickness", ShapeEffect.Surface, "Fino", "Grosso"),
        B("forearmThickness", "Braços", "Espessura do antebraço", "Forearm Thickness", ShapeEffect.Surface, "Fino", "Grosso"),
        B("wristWidth", "Braços", "Largura dos pulsos", "Wrist Width", ShapeEffect.Surface, "Finos", "Largos"),
        B("handSize", "Braços", "Tamanho das mãos", "Hand Size", ShapeEffect.Bone, "Pequenas", "Grandes"),
        // Pernas (Legs)
        OldB("legs", "Pernas", "Comprimento das pernas", "Leg Length", ShapeEffect.Bone, "Curtas", "Longas"),
        B("thighThickness", "Pernas", "Espessura das coxas", "Thigh Thickness", ShapeEffect.Surface, "Finas", "Grossas"),
        B("legMuscle", "Pernas", "Músculos das pernas", "Leg Muscles", ShapeEffect.Surface, "Poucos", "Muitos"),
        B("calfThickness", "Pernas", "Espessura das panturrilhas", "Calf Thickness", ShapeEffect.Surface, "Finas", "Grossas"),
        B("buttSize", "Pernas", "Nádegas", "Butt Size", ShapeEffect.Surface, "Pequenas", "Grandes"),
        B("saddleBags", "Pernas", "Culote", "Saddle Bags", ShapeEffect.Surface, "Nenhum", "Muito", 0),
        B("kneeAngle", "Pernas", "Ângulo dos joelhos", "Knee Angle", ShapeEffect.Surface, "Para dentro", "Para fora"),
        B("footSize", "Pernas", "Tamanho dos pés", "Foot Size", ShapeEffect.Bone, "Pequenos", "Grandes"),
        B("footWidth", "Pernas", "Largura dos pés", "Foot Width", ShapeEffect.Surface, "Finos", "Largos"),
    ];

    private static readonly Dictionary<string, ShapeParameter> ByKey = All.ToDictionary(p => p.Key, StringComparer.Ordinal);

    public static ShapeParameter? Find(string key) => key != null && ByKey.TryGetValue(key, out var p) ? p : null;

    public static IEnumerable<ShapeParameter> InGroup(string group) => All.Where(p => p.Group == group);

    /// <summary>The value of a control in a shape (the body sliders and the face sliders together), its default when missing.</summary>
    public static float ValueOf(IReadOnlyDictionary<string, float>? body, IReadOnlyDictionary<string, float>? face, ShapeParameter p)
    {
        var source = p.Body ? body : face;
        return source != null && source.TryGetValue(p.Key, out var v) && float.IsFinite(v) ? Math.Clamp(v, p.Range.Min, p.Range.Max) : p.Range.Default;
    }

    /// <summary>The strength (−1 to 1) of every control of a shape that is not at its default.</summary>
    public static Dictionary<string, float> Strengths(IReadOnlyDictionary<string, float>? body, IReadOnlyDictionary<string, float>? face)
    {
        var result = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var p in All) { var s = p.Strength(ValueOf(body, face, p)); if (Math.Abs(s) > 1e-4f) result[p.Key] = s; }
        return result;
    }

    /// <summary>The number shown next to a slider.</summary>
    public static string Number(float shown) => Math.Round(shown).ToString("0", CultureInfo.InvariantCulture);
}
