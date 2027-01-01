using System;
using Isidore.Maths;

namespace Isidore.ImgProcess
{
    /// <summary>
    /// Sobel edge image processing
    /// </summary>
    public class Sobel
    {
        /// <summary>
        /// First dimension kernel
        /// </summary>
        public static double[,] Sob0 = new double[,] {{-1,-2,-1},
                                                { 0, 0, 0},
                                                { 1, 2, 1}};

        /// <summary>
        /// Second dimension kernel
        /// </summary>
        public static double[,] Sob1 = new double[,] {{-1, 0, 1},
                                                {-2, 0, 2},
                                                {-1, 0, 1}};

        /// <summary>
        /// Applies Sobel edge detection to an array 
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="arr"> Array </param>
        /// <returns> 1st: edge detected image, 2nd: Dimension 0 gradient 
        /// image, 3rd: Dimension 1 gradient image. </returns>
        public static Tuple<double[,], double[,], double[,]> 
            Process<T>(T[,] arr)
        {
            Func<double, double> sqrt = x => Math.Sqrt(x);

            double[,] dArr = Operator.Convert<T, double>(arr);
            // Repeat the border so the image background does not create
            // an artificial edge when Canny normalizes by peak magnitude.
            int rows = dArr.GetLength(0);
            int cols = dArr.GetLength(1);
            double[,] padded = new double[rows + 2, cols + 2];
            if (rows > 0 && cols > 0)
                for (int i = 0; i < rows + 2; i++)
                {
                    int row = Math.Min(Math.Max(i - 1, 0), rows - 1);
                    for (int j = 0; j < cols + 2; j++)
                        padded[i, j] = dArr[row, Math.Min(Math.Max(j - 1, 0), cols - 1)];
                }

            double[,] G0 = Interior(Arr.Convolve(padded, Sob0));
            double[,] G1 = Interior(Arr.Convolve(padded, Sob1));
            double[,] G2 = Operator.Add(Operator.Multiply(G0, G0), 
                Operator.Multiply(G1, G1));
            double[,] G = Element.Op(sqrt, G2);
            return new Tuple<double[,], double[,], double[,]>(G, G0, G1);
        }

        private static double[,] Interior(double[,] padded)
        {
            int rows = padded.GetLength(0) - 2;
            int cols = padded.GetLength(1) - 2;
            double[,] result = new double[rows, cols];
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                    result[i, j] = padded[i + 1, j + 1];
            return result;
        }

        /// <summary>
        /// Applies Sobel edge detection to an array and returns 
        /// the edge image
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="arr"> Array </param>
        /// <returns> The edge image </returns>
        public static double[,] Image<T>(T[,] arr)
        {
            Tuple<double[,], double[,], double[,]> output = Process(arr);
            return output.Item1;
        }
    }
}
