using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Isidore.Maths;
using Isidore.Render;

namespace Isidore_Tests
{
    // Trace the window itself, without enlarging any mesh bounds.
    public static partial class StainedGlassTest
    {
        const double Height = 2.43, Thickness = .008, Index = 1.52;
        static readonly double[] Wave = { 460e-9, 540e-9, 630e-9 };

        // Interior samples in polar coordinates around the rose. Transmittance
        // follows the wavelength order above (the reverse of window.mtl RGB).
        static readonly (string Name, double Radius, double Angle, double[] T)[] Panes =
        {
            ("ruby",   0,    0,      new[] { .022, .008, .720 }),
            ("honey",  .107, 0,      new[] { .008, .170, .930 }),
            ("gold",   .100, 90,     new[] { .032, .510, .980 }),
            ("pearl",  .229, 105,    new[] { .500, .780, .940 }),
            ("violet", .350, 94,     new[] { .570, .022, .270 }),
            ("ice",    .350, 105,    new[] { .920, .500, .015 }),
            ("cobalt", .350, 124,    new[] { .740, .072, .012 }),
            ("jade",   .630, 107.35, new[] { .230, .560, .008 })
        };

        internal enum ImageMode { None, Preview, Full }

        public static bool Run() => Run(false, ImageMode.None);

        public static bool Run(bool gpu, bool preview) =>
            Run(gpu, preview ? ImageMode.Preview : ImageMode.None);

        internal static bool Run(bool gpu, ImageMode image)
        {
#if !REALISTIC_GLASS
            if (image == ImageMode.Full)
            {
                Console.Error.WriteLine("--full requires lighting and realistic glass. Use a dev build or choose --preview.");
                return false;
            }
#endif
            try
            {
                var scene = new Scene();
#if GPU_TRACER
                scene.UseGPU = gpu;
#else
                if (gpu) throw new NotSupportedException("This build has no GPU tracer.");
#endif
                var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "Inputs", "StainedGlass");
                var room = Isidore.Load.OBJ.Load(Path.Combine(folder, "room.obj"));
                var window = Isidore.Load.OBJ.Load(Path.Combine(folder, "window.obj"));
                room.Shapes.AddRange(window.Shapes);
                foreach (var shape in room.Shapes)
                {
                    var pane = Panes.SingleOrDefault(p => p.Name == shape.Name);
                    if (pane.Name != null)
                    {
                        var glass = new Transparency(new RefractiveIndex(Wave,
                            new[] { Index, Index, Index }));
#if REALISTIC_GLASS
                        glass.SpectralAbsorption = pane.T.Select(t => -Math.Log(t) / Thickness).ToArray();
#endif
                        shape.Materials.Add(new MaterialStack(glass));
                    }
#if REALISTIC_GLASS
                    else if (image == ImageMode.Full)
                        shape.Materials.Add(new MaterialStack(new RoomSurface(shape.Name)));
                    else if (shape.Name.StartsWith("floor", StringComparison.Ordinal))
                    {
                        var matte = new Reflector(new Reflectance(Wave, new[] { .1, .1, .1 }));
                        shape.Materials.Add(new MaterialStack(matte));
                    }
#endif
                }
                scene.Bodies.Add(room);
#if REALISTIC_GLASS
                scene.Sources.Add(new PointSource(new Point(-31, 50, 41), 4 * Math.PI * 5200 * 25));
                if (image == ImageMode.Full)
                    scene.Sources.Add(new PointSource(new Point(-2, 5.6, -4.1), 4 * Math.PI * 32 * .73));
#endif
                scene.AdvanceToTime(0, true);
                CheckPanes(scene);
                if (image != ImageMode.None) SaveImage(scene, image, gpu);
#if REALISTIC_GLASS
                // The floor ratio isolates the exterior lamp through the ruby pane.
                if (image == ImageMode.Full) scene.Sources[1].On = false;
                CheckFloor(scene, window);
#endif
#if GPU_TRACER
                if (gpu && !scene.UseGPU) throw new Exception("GPU search fell back to CPU.");
#endif
                Console.WriteLine("Stained glass passed on " + (gpu ? "GPU" : "CPU"));
                return true;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Stained glass failed: " + error);
                return false;
            }
        }

        static RayTree[] Trace(Scene scene, IEnumerable<Point> origins, Vector direction)
        {
            var paths = new List<RayTree>();
            foreach (var origin in origins)
                foreach (double wavelength in Wave)
                {
                    var ray = new RenderRay(origin, direction);
                    ray.Properties.Add(new Wavelength(wavelength));
                    paths.Add(new RayTree(ray));
                }
            var camera = new Projector { Rays = paths.ToArray() };
            while (camera.AnyOpenRayTrees()) scene.Render(ref camera);
            return camera.Rays;
        }

        static void CheckPanes(Scene scene)
        {
            var origins = Panes.Select(p =>
            {
                double angle = p.Angle * Math.PI / 180, r = 1.90 * p.Radius;
                return new Point(r * Math.Cos(angle), Height + r * Math.Sin(angle), -.4);
            });
            var paths = Trace(scene, origins, new Vector(0, 0, 1));
            for (int i = 0; i < paths.Length; i++)
            {
                var pane = Panes[i / Wave.Length];
                int channel = i % Wave.Length;
                var path = paths[i].Rays;
                string label = pane.Name + " at " + Wave[channel] * 1e9 + " nm";
                if (path.Count != 3 || path[0].IntersectData.Body?.Name != pane.Name ||
                    path[1].IntersectData.Body?.Name != pane.Name || path[2].IntersectData.Hit)
                    throw new Exception(label + " did not cross both faces and escape.");
                Near(path[1].IntersectData.Travel, Thickness, label + " thickness");
                Near(path[1].Properties.OfType<RefractiveIndex>().Single().Coefficient.Single(),
                    Index, label + " inside glass");
                Near(path[2].Properties.OfType<RefractiveIndex>().Single().Coefficient.Single(),
                    1, label + " back in air");
#if REALISTIC_GLASS
                double reflection = Math.Pow((Index - 1) / (Index + 1), 2);
                Near(LightFraction.Of(path[2].Properties), pane.T[channel] *
                    Math.Pow(1 - reflection, 2), label + " transmission");
#endif
            }
            Console.WriteLine("Checked {0} pane paths.", paths.Length);
        }

#if REALISTIC_GLASS
        static void CheckFloor(Scene scene, Polyshape window)
        {
            // Extend the line from the lamp through the ruby center to the floor.
            double factor = Height / (50 - Height);
            var foot = new Point(31 * factor, .02, .024 + (.024 - 41) * factor);
            double[] Measure() => Trace(scene, new[] { foot }, new Vector(0, -1, 0))
                .Select(tree => LightFraction.CameraRadiance(tree)).ToArray();
            var stained = Measure();
            foreach (var pane in window.Shapes)
                foreach (var glass in pane.Materials.SelectMany(stack => stack).OfType<Transparency>())
                    glass.SpectralAbsorption = null;
            var clear = Measure();

            // Snell's law gives the distance traveled inside the pane. Dividing
            // by the clear control cancels interface, lamp and floor factors.
            double dz = 41 - .024;
            double cosAir = dz / Math.Sqrt(31 * 31 + Math.Pow(50 - Height, 2) + dz * dz);
            double cosGlass = Math.Sqrt(1 - (1 - cosAir * cosAir) / (Index * Index));
            var ruby = Panes.Single(p => p.Name == "ruby");
            for (int c = 0; c < Wave.Length; c++)
                Near(stained[c] / clear[c], Math.Pow(ruby.T[c], 1 / cosGlass),
                    "Floor transmission at " + Wave[c] * 1e9 + " nm");
            Console.WriteLine("Checked 24 spectral transmissions and 3 floor ratios.");
        }
#endif

        static void Near(double actual, double expected, string label)
        {
            if (!(Math.Abs(actual - expected) < 1e-9))
                throw new Exception($"{label}: expected {expected:R}, got {actual:R}.");
        }
    }
}
