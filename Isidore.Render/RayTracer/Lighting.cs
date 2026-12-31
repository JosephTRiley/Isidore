using System;
using System.Linq;
using System.Threading.Tasks;
using Isidore.Maths;

namespace Isidore.Render
{
    /// <summary>Radiance leaving a hit toward the viewer, in W/m²/sr.</summary>
    public class Radiance : Property
    {
        /// <summary>Power per projected area per solid angle.</summary>
        public double Value { get; set; }

        /// <summary>Creates a scalar radiance sample.</summary>
        public Radiance(double value)
        {
            Value = value;
            Units = "W/m^2/sr";
        }
    }

    public partial class Scene
    {
        private void Shade(Projector projector)
        {
            if (Sources.Count == 0)
                return;

            RayTree[] trees = projector.Rays;
            if (UseMultiCores)
                Parallel.For(0, trees.Length, i => Shade(trees[i]));
            else
                foreach (RayTree tree in trees)
                    Shade(tree);
        }

        private void Shade(RayTree tree)
        {
            // Body.Intersect has propagated one ray. UpdateRayTrees will close
            // it and queue its children after shading.
            if (!tree.Open) return;
            RenderRay ray = tree.NextOpenRay();
            if (ray == null || ray.Status != RayStatus.Propagated) return;
            IntersectData hit = ray.IntersectData;
            if (!hit.Hit || !(hit.BodySpecificData is ShapeSpecificData surface))
                return;

            double value = DirectRadiance(ray, surface);
            hit.Properties.RemoveAll(p => p is Radiance);
            hit.Properties.Add(new Radiance(value));
        }

        private double DirectRadiance(RenderRay ray, ShapeSpecificData surface)
        {
            // Reflector stores its coefficient multiplied by the camera cosine.
            var reflectance = ray.IntersectData.GetProperty<Reflectance>() as Reflectance;
            if (reflectance == null || surface.CosIncAng == 0)
                return 0;
            var owner = ray.IntersectData.Owner;
            if (owner == null) return 0;
            Glossy glossy = null;
            bool matte = false;
            foreach (Material material in owner.MaterialsAt(ray))
            {
                if (material is Glossy finish) glossy = finish;
                if (material is Reflector) matte = true;
            }
            if (glossy == null && !matte) return 0;
            double diffuse = reflectance.MeanCoeff / surface.CosIncAng;
            Vector normal = surface.SurfaceNormal;
            double viewCosine = -normal.Dot(ray.Dir);
            Vector viewer = glossy == null ? null : -1.0 * ray.Dir.CopyNormalize();
            Vector facing = viewCosine < 0 ? -1.0 * normal : normal;
            double sum = matte ? diffuse * FocusedIrradiance(ray) : 0;
            foreach (Source source in Sources)
            {
                if (!source.On) continue;
                IncidentData sample = source.Incident(ray);
                if (sample == null) continue;
                Vector toLight = -1.0 * sample.PropVec;
                double lightCosine = normal.Dot(toLight);
                // Meshes store unsigned incidence angles. Use the actual directions.
                if (lightCosine * viewCosine <= 0) continue;
                var irradiance = sample.Properties.Find(p => p.GetType() == typeof(Irradiance)) as Irradiance;
                if (irradiance == null) continue;
                double transmission = ShadowTransmission(ray, toLight, sample.Travel, source);
                sample.LOS = transmission > 0;
                if (!sample.LOS) continue;
                double coefficient = glossy == null ? diffuse : glossy.Evaluate(facing, toLight, viewer);
                sum += coefficient * irradiance.Value * Math.Abs(lightCosine) * transmission;
            }
            return sum;
        }

        private double ShadowTransmission(RenderRay ray, Vector toLight, double distance, Source source)
        {
            GlassPath path = null;
            var shadow = new RenderRay(ray.IntersectData.IntersectPt, toLight, ray.Time,
                IntersectData: new IntersectData(false, distance));
            while (shadow.MinimumTravel < distance)
            {
                // Use geometry only. Applying materials would launch more rays.
                foreach (Body body in Bodies)
                    if (body is Shape shape && shape.On && shape.Intersect(ref shadow))
                        shadow.IntersectData.Owner = shape;

                IntersectData hit = shadow.IntersectData;
                if (!hit.Hit || hit.Travel >= distance) break;
                var glass = hit.Owner.MaterialsAt(shadow).OfType<Transparency>().FirstOrDefault();
                if (glass == null || (glass.FocusLight && HasFocusMap(source, hit.Body))) return 0;
                if (path == null) path = new GlassPath(ray.Properties, glass);
                path.Cross(shadow, glass);

                // Keep distances relative to the original hit through every pane.
                shadow.MinimumTravel = hit.Travel + 1e-6;
                shadow.IntersectData = new IntersectData(false, distance);
            }
            return path?.Transmission ?? 1;
        }
    }
}
