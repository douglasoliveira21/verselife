using LifeVerse.Unity.World;
using UnityEngine;

namespace LifeVerse.Unity.Avatar
{
    /// <summary>The dust a body raises where it comes down hard: one puff that spreads along the ground and settles. The graphics setting of particles thins it out or turns it off.</summary>
    public sealed class LandingDust : MonoBehaviour
    {
        /// <summary>0 to 1, from the particles setting.</summary>
        public static float Quality = 1f;
        private ParticleSystem _particles; private Material _material;
        /// <summary>How many puffs were raised and how many specks the last one had (for the checks).</summary>
        public int Puffs { get; private set; }
        public int LastCount { get; private set; }

        public static int CountFor(Airtime.Landing landing, float quality) => Mathf.RoundToInt((landing == Airtime.Landing.Hard ? 34f : landing == Airtime.Landing.Medium ? 16f : 0f) * Mathf.Clamp01(quality));

        public void Raise(Airtime.Landing landing)
        {
            var count = CountFor(landing, Quality); if (count == 0) return;
            if (_particles == null) Make();
            var hard = landing == Airtime.Landing.Hard; var main = _particles.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(hard ? .9f : .5f, hard ? 2.4f : 1.4f); main.startSize = new ParticleSystem.MinMaxCurve(hard ? .22f : .15f, hard ? .55f : .35f);
            _particles.Emit(count); Puffs++; LastCount = count;
        }

        private void Make()
        {
            var host = new GameObject("Landing dust"); host.transform.SetParent(transform, false); host.transform.localPosition = new Vector3(0f, .05f, 0f); host.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // the ring lies on the ground
            _particles = host.AddComponent<ParticleSystem>(); _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _particles.main; main.loop = false; main.playOnAwake = false; main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 80; main.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1f); main.gravityModifier = -.01f;
            var emission = _particles.emission; emission.rateOverTime = 0f;
            var shape = _particles.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = .22f; shape.radiusThickness = .6f;
            var rise = _particles.velocityOverLifetime; rise.enabled = true; rise.space = ParticleSystemSimulationSpace.World; rise.x = new ParticleSystem.MinMaxCurve(0f, 0f); rise.y = new ParticleSystem.MinMaxCurve(.1f, .45f); rise.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            var slow = _particles.limitVelocityOverLifetime; slow.enabled = true; slow.limit = .15f; slow.dampen = .12f;
            var grow = _particles.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, .5f), new Keyframe(1f, 1.7f)));
            var fade = _particles.colorOverLifetime; fade.enabled = true; var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .12f), new GradientAlphaKey(0f, 1f) }); fade.color = gradient;
            var renderer = _particles.GetComponent<ParticleSystemRenderer>(); renderer.renderMode = ParticleSystemRenderMode.Billboard; renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var prototype = Resources.Load<Material>("LifeVerse/EffectMaterial"); _material = prototype != null ? new Material(prototype) : new Material(Shader.Find("HDRP/Unlit"));
            _material.SetColor("_UnlitColor", new Color(.66f, .63f, .57f, .42f)); _material.SetTexture("_UnlitColorMap", ObjectEffects.Soft()); renderer.sharedMaterial = _material;
            _particles.Play();
        }

        private void OnDestroy() { if (_material != null) Destroy(_material); }
    }
}
