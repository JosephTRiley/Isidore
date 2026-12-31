using System;
using Isidore.Maths;

namespace Isidore.Render
{
    /// <summary>An isotropic light with a local Position and a total flux in watts.</summary>
    public class PointSource : Source
    {
        private double flux;

        /// <summary>Total power emitted in all directions, in watts.</summary>
        public double Flux
        {
            get { return flux; }
            set
            {
                if (!(value >= 0) || double.IsInfinity(value))
                    throw new ArgumentOutOfRangeException(nameof(value));
                flux = value;
            }
        }

        /// <summary>Light position after the current transform.</summary>
        public Point WorldPosition { get; private set; }

        /// <summary>Creates an isotropic source at the supplied local position.</summary>
        public PointSource(Point location, double flux)
        {
            if (location == null) throw new ArgumentNullException(nameof(location));
            Position = location.Clone();
            WorldPosition = Position.Clone();
            Flux = flux;
        }

        /// <inheritdoc/>
        public override void AdvanceToTime(double now = 0, bool force = false)
        {
            base.AdvanceToTime(now, force);
            WorldPosition = Position.CopyTransform(Local2World);
        }

        /// <summary>
        /// Returns the propagation direction and irradiance perpendicular to it.
        /// Disabled or coincident sources have no incident sample.
        /// </summary>
        public override IncidentData Incident(RenderRay ray)
        {
            if (!On) return null;
            Vector offset = (Vector)(ray.IntersectData.IntersectPt - WorldPosition);
            double distance = offset.Mag();
            if (!(distance > 0) || double.IsInfinity(distance)) return null;

            var sample = new IncidentData(true, distance, offset / distance, this);
            sample.Properties.Add(new Irradiance(Flux / (4 * Math.PI * distance * distance), "W/m^2"));
            return sample;
        }

        /// <inheritdoc/>
        protected override void DeepCopyOverride(ref Item copy)
        {
            base.DeepCopyOverride(ref copy);
            var light = (PointSource)copy;
            light.Position = Position.Clone();
            light.WorldPosition = WorldPosition.Clone();
            light.Dir = Dir?.Clone();
            light.Up = Up?.Clone();
        }
    }
}
