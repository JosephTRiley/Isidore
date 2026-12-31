using System;
using System.IO;
using System.Linq;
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
        static void SavePreview(Scene scene)
        {
#if REALISTIC_GLASS
            const int width = 480, height = 384, channels = 3;
            const double span = 7.94;
            var eye = new Point(-3.65, 5.25, -7.6);
            var target = new Point(.80, 1.98, -1.2);
#else
            // Without spectral absorption, show pane identity head-on.
            const int width = 320, height = 320, channels = 1;
            const double span = 4.78;
            var eye = new Point(0, Height, -7.5);
            var target = new Point(0, Height, 0);
#endif
            var forward = (Vector)(target - eye);
            var right = new Vector(0, 1, 0).Cross(forward).CopyNormalize();
            var up = forward.Cross(right).CopyNormalize();
            using (var image = new Bitmap(width, height))
            {
                // Batch only a few rows so the 32-bit test build can render it.
                for (int y0 = 0; y0 < height; y0 += 8)
                {
                    int count = width * Math.Min(8, height - y0);
                    var camera = new Projector { Rays = new RayTree[channels * count] };
                    for (int i = 0; i < count; i++)
                    {
                        double x = (i % width + .5 - width * .5) * span / width;
                        double y = (height * .5 - y0 - i / width - .5) * span / width;
                        var direction = (forward + x * right + y * up).CopyNormalize();
                        for (int c = 0; c < channels; c++)
                        {
                            var ray = new RenderRay(eye, direction);
                            ray.Properties.Add(new Wavelength(Wave[c]));
                            camera.Rays[channels * i + c] = new RayTree(ray);
                        }
                    }
                    while (camera.AnyOpenRayTrees()) scene.Render(ref camera);
                    for (int i = 0; i < count; i++)
                    {
                        int Channel(int c) => Display(camera.Rays[channels * i + c % channels], c);
                        image.SetPixel(i % width, y0 + i / width,
                            Color.FromArgb(Channel(2), Channel(1), Channel(0)));
                    }
                }
                string path = Path.GetFullPath("stained-glass-preview.png");
                image.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                Console.WriteLine("Saved " + path);
            }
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
