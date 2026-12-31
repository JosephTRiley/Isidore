using System;
using System.Linq;

namespace Isidore.Render
{
    // A straight segment to the light. Both faces see the external angle.
    internal sealed class GlassPath
    {
        private double entry;
        private double[] wavelengths, transmission;
        internal double Transmission => transmission.Average();

        internal GlassPath(Properties receiver, Transparency glass)
        {
            wavelengths = glass.Wavelengths(receiver);
            transmission = Enumerable.Repeat(1.0, wavelengths.Length).ToArray();
        }

        internal void Cross(RenderRay shadow, Transparency glass)
        {
            var hit = shadow.IntersectData;
            var surface = (ShapeSpecificData)hit.BodySpecificData;
            double cosine = shadow.Dir.Dot(surface.SurfaceNormal);
            double a = Math.Min(1, Math.Abs(cosine));
            if (cosine < 0) entry = hit.Travel;
            // A clear pane may precede the first wavelength-dependent one.
            if (wavelengths.Length == 1 && wavelengths[0] == 0 && glass.RefractiveIndex.Wavelength.Length > 1)
            {
                wavelengths = glass.RefractiveIndex.Wavelength;
                transmission = Enumerable.Repeat(transmission[0], wavelengths.Length).ToArray();
            }
            for (int i = 0; i < wavelengths.Length; i++)
            {
                double n = glass.IndexAt(wavelengths[i]);
                transmission[i] *= 1 - LightFraction.Fresnel(a, 1, n);
                if (cosine <= 0 || transmission[i] == 0) continue;
                // Use exact intersection distances, excluding the search offset.
                double thickness = (hit.Travel - entry) * a;
                double inside = Math.Sqrt(1 - (1 - a * a) / (n * n));
                transmission[i] *= Math.Exp(-glass.AbsorptionAt(wavelengths[i]) * thickness / inside);
            }
        }
    }
}
