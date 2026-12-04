using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>
    /// The stream of small glowing dots from the hand of someone editing to the object they edit, like the classic build tool: the dots leave the hand at a steady pace and spacing and
    /// travel straight to the object, where they fade out. The stream lives in the space of the line from the hand to the object, so it bends at once when either moves.
    /// The particles setting thins it out or turns it off.
    /// </summary>
    public sealed class EditBeam : MonoBehaviour
    {
        /// <summary>How fast the dots travel (m/s) and how far apart they are (m).</summary>
        public const float Speed = 3.2f, Spacing = .22f, DotSize = .07f;
        public const int MaxDots = 160;
        public static readonly Color Colour = new Color(.55f, 1f, .95f);

        private ParticleSystem _particles; private Material _material; private float _length;
        public bool Showing { get; private set; }
        public float Length => _length;
        public ParticleSystem Particles => _particles;
        /// <summary>Dots emitted per second, from the pace and the spacing (and the particles setting).</summary>
        public static float RateFor(float quality) => Speed / Spacing * Mathf.Clamp01(quality);

        /// <summary>Points the stream from the hand to the target (Unity space), or stops it (the dots already out finish their way).</summary>
        public void Show(Vector3 hand, Vector3 target, bool on)
        {
            var quality = LandingDust.Quality;
            if (!on || quality <= 0f) { if (Showing && _particles != null) _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting); Showing = false; return; }
            if (_particles == null) Make();
            var line = target - hand; _length = line.magnitude; if (_length < .05f) { _particles.Stop(true, ParticleSystemStopBehavior.StopEmitting); Showing = false; return; }
            transform.SetPositionAndRotation(hand, Quaternion.LookRotation(line / _length, Vector3.up));
            var main = _particles.main; main.startLifetime = _length / Speed; main.maxParticles = Mathf.Clamp(Mathf.CeilToInt(_length / Spacing) + 4, 4, MaxDots);
            var emission = _particles.emission; emission.rateOverTime = RateFor(quality);
            if (!_particles.isEmitting) _particles.Play(true);
            Showing = true;
        }

        private void Make()
        {
            _particles = gameObject.AddComponent<ParticleSystem>(); _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _particles.main; main.loop = true; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.Local;   // the dots ride the line: they follow the hand and the object
            main.startSpeed = Speed; main.startSize = DotSize; main.startColor = Colour; main.gravityModifier = 0f; main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var shape = _particles.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 0f; shape.radius = .001f;   // straight along the line, one behind the other
            var fade = _particles.colorOverLifetime; fade.enabled = true; var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .08f), new GradientAlphaKey(1f, .85f), new GradientAlphaKey(0f, 1f) }); fade.color = gradient;
            var renderer = _particles.GetComponent<ParticleSystemRenderer>(); renderer.renderMode = ParticleSystemRenderMode.Billboard; renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; renderer.receiveShadows = false;
            var prototype = Resources.Load<Material>("LifeVerse/EffectMaterialAdd"); _material = prototype != null ? new Material(prototype) : new Material(Shader.Find("HDRP/Unlit"));
            _material.SetColor("_UnlitColor", new Color(Colour.r, Colour.g, Colour.b, .9f)); _material.SetTexture("_UnlitColorMap", ObjectEffects.Soft()); renderer.sharedMaterial = _material;
        }

        private void OnDestroy() { if (_material != null) Destroy(_material); }
    }
}
