using System;
using System.Linq;
using LifeVerse.Shared.Land;
using LifeVerse.Shared.Terrain;
using LifeVerse.Unity.Audio;
using LifeVerse.Unity.World;
using NUnit.Framework;
using UnityEngine;

namespace LifeVerse.Unity.Tests.EditMode
{
    /// <summary>The weather of an island: the random weather, the rain fading in, the ground getting wet, the puddles, the rings where drops land, lightning and the wind of each weather.</summary>
    public sealed class WeatherTests
    {
        private GameObject _root; private IslandEnvironment _sky; private TerrainView _ground; private Camera _camera;
        private Func<DateTimeOffset> _clock;

        [SetUp]
        public void SetUp()
        {
            _clock = IslandEnvironment.Clock; _root = new GameObject("weather test");
            _ground = new GameObject("Ground").AddComponent<TerrainView>(); _ground.transform.SetParent(_root.transform); _ground.AlbedoSize = 64; _ground.Apply(new TerrainMap());
            _camera = new GameObject("Camera").AddComponent<Camera>(); _camera.transform.SetParent(_root.transform); _camera.transform.position = new Vector3(0f, 3f, 0f);
            _sky = new GameObject("Sky").AddComponent<IslandEnvironment>(); _sky.transform.SetParent(_root.transform); _sky.Initialize(_camera, _ground.Map.SeaLevel); _sky.Ground = _ground; _sky.DayNightCycle = false; _sky.Hour = 12f;
        }

        [TearDown]
        public void TearDown() { IslandEnvironment.Clock = _clock; if (_root != null) UnityEngine.Object.DestroyImmediate(_root); }

        private void Run(float seconds, float step = .25f) { for (var t = 0f; t < seconds; t += step) _sky.Apply(step); }

        [Test]
        public void ARandomIslandShowsTheWeatherOfItsCycleAndItChangesWithTheTime()
        {
            _sky.IslandId = Guid.Parse("4f6a1b2c-3d4e-5f60-7182-93a4b5c6d7e8"); _sky.Weather = WeatherCycle.Random;
            var start = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero); var seen = new System.Collections.Generic.HashSet<string>();
            for (var i = 0; i < 40; i++)
            {
                var at = start.AddMinutes(20 * i); IslandEnvironment.Clock = () => at;
                Assert.AreEqual(WeatherCycle.At(_sky.IslandId, at), _sky.WeatherShown); Assert.AreEqual(WeatherCycle.Random, _sky.WeatherChosen); seen.Add(_sky.WeatherShown);
            }
            Assert.GreaterOrEqual(seen.Count, 3, "o tempo muda ao longo do dia: " + string.Join(",", seen));
            _sky.Weather = "rain"; Assert.AreEqual("rain", _sky.WeatherShown, "um tempo fixo fica fixo");
        }

        [Test]
        public void TheRainFadesInTheGroundSoaksAndDriesSlowly()
        {
            _sky.Weather = "storm"; _sky.Apply(.25f);
            Assert.Less(_sky.RainAmount, .2f, "a chuva não começa de uma vez");
            Run(IslandEnvironment.RainFadeSeconds + 1f); Assert.AreEqual(1f, _sky.RainAmount, 1e-3f);
            Run(IslandEnvironment.SoakSeconds); Assert.Greater(_sky.Wetness, .95f, "meio minuto de temporal encharca o chão");
            Assert.AreEqual(TerrainView.ToneAt(_sky.Wetness), _ground.Wetness >= 0f ? TerrainView.ToneAt(_ground.Wetness) : -1f, .02f); Assert.Greater(_ground.Wetness, .95f, "o terreno recebe a umidade");
            _sky.Weather = "clear"; Run(20f);
            Assert.AreEqual(0f, _sky.RainAmount, 1e-3f, "a chuva para"); Assert.Greater(_sky.Wetness, .8f, "mas o chão continua molhado um tempo");
            Run(IslandEnvironment.DrySeconds + 5f); Assert.AreEqual(0f, _sky.Wetness, 1e-3f, "e seca ao sol");
        }

        [Test]
        public void WetGroundIsDarkerAndShinesLikeWater()
        {
            Assert.AreEqual(1f, TerrainView.ToneAt(0f), 1e-4f); Assert.AreEqual(TerrainView.WetDarkening, TerrainView.ToneAt(1f), 1e-4f);
            _sky.SetWetness(1f);
            var material = _ground.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual(TerrainView.WetSmoothness, material.GetFloat("_Smoothness"), 1e-3f); Assert.AreEqual(TerrainView.WetDarkening, material.GetColor("_BaseColor").r, 1e-3f);
            _sky.SetWetness(0f); Assert.AreEqual(TerrainView.DrySmoothness, material.GetFloat("_Smoothness"), 1e-3f); Assert.AreEqual(1f, material.GetColor("_BaseColor").r, 1e-3f);
        }

        [Test]
        public void PuddlesLieOnlyOnFlatDryLandAndAlwaysInTheSamePlaces()
        {
            var map = _ground.Map; var cells = Mathf.CeilToInt(map.HalfExtent / RainPuddles.Cell); var found = 0;
            for (var iz = -cells; iz <= cells; iz++)
                for (var ix = -cells; ix <= cells; ix++)
                {
                    if (!RainPuddles.Candidate(map, ix, iz, 5, out var c, out var r, out _, out _)) continue; found++;
                    Assert.Greater(map.SampleHeight(c.x, c.y), map.SeaLevel + .1f, "nunca debaixo do mar");
                    Assert.IsTrue(RainPuddles.Candidate(map, ix, iz, 5, out var again, out _, out _, out _) && again == c, "sempre no mesmo lugar");
                    Assert.That(r, Is.InRange(.8f, 2.7f));
                }
            Assert.Greater(found, 10, "a ilha tem poças");
            var steep = new TerrainMap(); for (var i = 0; i < 12; i++) steep.Apply(TerrainTool.Raise, 0f, 0f, 24f, 1f);
            var onTheHill = 0; for (var iz = -2; iz <= 1; iz++) for (var ix = -2; ix <= 1; ix++) if (RainPuddles.Candidate(steep, ix, iz, 5, out var c, out var r, out _, out _) && Vector2.Distance(c, Vector2.zero) > 6f && Vector2.Distance(c, Vector2.zero) < 18f) onTheHill++;
            Assert.AreEqual(0, onTheHill, "nenhuma poça na encosta do morro");
            var drowned = new TerrainMap(); drowned.SetSeaLevel(TerrainMap.MaxSeaLevel); var under = 0;
            for (var iz = -cells; iz <= cells; iz++) for (var ix = -cells; ix <= cells; ix++) if (RainPuddles.Candidate(drowned, ix, iz, 5, out _, out _, out _, out _)) under++;
            Assert.AreEqual(0, under, "com o mar por cima, nenhuma poça");
        }

        [Test]
        public void PuddlesAppearAsTheGroundGetsWetAroundTheCamera()
        {
            _sky.Weather = "clear"; _sky.SetWetness(.3f); _sky.Apply(.1f); Assert.AreEqual(0, _sky.Puddles.Shown, "chão só úmido: sem poças");
            _sky.SetWetness(1f); _sky.Apply(.1f);
            Assert.Greater(_sky.Puddles.Shown, 5); Assert.LessOrEqual(_sky.Puddles.Shown, RainPuddles.Max); Assert.AreEqual(1f, _sky.PuddleAmount, 1e-3f);
            foreach (var c in _sky.Puddles.Centres) Assert.Less(Vector2.Distance(new Vector2(c.x, c.z), new Vector2(_camera.transform.position.x, _camera.transform.position.z)), RainPuddles.Reach + 1f);
            var before = _sky.Puddles.Centres.ToList(); _sky.Apply(.1f); CollectionAssert.AreEquivalent(before, _sky.Puddles.Centres.ToList(), "parado, as mesmas poças");
            _sky.SetWetness(0f); _sky.Apply(.1f); Assert.AreEqual(0, _sky.Puddles.Shown, "seco, as poças somem");
        }

        [Test]
        public void DropsLeaveRingsOnTheGroundAroundTheCamera()
        {
            _sky.Weather = "storm"; Run(IslandEnvironment.RainFadeSeconds + 1f);
            var before = _sky.Splashes; Run(1f, .1f);
            Assert.Greater(_sky.Splashes - before, IslandEnvironment.SplashesPerSecond * .5f, "uns trezentos respingos por segundo no temporal");
            _sky.RainQuality = 0f; Run(IslandEnvironment.RainFadeSeconds + 1f); before = _sky.Splashes; Run(1f, .1f); Assert.AreEqual(before, _sky.Splashes, "sem chuva (efeitos desligados), sem respingos");
        }

        [Test]
        public void AStormHasLightningAndThenThunderOtherWeathersDoNot()
        {
            var thunders = 0; var delay = -1f; _sky.Thunder += (seconds, loud) => { thunders++; delay = seconds; };
            _sky.Weather = "rain"; Run(60f, .5f); Assert.AreEqual(0, _sky.Strikes, "chuva sem raios");
            _sky.Weather = "storm"; Run(60f, .05f); Assert.GreaterOrEqual(_sky.Strikes, 2, "um minuto de temporal tem raios"); Assert.AreEqual(_sky.Strikes, thunders); Assert.That(delay, Is.InRange(.5f, 4.1f), "o trovão vem depois");
            Assert.Greater(IslandEnvironment.FlashAt(.03f), .9f); Assert.AreEqual(0f, IslandEnvironment.FlashAt(.6f)); Assert.Greater(IslandEnvironment.FlashAt(.2f), .5f, "dois clarões");
        }

        [Test]
        public void ThereIsNoWindInClearWeatherAndOnlyABreezeInCloudsAndFog()
        {
            float Wind(string weather, float height = 0f) => AmbientLevels.Compute(300f, false, height, weather).Wind;
            Assert.AreEqual(0f, Wind("clear")); Assert.AreEqual(0f, Wind("clear", 30f), "nem no alto");
            Assert.Less(Wind("fog"), Wind("cloudy")); Assert.Less(Wind("cloudy"), .05f, "nublado: brisa fraca"); Assert.Less(Wind("cloudy"), Wind("rain")); Assert.Less(Wind("rain"), Wind("storm"));
            Assert.Greater(Wind("cloudy", 30f), Wind("cloudy"), "o vento sobe com a altura");
        }
    }
}
