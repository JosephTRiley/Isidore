using System;
using Isidore.Maths;

namespace Isidore.Render
{
    /// <summary>Isotropic GGX reflection with a diffuse base and Schlick Fresnel.</summary>
    public class Glossy : Material
    {
        private double diffuse, headOn, roughness;

        /// <summary>Diffuse albedo, from zero to one.</summary>
        public double Diffuse
        {
            get { return diffuse; }
            set { diffuse = UnitInterval(value, nameof(Diffuse)); }
        }

        /// <summary>Normal-incidence reflectance, from zero to one.</summary>
        public double HeadOn
        {
            get { return headOn; }
            set { headOn = UnitInterval(value, nameof(HeadOn)); }
        }

        /// <summary>Perceptual roughness, from zero to one.</summary>
        public double Roughness
        {
            get { return roughness; }
            set { roughness = UnitInterval(value, nameof(Roughness)); }
        }

        /// <summary>Creates a glossy finish. Use zero diffuse albedo for metals.</summary>
        public Glossy(double diffuse = 0.5, double headOn = 0.04, double roughness = 0.3)
        {
            Diffuse = diffuse;
            HeadOn = headOn;
            Roughness = roughness;
        }

        private static double UnitInterval(double value, string name)
        {
            if (!(value >= 0 && value <= 1))
                throw new ArgumentOutOfRangeException(name);
            return value;
        }

        private double Fresnel(double cosine)
        {
            double x = 1 - cosine;
            double square = x * x;
            return HeadOn + (1 - HeadOn) * square * square * x;
        }

        /// <summary>
        /// Evaluates reflectance per steradian for unit vectors pointing away
        /// from the surface. The normal must face the viewer.
        /// </summary>
        public double Evaluate(Vector normal, Vector toLight, Vector toViewer)
        {
            double l = Math.Min(1, normal.Dot(toLight));
            double v = Math.Min(1, normal.Dot(toViewer));
            if (l <= 0 || v <= 0) return 0;

            // Project the normalized half vector without allocating a vector per light.
            double x = toLight.Comp[0] + toViewer.Comp[0];
            double y = toLight.Comp[1] + toViewer.Comp[1];
            double z = toLight.Comp[2] + toViewer.Comp[2];
            double length = Math.Sqrt(x * x + y * y + z * z);
            if (length == 0) return 0;
            double nh = Math.Min(1, (l + v) / length);
            double vh = Math.Min(1, length * 0.5);

            double a = Math.Max(Roughness * Roughness, 1e-4);
            double a2 = a * a;
            double denominator = 1 - nh * nh + nh * nh * a2;
            double distribution = a2 / (Math.PI * denominator * denominator);
            double visibility = 0.5 / (l * Math.Sqrt(v * v * (1 - a2) + a2)
                + v * Math.Sqrt(l * l * (1 - a2) + a2));
            return distribution * visibility * Fresnel(vh)
                + Diffuse / Math.PI * (1 - Fresnel(l)) * (1 - Fresnel(v));
        }

        /// <summary>Stores a cosine-weighted diffuse sample for unlit rendering.</summary>
        public override bool ProcessIntersectData(ref RenderRay ray)
        {
            if (!(ray.IntersectData.BodySpecificData is ShapeSpecificData surface))
                return false;
            ray.IntersectData.Properties.Add(new Reflectance(Diffuse / Math.PI * surface.CosIncAng));
            return true;
        }
    }
}
