using UnityEngine;

namespace DonkaPhiPisa.Props
{
    /// <summary>
    /// Mist for the Pledge Van's drive-off, so it doesn't just vanish: a low bank of mist rolls in down the road ahead
    /// as the shop closes (thin near the van, thick further on), the van pulls away into it trailing exhaust, and it's
    /// swallowed up before it's moved to the exit. Every game makes its own; nothing here is networked.
    /// Uses the ritual's smoke material (Resources/OldPaddle/RitualSmoke), tinted pale grey; no mist if it's missing.
    /// </summary>
    public static class VanMist
    {
        private static readonly Color MistColor = new Color(0.32f, 0.34f, 0.37f, 0.55f);
        private static readonly Color MistColorDeep = new Color(0.26f, 0.28f, 0.31f, 0.8f);
        private static readonly Color ExhaustColor = new Color(0.4f, 0.4f, 0.42f, 0.5f);

        private static Material Material =>
            Resources.Load<Material>(DonkaPhiPisa.Objectives.OldPaddle.StoneAltar.SmokeMaterialResource);

        /// <summary>
        /// Rolls a bank of mist in along the road from <paramref name="from"/> heading <paramref name="dir"/>: a thin veil from
        /// <paramref name="near"/> m out, thick from halfway on to <paramref name="far"/> m. It hangs for a while, then thins away.
        /// </summary>
        public static void RollIn(Vector3 from, Vector3 dir, float near, float far, float width, System.Func<Vector3, float> groundAt)
        {
            Material mat = Material;
            if (mat == null) return;
            dir = Vector3.ProjectOnPlane(dir, Vector3.up).normalized;
            float mid = (near + far) * 0.5f;
            Bank(mat, from, dir, near, mid + 4f, width, 0.55f, MistColor, groundAt);     // the thin veil
            Bank(mat, from, dir, mid, far, width * 1.3f, 1f, MistColorDeep, groundAt);   // the thick of it
        }

        /// <summary>One stretch of mist along the road, from <paramref name="start"/> to <paramref name="end"/> m out, sat on the
        /// ground there. It rolls in over 5 s, drifts, and cleans itself up afterwards.</summary>

        private static void Bank(Material mat, Vector3 from, Vector3 dir, float start, float end, float width, float density,
            Color colour, System.Func<Vector3, float> groundAt)
        {
            Vector3 centre = from + dir * ((start + end) * 0.5f);
            float ground = groundAt != null ? groundAt(centre) : float.NaN;
            centre.y = (float.IsNaN(ground) ? from.y : ground) + 1.3f;

            var go = new GameObject("Van Mist");
            go.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(dir));
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 5f;                                         // it rolls in over a few seconds
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(3.5f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = colour;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0f;
            main.maxParticles = 600;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 20f * density), new Keyframe(0.4f, 55f * density), new Keyframe(1f, 30f * density)));

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(width, 1.8f, end - start);

            // slow, low and drifting: it creeps in and hangs about
            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.25f;
            noise.frequency = 0.15f;
            noise.scrollSpeed = 0.1f;

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.7f), new Keyframe(1f, 1.4f)));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.85f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);

            Render(ps, mat, 8f);
            ps.Play();
            Object.Destroy(go, main.duration + 15f);
        }

        /// <summary>Exhaust puffing from the van's tailpipe while it drives off (parented to the van, left behind in the air).</summary>
        public static ParticleSystem Exhaust(Transform van, Vector3 tailpipeLocal)
        {
            Material mat = Material;
            if (mat == null) return null;
            var go = new GameObject("Van Exhaust");
            go.transform.SetParent(van, false);
            go.transform.localPosition = tailpipeLocal;
            go.transform.localRotation = Quaternion.LookRotation(Vector3.back);
            Vector3 s = van.lossyScale;
            go.transform.localScale = new Vector3(1f / s.x, 1f / s.y, 1f / s.z);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startColor = ExhaustColor;
            main.simulationSpace = ParticleSystemSimulationSpace.World; // it hangs where it was puffed out
            main.gravityModifier = -0.02f;
            main.maxParticles = 300;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 28f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.04f;

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 3f)));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(g);

            Render(ps, mat, 2f);
            ps.Play();
            return ps;
        }

        /// <summary>Draws the particles as soft billboards with the smoke material, sorted by distance, with no shadows.</summary>
        private static void Render(ParticleSystem ps, Material mat, float maxSize)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = maxSize;
        }
    }
}
