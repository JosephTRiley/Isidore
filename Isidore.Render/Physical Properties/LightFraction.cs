using System;
using System.Linq;
using Isidore.Maths;

namespace Isidore.Render
{
    /// <summary>Fraction of the original light remaining along a ray path.</summary>
    public sealed class LightFraction : Property
    {
        /// <summary>Dimensionless throughput of this path.</summary>
        public double Value { get; private set; }

        // Keep spectral averaging separate from the physical loss at an interface.
        internal double Weight { get; private set; } = 1;

        /// <summary>Creates a path fraction, initially one for an unattenuated ray.</summary>
        public LightFraction(double value = 1)
        {
            Value = value;
            Units = "unitless";
        }

        /// <summary>Returns one when the ray has not yet been attenuated.</summary>
        public static double Of(Properties properties)
        {
            return properties.OfType<LightFraction>().FirstOrDefault()?.Value ?? 1;
        }

        // Scale only the cloned child properties, never the incoming ray.
        internal static void Scale(Properties properties, double factor,
            Reflectance mirror = null, int channels = 1)
        {
            var incoming = properties.OfType<LightFraction>().FirstOrDefault();
            properties.RemoveAll(p => p is LightFraction);
            properties.Add(new LightFraction((incoming?.Value ?? 1) * factor)
                { Weight = (incoming?.Weight ?? 1) / channels });
            foreach (Property p in properties)
                if (p is SpectralIrradiance spectrum)
                {
                    for (int i = 0; i < spectrum.Irradiance.Length; i++)
                        spectrum.Irradiance[i] *= mirror == null ? factor :
                            Interpolate.Linear(spectrum.Wavelength[i], mirror.Wavelength, mirror.Coefficient);
                }
                else if (p is Irradiance energy)
                    energy.Value *= factor;
        }

        /// <summary>Unpolarized power reflectance at a dielectric interface.</summary>
        public static double Fresnel(double cosine, double n1, double n2)
        {
            if (n1 == n2) return 0;
            double c1 = Math.Min(1, Math.Abs(cosine));
            double sinSquared = (n1 / n2) * (n1 / n2) * (1 - c1 * c1);
            if (sinSquared >= 1) return 1;
            double c2 = Math.Sqrt(1 - sinSquared);
            double s = (n1 * c1 - n2 * c2) / (n1 * c1 + n2 * c2);
            double p = (n1 * c2 - n2 * c1) / (n1 * c2 + n2 * c1);
            return (s * s + p * p) / 2;
        }

        internal static double Weighted(Properties properties)
        {
            var fraction = properties.OfType<LightFraction>().FirstOrDefault();
            return fraction == null ? 1 : fraction.Value * fraction.Weight;
        }

        /// <summary>Sum the paths and average equal-weight channels without changing local radiance.</summary>
        public static double CameraRadiance(RayTree tree)
        {
            double result = 0;
            foreach (RenderRay ray in tree.Rays)
                if (ray.IntersectData.GetProperty<Radiance>() is Radiance local)
                    result += Weighted(ray.Properties) * local.Value;
            return result;
        }
    }
}
