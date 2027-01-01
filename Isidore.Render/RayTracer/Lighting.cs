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
        private class Surface
        {
            public RenderRay Ray;
            public Radiance Radiance;
            public Vector Normal, Viewer;
            public Glossy Glossy;
            public double Diffuse;
        }

        private struct Shadow
        {
            public RenderRay Ray;
            public IncidentData Sample;
            public Radiance Target;
            public double Contribution;
            public Properties Receiver;
            public GlassPath Path;
        }

        private void Shade(Projector projector)
        {
            if (Sources.Count == 0) return;
            RayTree[] trees = projector.Rays;
            var surfaces = new Surface[trees.Length];
            var cores = new ParallelOptions { MaxDegreeOfParallelism = UseMultiCores ? -1 : 1 };
            Parallel.For(0, trees.Length, cores, i => surfaces[i] = Prepare(trees[i]));

            foreach (Source source in Sources)
            {
                if (!source.On) continue;
                var shadows = new Shadow[surfaces.Length];
                Parallel.For(0, surfaces.Length, cores, i =>
                {
                    if (surfaces[i] != null)
                        shadows[i] = Illuminate(surfaces[i], source);
                });
                TraceShadows(shadows, cores);
            }
        }

        private Surface Prepare(RayTree tree)
        {
            // Only shade the ray propagated in this pass, before the tree closes it.
            if (!tree.Open) return null;
            RenderRay ray = tree.NextOpenRay();
            if (ray == null || ray.Status != RayStatus.Propagated) return null;
            IntersectData hit = ray.IntersectData;
            if (!hit.Hit || !(hit.BodySpecificData is ShapeSpecificData surface))
                return null;

            var radiance = new Radiance(0);
            hit.Properties.RemoveAll(p => p is Radiance);
            hit.Properties.Add(radiance);
            // Reflector stores its coefficient multiplied by the camera cosine.
            var reflectance = hit.GetProperty<Reflectance>() as Reflectance;
            if (reflectance == null || surface.CosIncAng == 0)
                return null;
            var owner = hit.Owner;
            if (owner == null) return null;
            Glossy glossy = null;
            bool matte = false;
            foreach (Material material in owner.MaterialsAt(ray))
            {
                if (material is Glossy finish) glossy = finish;
                if (material is Reflector) matte = true;
            }
            if (glossy == null && !matte) return null;
            Vector normal = surface.SurfaceNormal;
            double view = normal.Dot(ray.Dir);
            if (view == 0) return null;
            double diffuse = reflectance.MeanCoeff / surface.CosIncAng;
            if (matte) radiance.Value = diffuse * FocusedIrradiance(ray);
            return new Surface
            {
                Ray = ray, Radiance = radiance, Glossy = glossy,
                Normal = view > 0 ? -1.0 * normal : normal,
                Viewer = glossy == null ? null : -1.0 * ray.Dir.CopyNormalize(),
                Diffuse = diffuse
            };
        }

        private static Shadow Illuminate(Surface surface, Source source)
        {
            RenderRay ray = surface.Ray;
            IncidentData sample = source.Incident(ray);
            if (sample == null) return default(Shadow);
            Vector toLight = -1.0 * sample.PropVec;
            double cosine = surface.Normal.Dot(toLight);
            if (cosine <= 0) return default(Shadow);
            var irradiance = sample.Properties.Find(p => p.GetType() == typeof(Irradiance)) as Irradiance;
            if (irradiance == null) return default(Shadow);
            double coefficient = surface.Glossy == null ? surface.Diffuse :
                surface.Glossy.Evaluate(surface.Normal, toLight, surface.Viewer);
            return new Shadow
            {
                Ray = new RenderRay(ray.IntersectData.IntersectPt, toLight, ray.Time,
                    IntersectData: new IntersectData(false, sample.Travel)),
                Target = surface.Radiance, Sample = sample, Receiver = ray.Properties,
                Contribution = coefficient * irradiance.Value * cosine
            };
        }

        private void TraceShadows(Shadow[] shadows, ParallelOptions cores)
        {
            int count = shadows.Length;
            while (count > 0)
            {
                // On subsequent passes only rays that went through glass remain.
                int active = 0;
                for (int i = 0; i < count; i++)
                    if (shadows[i].Ray != null)
                        shadows[active++] = shadows[i];
                if (active == 0) break;
                Array.Clear(shadows, active, count - active);
                count = active;
                try
                {
                    // Search can reorder its input. Copy just the ray references.
                    if (UseGPU)
                    {
                        var rays = new RenderRay[count];
                        for (int i = 0; i < count; i++)
                            rays[i] = shadows[i].Ray;
                        UseGPU = gpu.Search(Bodies, rays, UseMultiCores);
                    }
                    Parallel.For(0, count, cores, i =>
                    {
                        if (TraceShadow(ref shadows[i]))
                            shadows[i] = default(Shadow);
                    });
                }
                finally
                {
                    gpu.Release();
                }
            }
        }

        private bool TraceShadow(ref Shadow shadow)
        {
            RenderRay ray = shadow.Ray;
            double distance = shadow.Sample.Travel;
            // Geometry only. Applying materials here would launch more rays.
            if (ray.MinimumTravel < distance)
                foreach (Body body in Bodies)
                    if (body is Shape shape && shape.On && shape.Intersect(ref ray))
                        ray.IntersectData.Owner = shape;

            IntersectData hit = ray.IntersectData;
            if (!hit.Hit || hit.Travel >= distance)
            {
                double transmission = shadow.Path?.Transmission ?? 1;
                shadow.Sample.LOS = transmission > 0;
                shadow.Target.Value += shadow.Contribution * transmission;
                return true;
            }
            var glass = hit.Owner.MaterialsAt(ray).OfType<Transparency>().FirstOrDefault();
            if (glass == null || (glass.FocusLight && HasFocusMap(shadow.Sample.Source, hit.Body)))
            {
                shadow.Sample.LOS = false;
                return true;
            }

            if (shadow.Path == null) shadow.Path = new GlassPath(shadow.Receiver, glass);
            shadow.Path.Cross(ray, glass);

            // Keep distances relative to the original hit through every pane.
            ray.MinimumTravel = hit.Travel + 1e-6;
            ray.IntersectData = new IntersectData(false, distance);
            return false;
        }
    }
}
