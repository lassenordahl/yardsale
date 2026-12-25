using System;
using Ski.Sim;
using Ski.Sim.Play;
using Ski.Sim.Ride;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ski.Game
{
    /// <summary>
    /// The jump on the snow round the skier (beyond the web game): a ring that fills as the crouch charges and turns
    /// gold when it is full, and the ring of the launch and of the landing running out from where they were; in the air, a
    /// mark on the snow straight below, which is what shows the height from above. Laid on
    /// the real shape of the snow. Allocation-free per frame.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after the skier has moved
    public sealed class JumpRingView : MonoBehaviour
    {
        static readonly int FillId = Shader.PropertyToID("_Fill"), TintId = Shader.PropertyToID("_Tint"), BackId = Shader.PropertyToID("_Back"), DiscId = Shader.PropertyToID("_Disc");
        const double M = Units.Metre;
        const int Around = 72, Rows = 3;
        /// <summary>The charge's ring: clear of the skis' tips (m), and how wide its band is.</summary>
        const double Radius = 1.35, Band = .3;
        const double Lasts = .45;
        static readonly Color Filling = new(1f, .42f, .08f, 1), Full = new(1f, .74f, .05f, 1), Wave = new(.13f, .3f, .55f, 1), Under = new(.1f, .2f, .45f, 1);

        SkiGame game;
        Ring charge, wave, under;
        int pops, landings;
        double waveAt = 9, waveX, waveZ, reach, strength, shown, full;

        sealed class Ring
        {
            public MeshRenderer Renderer;
            public Material Material;
            public Mesh Mesh;
            public readonly Vector3[] Verts = new Vector3[(Around + 1) * Rows];
        }

        public static JumpRingView Create(SkiGame game)
        {
            var view = new GameObject("Jump rings").AddComponent<JumpRingView>();
            view.transform.SetParent(game.transform, false);
            view.game = game;
            view.charge = view.Make("Charge");
            view.wave = view.Make("Wave");
            view.under = view.Make("Under");
            view.under.Material.SetFloat(DiscId, 1);
            view.under.Material.SetFloat(FillId, 1);
            return view;
        }

        Ring Make(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ring = new Ring { Mesh = new Mesh { name = name }, Material = new Material(Resources.Load<Shader>("Shaders/JumpRing")) { name = name } };
            ring.Mesh.MarkDynamic();
            var uv = new Vector2[ring.Verts.Length];
            for (int i = 0, k = 0; i <= Around; i++)
                for (var j = 0; j < Rows; j++) uv[k++] = new Vector2(i / (float)Around, j / (Rows - 1f));
            var index = new int[Around * (Rows - 1) * 6];
            for (int i = 0, k = 0; i < Around; i++)
                for (var j = 0; j < Rows - 1; j++)
                {
                    int a = i * Rows + j, b = a + Rows;
                    index[k++] = a; index[k++] = b; index[k++] = a + 1;
                    index[k++] = a + 1; index[k++] = b; index[k++] = b + 1;
                }
            ring.Mesh.SetVertices(ring.Verts);
            ring.Mesh.SetUVs(0, uv);
            ring.Mesh.SetIndices(index, MeshTopology.Triangles, 0);
            ring.Mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000);
            go.AddComponent<MeshFilter>().sharedMesh = ring.Mesh;
            ring.Renderer = go.AddComponent<MeshRenderer>();
            ring.Renderer.sharedMaterial = ring.Material;
            ring.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            ring.Renderer.receiveShadows = false;
            ring.Renderer.enabled = false;
            return ring;
        }

        /// <summary>Lay a ring on the snow, its start at the top of the screen, running clockwise.</summary>
        void Lay(Ring ring, double x, double z, double radius, double band)
        {
            var ground = game.Session.Ground;
            var start = game.Chase.Angle + game.Chase.Cam.Orbit * Math.PI / 180 + Math.PI;
            for (int i = 0, k = 0; i <= Around; i++)
            {
                var a = start - i * 2 * Math.PI / Around;
                double sx = Math.Sin(a) * M, sz = Math.Cos(a) * M;
                for (var j = 0; j < Rows; j++)
                {
                    var r = radius + band * (j / (Rows - 1.0) - .5);
                    double px = x + sx * r, pz = z + sz * r;
                    ring.Verts[k++] = SceneUnits.Point(px, ground.SurfaceY(px, pz) + .04 * M, pz);
                }
            }
            ring.Mesh.SetVertices(ring.Verts);
        }

        void LateUpdate()
        {
            if (!game.Ready || game.Hud.Paused) return;
            var session = game.Session;
            var s = session.S;
            var dt = game.FixedDt > 0 ? game.FixedDt : Math.Min(.04, Time.unscaledDeltaTime);
            var wp = session.ViewPosition();

            var on = !session.WipedOut && s.Grounded && s.Charge > .02;
            // Gone at once when let go: the wave takes over from it.
            shown = on ? shown + (1 - shown) * (1 - Math.Exp(-dt / .04)) : 0;
            charge.Renderer.enabled = on;
            if (on)
            {
                full = s.Charge >= 1 ? full + dt : 0;
                // Drawn in toward the skier as it fills; full, it beats.
                var beat = s.Charge >= 1 ? .06 * Math.Exp(-full * 5) + .025 * Math.Sin(full * 22) : 0;
                Lay(charge, wp.X, wp.Z, Radius * (1.12 - .12 * s.Charge + beat), Band * (s.Charge >= 1 ? 1.25 : 1));
                var tint = s.Charge >= 1 ? Full : Filling;
                tint.a = (float)shown;
                charge.Material.SetColor(TintId, tint);
                charge.Material.SetFloat(FillId, (float)s.Charge);
                charge.Material.SetFloat(BackId, .3f);
            }
            else full = 0;

            if (session.Pops != pops) Burst(wp, 1.6 + 3.4 * session.PopPower, .55 + .4 * session.PopPower);
            else if (session.Landings != landings && !session.WipedOut && session.LandImpact > 1.5)
                Burst(wp, 1.4 + Math.Min(3, .45 * session.LandImpact), Math.Min(.9, .3 + .1 * session.LandImpact));
            pops = session.Pops;
            landings = session.Landings;
            // Straight below, smaller and darker the nearer the snow is: where the skier will come down.
            var high = !session.WipedOut && !s.Grounded ? game.Chase.Air / M : 0;
            under.Renderer.enabled = high > .15;
            if (high > .15)
            {
                var size = .75 + .12 * Math.Min(8, high);
                Lay(under, wp.X, wp.Z, size / 2, size);
                var shade = Under;
                shade.a = (float)(Math.Min(1, high / .5) * (.55 - .03 * Math.Min(8, high)));
                under.Material.SetColor(TintId, shade);
            }
            waveAt += dt;
            var t = waveAt / Lasts;
            wave.Renderer.enabled = t < 1;
            if (t >= 1) return;
            var out_ = 1 - (1 - t) * (1 - t) * (1 - t);
            Lay(wave, waveX, waveZ, .6 + (reach - .6) * out_, .55 * (1 - .6 * t));
            var c = Wave;
            c.a = (float)(strength * (1 - t) * (1 - t * t));
            wave.Material.SetColor(TintId, c);
            wave.Material.SetFloat(FillId, 1);
            wave.Material.SetFloat(BackId, 0);
        }

        void Burst(V3 at, double far, double strong)
        {
            (waveAt, waveX, waveZ, reach, strength) = (0, at.X, at.Z, far, strong);
        }

        void OnDestroy()
        {
            foreach (var ring in new[] { charge, wave, under })
            {
                if (ring == null) continue;
                Destroy(ring.Mesh);
                Destroy(ring.Material);
            }
        }
    }
}
