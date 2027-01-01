using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Isidore.Maths;
using Isidore.Render;
using Bitmap = System.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Isidore_Tests
{
    public static partial class StainedGlassTest
    {
        // Keep image generation opt-in. The numerical checks use linear values
        // before the display curve and do not depend on pixels or file output.
        static void SaveImage(Scene scene, ImageMode mode, bool gpu)
        {
#if REALISTIC_GLASS
            if (mode == ImageMode.Full)
            {
                SaveRoom(scene, gpu);
                return;
            }
            const int width = 480, height = 384;
#else
            const int width = 320, height = 320;
#endif
            using (var image = new Bitmap(width, height))
            {
                for (int y0 = 0; y0 < height; y0 += 8)
                {
                    var rays = TraceRows(scene, width, height, y0, 8, gpu);
                    for (int i = 0; i < rays.Length / Channels; i++)
                    {
                        int Channel(int c) => Display(rays[Channels * i + c % Channels], c);
                        image.SetPixel(i % width, y0 + i / width,
                            Color.FromArgb(Channel(2), Channel(1), Channel(0)));
                    }
                }
                SavePng(image, "stained-glass-preview.png");
            }
        }

        static void SavePng(Bitmap image, string name)
        {
            string path = Path.GetFullPath(name);
            image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            Console.WriteLine("Saved " + path);
        }

#if REALISTIC_GLASS
        const int Channels = 3;
#else
        const int Channels = 1;
#endif

        // Use the same camera for the diagnostic and full images. Limit the
        // number of live ray trees so a full image fits in a 32-bit test run.
        static RayTree[] TraceRows(Scene scene, int width, int height, int y0, int rows, bool gpu)
        {
#if REALISTIC_GLASS
            const double span = 7.94;
            var eye = new Point(-3.65, 5.25, -7.6);
            var target = new Point(.80, 1.98, -1.2);
#else
            // Without spectral absorption, show pane identity head-on.
            const double span = 4.78;
            var eye = new Point(0, Height, -7.5);
            var target = new Point(0, Height, 0);
#endif
            var forward = (Vector)(target - eye);
            var right = new Vector(0, 1, 0).Cross(forward).CopyNormalize();
            var up = forward.Cross(right).CopyNormalize();
            int count = width * Math.Min(rows, height - y0);
            var rays = new RayTree[Channels * count];
            Parallel.For(0, count, i =>
            {
                double x = (i % width + .5 - width * .5) * span / width;
                double y = (height * .5 - y0 - i / width - .5) * span / width;
                var direction = (forward + x * right + y * up).CopyNormalize();
                for (int c = 0; c < Channels; c++)
                {
                    var ray = new RenderRay(eye, direction);
                    ray.Properties.Add(new Wavelength(Wave[c]));
                    rays[Channels * i + c] = new RayTree(ray);
                }
            });
            var camera = new Projector { Rays = rays };
            while (camera.AnyOpenRayTrees()) scene.Render(ref camera);
#if GPU_TRACER
            if (gpu && !scene.UseGPU) throw new Exception("GPU search fell back to CPU.");
#endif
            return camera.Rays;
        }

        static int Display(RayTree tree, int channel)
        {
            var first = tree.Rays[0].IntersectData;
            var last = tree.Rays.Last();
            var name = first.Body?.Name;
            bool transmitted = tree.Rays.Count > 1 && !last.IntersectData.Hit;
            double value = name == "lead" || name == "grout" ? .003 : .035;
#if REALISTIC_GLASS
            value += LightFraction.CameraRadiance(tree);
            if (transmitted) value = 2 * LightFraction.Of(last.Properties);
#else
            if (transmitted) value = 2 * Panes.Single(p => p.Name == name).T[channel];
#endif
            if (!(value >= 0) || double.IsInfinity(value))
                throw new Exception("Invalid preview radiance.");
            return (int)Math.Round(255 * Math.Pow(value / (1 + value), 1 / 2.2));
        }
    }
}
