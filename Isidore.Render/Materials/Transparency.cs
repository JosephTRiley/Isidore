using System;
using System.Linq;
using Isidore.Maths;

namespace Isidore.Render
{
    /// <summary>
    /// Transparency provides an transparent bulk material using
    /// the RefractiveIndex physical property.  Refractive indices are
    /// interpolated if the spectral and ray wavelengths aren't equivalent.
    /// Reflected and refracted vectors are calculated using Whitted's method.
    /// </summary>
    public class Transparency: Material
    {
        #region Fields & Properties

        /// <summary>
        /// speed of light (need to create a physical constant feature in Maths)
        /// </summary>
        private double c = 299792458;

        /// <summary>
        /// Refractive indices of this transparent material.
        /// </summary>
        public RefractiveIndex RefractiveIndex { get; set; }

        /// <summary>
        /// Flag to cast a reflected ray in addition to the transmitted ray
        /// </summary>
        public bool CastReflectedRays { get; set; }

        /// <summary>Trace point light through this sphere or closed mesh onto matte surfaces.</summary>
        public bool FocusLight { get; set; }

        private double absorption;
        private double[] spectralAbsorption;

        /// <summary>
        /// Optional inverse-meter coefficients on the refractive index grid,
        /// overriding Absorption. Assign null to return to scalar absorption.
        /// </summary>
        public double[] SpectralAbsorption
        {
            get { return spectralAbsorption; }
            set
            {
                if (value != null && (value.Length != RefractiveIndex.Wavelength.Length ||
                    value.Any(a => !(a >= 0) || double.IsInfinity(a))))
                    throw new ArgumentException("Supply one finite nonnegative absorption per wavelength.");
                spectralAbsorption = (double[])value?.Clone();
            }
        }

        /// <summary>Bulk absorption coefficient in inverse meters.</summary>
        public double Absorption
        {
            get { return absorption; }
            set
            {
                if (!(value >= 0) || double.IsInfinity(value))
                    throw new ArgumentOutOfRangeException(nameof(value));
                absorption = value;
            }
        }

        #endregion Fields & Properties
        #region Constructors

        /// <summary>
        /// Transparent media constructor.  Refractive index is referenced
        /// (Not cloned).
        /// </summary>
        /// <param name="refractiveIndex"> Refractive index spectrum </param>
        public Transparency(RefractiveIndex refractiveIndex)
        {
            RefractiveIndex = refractiveIndex;
        }

        /// <summary>
        /// Single refractive index transparent media constructor.
        /// </summary>
        /// <param name="n"> Refractive index coefficient </param>
        public Transparency(double n = 1.52) : this(new RefractiveIndex(n)) { }

        #endregion Constructor
        #region Methods

        /// <summary>
        /// Overrides the Material abstract class to applies this material's
        /// effect on the ray.  Returns a boolean if the interaction was
        /// successful.
        /// </summary>
        /// <param name="ray"> Ray intersecting the material </param>
        /// <returns> Indicator for successful ray/material interaction </returns>
        public override bool ProcessIntersectData(ref RenderRay ray)
        {
            IntersectData hit = ray.IntersectData;
            if (!(hit.BodySpecificData is ShapeSpecificData surface)) return false;

            var medium = ray.Properties.OfType<RefractiveIndex>().FirstOrDefault();
            double[] wavelengths = Wavelengths(ray.Properties);
            double cosine = -ray.Dir.Dot(surface.SurfaceNormal);
            bool exiting = cosine < 0;
            Vector normal = exiting ? -1.0 * surface.SurfaceNormal : surface.SurfaceNormal;
            foreach (double wavelength in wavelengths)
            {
                double glass = IndexAt(wavelength);
                double n1 = exiting ? glass : medium == null ? 1 :
                    Interpolate.Linear(wavelength, medium.Wavelength, medium.Coefficient);
                double n2 = exiting ? 1 : glass;
                var directions = Refraction(ray.Dir, normal, n1, n2);
                double reflection = LightFraction.Fresnel(cosine, n1, n2);
                double bulk = exiting ? Math.Exp(-AbsorptionAt(wavelength) * hit.Travel) : 1;
                double time = ray.Time + n1 * hit.Travel / c;

                if (!double.IsNaN(directions.Item1.Comp[0]))
                    Cast(ray, directions.Item1, time, RayType.Transmitted,
                        wavelength, n2, bulk * (1 - reflection), wavelengths.Length);
                if (CastReflectedRays)
                    Cast(ray, directions.Item2, time, RayType.Reflected,
                        wavelength, n1, bulk * reflection, wavelengths.Length);
            }
            return true;
        }

        internal double[] Wavelengths(Properties properties)
        {
            var grid = properties.OfType<Wavelength>().FirstOrDefault()?.Value ??
                properties.OfType<SpectralIrradiance>().FirstOrDefault()?.Wavelength ??
                properties.OfType<RefractiveIndex>().FirstOrDefault()?.Wavelength;
            // Zero is the conventional placeholder for an unspecified wavelength.
            return grid == null || (grid.Length == 1 && grid[0] == 0)
                ? RefractiveIndex.Wavelength : grid;
        }

        internal double AbsorptionAt(double wavelength)
        {
            if (spectralAbsorption == null) return Absorption;
            if (spectralAbsorption.Length != RefractiveIndex.Wavelength.Length)
                throw new InvalidOperationException("Absorption and refractive index grids must agree.");
            return Interpolate.Linear(wavelength, RefractiveIndex.Wavelength, spectralAbsorption);
        }

        internal double IndexAt(double wavelength)
        {
            return Interpolate.Linear(wavelength, RefractiveIndex.Wavelength,
                RefractiveIndex.Coefficient);
        }

        private static void Cast(RenderRay parent, Vector direction, double time,
            RayType type, double wavelength, double index, double factor, int channels)
        {
            var properties = parent.Properties.Clone();
            properties.RemoveAll(p => p is RefractiveIndex || p is Wavelength);
            properties.Add(new Wavelength(wavelength));
            properties.Add(new RefractiveIndex(wavelength, index));
            var energy = properties.OfType<SpectralIrradiance>().FirstOrDefault();
            if (energy != null)
            {
                double sample = Interpolate.Linear(wavelength, energy.Wavelength, energy.Irradiance);
                energy.Value = new Spectrum<double, double>(new[] { wavelength }, new[] { sample });
            }
            LightFraction.Scale(properties, factor, channels: channels);
            var child = new RenderRay(parent.IntersectData.IntersectPt, direction,
                time, parent.Rank + 1, type, properties) { ParentRay = parent };
            parent.IntersectData.CastedRays.Add(child);
        }

        /// <summary>
        /// Calculates the reflection and refraction propagation vectors using
        /// a modified Heckbert method.
        /// </summary>
        /// <param name="dir"> Ray direction </param>
        /// <param name="norm"> Surface normal </param>
        /// <param name="n1"> Exiting material index </param>
        /// <param name="n2"> Entering material index </param>
        /// <returns> The transmitted and refraction propagation vectors </returns>
        public static Tuple<Vector,Vector> Refraction(Vector dir, Vector norm, 
            double n1, double n2)
        {
            double c1 = norm.Dot(-1.0*dir);

            // Reflection
            Vector reflect = dir + 2 * c1 * norm;

            double eta = n1 / n2;
            double c2 = Math.Sqrt(1 - eta * eta * (1 - c1 * c1));

            // Transmission (c2 = NaN Total for internal reflection) 
            Vector transmit = new Vector();
            if (!double.IsNaN(c2))
                transmit = eta * dir + (eta * c1 - c2) * norm;
            else
                transmit = new Vector(new double[]{ double.NaN });

            return new Tuple<Vector, Vector>(transmit, reflect);
        }

        /// <summary>
        /// Clones this instance by performing a deep copy
        /// </summary>
        /// <returns> Clone copy of this instance </returns>
        new public Transparency Clone()
        {
            return (Transparency)CloneImp();
        }

        /// <summary>
        /// Deep-copy clones this instance
        /// </summary>
        /// <returns> Clone copy of this instance </returns>
        protected override Material CloneImp()
        {
            // Shallow copies from base
            Transparency newCopy = (Transparency)base.CloneImp();

            // Deep-copies all data this is referenced by default
            if (RefractiveIndex != null)
                newCopy.RefractiveIndex = RefractiveIndex.Clone();
            newCopy.spectralAbsorption = (double[])spectralAbsorption?.Clone();

            return newCopy;
        }
        #endregion Methods
    }
}
