using System;
using System.Collections.Generic;
using System.Linq;
using LifeVerse.Shared.Avatar;
using UnityEngine;
using N = System.Numerics;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The surface controls of the shape (fat, belly, breast, nose, ears, jaw… everything <see cref="ShapeFields"/> knows) on a body with a skeleton and on the clothes bound to it.
    /// Every skinned mesh is read once at rest in the space of the body (the bind poses and where the bones rest), the landmarks come from the body's own meshes, and each control
    /// becomes a field of displacements kept in a cache shared by everybody wearing the same mesh (the man of LifeVerse is one import for all). A person whose shape is the default
    /// keeps the shared mesh; the first control away from the default gives them their own copy, where only the vertices are rewritten (normals, UVs, weights, materials and the
    /// hierarchy stay as imported). Changes are gathered and applied once per frame, so dragging a slider never rebuilds more than that.
    /// </summary>
    public sealed class ShapeDeformer : MonoBehaviour
    {
        private sealed class Target
        {
            public SkinnedMeshRenderer Renderer; public Mesh Original, Copy; public bool Body, OwnMesh;   // OwnMesh: a garment's mesh, this person's alone (written in place)
            public Vector3[] Rest, Work; public Matrix4x4[] ToMesh;   // per vertex: from the body's space back to the mesh (the dominant bone)
            public ShapeMesh Shape;   // positions in the body's space, parts by standard bone
            public readonly Dictionary<string, ShapeFields.Field> Fields = new Dictionary<string, ShapeFields.Field>();
            public readonly Dictionary<string, int> Blend = new Dictionary<string, int>();   // control → the body's own blend shape that raises it
        }

        private static readonly Dictionary<(Mesh Mesh, string Key), ShapeFields.Field> SharedFields = new Dictionary<(Mesh, string), ShapeFields.Field>();
        private static readonly Dictionary<string, BodyPart> PartOf = new Dictionary<string, BodyPart>
        {
            ["hips"] = BodyPart.Hips, ["spine"] = BodyPart.Spine, ["chest"] = BodyPart.Chest, ["neck"] = BodyPart.Neck, ["head"] = BodyPart.Head,
            ["upper_arm_l"] = BodyPart.UpperArmL, ["lower_arm_l"] = BodyPart.LowerArmL, ["hand_l"] = BodyPart.HandL, ["upper_arm_r"] = BodyPart.UpperArmR, ["lower_arm_r"] = BodyPart.LowerArmR, ["hand_r"] = BodyPart.HandR,
            ["upper_leg_l"] = BodyPart.UpperLegL, ["lower_leg_l"] = BodyPart.LowerLegL, ["foot_l"] = BodyPart.FootL, ["upper_leg_r"] = BodyPart.UpperLegR, ["lower_leg_r"] = BodyPart.LowerLegR, ["foot_r"] = BodyPart.FootR,
        };

        private SkeletalBody _body; private readonly List<Target> _targets = new List<Target>(); private BodyLandmarks _marks; private bool _dirty, _scanned;
        private Dictionary<string, float> _strengths = new Dictionary<string, float>();

        /// <summary>The landmarks found on this body (null until the body was read, or when it has no head or feet).</summary>
        public BodyLandmarks Landmarks { get { Scan(); return _marks; } }
        /// <summary>How many meshes the shape reaches (the body's and the clothes').</summary>
        public int Meshes => _targets.Count;
        /// <summary>How many of them have their own copy now (a shape away from the default).</summary>
        public int Copies => _targets.Count(t => t.Copy != null);
        /// <summary>Times the vertices were rewritten (for the tests: dragging a slider for a while is one rewrite per frame).</summary>
        public int Rewrites { get; private set; }

        public static ShapeDeformer For(SkeletalBody body)
        {
            var deformer = body.GetComponent<ShapeDeformer>(); if (deformer == null) { deformer = body.gameObject.AddComponent<ShapeDeformer>(); deformer._body = body; }
            return deformer;
        }

        /// <summary>The strengths of the surface controls (−1 to 1, from <see cref="ShapeCatalog.Strengths"/>); applied at the end of the frame.</summary>
        public void Set(Dictionary<string, float> strengths)
        {
            var surface = new Dictionary<string, float>(); foreach (var kv in strengths) if (ShapeFields.Regions.ContainsKey(kv.Key)) surface[kv.Key] = kv.Value;
            if (Same(surface, _strengths)) return; _strengths = surface; _dirty = true;
        }

        /// <summary>Reads the clothes again (after the wardrobe bound new ones) and puts the shape on them.</summary>
        public void Rescan() { _scanned = false; _dirty = true; }

        /// <summary>
        /// Whether this body can show a control: false for a region that could not be placed on it (a face that was not found, an imported body without feet…). Bone controls are
        /// always shown on a body with a skeleton.
        /// </summary>
        public bool CanShow(string key)
        {
            if (!ShapeFields.Regions.ContainsKey(key)) return true;
            Scan(); if (_marks == null) return false;
            foreach (var t in _targets) if (t.Body && (t.Blend.ContainsKey(key) || FieldOf(t, key) is { Count: > 0 })) return true;   // the skin, the eyes, the teeth… any part of the body it moves
            return false;
        }

        /// <summary>
        /// What this body does with each control and why (the compatibility page). <paramref name="lifeVerseMan"/>: the body is the man of LifeVerse, for whom the shape was made.
        /// </summary>
        public ShapeCompatibility Compatibility(bool lifeVerseMan)
        {
            Scan(); var bones = new HashSet<string>(ShapeAdapters.StandardBones.Where(b => _body != null && _body.HasBone(b)));
            var blend = new List<string>(); foreach (var t in _targets.Where(t => t.Body)) { var m = t.Original; for (var i = 0; i < m.blendShapeCount; i++) blend.Add(m.GetBlendShapeName(i)); }
            var report = ShapeAdapters.Report(_targets.Any(t => t.Body), lifeVerseMan, bones, key => _marks != null && _targets.Any(t => t.Body && FieldOf(t, key) is { Count: > 0 }), blend, _marks?.Missing);
            return report;
        }

        /// <summary>Applies now what is pending (the game does it in LateUpdate; the tests call it).</summary>
        public void ApplyNow() { _dirty = false; Apply(); }

        private void LateUpdate() { if (_dirty) ApplyNow(); }

        private static bool Same(Dictionary<string, float> a, Dictionary<string, float> b)
        {
            if (a.Count != b.Count) return false; foreach (var kv in a) if (!b.TryGetValue(kv.Key, out var v) || Mathf.Abs(v - kv.Value) > 1e-4f) return false; return true;
        }

        private void Apply()
        {
            Scan(); if (_marks == null) return;
            foreach (var t in _targets)
            {
                if (t.Renderer == null) continue;
                var active = new List<(ShapeFields.Field, float)>();
                // a control with the body's own blend shape grows by it (the artist's sculpt); shrinking still goes through the field
                foreach (var kv in t.Blend) { var s = _strengths.TryGetValue(kv.Key, out var v) ? v : 0f; t.Renderer.SetBlendShapeWeight(kv.Value, Mathf.Max(0f, s) * 100f); }
                foreach (var kv in _strengths)
                {
                    if (Mathf.Abs(kv.Value) < 1e-4f || (kv.Value > 0f && t.Blend.ContainsKey(kv.Key))) continue;
                    var f = FieldOf(t, kv.Key); if (f != null && f.Count > 0) active.Add((f, kv.Value));
                }
                // the mesh shown may be a copy of this person's own already: the body without the skin under the clothes (SkeletalBody.HideUnder), a garment bound to this body
                var shown = t.Renderer.sharedMesh; var ownShown = shown != null && shown != t.Original && shown != t.Copy && shown.vertexCount == t.Rest.Length;
                if (active.Count == 0)
                {
                    if (ownShown || (t.OwnMesh && shown == t.Original)) { shown.SetVertices(t.Rest); shown.RecalculateBounds(); }
                    if (t.Copy != null && shown == t.Copy) { t.Renderer.sharedMesh = t.Original; Gone(t.Copy); t.Copy = null; }
                    else if (t.Copy != null) { t.Copy.SetVertices(t.Rest); t.Copy.RecalculateBounds(); }
                    continue;
                }
                if (t.Copy == null && !ownShown && !t.OwnMesh) { t.Copy = Instantiate(t.Original); t.Copy.name = t.Original.name + " (forma)"; t.Copy.MarkDynamic(); t.Renderer.sharedMesh = t.Copy; shown = t.Copy; }
                Array.Copy(t.Rest, t.Work, t.Rest.Length);
                foreach (var (field, strength) in active) for (var k = 0; k < field.Indices.Length; k++) { var d = field.Deltas[k]; t.Work[field.Indices[k]] += new Vector3(d.X, d.Y, d.Z) * strength; }
                if (t.Copy != null) { t.Copy.SetVertices(t.Work); t.Copy.RecalculateBounds(); }
                if (t.OwnMesh && shown == t.Original) { shown.SetVertices(t.Work); shown.RecalculateBounds(); }
                if (ownShown) { shown.SetVertices(t.Work); shown.RecalculateBounds(); }
            }
            Rewrites++;
        }

        private ShapeFields.Field FieldOf(Target t, string key)
        {
            if (t.Fields.TryGetValue(key, out var known)) return known;
            var shared = t.Body ? (t.Original, key) : default;
            if (t.Body && SharedFields.TryGetValue(shared, out var cached)) { t.Fields[key] = cached; return cached; }
            var field = ShapeFields.Compute(key, t.Shape, _marks);
            if (field != null)
                for (var k = 0; k < field.Count; k++)   // from the body's space back to the mesh's
                {
                    var d = field.Deltas[k]; var m = t.ToMesh[field.Indices[k]].MultiplyVector(new Vector3(d.X, d.Y, d.Z)); field.Deltas[k] = new N.Vector3(m.x, m.y, m.z);
                }
            t.Fields[key] = field; if (t.Body) { if (SharedFields.Count > 4096) SharedFields.Clear(); SharedFields[shared] = field; }
            return field;
        }

        // ---- reading the meshes ----

        private void Scan()
        {
            if (_scanned) return; _scanned = true; if (_body == null) _body = GetComponent<SkeletalBody>(); if (_body == null) return;
            var keep = _targets.Where(t => t.Renderer != null).ToDictionary(t => t.Renderer);
            var root = _body.transform.parent != null ? _body.transform.parent : _body.transform;
            var found = new List<Target>();
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (keep.TryGetValue(renderer, out var old)) { found.Add(old); continue; }
                var bodyOwn = _body.IsOwnPart(renderer);
                var mesh = bodyOwn ? _body.BareMeshOf(renderer) : renderer.sharedMesh; if (mesh == null || !mesh.isReadable || renderer.bones == null || renderer.bones.Length == 0) continue;
                if (!bodyOwn && !renderer.bones.Any(b => b != null && b.IsChildOf(_body.Content))) continue;   // only what is bound to this body
                var target = Read(renderer, mesh, bodyOwn); if (target != null) found.Add(target);
            }
            foreach (var gone in _targets.Where(t => !found.Contains(t))) if (gone.Copy != null) { if (gone.Renderer != null && gone.Renderer.sharedMesh == gone.Copy) gone.Renderer.sharedMesh = gone.Original; Gone(gone.Copy); }
            _targets.Clear(); _targets.AddRange(found);
            if (_marks == null)
            {
                var bodies = _targets.Where(t => t.Body).ToList(); if (bodies.Count == 0) return;
                var positions = bodies.SelectMany(t => t.Shape.Positions).ToArray(); var parts = bodies.SelectMany(t => t.Shape.Parts).ToArray();
                var bones = new Dictionary<string, N.Vector3>(); foreach (var name in PartOf.Keys) if (_body.RestPoint(name, out var at)) bones[name] = new N.Vector3(at.x, at.y, at.z);
                var extra = new Dictionary<string, N.Vector3>(); foreach (var (side, at) in _body.EyePoints()) extra["eye_" + side] = new N.Vector3(at.x, at.y, at.z);
                _marks = BodyLandmarks.Find(new ShapeMesh { Positions = positions, Parts = parts }, bones, extra);
            }
        }

        private Target Read(SkinnedMeshRenderer renderer, Mesh mesh, bool body)
        {
            var original = mesh; if (original.name.EndsWith(" (forma)", StringComparison.Ordinal)) return null;
            var vertices = mesh.vertices; var bindposes = mesh.bindposes; var bones = renderer.bones; var count = vertices.Length; if (count == 0 || bindposes.Length != bones.Length) return null;
            // each bone: where it rests in the body's space, and the standard part it belongs to
            var rest = new Matrix4x4[bones.Length]; var part = new int[bones.Length];
            for (var b = 0; b < bones.Length; b++)
            {
                rest[b] = (bones[b] != null && _body.RestOf(bones[b], out var inContent) ? inContent : Matrix4x4.identity) * bindposes[b];
                part[b] = -1; for (var up = bones[b]; up != null && up != _body.Content; up = up.parent) { var standard = BoneMapper.Map(up.name); if (standard != null && PartOf.TryGetValue(standard, out var p)) { part[b] = (int)p; break; } }
            }
            var weights = mesh.GetAllBoneWeights(); var perVertex = mesh.GetBonesPerVertex();
            var positions = new N.Vector3[count]; var parts = new float[count * ShapeMesh.PartCount]; var toMesh = new Matrix4x4[count];
            var cursor = 0;
            for (var i = 0; i < count; i++)
            {
                var n = perVertex.Length == count ? perVertex[i] : 0; var at = Vector3.zero; var total = 0f; var best = -1; var bestWeight = -1f;
                for (var k = 0; k < n; k++)
                {
                    var w = weights[cursor + k]; if (w.boneIndex < 0 || w.boneIndex >= bones.Length) continue;
                    at += rest[w.boneIndex].MultiplyPoint3x4(vertices[i]) * w.weight; total += w.weight;
                    if (part[w.boneIndex] >= 0) parts[i * ShapeMesh.PartCount + part[w.boneIndex]] += w.weight;
                    if (w.weight > bestWeight) { bestWeight = w.weight; best = w.boneIndex; }
                }
                cursor += n;
                if (total <= 1e-5f || best < 0) { at = vertices[i]; toMesh[i] = Matrix4x4.identity; } else { at /= total; toMesh[i] = rest[best].inverse; }
                positions[i] = new N.Vector3(at.x, at.y, at.z);
            }
            weights.Dispose(); perVertex.Dispose();
            var target = new Target { Renderer = renderer, Original = original, Body = body, OwnMesh = !body, Rest = vertices, Work = new Vector3[count], ToMesh = toMesh, Shape = new ShapeMesh { Positions = positions, Parts = parts } };
            if (body && mesh.blendShapeCount > 0)
            {
                var names = new List<string>(); for (var i = 0; i < mesh.blendShapeCount; i++) names.Add(mesh.GetBlendShapeName(i));
                foreach (var key in ShapeAdapters.Aliases.Keys) { var index = ShapeAdapters.BlendShapeFor(key, names); if (index >= 0) target.Blend[key] = index; }
            }
            return target;
        }

        private static void Gone(UnityEngine.Object thing) { if (thing == null) return; if (Application.isPlaying) Destroy(thing); else DestroyImmediate(thing); }

        private void OnDestroy() { foreach (var t in _targets) if (t.Copy != null) Gone(t.Copy); }
    }
}
