using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    public sealed partial class SkeletalBody
    {
        /// <summary>How far (metres) the cloth may sit from the skin and still hide it: the skin under a snug garment, or poking a little through it.</summary>
        public const float CoverReach = .035f;
        /// <summary>How far (metres) out from the skin, along its normal, loose cloth still hides it.</summary>
        public const float CoverOutward = .12f;
        /// <summary>How far (metres) behind the skin the cloth may be and the skin still count as poking through it (less than the thickness of an arm, so the far side of a limb is not taken for its cloth).</summary>
        public const float CoverInward = .06f;

        // the meshes as the import made them (maybe shared with other people), while a copy without the covered skin is shown
        private readonly Dictionary<SkinnedMeshRenderer, Mesh> _bareMeshes = new Dictionary<SkinnedMeshRenderer, Mesh>();

        /// <summary>Triangles of the skin hidden now (for the tests and the logs).</summary>
        public int HiddenTriangles { get; private set; }

        /// <summary>
        /// Where the vertices of a skinned mesh tied to this body rest, in the space of the content: through the rest of the bone each vertex follows most (for the body itself and for a
        /// garment after <see cref="AvatarWardrobe.Bind"/>, every bone gives the same place).
        /// </summary>
        public Vector3[] RestPositions(SkinnedMeshRenderer skin, Mesh mesh = null) => Rest(skin, mesh, false);

        /// <summary>The normals of the mesh at rest, in the space of the content (as <see cref="RestPositions"/>).</summary>
        public Vector3[] RestNormals(SkinnedMeshRenderer skin, Mesh mesh = null) => Rest(skin, mesh, true);

        private Vector3[] Rest(SkinnedMeshRenderer skin, Mesh mesh, bool normals)
        {
            mesh = mesh != null ? mesh : skin.sharedMesh; var vertices = normals ? mesh.normals : mesh.vertices; if (vertices.Length != mesh.vertexCount) return null; var weights = mesh.boneWeights; var poses = mesh.bindposes; var bones = skin.bones;
            var matrices = new Matrix4x4?[bones.Length];
            Matrix4x4 Of(int b)
            {
                if (b < 0 || b >= bones.Length || b >= poses.Length || bones[b] == null) return Matrix4x4.identity;
                if (matrices[b] is { } m) return m;
                m = RestOf(bones[b], out var rest) ? rest * poses[b] : _content.worldToLocalMatrix * bones[b].localToWorldMatrix * poses[b]; matrices[b] = m; return m;
            }
            var result = new Vector3[vertices.Length];
            for (var v = 0; v < vertices.Length; v++) { var m = Of(weights.Length == vertices.Length ? weights[v].boneIndex0 : 0); result[v] = normals ? m.MultiplyVector(vertices[v]).normalized : m.MultiplyPoint3x4(vertices[v]); }
            return result;
        }

        // the garments last given, kept so the skin can be hidden again when the alpha masks change
        private List<SkinnedMeshRenderer> _garments = new List<SkinnedMeshRenderer>();

        /// <summary>
        /// Hides the skin the garments cover (in place of the clothes the body had before), so it does not show through them when the body bends; what the alpha masks hide stays hidden.
        /// No garments: only the alpha masks hide.
        /// </summary>
        public void HideUnder(IEnumerable<SkinnedMeshRenderer> garments)
        {
            _garments = garments != null ? garments.Where(g => g != null).ToList() : new List<SkinnedMeshRenderer>(); RebuildHidden();
        }

        private void RebuildHidden()
        {
            RestoreMeshes();
            var cloth = new List<Vector3>();
            foreach (var garment in _garments)
            {
                if (garment == null || garment.sharedMesh == null) continue; var mesh = garment.sharedMesh; var at = RestPositions(garment);
                for (var sub = 0; sub < mesh.subMeshCount; sub++) { if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue; foreach (var i in mesh.GetTriangles(sub)) cloth.Add(at[i]); }
            }
            var alpha = _alphaRegions.Count > 0 || _alphaMasks.Count > 0;
            if (cloth.Count == 0 && !alpha) return;
            var reach = CoverReach / Mathf.Max(1e-4f, _unit); var outward = CoverOutward / Mathf.Max(1e-4f, _unit); var inward = CoverInward / Mathf.Max(1e-4f, _unit);   // the content is in the model's own units
            foreach (var skin in _renderers.OfType<SkinnedMeshRenderer>())
            {
                var bare = skin.sharedMesh; if (bare == null) continue; var at = cloth.Count > 0 ? RestPositions(skin, bare) : null; var normals = cloth.Count > 0 ? RestNormals(skin, bare) : null;
                Mesh copy = null; var hidden = 0; var materials = skin.sharedMaterials; var uvs = alpha ? bare.uv : null;
                for (var sub = 0; sub < bare.subMeshCount; sub++)
                {
                    if (bare.GetTopology(sub) != MeshTopology.Triangles) continue;
                    var triangles = bare.GetTriangles(sub); var covered = cloth.Count > 0 && at != null ? BodyCover.Covered(at, normals, triangles, cloth, reach, outward, inward) : new bool[triangles.Length / 3];
                    if (alpha && sub < materials.Length && materials[sub] != null)
                    {
                        var masked = HiddenByAlpha(materials[sub].name, triangles, uvs);
                        for (var t = 0; t < covered.Length; t++) if (masked[t]) { if (!covered[t]) AlphaHiddenTriangles++; covered[t] = true; }
                    }
                    var count = covered.Count(c => c); if (count == 0) continue;
                    var kept = new List<int>(triangles.Length - count * 3); for (var t = 0; t < covered.Length; t++) if (!covered[t]) { kept.Add(triangles[t * 3]); kept.Add(triangles[t * 3 + 1]); kept.Add(triangles[t * 3 + 2]); }
                    if (copy == null) { copy = Instantiate(bare); copy.name = bare.name + " (dressed)"; }
                    copy.SetTriangles(kept, sub, false); hidden += count;
                }
                if (copy == null) continue;
                _bareMeshes[skin] = bare; skin.sharedMesh = copy; HiddenTriangles += hidden;
            }
        }

        /// <summary>The mesh a part of the body shows when no skin is hidden (what <see cref="ShapeDeformer"/> reads at rest).</summary>
        public Mesh BareMeshOf(SkinnedMeshRenderer skin) => skin != null && _bareMeshes.TryGetValue(skin, out var bare) ? bare : skin != null ? skin.sharedMesh : null;

        /// <summary>Whether a renderer is one of the body's own parts (not a garment tied to it).</summary>
        public bool IsOwnPart(Renderer renderer) => System.Array.IndexOf(_renderers, renderer) >= 0;

        /// <summary>Shows all the skin again (the clothes came off; the alpha masks hide again with the next clothes or layers).</summary>
        public void ShowSkin() { _garments.Clear(); RestoreMeshes(); }

        private void RestoreMeshes()
        {
            foreach (var pair in _bareMeshes) if (pair.Key != null) { var dressed = pair.Key.sharedMesh; pair.Key.sharedMesh = pair.Value; if (dressed != null && dressed != pair.Value) { if (Application.isPlaying) Destroy(dressed); else DestroyImmediate(dressed); } }
            _bareMeshes.Clear(); HiddenTriangles = 0; AlphaHiddenTriangles = 0;
        }

        private void OnDestroy() { ShowSkin(); Unpaint(); }   // the copies without the covered skin, and the painted skin, belong to this body alone
    }
}
