#if REALISTIC_GLASS
using System;
using System.Threading.Tasks;
using Bitmap = System.Drawing.Bitmap;
using Color = System.Drawing.Color;

namespace Isidore_Tests
{
    public static partial class StainedGlassTest
    {
        // Three separable box passes approximate a soft bloom. Use a running
        // sum along each scan line, keeping the input radiance unchanged.
        static float[] Blur(float[] film, int width, int height, int radius)
        {
            var result = (float[])film.Clone();
            var temp = new float[film.Length];
            int stride = width * Channels;
            void Line(float[] src, float[] dst, int start, int step, int count)
            {
                double sum = 0;
                for (int i = -radius; i < count; i++)
                {
                    sum += src[start + step * Math.Min(count - 1, i + radius)];
                    if (i > radius) sum -= src[start + step * (i - radius - 1)];
                    if (i >= 0)
                        dst[start + step * i] = (float)(sum / (Math.Min(i, radius) + 1 + radius));
                }
            }
            for (int pass = 0; pass < 3; pass++)
            {
                Parallel.For(0, height, y =>
                {
                    for (int c = 0; c < Channels; c++)
                        Line(result, temp, stride * y + c, Channels, width);
                });
                Parallel.For(0, stride, x => Line(temp, result, x, stride, height));
            }
            return result;
        }

        static int DisplayByte(double value)
        {
            // Filmic highlight compression followed by sRGB encoding.
            double x = Math.Max(0, value);
            double t = x * (2.51 * x + .03) / (x * (2.43 * x + .59) + .14);
            double srgb = t <= .0031308 ? 12.92 * t : 1.055 * Math.Pow(t, 1 / 2.4) - .055;
            return (int)(255 * Math.Min(1, srgb) + .5);
        }

        static void SaveFilm(float[] film, int width, int height)
        {
            var near = Blur(film, width, height, width / 245);
            var wide = Blur(film, width, height, width / 34);
            using (var image = new Bitmap(width / 2, height / 2))
            {
                for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                {
                    double u = (2 * x + 1.0) / image.Width - 1;
                    double v = (2 * y + 1.0) / image.Height - 1;
                    double falloff = Math.Max(.48, 1 - .24 * (u * u + v * v));
                    int Channel(int c)
                    {
                        // Average the four spatial samples in linear light.
                        double sample = 0;
                        for (int j = 0; j < 2; j++)
                        for (int k = 0; k < 2; k++)
                        {
                            int i = ((2 * y + j) * width + 2 * x + k) * Channels + c;
                            sample += film[i] + 1.55 * (.036 * near[i] + .029 * wide[i]);
                        }
                        return DisplayByte(.80 * falloff * sample / 4);
                    }
                    image.SetPixel(x, y, Color.FromArgb(Channel(2), Channel(1), Channel(0)));
                }
                SavePng(image, "stained-glass-full.png");
            }
        }
    }
}
#endif
