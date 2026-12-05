using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// Imported models shared (LIRSS): a model file (or one of its stored levels) is read and imported once, and every object that uses it is a copy of that import, sharing its meshes,
    /// materials and pictures. An import no object uses any more is let go after <see cref="ModelKeepSeconds"/>, so walking away and back does not read it again at once.
    /// Painting the faces of one object makes copies of its own meshes and materials (see <c>WorldObjects.ModelFaces</c>), so the others are not touched.
    /// </summary>
    public sealed partial class WorldObjects
    {
        public static float ModelKeepSeconds = 60f;

        private sealed class SharedModel
        {
            public Task<GLTFast.GltfImport> Import; public int Users; public float UnusedSince; public string Step = "";
        }

        private static readonly Dictionary<(Guid Asset, int Level), SharedModel> Shared = new Dictionary<(Guid, int), SharedModel>();
        private static readonly Dictionary<GameObject, (Guid, int)> SharedOf = new Dictionary<GameObject, (Guid, int)>();
        /// <summary>Imports kept now, objects drawn from them and imports made since the game started (for the panel and the tests).</summary>
        public static int SharedModels => Shared.Count;
        public static int SharedModelUsers => Shared.Values.Sum(s => s.Users);
        public static int ModelImports { get; private set; }
        /// <summary>Where the import of a model file stands (for the checks): none, its task's status, how many objects use it, and the last thing it did.</summary>
        public static string SharedStateOf(Guid asset, int level = 0) => Shared.TryGetValue((asset, level), out var s) ? (s.Import != null ? s.Import.Status.ToString() : "sem tarefa") + " usuários " + s.Users + " " + s.Step : "nenhuma";

        /// <summary>A copy of a model (level 0: its own file; 1–3: a stored level), from the import it shares with the other objects that use the same file. Null when it cannot be had.</summary>
        private async Task<GameObject> SharedCopy(Guid asset, int level, Func<Task<byte[]>> bytes)
        {
            var key = (asset, level); var mine = false;
            if (!Shared.TryGetValue(key, out var shared) || shared.Import == null || shared.Import.IsCompleted && shared.Import.Result == null)
            { Shared[key] = shared = new SharedModel { Import = ImportOnce(bytes) }; mine = true; }
            shared.Users++;
            GameObject holder = null;
            try
            {
                shared.Step = "lendo"; var import = await shared.Import;
                if (import == null && !mine)
                {
                    // another world started the import and could not read the file (it may not reach it, say a closed preview): this one tries with its own loader
                    Release(key); if (!Shared.TryGetValue(key, out shared) || shared.Import.IsCompleted && shared.Import.Result == null) Shared[key] = shared = new SharedModel { Import = ImportOnce(bytes) };
                    shared.Users++; import = await shared.Import;
                }
                if (import == null) { shared.Step = "não importou"; return null; }
                shared.Step = "copiando"; holder = await Instantiate(import); shared.Step = holder != null ? "copiado" : "cópia vazia";
                if (holder != null) SharedOf[holder] = key;
                return holder;
            }
            finally { if (holder == null) Release(key); }
        }

        private static async Task<GLTFast.GltfImport> ImportOnce(Func<Task<byte[]>> bytes)
        {
            var data = await bytes(); if (data == null) return null;
            var gltf = new GLTFast.GltfImport(); ModelImports++;
            if (await gltf.LoadGltfBinary(data, new Uri("file:///model.glb"))) return gltf;
            gltf.Dispose(); return null;
        }

        // a copy of an import away from everything, turned into the game space (see ImportModel); null when it shows nothing
        private static async Task<GameObject> Instantiate(GLTFast.GltfImport gltf)
        {
            var holder = new GameObject("Model"); holder.transform.position = new Vector3(0f, -10000f, 0f);
            var content = new GameObject("Content"); content.transform.SetParent(holder.transform, false); content.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            if (!await gltf.InstantiateMainSceneAsync(content.transform) || content.GetComponentsInChildren<Renderer>(true).Length == 0) { Discard(holder); return null; }
            return holder;
        }

        /// <summary>A copy of a shared model goes away: the import loses a user (and is let go later if it has none).</summary>
        private static void DropModel(GameObject model)
        {
            if (model == null) return;
            if (SharedOf.TryGetValue(model, out var key)) { SharedOf.Remove(model); Release(key); }
            Discard(model);
        }

        private static void Release((Guid, int) key)
        {
            if (!Shared.TryGetValue(key, out var shared)) return;
            shared.Users = Math.Max(0, shared.Users - 1); if (shared.Users == 0) shared.UnusedSince = Time.realtimeSinceStartup;
        }

        /// <summary>Lets go of the imports nobody used for a while (their meshes, materials and pictures leave the memory).</summary>
        private static void TickModels()
        {
            if (Shared.Count == 0) return; var now = Time.realtimeSinceStartup; List<(Guid, int)> gone = null;
            foreach (var pair in Shared)
                if (pair.Value.Users == 0 && pair.Value.Import.IsCompleted && now - pair.Value.UnusedSince > ModelKeepSeconds) (gone ??= new List<(Guid, int)>()).Add(pair.Key);
            if (gone == null) return;
            foreach (var key in gone) { var import = Shared[key].Import.Result; Shared.Remove(key); import?.Dispose(); }
        }

        // the lighter copies of the meshes of models (made in the game when the platform keeps no levels), one per mesh, whatever object shows it
        private static readonly Dictionary<Mesh, Mesh> LowCopies = new Dictionary<Mesh, Mesh>();
        private static Mesh LowCopyOf(Mesh source)
        {
            if (source == null) return null;
            if (LowCopies.TryGetValue(source, out var low)) return low;
            low = MeshSimplifier.Simplify(source, .25f); LowCopies[source] = low; return low;
        }
    }
}
