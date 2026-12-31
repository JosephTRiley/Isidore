using System;

namespace Isidore.Render
{
    // A straight segment to the light. Both faces see the external angle.
    internal sealed class GlassPath
    {
        private double entry;
        internal double Transmission { get; private set; } = 1;

        internal void Cross(RenderRay shadow, Transparency glass)
        {
            var hit = shadow.IntersectData;
            var surface = (ShapeSpecificData)hit.BodySpecificData;
            double cosine = shadow.Dir.Dot(surface.SurfaceNormal);
            double a = Math.Min(1, Math.Abs(cosine));
            double n = glass.IndexAt(0);
            Transmission *= 1 - LightFraction.Fresnel(a, 1, n);
            if (cosine < 0)
                entry = hit.Travel;
            else if (glass.Absorption > 0 && Transmission > 0)
            {
                // Use exact intersection distances, excluding the search offset.
                double thickness = (hit.Travel - entry) * a;
                double inside = Math.Sqrt(1 - (1 - a * a) / (n * n));
                Transmission *= Math.Exp(-glass.Absorption * thickness / inside);
            }
        }
    }
}
