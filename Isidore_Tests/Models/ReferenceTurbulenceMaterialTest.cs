using System;
using System.Collections.Generic;
using Isidore.Maths;
using Isidore.Models;
using Isidore.Render;

namespace Isidore_Tests
{
    public static class ReferenceTurbulenceMaterialTest
    {
        public static bool Run()
        {
            var walk = new TurbulencePointWFS(new Point(1, 2, 3),
                timestep: 0.05, coherenceRate: 0.5);
            var root = new ReferencePoint(0, 0, 2, new List<Point> { walk });
            var model = new ReferencePointTurbulence(new List<ReferencePoint> { root });
            var screen = new Billboard(new Point(-0.5, -0.5, 2));
            screen.Materials.Add(new MaterialStack(new ReferenceTurbulenceMaterial(model)));
            var camera = new RectangleProjector(3, 2, 0.2, 0.2);
            var scene = new Scene();
            scene.Bodies.Add(screen);
            scene.Projectors.Add(camera);

            foreach (double time in new[] { 0.125, 0.375 })
            {
                scene.AdvanceToTime(time, true);
                foreach (var tree in camera.Rays)
                {
                    var ray = tree.Rays[0];
                    var hit = ray.IntersectData;
                    if (!hit.Hit || ray.Time != time || !(hit.GetProperty<Scalar>() is Scalar value))
                        return false;
                    double expected = model.GetVal(hit.IntersectPt, ray.Time);
                    if (!(Math.Abs(value.Value - expected) < 1e-12))
                        return false;
                }
            }
            return true;
        }
    }
}
