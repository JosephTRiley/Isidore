using System;
using System.Collections.Generic;

namespace Isidore.Render
{
    /// <summary>Collects primary-ray images and projector coordinates for a sequence of times.</summary>
    public static class AnimationFrames
    {
        private static readonly string[] DefaultImages =
            { "Depth", "cosIncAng", "U", "V", "ID", "Alpha", "Reflect", "Temp" };

        /// <summary>
        /// Renders each time in order. Images are indexed by x, y, frame.
        /// Missing values are NaN, missing IDs are -1 and Alpha is the hit mask.
        /// </summary>
        /// <param name="scene">Scene to render. It remains at the last time.</param>
        /// <param name="projector">A rectangular projector in the scene.</param>
        /// <param name="times">Frame times.</param>
        /// <param name="names">Image names or property type names with a numeric Value.
        /// Omit to collect Depth, cosIncAng, U, V, ID, Alpha, Reflect and Temp.</param>
        /// <returns>Images plus Time, xPos, yPos, xAng and yAng vectors.</returns>
        public static Dictionary<string, Array> Collect(Scene scene, RectangleProjector projector,
            double[] times, params string[] names)
        {
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            if (projector == null) throw new ArgumentNullException(nameof(projector));
            if (!scene.Projectors.Contains(projector))
                throw new ArgumentException("The projector must belong to the scene.", nameof(projector));
            if (times == null) throw new ArgumentNullException(nameof(times));
            if (names == null) throw new ArgumentNullException(nameof(names));

            var result = new Dictionary<string, Array>
            {
                { "Time", (double[])times.Clone() },
                { "xPos", (double[])projector.Pos0.Clone() },
                { "yPos", (double[])projector.Pos1.Clone() },
                { "xAng", (double[])projector.Ang0.Clone() },
                { "yAng", (double[])projector.Ang1.Clone() }
            };
            int width = projector.Pos0.Length, height = projector.Pos1.Length;
            var images = new Dictionary<string, double[,,]>();
            int[,,] ids = null;
            foreach (string name in names.Length == 0 ? DefaultImages : names)
            {
                if (string.IsNullOrWhiteSpace(name))
                    throw new ArgumentException("Expected a nonempty image name.", nameof(names));
                if (result.ContainsKey(name))
                    continue;
                if (name == "ID")
                {
                    ids = new int[width, height, times.Length];
                    result.Add(name, ids);
                }
                else
                {
                    var image = new double[width, height, times.Length];
                    images.Add(name, image);
                    result.Add(name, image);
                }
            }

            for (int f = 0; f < times.Length; f++)
            {
                scene.AdvanceToTime(times[f], true);
                for (int x = 0; x < width; x++)
                    for (int y = 0; y < height; y++)
                    {
                        // A reflected or transmitted child can have a different hit.
                        IntersectData hit = projector.Ray(x, y).Rays[0].IntersectData;
                        if (ids != null)
                            ids[x, y, f] = hit.Hit && hit.Body != null ? hit.Body.ID : -1;
                        foreach (var image in images)
                            image.Value[x, y, f] = Sample(hit, image.Key);
                    }
            }
            return result;
        }

        private static double Sample(IntersectData hit, string name)
        {
            if (name == "Alpha")
                return hit.Hit ? 1 : 0;
            if (!hit.Hit)
                return double.NaN;

            var surface = hit.BodySpecificData as ShapeSpecificData;
            switch (name)
            {
                case "Depth": return hit.Travel;
                case "cosIncAng": return surface?.CosIncAng ?? double.NaN;
                case "U": return surface?.U ?? double.NaN;
                case "V": return surface?.V ?? double.NaN;
                case "Reflect": return (hit.GetProperty<Reflectance>() as Reflectance)?.MeanCoeff ?? double.NaN;
                case "Temp": return (hit.GetProperty<Temperature>() as Temperature)?.Value ?? double.NaN;
            }

            // Allow scalar properties defined by applications or other features.
            foreach (Property property in hit.Properties)
            {
                if (property.GetType().Name != name)
                    continue;
                object value = property.GetData<object>("Value");
                if (value == null || value.GetType().IsEnum)
                    return double.NaN;
                TypeCode code = Type.GetTypeCode(value.GetType());
                if (code >= TypeCode.SByte && code <= TypeCode.Decimal)
                    return Convert.ToDouble(value);
            }
            return double.NaN;
        }
    }
}
