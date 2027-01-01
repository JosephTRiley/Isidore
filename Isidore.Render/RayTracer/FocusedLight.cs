using System;
using System.Collections.Generic;
using System.Linq;
using Isidore.Maths;

namespace Isidore.Render
{
    public partial class Scene
    {
        private const int LightRayCount = 50000;
        private readonly List<FocusMap> focusMaps = new List<FocusMap>();

        private bool HasFocusMap(Source source, Body body)
        {
            return focusMaps.Any(map => map.Source == source && map.Glass == body);
        }

        private double FocusedIrradiance(RenderRay ray)
        {
            double sum = 0;
            foreach (FocusMap map in focusMaps)
                sum += map.Gather(ray);
            return sum;
        }

        private void CollectFocusedLight(double now)
        {
            focusMaps.Clear();
            if (Projectors.Count == 0 || Sources.Count == 0) return;
            foreach (Shape owner in Bodies.OfType<Shape>().Where(s => s.On))
            foreach (Shape glass in Parts(owner))
            {
                var stacks = glass.Materials.Count > 0 ? glass.Materials : owner.Materials;
                if (!stacks.Any(Focuses) || !Bounds(glass, out Point center, out double radius))
                    continue;

                foreach (PointSource light in Sources.OfType<PointSource>())
                {
                    if (!light.On || light.Flux == 0) continue;
                    Vector axis = (Vector)(center - light.WorldPosition);
                    double distance = axis.Mag();
                    if (distance == 0 || radius <= 0) continue;
                    axis /= distance;
                    // Evaluate 1 - cos(theta) without cancellation for distant lights.
                    double ratio = radius / distance;
                    double span = ratio >= 1 ? 2 :
                        ratio * ratio / (1 + Math.Sqrt(1 - ratio * ratio));
                    var map = new FocusMap(light, glass, .04 * radius);
                    TraceLight(map, axis, span, now);
                    focusMaps.Add(map);
                }
            }
        }

        private static bool Focuses(MaterialStack stack)
        {
            return stack.Any(m => m.On && (m is Transparency glass && glass.FocusLight ||
                m is MaterialMap map && map.Stacks.Any(Focuses)));
        }

        private static IEnumerable<Shape> Parts(Shape shape)
        {
            if (shape is Polyshape group)
                return group.Shapes.Where(s => s.On).SelectMany(Parts);
            return new[] { shape };
        }

        private static bool Bounds(Shape shape, out Point center, out double radius)
        {
            if (shape is Sphere sphere)
            {
                center = sphere.Center;
                radius = sphere.Radius;
                return true;
            }
            if (shape is Mesh mesh && mesh.GlobalVertices.Count > 0)
            {
                var points = mesh.GlobalVertices.Select(v => v.Position).ToArray();
                var mid = Point.Zero();
                for (int k = 0; k < 3; k++)
                    mid.Comp[k] = (points.Min(p => p.Comp[k]) + points.Max(p => p.Comp[k])) / 2;
                center = mid;
                radius = points.Max(p => ((Vector)(p - mid)).Mag());
                return true;
            }
            center = null;
            radius = 0;
            return false;
        }

        private void TraceLight(FocusMap map, Vector axis, double span, double now)
        {
            Vector u = axis.Cross(Math.Abs(axis.Comp[0]) < .9 ?
                new Vector(1, 0, 0) : new Vector(0, 1, 0));
            u.Normalize();
            Vector v = axis.Cross(u);
            double power = map.Source.Flux * span / (2 * LightRayCount);

            // Bound memory even for many wavelength channels on 32-bit builds.
            const int batch = 2500;
            for (int start = 0; start < LightRayCount; start += batch)
            {
                var rays = new RenderRay[Math.Min(batch, LightRayCount - start)];
                for (int j = 0; j < rays.Length; j++)
                {
                    int i = start + j;
                    double e = (i + .5) * span / LightRayCount;
                    double sin = Math.Sqrt(e * (2 - e));
                    double phi = i * 2.399963229728653;
                    Vector direction = (1 - e) * axis + sin * Math.Cos(phi) * u + sin * Math.Sin(phi) * v;
                    rays[j] = new RenderRay(map.Source.WorldPosition, direction, now);
                }

                var projector = new Projector(rays);
                projector.AdvanceToTime(now, true);
                while (projector.AnyOpenRayTrees())
                {
                    // Run only intersections and materials, never camera shading.
                    TraceIntersections(ref projector);
                    foreach (RayTree tree in projector.Rays)
                    {
                        if (!tree.Open) continue;
                        RenderRay ray = tree.NextOpenRay();
                        var hit = ray.IntersectData;
                        if (!hit.Hit || hit.Owner == null) continue;
                        var materials = hit.Owner.MaterialsAt(ray);
                        if (ray.Rank == 0 && (hit.Body != map.Glass ||
                            !materials.OfType<Transparency>().Any(t => t.FocusLight)))
                            hit.CastedRays.Clear();
                        else if (ray.Rank > 0 && materials.Any(m => m is Reflector))
                        {
                            map.Store(ray, power * LightFraction.Weighted(ray.Properties));
                            hit.CastedRays.Clear();
                        }
                        else
                            hit.CastedRays.RemoveAll(child => child.Type != RayType.Transmitted);
                    }
                    projector.UpdateRayTrees();
                }
            }
        }

        // A spatial grid keeps each lookup local to the receiving face.
        private sealed class FocusMap
        {
            internal readonly PointSource Source;
            internal readonly Shape Glass;
            private readonly double radius;
            private readonly Dictionary<(long, long, long), List<Sample>> cells =
                new Dictionary<(long, long, long), List<Sample>>();

            private struct Sample
            {
                internal Body Receiver;
                internal double[] Position;
                internal Vector Normal;
                internal double Power;
            }

            internal FocusMap(PointSource source, Shape glass, double radius)
            {
                Source = source;
                Glass = glass;
                this.radius = radius;
            }

            private (long, long, long) Cell(double[] p)
            {
                return ((long)Math.Floor(p[0] / radius), (long)Math.Floor(p[1] / radius),
                    (long)Math.Floor(p[2] / radius));
            }

            private static Vector Facing(RenderRay ray)
            {
                var normal = ((ShapeSpecificData)ray.IntersectData.BodySpecificData).SurfaceNormal;
                return normal.Dot(ray.Dir) > 0 ? -1.0 * normal : normal;
            }

            internal void Store(RenderRay ray, double power)
            {
                if (power <= 0) return;
                var hit = ray.IntersectData;
                var point = hit.IntersectPt.Comp;
                var key = Cell(point);
                if (!cells.TryGetValue(key, out var samples))
                    cells.Add(key, samples = new List<Sample>());
                samples.Add(new Sample { Receiver = hit.Body, Position = point,
                    Normal = Facing(ray), Power = power });
            }

            internal double Gather(RenderRay ray)
            {
                var hit = ray.IntersectData;
                double[] p = hit.IntersectPt.Comp;
                var (x, y, z) = Cell(p);
                Vector normal = Facing(ray);
                double sum = 0;
                for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                for (int k = -1; k <= 1; k++)
                {
                    if (!cells.TryGetValue((x + i, y + j, z + k), out var samples)) continue;
                    foreach (var sample in samples)
                    {
                        if (sample.Receiver != hit.Body || normal.Dot(sample.Normal) <= 0) continue;
                        double dx = p[0] - sample.Position[0], dy = p[1] - sample.Position[1],
                            dz = p[2] - sample.Position[2];
                        if (dx * dx + dy * dy + dz * dz <= radius * radius)
                            sum += sample.Power;
                    }
                }
                return sum / (Math.PI * radius * radius);
            }
        }
    }
}
