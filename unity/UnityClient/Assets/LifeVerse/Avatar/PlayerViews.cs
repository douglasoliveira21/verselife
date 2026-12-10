using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using LifeVerse.Shared.Avatar;
using LifeVerse.Shared.Networking;
using LifeVerse.Unity.World;
using LifeVerse.Wire;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// One <see cref="AvatarView"/> for every person the server tells about: it creates a body when someone spawns (inside the interest radius), dresses it from the appearance the
    /// server sends (and again when it changes), moves it with the snapshots, leans the head as far as the person looks, plays the gestures others make, and removes it when they
    /// leave or go out of range. With a custom body (an asset id in the appearance) it fetches the GLB through <see cref="AssetLoader"/> and draws that skeleton instead.
    /// Twice a second the shared <see cref="AvatarDetailPlanner"/> decides how much of each is drawn from the distance and a triangle budget: the person's own is always whole, the
    /// ones far away are the simple body or not drawn at all. The body of the local player is kept too (placed by <see cref="LocalPlayer"/>).
    /// </summary>
    public sealed class PlayerViews : MonoBehaviour
    {
        public WorldClient Client;
        /// <summary>Gets the bytes of an asset of the island (a custom body). Set by <see cref="WorldJoin"/>; without it custom bodies are skipped and the simple body stays.</summary>
        public Func<Guid, Task<byte[]>> AssetLoader;
        public DetailBudget Budget = new DetailBudget();
        public Camera Camera;
        /// <summary>When false the detail is not planned by itself (tests call <see cref="PlanDetail"/>).</summary>
        public bool AutoPlan = true;
        private readonly Dictionary<int, AvatarView> _views = new Dictionary<int, AvatarView>();
        private readonly Dictionary<int, PlayerSnapshot> _latest = new Dictionary<int, PlayerSnapshot>();
        private readonly Dictionary<int, int> _bodyGeneration = new Dictionary<int, int>();
        private float _planClock;

        public int Count => _views.Count;
        /// <summary>How many bodies are drawn at each detail (Hidden, Basic, Reduced, Full), for the rendering panel.</summary>
        public int[] DetailCounts() { var counts = new int[4]; foreach (var view in _views.Values) if (view != null) counts[Mathf.Clamp((int)view.Detail, 0, 3)]++; return counts; }
        public int CustomBodiesLoaded { get; private set; }
        public AvatarView ViewOf(int peerId) => _views.TryGetValue(peerId, out var view) ? view : null;
        public IReadOnlyCollection<int> Peers => _views.Keys;
        public bool TryGetSnapshot(int peerId, out PlayerSnapshot snapshot) => _latest.TryGetValue(peerId, out snapshot);

        /// <summary>Who is editing points at it: each body listed gets its target (Unity space), every other body lowers its arm.</summary>
        public void PointEditors(IEnumerable<KeyValuePair<int, Vector3>> editing)
        {
            var targets = new Dictionary<int, Vector3>(); if (editing != null) foreach (var pair in editing) targets[pair.Key] = pair.Value;
            foreach (var pair in _views) if (pair.Value != null) pair.Value.EditTarget = targets.TryGetValue(pair.Key, out var at) ? at : (Vector3?)null;
        }

        public void Attach(WorldClient client)
        {
            Client = client;
            client.PlayerSpawned += OnSpawn; client.PlayerDespawned += OnDespawn; client.SnapshotReceived += OnSnapshot; client.GestureChanged += OnGesture; client.AnimationPlayed += OnAnimationPlayed;
            client.AppearanceChanged += OnAppearanceChanged; client.HeadLookChanged += OnHeadLook;
        }

        private void OnGesture(GestureChangedMessage gesture) { if (_views.TryGetValue(gesture.PeerId, out var view)) view.PlayGesture(gesture.GestureId, ExtraGestures.Seconds); }

        // ---- animations of the inventory played in the world (protocol 14) ----

        /// <summary>The file of an animation someone plays, by their avatar and the item (<c>/api/v1/avatars/{avatar}/played/{item}/file</c>): the platform gives it only for an animation of that person.</summary>
        public static System.Func<System.Guid, System.Guid, System.Threading.Tasks.Task<byte[]>> PlayedFiles;
        private static readonly Dictionary<(System.Guid, System.Guid), System.Threading.Tasks.Task<byte[]>> PlayedCache = new Dictionary<(System.Guid, System.Guid), System.Threading.Tasks.Task<byte[]>>();
        private readonly Dictionary<int, System.Guid> _avatars = new Dictionary<int, System.Guid>();
        private readonly Dictionary<int, int> _playTurn = new Dictionary<int, int>();   // a stop that comes while the file is on its way wins

        public System.Guid? AvatarOf(int peer) => _avatars.TryGetValue(peer, out var avatar) ? avatar : (System.Guid?)null;

        private static System.Threading.Tasks.Task<byte[]> PlayedFile(System.Guid avatar, System.Guid item)
        {
            if (PlayedFiles == null) return System.Threading.Tasks.Task.FromResult<byte[]>(null);
            lock (PlayedCache) { if (!PlayedCache.TryGetValue((avatar, item), out var task) || task.IsFaulted || task.IsCompleted && task.Result == null) { task = PlayedFiles(avatar, item); PlayedCache[(avatar, item)] = task; } return task; }
        }

        private int NextTurn(int peer) { _playTurn.TryGetValue(peer, out var turn); _playTurn[peer] = ++turn; return turn; }

        private async void OnAnimationPlayed(AnimationPlayedMessage played)
        {
            var turn = NextTurn(played.PeerId);
            if (!_views.TryGetValue(played.PeerId, out var view)) return;
            if (string.IsNullOrEmpty(played.ItemId)) { view.StopPlayed(); return; }
            if (!System.Guid.TryParse(played.ItemId, out var item) || !_avatars.TryGetValue(played.PeerId, out var avatar)) return;
            byte[] bytes; try { bytes = await PlayedFile(avatar, item); } catch (System.Exception) { return; }
            if (this == null || _playTurn[played.PeerId] != turn || bytes == null || !_views.TryGetValue(played.PeerId, out view) || view == null) return;
            var clip = SkeletonClip.Read(bytes, played.Clip); if (clip != null) view.PlayAnimation(clip, played.Loop);
        }

        /// <summary>
        /// Plays an animation of the own inventory on the own avatar and tells the island, so everyone nearby sees it (Inventário › Tocar no mundo). The first clip of the file is played.
        /// Null when it plays, otherwise why not. When it ends by itself after playing over and over (the person walked, made a gesture or sat), the island is told to stop.
        /// </summary>
        public async System.Threading.Tasks.Task<string> PlaySelf(System.Guid item, bool loop)
        {
            if (Client == null || Client.SelfPeerId < 0 || !_views.TryGetValue(Client.SelfPeerId, out var view)) return "Entre numa ilha primeiro.";
            if (!_avatars.TryGetValue(Client.SelfPeerId, out var avatar)) return "O seu avatar ainda não chegou à ilha.";
            var turn = NextTurn(Client.SelfPeerId);
            byte[] bytes; try { bytes = await PlayedFile(avatar, item); } catch (System.Exception) { bytes = null; }
            if (this == null || Client == null || _playTurn[Client.SelfPeerId] != turn) return null;
            if (bytes == null) return "Não foi possível baixar a animação.";
            var names = SkeletonClip.Names(bytes); var name = names != null && names.Count > 0 ? names[0] : null;
            var clip = name != null ? SkeletonClip.Read(bytes, name) : null; if (clip == null) return "Este arquivo não tem uma animação que o corpo possa fazer.";
            if (!_views.TryGetValue(Client.SelfPeerId, out view) || view == null) return "Entre numa ilha primeiro.";
            view.PlayAnimation(clip, loop); view.PlayedEnded = wasLoop => { if (wasLoop && Client != null) Client.PlayAnimation(null, null, false); };
            Client.PlayAnimation(item, name, loop); return null;
        }

        /// <summary>Stops the animation of the inventory on the own avatar, here and for the others.</summary>
        public void StopSelfPlayed()
        {
            if (Client == null || !_views.TryGetValue(Client.SelfPeerId, out var view)) return;
            NextTurn(Client.SelfPeerId); var was = view.Played != null; view.StopPlayed(); if (was) Client.PlayAnimation(null, null, false);
        }
        private void OnHeadLook(HeadLookChangedMessage look) { if (_views.TryGetValue(look.PeerId, out var view)) view.ApplyHeadLook(look.Pitch); }
        private void OnAppearanceChanged(AppearanceChangedMessage changed) => ApplyAppearance(changed.PeerId, changed.AppearanceJson);

        private static Color ColorOf(string name)
        {
            var hash = 17; foreach (var c in name) hash = hash * 31 + c; var hue = Mathf.Abs(hash % 360) / 360f; return Color.HSVToRGB(hue, .55f, .8f);
        }

        private void OnSpawn(SpawnPlayerMessage spawn)
        {
            if (_views.TryGetValue(spawn.PeerId, out var existing)) { existing.PlaceAt(new Vector3(spawn.X, spawn.Y, spawn.Z)); return; }
            var view = AvatarView.Create(spawn.PeerId, spawn.DisplayName, ColorOf(spawn.DisplayName)); view.transform.SetParent(transform, false); view.Ground = GroundUnder; var sounds = view.GetComponent<AvatarSounds>(); if (sounds != null) sounds.SurfaceAt = SurfaceUnder;
            view.PlaceAt(new Vector3(spawn.X, spawn.Y, spawn.Z)); view.External = spawn.PeerId == Client.SelfPeerId && SelfIsExternal; _views[spawn.PeerId] = view;
            if (System.Guid.TryParse(spawn.AvatarId, out var avatar)) _avatars[spawn.PeerId] = avatar;
            if (!string.IsNullOrWhiteSpace(spawn.AppearanceJson) && spawn.AppearanceJson != "{}") ApplyAppearance(spawn.PeerId, spawn.AppearanceJson);
        }

        /// <summary>The height of what a foot may stand on under a point of the scene: the terrain, or the top of something solid there. Null off the island.</summary>
        private float? GroundUnder(Vector3 point)
        {
            var map = Client != null && Client.Terrain != null ? Client.Terrain.Map : null; if (map == null) return null;
            var game = GameSpace.ToGame(point); var ground = map.SampleHeight(game.x, game.z);
            var solid = Client.Objects != null && Client.Objects.Obstacles != null ? Client.Objects.Obstacles.SupportHeight(game.x, game.y, game.z) : float.NegativeInfinity;
            return float.IsNegativeInfinity(solid) ? ground : Mathf.Max(ground, solid);
        }

        /// <summary>What a foot comes down on at a place of the game: something built (a floor), shallow water, or the paint of the terrain there (grass, rock, gravel…). Decides the sound of a step.</summary>
        public string SurfaceUnder(Vector3 game)
        {
            var map = Client != null && Client.Terrain != null ? Client.Terrain.Map : null; if (map == null) return LifeVerse.Unity.Audio.StepSet.Floor;
            var ground = map.SampleHeight(game.x, game.z);
            var solid = Client.Objects != null && Client.Objects.Obstacles != null ? Client.Objects.Obstacles.SupportHeight(game.x, game.y + .1f, game.z) : float.NegativeInfinity;
            if (!float.IsNegativeInfinity(solid) && solid > ground + .05f && game.y - solid < .3f) return LifeVerse.Unity.Audio.StepSet.Floor;
            if (map.SeaLevel > ground + .05f) return LifeVerse.Unity.Audio.StepSet.Water;
            // the paint at the nearest point of the grid: the layer with the most weight there
            var x = Mathf.RoundToInt((game.x + map.HalfExtent) / map.CellSize); var z = Mathf.RoundToInt((game.z + map.HalfExtent) / map.CellSize); var best = 0; var weight = -1;
            for (var layer = 0; layer < LifeVerse.Shared.Terrain.TerrainMap.LayerCount; layer++) { var w = map.SplatAt(x, z, layer); if (w > weight) { weight = w; best = layer; } }
            return AvatarSounds.SetOfLayer(best);
        }

        /// <summary>True when the local player's prediction places its own body (set by <see cref="LocalPlayer"/>).</summary>
        public bool SelfIsExternal;

        // what each person's skeletal body was made from (the id of their own model, or the base model of the game)
        private readonly Dictionary<int, string> _bodySource = new Dictionary<int, string>();
        /// <summary>Times a new look was put on a body already there instead of loading it again (for the tests).</summary>
        public int BodiesReshaped { get; private set; }

        /// <summary>Dresses one person from the JSON the server sent and starts loading their custom body when they have one.</summary>
        public void ApplyAppearance(int peerId, string json)
        {
            if (!_views.TryGetValue(peerId, out var view)) return;
            var appearance = AvatarAppearance.Parse(json); view.ApplyAppearance(appearance);
            var generation = _bodyGeneration.TryGetValue(peerId, out var g) ? g + 1 : 1; _bodyGeneration[peerId] = generation;
            // the same body as before (only the shape, the skin or the clothes changed): put the change on it instead of loading it again
            var source = appearance.CustomModelId is { } own ? own.ToString() : appearance.BaseModel == LifeVerse.Shared.Avatar.AvatarRules.DefaultMan && BuiltInBodies.Available ? appearance.BaseModel : null;
            if (source != null && view.Skeleton != null && _bodySource.TryGetValue(peerId, out var had) && had == source)
            {
                if (appearance.CustomModelId == null) view.Skeleton.TintSkin(appearance.Skin);
                view.Skeleton.ApplySkin(appearance.SkinSettings, appearance.CustomModelId); view.Skeleton.ApplyLayers(appearance.BodyLayers, appearance.CustomModelId); view.Skeleton.ApplyShape(appearance.Body, appearance.Face); Dress(view, appearance); BodiesReshaped++; return;
            }
            _bodySource.Remove(peerId);
            if (appearance.CustomModelId is { } model && (AssetLoader ?? Client?.AssetLoader) != null) _ = LoadBodyAsync(view, model, generation, appearance);
            else if (appearance.BaseModel == LifeVerse.Shared.Avatar.AvatarRules.DefaultMan && BuiltInBodies.Available) _ = LoadBuiltInAsync(view, appearance, generation);
            else if (view.Skeleton != null) { Destroy(view.Skeleton.gameObject); view.UseSkeleton(null); }
        }

        /// <summary>The man of LifeVerse, from the file that comes with the game: one import shared by everybody, a body per person, the skin in their colour.</summary>
        private async Task LoadBuiltInAsync(AvatarView view, AvatarAppearance appearance, int generation)
        {
            try
            {
                _ = DefaultClips.Preload(); var import = await BuiltInBodies.ImportAsync(); if (import == null || view == null || _bodyGeneration[view.PeerId] != generation) return;
                var skeleton = await SkeletalBody.CreateAsync(view.transform, import); if (skeleton == null) return;
                if (view == null || _bodyGeneration[view.PeerId] != generation) { Destroy(skeleton.gameObject); return; }
                skeleton.TintSkin(appearance.Skin); skeleton.ApplySkin(appearance.SkinSettings, null); skeleton.ApplyLayers(appearance.BodyLayers, null); skeleton.ApplyShape(appearance.Body, appearance.Face); appearance.CustomModelTriangles = skeleton.Triangles;
                if (view.Skeleton != null) Destroy(view.Skeleton.gameObject); view.UseSkeleton(skeleton); _bodySource[view.PeerId] = appearance.BaseModel; CustomBodiesLoaded++; Dress(view, appearance);
            }
            catch (Exception exception) { Debug.LogWarning("[LifeVerse] corpo do jogo: " + exception.Message); }
        }

        private async Task LoadBodyAsync(AvatarView view, Guid model, int generation, AvatarAppearance appearance)
        {
            try
            {
                var bytes = await (AssetLoader ?? Client.AssetLoader)(model); if (bytes == null || view == null || _bodyGeneration[view.PeerId] != generation) return;
                _ = DefaultClips.Preload();
                var skeleton = await SkeletalBody.CreateAsync(view.transform, bytes);
                if (skeleton == null) return;
                if (view == null || _bodyGeneration[view.PeerId] != generation) { Destroy(skeleton.gameObject); return; }
                if (view.Skeleton != null) Destroy(view.Skeleton.gameObject);
                skeleton.ApplySkin(appearance.SkinSettings, model); skeleton.ApplyLayers(appearance.BodyLayers, model); skeleton.ApplyShape(appearance.Body, appearance.Face); view.UseSkeleton(skeleton); _bodySource[view.PeerId] = model.ToString(); CustomBodiesLoaded++; Dress(view, appearance);
            }
            catch (Exception exception) { Debug.LogWarning("[LifeVerse] corpo personalizado: " + exception.Message); }
        }

        /// <summary>The person's own clothes and animations, on their skeletal body.</summary>
        private static void Dress(AvatarView view, AvatarAppearance appearance)
        {
            if (view == null || view.Skeleton == null) return; var wardrobe = view.GetComponent<AvatarWardrobe>() ?? view.gameObject.AddComponent<AvatarWardrobe>(); wardrobe.Dress(view.Skeleton, appearance);
        }

        /// <summary>The wardrobe of a person (for the tests).</summary>
        public AvatarWardrobe WardrobeOf(int peerId) => _views.TryGetValue(peerId, out var view) ? view.GetComponent<AvatarWardrobe>() : null;

        private void OnDespawn(DespawnPlayerMessage gone)
        {
            if (!_views.TryGetValue(gone.PeerId, out var view)) return;
            Destroy(view.gameObject); _views.Remove(gone.PeerId); _latest.Remove(gone.PeerId); _bodyGeneration.Remove(gone.PeerId); _bodySource.Remove(gone.PeerId);
        }

        private void OnSnapshot(WorldSnapshot snapshot)
        {
            foreach (var player in snapshot.Players)
            {
                _latest[player.PeerId] = player;
                if (!_views.TryGetValue(player.PeerId, out var view)) continue;
                if (player.PeerId == Client.SelfPeerId && view.External) continue;
                view.ApplySnapshot(player);
            }
        }

        private void Update()
        {
            if (!AutoPlan) return; _planClock += Time.deltaTime; if (_planClock < .5f) return; _planClock = 0f;
            PlanDetail(Camera != null ? Camera : Camera.main);
        }

        /// <summary>Decides how much of each body is drawn (the shared planner: distance, whether it is in front of the camera, a budget of triangles and of full bodies).</summary>
        public void PlanDetail(Camera camera)
        {
            if (camera == null || Client == null) return;
            var candidates = new List<DetailCandidate>(_views.Count); var eye = camera.transform.position; var forward = camera.transform.forward;
            foreach (var pair in _views)
            {
                var view = pair.Value; var offset = view.transform.position - eye; var self = pair.Key == Client.SelfPeerId;
                var cost = view.Appearance.CustomModelTriangles > 0 ? view.Appearance.CustomModelTriangles : Budget.BasicCost;
                candidates.Add(new DetailCandidate(pair.Key, offset.magnitude, Vector3.Dot(forward, offset) > -1f, cost, Mathf.Min(cost, Budget.BasicCost * 4), self, view.Detail));
            }
            var plan = AvatarDetailPlanner.Plan(candidates, Budget);
            foreach (var pair in plan) if (_views.TryGetValue(pair.Key, out var view) && view.Detail != pair.Value) view.SetDetail(pair.Value);
        }

        private void OnDestroy()
        {
            if (Client == null) return;
            Client.PlayerSpawned -= OnSpawn; Client.PlayerDespawned -= OnDespawn; Client.SnapshotReceived -= OnSnapshot; Client.GestureChanged -= OnGesture; Client.AnimationPlayed -= OnAnimationPlayed; Client.AppearanceChanged -= OnAppearanceChanged; Client.HeadLookChanged -= OnHeadLook;
        }
    }
}
