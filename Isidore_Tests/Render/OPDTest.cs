using Isidore.Maths;
using Isidore.Render;

namespace Isidore_Tests
{
    public static class OPDTest
    {
        public static bool Run()
        {
            var scene = new Scene();
            var screen = new Billboard(new Point(-0.5, -0.5, 2));
            var opd = new OPD(2.5);
            screen.Materials.Add(new MaterialStack(opd));
            scene.Bodies.Add(screen);
            var camera = new RectangleProjector(1, 1);
            scene.Projectors.Add(camera);

            bool Check(double expected)
            {
                scene.AdvanceToTime(0, true);
                var hit = camera.Ray(0, 0).Rays[0].IntersectData;
                return hit.Hit && hit.GetProperty<Length>() is Length length &&
                    length.Value == expected;
            }

            if (!Check(2.5))
                return false;
            opd.ScaleTexture = new MapTexture(new double[,] { { 0.5 } });
            return Check(1.25);
        }
    }
}
