using System;
using Isidore.ImgProcess;

namespace Isidore_Tests
{
    public static class CannyTest
    {
        public static bool Run()
        {
            foreach (int background in new[] { 0, 100, 300, 1100 })
            {
                // Keep the noise identical so only the background changes.
                var random = new Random(3);
                var image = new double[80, 80];
                for (int i = 0; i < 80; i++)
                    for (int j = 0; j < 80; j++)
                    {
                        bool square = i >= 25 && i < 55 && j >= 25 && j < 55;
                        image[i, j] = background + (square ? 60 : 0) +
                            18 * (random.NextDouble() + random.NextDouble() - 1);
                    }

                var edges = Canny.Process(image, 0.3, 0.1).Item1;
                int outline = 0;
                for (int i = 23; i <= 57; i++)
                    for (int j = 23; j <= 57; j++)
                        if (edges[i, j] && (i <= 27 || i >= 53 || j <= 27 || j >= 53))
                            outline++;
                if (outline != 130)
                {
                    Console.WriteLine($"Canny found {outline} outline pixels at brightness {background}, expected 130.");
                    return false;
                }
            }

            var ramp = Sobel.Process(new int[,] { { 2, 3, 4 } }).Item1;
            return ramp[0, 0] == 4 && ramp[0, 1] == 8 && ramp[0, 2] == 4;
        }
    }
}
