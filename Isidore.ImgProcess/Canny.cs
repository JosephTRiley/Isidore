using System;
using System.Linq;
using Isidore.Maths;

namespace Isidore.ImgProcess
{
    /// <summary>
    /// Canny image processing
    /// </summary>
    public class Canny
    {
        /// <summary>
        /// Applies Canny edge processing to an array
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="arr"> Array </param>
        /// <param name="HiRelThresh"> Edge thinning high relative 
        /// threshold </param>
        /// <param name="LowRelThresh">Edge thinning low relative 
        /// threshold </param>
        /// <returns> 1st: Canny edge array, 2nd: 
        /// Dimension 0 gradient image, 3rd: Dimension 1 gradient image
        /// 4th: Edge magnitude, 5th: Edge angle, 
        /// 6th: Edge direction </returns>
        public static Tuple<bool[,], double[,], double[,], 
            double[,], double[,], int[,]> Process<T>
            (T[,] arr, double HiRelThresh, double LowRelThresh)
        {
            return Process(arr, HiRelThresh, LowRelThresh, 0);
        }

        /// <summary>
        /// Applies Canny edge detection after Gaussian smoothing. Sigma is
        /// the standard deviation in pixels. Zero disables smoothing.
        /// </summary>
        public static Tuple<bool[,], double[,], double[,],
            double[,], double[,], int[,]> Process<T>
            (T[,] arr, double HiRelThresh, double LowRelThresh, double sigma)
        {
            // The kernel has 2 * floor(2 * sigma) + 1 entries.
            if (double.IsNaN(sigma) || sigma < 0 || sigma >= (int.MaxValue + 1.0) / 4)
                throw new ArgumentOutOfRangeException(nameof(sigma));

            int len0 = arr.GetLength(0);
            int len1 = arr.GetLength(1);

            // Steps 1 and 2: optional smoothing, then intensity gradients.
            var SobelTuple = sigma == 0 ? Sobel.Process(arr) :
                Sobel.Process(Smooth(Operator.Convert<T, double>(arr), sigma));
            double[,] Mag = SobelTuple.Item1;
            double[,] G0 = SobelTuple.Item2;
            double[,] G1 = SobelTuple.Item3;

            double[] minMax = Stats.MinMax(Mag);
            if (minMax[1] > 0)
                Mag = Operator.Divide(Mag, minMax[1]);

            // Step 3, 4, & 5: Gradient edge angle, 
            // Directional bins, & Edge Thinning
            double[,] Angle = new double[len0, len1];
            int[,] Dir = new int[len0, len1];
            bool[,] EdgeHi = new bool[len0, len1];
            bool[,] EdgeLow = new bool[len0, len1];
            for (int idx0 = 1; idx0 < len0-1; idx0++)
                for (int idx1 = 1; idx1 < len1-1; idx1++)
                {
                    if (Mag[idx0, idx1] >= LowRelThresh)
                    {
                        Angle[idx0, idx1] = Math.Atan2(G1[idx0, idx1], 
                            G0[idx0, idx1]) * 180.0 / Math.PI;
                        // Angle Bin 1
                        if (Angle[idx0, idx1] >= -22.5 && 
                            Angle[idx0, idx1] < 22.5 || 
                            Angle[idx0, idx1] < -157.5 || 
                            Angle[idx0, idx1] > 157.5)
                        {
                            Dir[idx0, idx1] = 1;
                            if (Mag[idx0, idx1] > Mag[idx0 + 1, idx1] && 
                                Mag[idx0, idx1] >= Mag[idx0 - 1, idx1])
                            {
                                if (Mag[idx0, idx1] >= HiRelThresh)
                                    EdgeHi[idx0, idx1] = true;
                                else
                                    EdgeLow[idx0, idx1] = true;
                            }
                        }

                        // Angle Bin 2
                        if (Angle[idx0, idx1] >= -112.5 && 
                            Angle[idx0, idx1] < -67.5 || 
                            Angle[idx0, idx1] >= 67.5 && 
                            Angle[idx0, idx1] < 112.5)
                        {
                            Dir[idx0, idx1] = 2;
                            if (Mag[idx0, idx1] > Mag[idx0, idx1+1] && 
                                Mag[idx0, idx1] >= Mag[idx0, idx1-1])
                            {
                                if (Mag[idx0, idx1] >= HiRelThresh)
                                    EdgeHi[idx0, idx1] = true;
                                else
                                    EdgeLow[idx0, idx1] = true;
                            }
                        }

                        // Angle Bin 3
                        if (Angle[idx0, idx1] >= -67.5 && 
                            Angle[idx0, idx1] < -22.5 ||
                           Angle[idx0, idx1] >= 112.5 && 
                           Angle[idx0, idx1] < 157.5)
                        {
                            Dir[idx0, idx1] = 3;
                            if (Mag[idx0, idx1] > Mag[idx0 + 1, idx1 - 1] && 
                                Mag[idx0, idx1] >= Mag[idx0 - 1, idx1 + 1])
                            {
                                if (Mag[idx0, idx1] >= HiRelThresh)
                                    EdgeHi[idx0, idx1] = true;
                                else
                                    EdgeLow[idx0, idx1] = true;
                            }
                        }

                        // Angle Bin 4
                        if (Angle[idx0, idx1] >= -157.5 && 
                            Angle[idx0, idx1] < -112.5 ||
                           Angle[idx0, idx1] >= 22.5 && 
                           Angle[idx0, idx1] < 67.5)
                        {
                            Dir[idx0, idx1] = 4;
                            if (Mag[idx0, idx1] > Mag[idx0 + 1, idx1 + 1] && 
                                Mag[idx0, idx1] >= Mag[idx0 - 1, idx1 - 1])
                            {
                                if (Mag[idx0, idx1] >= HiRelThresh)
                                    EdgeHi[idx0, idx1] = true;
                                else
                                    EdgeLow[idx0, idx1] = true;
                            }
                        }
                    }
                    else
                        Mag[idx0, idx1] = 0;
                }

            // Step 6: Hysteresis
            bool converge = true;
            while (converge)
            {
                converge = false;
                for (int idx0 = 1; idx0 < len0 - 1; idx0++)
                    for (int idx1 = 1; idx1 < len1 - 1; idx1++)
                    {
                        if (EdgeHi[idx0, idx1])
                        {
                            for (int sidx0 = -1; sidx0 <= 1; sidx0++)
                                for (int sidx1 = -1; sidx1 <= 1; sidx1++)
                                    if (EdgeLow[idx0 + sidx0, idx1 + sidx1])
                                    {
                                        EdgeHi[idx0 + sidx0, idx1 + sidx1] 
                                            = true;
                                        EdgeLow[idx0 + sidx0, idx1 + sidx1] 
                                            = false;
                                        // Tags that some low has switch over
                                        converge = true;
                                    }
                        }
                    }
            }

            return Tuple.Create(EdgeHi, G0, G1, Mag, Angle, Dir);
        }

        // A Gaussian separates into two 1-D passes. Repeat edge pixels
        // in both passes, as Sobel does when computing the gradients.
        private static double[,] Smooth(double[,] image, double sigma)
        {
            int radius = Math.Max(1, (int)(2 * sigma));
            double[] kernel = Distribution.Gaussian(1.0, sigma, 2 * radius + 1);
            // For very small sigma, the Gaussian collapses to a single pixel.
            if (kernel[radius - 1] == 0)
                return image;
            double sum = kernel.Sum();
            for (int k = 0; k < kernel.Length; k++)
                kernel[k] /= sum;

            int rows = image.GetLength(0), cols = image.GetLength(1);
            var horizontal = new double[rows, cols];
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                    for (int k = 0; k < kernel.Length; k++)
                    {
                        int col = Math.Max(0, Math.Min(j + k - radius, cols - 1));
                        horizontal[i, j] += kernel[k] * image[i, col];
                    }

            var result = new double[rows, cols];
            for (int i = 0; i < rows; i++)
                for (int k = 0; k < kernel.Length; k++)
                {
                    int row = Math.Max(0, Math.Min(i + k - radius, rows - 1));
                    for (int j = 0; j < cols; j++)
                        result[i, j] += kernel[k] * horizontal[row, j];
                }
            return result;
        }

        /// <summary>
        /// Applies Canny edge processing to an array
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="arr"> Array </param>
        /// <param name="HiRelThresh"> Edge thinning high relative 
        /// threshold </param>
        /// <param name="LowRelThresh">Edge thinning low relative 
        /// threshold </param>
        /// <returns>1st: Canny edge array, 2nd: Edge magnitude, 
        /// 3rd: Edge direction </returns>
        public static Tuple<bool[,], double[,], int[,]> ShortProcess<T>
            (T[,] arr, double HiRelThresh, double LowRelThresh)
        {
            return ShortProcess(arr, HiRelThresh, LowRelThresh, 0);
        }

        /// <summary>
        /// Returns edges, magnitude and direction with Gaussian smoothing
        /// of standard deviation sigma pixels (zero disables smoothing).
        /// </summary>
        public static Tuple<bool[,], double[,], int[,]> ShortProcess<T>
            (T[,] arr, double HiRelThresh, double LowRelThresh, double sigma)
        {
            var output = Process(arr, HiRelThresh, LowRelThresh, sigma);
            return Tuple.Create(output.Item1, output.Item4, output.Item6);
        }

        /// <summary>
        /// Applies Canny edge processing to an array
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="arr"> Array </param>
        /// <param name="HiRelThresh"> Edge thinning high relative 
        /// threshold </param>
        /// <param name="LowRelThresh">Edge thinning low relative 
        /// threshold </param>
        /// <returns> Canny edge array </returns>
        public static bool[,] Image<T>(T[,] arr, double HiRelThresh, 
            double LowRelThresh)
        {
            return Image(arr, HiRelThresh, LowRelThresh, 0);
        }

        /// <summary>
        /// Returns edges with Gaussian smoothing of standard deviation
        /// sigma pixels (zero disables smoothing).
        /// </summary>
        public static bool[,] Image<T>(T[,] arr, double HiRelThresh,
            double LowRelThresh, double sigma)
        {
            return Process(arr, HiRelThresh, LowRelThresh, sigma).Item1;
        }

    }
}
