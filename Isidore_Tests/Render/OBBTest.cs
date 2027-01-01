using System;
using Isidore.Maths;
using Isidore.Render;

namespace Isidore_Tests
{
    public static class OBBTest
    {
        public static bool Run()
        {
            double r = Math.Sqrt(0.5);
            var axes = new[] { new Vector(r, r, 0), new Vector(-r, r, 0), new Vector(0, 0, 1) };
            var box = new OBB(Point.Zero(), axes, new double[] { 2, 2, 2 });
            var direction = new Vector(1, 0, 0);
            var hit = box.Intersect(new Ray(new Point(-5, 0, 0), direction));
            var miss = box.Intersect(new Ray(new Point(-5, 1.5, 0), direction));
            return hit.Item1 && !miss.Item1 &&
                Math.Abs(hit.Item2[0] - (5 - Math.Sqrt(2))) < 1e-6 &&
                Math.Abs(hit.Item2[1] - (5 + Math.Sqrt(2))) < 1e-6;
        }
    }
}
