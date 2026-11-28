using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace LifeVerse.Unity.World
{
    public sealed partial class WorldObjects
    {
        // what is known and loaded of the stored levels of one imported model
        private sealed class LevelState
        {
            public Guid Asset; public float Factor = 1f; public Vector3 Centre;
            /// <summary>The levels the platform keeps (1 to 3), null while unknown.</summary>
            public List<int> Stored;
            public bool Asking, Loading; public float AskAgain;
            public readonly GameObject[] Models = new GameObject[4]; public int Shown;
        }

        /// <summary>Which stored levels a model has (1 medium, 2 low, 3 lowest): empty for none, null when it is not known yet. Without it every model is as before.</summary>
        public Func<Guid, Task<IReadOnlyList<int>>> LevelsLoader;
        /// <summary>The bytes of one stored level of a model.</summary>
        public Func<Guid, int, Task<byte[]>> LevelLoader;
        /// <summary>How many level files may be on their way at once.</summary>
        public const int LevelsAtOnce = 2;
        /// <summary>Seconds before asking again about a model the island had not listed.</summary>
        public static float AskLevelsAgain = 15f;
        private int _levelsComing;
        /// <summary>Level files drawn since the world started (for the tests).</summary>
        public int LevelModelsLoaded { get; private set; }

        /// <summary>The stored level a model is drawn with now (0: its own file).</summary>
        public int LevelShownOf(Guid id) => _objects.TryGetValue(id, out var entry) && entry.Levels != null ? entry.Levels.Shown : 0;

        /// <summary>The level a distance asks for, as a share of the object's range: its own file up to <paramref name="at"/>, then the three others over what is left, in equal parts.</summary>
        public static int LevelAt(float share, float at) => share <= at ? 0 : share <= at + (1f - at) / 3f ? 1 : share <= at + (1f - at) * 2f / 3f ? 2 : 3;

        /// <summary>The level to draw: the one the distance asks for, coming back to a finer one only a tenth inside its limit so it does not flicker; of the stored ones, the nearest above it.</summary>
        public static int LevelFor(float share, float at, int shown, IReadOnlyList<int> stored)
        {
            var wanted = LevelAt(share, at);
            if (wanted < shown) wanted = Mathf.Min(shown, LevelAt(share / .9f, at));
            var best = 0; foreach (var level in stored) if (level <= wanted && level > best) best = level;
            return best;
        }

        private void DropLevels(Entry entry)
        {
            if (entry.Levels == null) return;
            for (var i = 1; i < 4; i++) if (entry.Levels.Models[i] != null) Destroy(entry.Levels.Models[i]);
            entry.Levels = null;
        }

        // called for every object as often as the ranges are checked; true when the model's detail is handled by its stored levels
        private bool ByStoredLevels(Entry entry, float share)
        {
            var state = entry.Levels; if (state == null || entry.Model == null) return false;
            if (LevelsLoader == null || LevelLoader == null) return false;
            if (state.Stored == null)
            {
                // asked only once the model is far enough for it to matter; while the answer is on its way nothing changes, and without one it is treated as a model without levels
                if (share <= LodAt) return false;
                if (!state.Asking && Time.realtimeSinceStartup >= state.AskAgain) _ = AskLevels(state);
                if (state.Stored == null) return state.Asking;
            }
            if (state.Stored.Count == 0 && state.Shown == 0) return false;
            if (state.Shown == 0 && entry.LowShown) SetLod(entry, false);   // a copy made here while the island had not answered gives way
            var wanted = LevelFor(share, LodAt, state.Shown, state.Stored);
            if (wanted == state.Shown) return true;
            if (wanted == 0 || state.Models[wanted] != null) { ShowLevel(entry, state, wanted); return true; }
            if (!state.Loading && _levelsComing < LevelsAtOnce) _ = LoadLevelAsync(entry, state, wanted);
            return true;
        }

        private async Task AskLevels(LevelState state)
        {
            state.Asking = true;
            try
            {
                var found = await LevelsLoader(state.Asset);
                if (found != null) state.Stored = found.Where(l => l >= 1 && l <= 3).Distinct().ToList();
                else state.AskAgain = Time.realtimeSinceStartup + AskLevelsAgain;
            }
            catch (Exception exception) { Debug.LogWarning("[LifeVerse] níveis do modelo " + state.Asset + ": " + exception.Message); state.AskAgain = Time.realtimeSinceStartup + AskLevelsAgain; }
            finally { state.Asking = false; }
        }

        private async Task LoadLevelAsync(Entry entry, LevelState state, int level)
        {
            state.Loading = true; _levelsComing++;
            try
            {
                var bytes = await LevelLoader(state.Asset, level);
                if (entry.Object == null || entry.Levels != state) return;
                var holder = bytes != null ? await ImportModel(bytes) : null;
                if (entry.Object == null || entry.Levels != state) { if (holder != null) Destroy(holder); return; }
                if (holder == null) { state.Stored.Remove(level); return; }   // it cannot be had: the level above is shown in its place
                // the same place and size as the model's own file, whose box set them
                holder.name = "Level " + level; holder.transform.SetParent(entry.Object.transform, false); holder.transform.localRotation = Quaternion.identity; holder.transform.localScale = Vector3.one * state.Factor; holder.transform.localPosition = -state.Centre * state.Factor;
                holder.SetActive(false); state.Models[level] = holder; LevelModelsLoaded++;
                entry.Renderers = entry.Object.GetComponentsInChildren<Renderer>(true);
                if (entry.Culled) foreach (var r in holder.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }
            catch (Exception exception) { Debug.LogWarning("[LifeVerse] nível " + level + " do modelo " + state.Asset + ": " + exception.Message); state.Stored?.Remove(level); }
            finally { state.Loading = false; _levelsComing--; }
        }

        private void ShowLevel(Entry entry, LevelState state, int level)
        {
            var now = level == 0 ? entry.Model : state.Models[level]; if (now == null) return;
            entry.Model.SetActive(level == 0); for (var i = 1; i < 4; i++) if (state.Models[i] != null) state.Models[i].SetActive(i == level);
            state.Shown = level; entry.LowShown = level > 0;
            // the clip plays by the server's clock, so the level that appears is at the same point as the others
            ModelAnimations.Apply(now, ModelAnimations.Settings(entry.State.MaterialJson), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
        }
    }
}
