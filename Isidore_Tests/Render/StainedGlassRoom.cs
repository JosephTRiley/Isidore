#if REALISTIC_GLASS
using System;
using System.Diagnostics;
using System.Linq;
using Isidore.Render;

namespace Isidore_Tests
{
    public static partial class StainedGlassTest
    {
        // Spectra follow Wave in ascending wavelength order (blue, green, red).
        static readonly double[] Sky = { 2.04, 1.89, 1.95 };

        static double[] Albedo(string name)
        {
            double[] Tint(double r, double g, double b, double scale = 1) =>
                new[] { b * scale, g * scale, r * scale };

            int shade = name.Last() - '0';
            if (name.StartsWith("floor", StringComparison.Ordinal))
                return Tint(.33, .31, .285, .82 + .075 * shade);
            if (name.StartsWith("wall", StringComparison.Ordinal))
                return Tint(.305, .293, .28, .78 + .08 * shade);
            if (name.StartsWith("arch", StringComparison.Ordinal))
                return Tint(.47, .40, .29, .85 + .105 * shade);
            switch (name)
            {
                case "bronze": return Tint(.38, .215, .077);
                case "brass": return Tint(.81, .52, .15);
                case "trim": return Tint(.54, .47, .36);
                case "lead": return Tint(.072, .061, .054);
                case "mortar": return Tint(.12, .103, .086);
                default: return Tint(.055, .052, .051);
            }
        }

        // Deterministic noise in world coordinates keeps grain aligned across
        // adjacent facets, spectral channels and independently rendered rows.
        static double Noise(double x, double y)
        {
            double Sample(int a, int b)
            {
                unchecked
                {
                    uint h = (uint)(a * 1619 + b * 31337);
                    h = (h ^ (h >> 16)) * 0x7feb352dU;
                    h = (h ^ (h >> 15)) * 0x846ca68bU;
                    return ((h ^ (h >> 16)) & 0xffffff) / 16777216.0;
                }
            }

            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            double u = x - i, v = y - j;
            u *= u * (3 - 2 * u);
            v *= v * (3 - 2 * v);
            return (Sample(i, j) * (1 - u) + Sample(i + 1, j) * u) * (1 - v)
                + (Sample(i, j + 1) * (1 - u) + Sample(i + 1, j + 1) * u) * v;
        }

        sealed class RoomSurface : Reflector
        {
            readonly bool pavement;

            public RoomSurface(string name) : base(new Reflectance(Wave,
                Albedo(name).Select(a => a / Math.PI).ToArray()))
            {
                pavement = name.StartsWith("floor", StringComparison.Ordinal) || name == "grout";
            }

            public override bool ProcessIntersectData(ref RenderRay ray)
            {
                if (!base.ProcessIntersectData(ref ray)) return false;
                var data = ray.IntersectData;
                var r = (Reflectance)data.GetProperty<Reflectance>();
                var p = data.IntersectPt.Comp;
                double x = p[0] + .33 * p[2], y = pavement ? p[2] : p[1] + .42 * p[2];
                double a = Noise(3 * x, 3 * y), b = Noise(12 * x + 17, 12 * y + 15);
                double veins = Math.Pow(Math.Abs(Math.Sin(9 * y + 4 * x + 7 * a + 4 * b)), 13);
                double grain = .56 + .20 * a + .19 * b + .14 * Noise(38 * x - 4, 38 * y + 3)
                    + .23 * Noise(116 * x, 116 * y) + .21 * Noise(320 * x, 320 * y) - .095 * veins;
                for (int c = 0; c < r.Coefficient.Length; c++) r.Coefficient[c] *= grain;
                return true;
            }
        }

        static double GlassTexture(double[] p)
        {
            double a = Noise(9 * p[0], 14 * p[1]), b = Noise(38 * p[0], 63 * p[1]);
            double streak = Noise(142 * p[0] + 4 * a + b, 58 * p[1] + 2 * b);
            return .21 + 1.04 * a + .48 * b + .31 * streak;
        }

        static void SaveRoom(Scene scene, bool gpu)
        {
            const int width = 2160, height = 1728;
            int rows = Environment.Is64BitProcess ? 27 : 4;
            var film = new float[width * height * Channels];
            var albedos = ((Polyshape)scene.Bodies[0]).Shapes.Select(s => s.Name)
                .Distinct().ToDictionary(name => name, Albedo);
            var timer = Stopwatch.StartNew();
            int glass = 0, lit = 0, floor = 0;
            Console.WriteLine("Rendering 1080 x 864 with four samples per pixel on " + (gpu ? "GPU" : "CPU"));
            for (int y = 0; y < height; y += rows)
            {
                var rays = TraceRows(scene, width, height, y, rows, gpu);
                for (int i = 0; i < rays.Length; i += Channels)
                {
                    var first = rays[i].Rays[0].IntersectData;
                    if (!first.Hit) throw new Exception("Camera ray missed the room.");
                    bool tile = first.Body.Name.StartsWith("floor", StringComparison.Ordinal);
                    if (tile) floor++;
                    double high = 0, low = double.MaxValue;
                    for (int c = 0; c < Channels; c++)
                    {
                        var tree = rays[i + c];
                        var last = tree.Rays.Last();
                        double value = LightFraction.CameraRadiance(tree);
                        double transmission = LightFraction.Of(last.Properties);
                        if (!last.IntersectData.Hit && tree.Rays.Count > 1)
                        {
                            // Exterior sky seen through both refracting faces.
                            value += Sky[c] * transmission * GlassTexture(first.IntersectPt.Comp);
                            if (c == 0) glass++;
                        }
                        else if (last.IntersectData.Hit)
                        {
                            // Weak ambient light on the final opaque surface.
                            value += albedos[last.IntersectData.Body.Name][c] * .043 * transmission;
                        }
                        if (!(value >= 0) || double.IsInfinity(value))
                            throw new Exception("Invalid room radiance.");
                        film[y * width * Channels + i + c] = (float)value;
                        high = Math.Max(high, value);
                        low = Math.Min(low, value);
                    }
                    if (tile && high > .10 && high > 2 * low) lit++;
                }
                if (y == 0 || y / rows % 5 == 0 || y + rows >= height)
                    Console.WriteLine("{0}/{1} rows in {2:F1} s", Math.Min(y + rows, height),
                        height, timer.Elapsed.TotalSeconds);
            }
            Console.WriteLine("{0} samples through glass, {1}/{2} floor samples with strong color.", glass, lit, floor);
            if (glass == 0 || floor == 0 || lit < .03 * floor)
                throw new Exception("Missing window or colored light on the floor.");
            SaveFilm(film, width, height);
        }
    }
}
#endif
