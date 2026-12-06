using System;
using LifeVerse.Shared.Land;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LifeVerse.Unity.World
{
    /// <summary>
    /// The rain of an island. Each part fades in and out, so a change of weather never snaps:
    /// - **The drops:** soft streaks with a head and a fading tail. They are lit by the sky (bright by day, dim at night), slanted by the wind of a storm and of different sizes.
    /// - **Where they land:** rings on the ground and on the sea, and a few tiny droplets that jump up.
    /// - **The ground:** it gets wet (darker and shinier) over half a minute of rain and dries slowly afterwards.
    /// - **The puddles:** on flat ground, once the ground is wet (<see cref="RainPuddles"/>).
    /// - **Storms:** they have lightning, a flash of the sky and the land, and then thunder (<see cref="Thunder"/>).
    /// - **Random weather:** an island whose weather is "random" changes it by the island's cycle (<see cref="WeatherCycle"/>), the same for everybody there.
    /// </summary>
    public sealed partial class IslandEnvironment
    {
        /// <summary>The island shown: its weather cycle and the place of its puddles come from it.</summary>
        public Guid IslandId;
        /// <summary>The ground of the island (heights for the rings and the puddles, and the material that gets wet). Null in the previews.</summary>
        public TerrainView Ground;
        /// <summary>The time of the world, for the weather cycle (tests set it).</summary>
        public static Func<DateTimeOffset> Clock = () => DateTimeOffset.UtcNow;

        /// <summary>How much rain falls of each weather (0 to 1), before the graphics setting.</summary>
        public static float RainOf(string weather) => weather == "storm" ? 1f : weather == "rain" ? .6f : 0f;
        /// <summary>How fast the wind pushes the drops sideways (metres a second).</summary>
        public static float WindOf(string weather) => weather == "storm" ? 5f : weather == "rain" ? 1.4f : 0f;
        /// <summary>Seconds of full rain until the ground is soaked, and of dry weather (by day; twice as long at night) until it is dry again.</summary>
        public const float SoakSeconds = 30f, DrySeconds = 150f, RainFadeSeconds = 6f;
        public const float SplashesPerSecond = 340f, SplashReach = 16f;
        /// <summary>The light of a lightning flash at its peak (lux), from high above.</summary>
        public const float FlashLux = 70000f;

        /// <summary>How much rain falls now, 0 to 1 (it glides to the weather's amount in <see cref="RainFadeSeconds"/>).</summary>
        public float RainAmount { get; private set; }
        /// <summary>How wet the ground is, 0 (dry) to 1 (soaked).</summary>
        public float Wetness { get; private set; }
        /// <summary>How much the puddles show, 0 to 1: they come once the ground is about half wet.</summary>
        public float PuddleAmount => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.45f, 1f, Wetness));
        /// <summary>Rings made where drops landed (for the checks).</summary>
        public int Splashes { get; private set; }
        public RainPuddles Puddles => _puddles;
        /// <summary>The flash of a lightning now, 0 to about 1.7.</summary>
        public float Flash { get; private set; }
        /// <summary>Lightnings so far (for the checks).</summary>
        public int Strikes { get; private set; }
        /// <summary>A lightning struck: the thunder comes after the first number (seconds, the farther the later), as loud as the second (0 to 1).</summary>
        public event Action<float, float> Thunder;

        private ParticleSystem _rain, _splash, _spray; private Material _rainMaterial, _splashMaterial; private RainPuddles _puddles;
        private Light _bolt; private HDAdditionalLightData _boltData; private float _flashTime = 99f, _nextStrike = 8f, _splashDebt;
        private System.Random _weatherRandom = new System.Random(7);

        /// <summary>Wets (or dries) the ground at once: for tests and pictures.</summary>
        public void SetWetness(float wetness) { Create(); Wetness = Mathf.Clamp01(wetness); if (Ground != null) Ground.SetWetness(Wetness); }

        /// <summary>Strikes a lightning now (for the checks and pictures).</summary>
        public void Strike() { Create(); _flashTime = 0f; Strikes++; _bolt.transform.rotation = Quaternion.Euler(62f + (float)_weatherRandom.NextDouble() * 20f, (float)_weatherRandom.NextDouble() * 360f, 0f); Thunder?.Invoke(.6f + (float)_weatherRandom.NextDouble() * 3.4f, .55f + (float)_weatherRandom.NextDouble() * .45f); }

        private void BuildRain()
        {
            var rainObject = new GameObject("Rain"); rainObject.transform.SetParent(transform, false); rainObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // a box emits along its forward: down
            _rain = rainObject.AddComponent<ParticleSystem>(); _rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _rain.main; main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 14000;
            main.startLifetime = 1.15f; main.startSpeed = new ParticleSystem.MinMaxCurve(27f, 35f); main.startSize = new ParticleSystem.MinMaxCurve(.018f, .034f); main.gravityModifier = .15f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, .45f), new Color(1f, 1f, 1f, 1f));   // some drops nearer the light than others
            var shape = _rain.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(44f, 44f, .5f);
            var emission = _rain.emission; emission.rateOverTime = 0f;
            var wind = _rain.velocityOverLifetime; wind.enabled = true; wind.space = ParticleSystemSimulationSpace.World; wind.x = 0f; wind.y = 0f; wind.z = 0f;
            var renderer = _rain.GetComponent<ParticleSystemRenderer>(); renderer.renderMode = ParticleSystemRenderMode.Stretch; renderer.lengthScale = 3f; renderer.velocityScale = .02f; renderer.maxParticleSize = .004f;   // a drop right by the eye stays a thin streak, not a white bar renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var material = Resources.Load<Material>("LifeVerse/RainMaterial"); if (material != null) renderer.sharedMaterial = _rainMaterial = new Material(material);

            // the rings where the drops land, lying flat on the ground (and on the sea, where they are ripples)
            var splashObject = new GameObject("Rain Splashes"); splashObject.transform.SetParent(transform, false);
            _splash = splashObject.AddComponent<ParticleSystem>(); _splash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sm = _splash.main; sm.loop = true; sm.playOnAwake = false; sm.simulationSpace = ParticleSystemSimulationSpace.World; sm.maxParticles = 3000; sm.startLifetime = .32f; sm.startSpeed = 0f; sm.startSize = .32f;
            var se = _splash.emission; se.rateOverTime = 0f;
            var ss = _splash.shape; ss.enabled = false;
            var grow = _splash.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .12f), new Keyframe(1f, 1f, 1.2f, 0f)));
            var fade = _splash.colorOverLifetime; fade.enabled = true; var gradient = new Gradient(); gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.6f, .35f), new GradientAlphaKey(0f, 1f) }); fade.color = gradient;
            var sr = _splash.GetComponent<ParticleSystemRenderer>(); sr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var splashMaterial = Resources.Load<Material>("LifeVerse/RainSplashMaterial"); if (splashMaterial != null) sr.sharedMaterial = _splashMaterial = new Material(splashMaterial);

            // the tiny droplets that jump up where a drop lands
            var sprayObject = new GameObject("Rain Spray"); sprayObject.transform.SetParent(transform, false);
            _spray = sprayObject.AddComponent<ParticleSystem>(); _spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var pm = _spray.main; pm.loop = true; pm.playOnAwake = false; pm.simulationSpace = ParticleSystemSimulationSpace.World; pm.maxParticles = 3000; pm.startLifetime = .26f; pm.startSize = .008f; pm.gravityModifier = 1f;
            var pe = _spray.emission; pe.rateOverTime = 0f; var ps = _spray.shape; ps.enabled = false;
            var pr = _spray.GetComponent<ParticleSystemRenderer>(); pr.renderMode = ParticleSystemRenderMode.Stretch; pr.lengthScale = 1.5f; pr.velocityScale = .03f; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; if (_rainMaterial != null) pr.sharedMaterial = _rainMaterial;

            _puddles = new GameObject("Puddles").AddComponent<RainPuddles>(); _puddles.transform.SetParent(transform, false);

            // the flash of a lightning: a light from high above, off until a storm strikes
            var boltObject = new GameObject("Lightning"); boltObject.transform.SetParent(transform, false); boltObject.transform.rotation = Quaternion.Euler(70f, 30f, 0f);
            _bolt = boltObject.AddComponent<Light>(); _bolt.type = LightType.Directional; _bolt.color = new Color(.82f, .88f, 1f); _bolt.shadows = LightShadows.None;
            _boltData = boltObject.AddComponent<HDAdditionalLightData>(); _boltData.SetIntensity(0f, LightUnit.Lux); _bolt.enabled = false;
        }

        /// <summary>The brightness of a lightning <paramref name="t"/> seconds after it struck: two quick flickers, gone in under half a second.</summary>
        public static float FlashAt(float t) => t < 0f || t > .5f ? 0f : Mathf.Exp(-Mathf.Pow((t - .03f) / .035f, 2f)) + .75f * Mathf.Exp(-Mathf.Pow((t - .2f) / .05f, 2f));

        private void UpdateLightning(string weather, float delta)
        {
            if (weather == "storm")
            {
                _nextStrike -= delta;
                if (_nextStrike <= 0f) { Strike(); _nextStrike = 7f + (float)_weatherRandom.NextDouble() * 16f; }
            }
            else _nextStrike = Mathf.Max(_nextStrike, 4f);   // the first lightning of a storm comes a few seconds after it starts
            _flashTime += delta; Flash = FlashAt(_flashTime);
            _bolt.enabled = Flash > .001f; _boltData.SetIntensity(FlashLux * Flash, LightUnit.Lux);
            _sky.multiplier.value = SkyNits * (1f + Flash * 1.5f);
        }

        private void UpdateRain(string weather, float delta, float day)
        {
            var target = RainOf(weather) * RainQuality; RainAmount = Mathf.MoveTowards(RainAmount, target, delta / RainFadeSeconds);
            var amount = RainAmount; var emission = _rain.emission; emission.rateOverTime = 10000f * amount;   // about 5 drops a square metre a second in a storm, near the camera where they show
            if (amount > 0f && !_rain.isPlaying) { _rain.Play(); _splash.Play(); _spray.Play(); } else if (amount <= 0f && _rain.isPlaying) { _rain.Stop(true, ParticleSystemStopBehavior.StopEmitting); _splash.Stop(true, ParticleSystemStopBehavior.StopEmitting); _spray.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
            _sunData.affectSpecular = RainOf(weather) <= 0f && weather != "fog";   // under rain clouds the sun makes no glare on the wet ground (its light still comes, as in Godot)
            var wind = _rain.velocityOverLifetime; var push = WindOf(weather); wind.x = push * .8f; wind.z = push * .6f;
            // the drops are lit by the sky: pale by day, dim at night, white in a lightning
            var light = Mathf.Lerp(.13f, 1f, day) + Flash * .8f; var tint = new Color(.88f * light, .92f * light, 1f * light, .7f);
            if (_rainMaterial != null) _rainMaterial.SetColor("_UnlitColor", tint);
            if (_splashMaterial != null) _splashMaterial.SetColor("_UnlitColor", new Color(tint.r * 1.1f, tint.g * 1.1f, tint.b * 1.1f, .6f));
            if (_camera != null) _rain.transform.position = _camera.transform.position + Vector3.up * 14f - new Vector3(push * .8f, 0f, push * .6f) * .5f;   // upwind, so the slanted drops still fall around the camera

            // the ground soaks in rain and dries in dry weather, faster under the sun
            var soak = amount > .005f && RainQuality > .01f ? amount / RainQuality : 0f;   // how hard it rains, whatever the graphics setting: a storm soaks in 30 s, rain in 50 s
            Wetness = soak > 0f ? Mathf.MoveTowards(Wetness, 1f, delta * soak / SoakSeconds) : Mathf.MoveTowards(Wetness, 0f, delta * (.5f + .5f * day) / DrySeconds);
            if (Ground != null) Ground.SetWetness(Wetness);
            Shader.SetGlobalFloat("_LVWetness", Wetness);
            if (_puddles != null) _puddles.Tick(_camera != null ? _camera.transform.position : transform.position, Ground, PuddleAmount, IslandId.GetHashCode());

            if (amount > 0f && _camera != null && Ground != null && Ground.Map != null) EmitSplashes(delta, amount);
        }

        /// <summary>Lays rings where drops land around the camera: on the ground, or on the sea where the ground is under water.</summary>
        private void EmitSplashes(float delta, float amount)
        {
            _splashDebt += SplashesPerSecond * amount * delta; var count = Mathf.Min(64, (int)_splashDebt); _splashDebt -= count; if (count <= 0) return;
            var map = Ground.Map; var at = GameSpace.ToGame(_camera.transform.position); var sea = map.SeaLevel;
            for (var i = 0; i < count; i++)
            {
                var angle = (float)_weatherRandom.NextDouble() * Mathf.PI * 2f; var radius = Mathf.Sqrt((float)_weatherRandom.NextDouble()) * SplashReach;
                var x = at.x + Mathf.Cos(angle) * radius; var z = at.z + Mathf.Sin(angle) * radius;
                if (Mathf.Abs(x) > map.HalfExtent || Mathf.Abs(z) > map.HalfExtent) continue;
                var y = Mathf.Max(map.SampleHeight(x, z), sea) + .02f; var where = GameSpace.ToUnity(x, y, z);
                _splash.Emit(new ParticleSystem.EmitParams { position = where, startSize = .22f + (float)_weatherRandom.NextDouble() * .22f, applyShapeToPosition = false }, 1); Splashes++;
                for (var k = 0; k < 2; k++)
                {
                    var up = new Vector3(((float)_weatherRandom.NextDouble() - .5f) * 1.2f, 1.1f + (float)_weatherRandom.NextDouble() * .9f, ((float)_weatherRandom.NextDouble() - .5f) * 1.2f);
                    _spray.Emit(new ParticleSystem.EmitParams { position = where, velocity = up, applyShapeToPosition = false }, 1);
                }
            }
        }

        private void OnDisable() { if (_bolt != null) _bolt.enabled = false; }

        private void DestroyRain() { if (_rainMaterial != null) Destroy(_rainMaterial); if (_splashMaterial != null) Destroy(_splashMaterial); }
    }
}
