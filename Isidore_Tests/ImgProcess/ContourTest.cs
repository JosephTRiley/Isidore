using Isidore.ImgProcess;

namespace Isidore_Tests
{
    public static class ContourTest
    {
        public static bool Run()
        {
            var image = new int[20, 20];
            for (int i = 5; i <= 14; i++)
                for (int j = 7; j <= 12; j++)
                    image[i, j] = 1;

            var contour = new Contour<int>(image, 1, 9, 9);
            contour.GetMinMax(out int xMin, out int xMax, out int yMin, out int yMax);
            if (xMin != 5 || xMax != 14 || yMin != 7 || yMax != 12)
                return false;

            bool[,] mask = contour.InSide();
            if (mask.GetLength(0) != 20 || mask.GetLength(1) != 20)
                return false;
            for (int i = 0; i < 20; i++)
                for (int j = 0; j < 20; j++)
                    if (mask[i, j] != (image[i, j] == 1))
                        return false;
            return true;
        }
    }
}
