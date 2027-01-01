using System;

namespace Isidore_Tests
{
    public static class ImgProcessTests
    {
        public static bool Run()
        {
            Console.WriteLine("Image processing checks");
            bool edges = CannyTest.Run();
            bool contour = ContourTest.Run();
            return edges && contour;
        }
    }
}
