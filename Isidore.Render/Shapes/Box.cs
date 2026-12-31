using System;
using Isidore.Maths;

namespace Isidore.Render
{
    /// <summary>
    /// A rectangular box. Each face has the same UV orientation as the
    /// corresponding face of the library cube.
    /// </summary>
    public class Box : Shape
    {
        private object geometryLock = new object();
        private Point localCenter;
        private double[] size;
        private Point center;
        private Vector[] axes;
        private double[] halfLengths;
        private Transform geometryTransform;

        /// <summary>
        /// Give each face its own cell in a 3 by 2 UV map. Columns follow
        /// local x, y, z. Positive faces occupy the upper half (V >= 0.5).
        /// The default maps each face over the whole texture.
        /// </summary>
        public bool UnwrapUV { get; set; }

        /// <summary>Center before applying the transform timeline.</summary>
        public Point LocalCenter
        {
            get { return localCenter.Clone(); }
            set
            {
                if (value == null || value.Comp.Length != 3)
                    throw new ArgumentException("Expected a 3D center.", nameof(value));
                lock (geometryLock)
                {
                    localCenter = value.Clone();
                    geometryTransform = null;
                }
            }
        }

        /// <summary>Full side lengths along the local x, y and z axes.
        /// Assign a new array to change the dimensions.</summary>
        public double[] Size
        {
            get { return (double[])size.Clone(); }
            set
            {
                if (value == null || value.Length != 3)
                    throw new ArgumentException("Expected three side lengths.", nameof(value));
                foreach (double length in value)
                    if (!(length > 0) || double.IsInfinity(length))
                        throw new ArgumentOutOfRangeException(nameof(value),
                            "Box side lengths must be positive and finite.");
                lock (geometryLock)
                {
                    size = (double[])value.Clone();
                    geometryTransform = null;
                }
            }
        }

        /// <summary>Creates a box, by default a unit cube at the origin.</summary>
        public Box(Point center = null, double[] size = null)
        {
            LocalCenter = center ?? Point.Zero();
            Size = size ?? new double[] { 1, 1, 1 };
        }

        /// <summary>Updates the world-space box. Scaling is allowed but shear is not.</summary>
        public override void AdvanceToTime(double now = 0, bool force = false)
        {
            lock (geometryLock)
            {
                if (!force && now == CurrentTime && geometryTransform != null &&
                    ReferenceEquals(geometryTransform, Local2World))
                    return;

                geometryTransform = null;
                base.AdvanceToTime(now, force);
                Transform transform = Local2World;
                center = localCenter.CopyTransform(transform);
                axes = new Vector[3];
                halfLengths = new double[3];
                for (int i = 0; i < 3; i++)
                {
                    Vector axis = Vector.Unit(3, i).CopyTransform(transform);
                    double length = axis.Mag();
                    halfLengths[i] = 0.5 * size[i] * length;
                    if (!(halfLengths[i] > 0) || double.IsInfinity(halfLengths[i]))
                        throw new InvalidOperationException("Degenerate box transform.");
                    axes[i] = axis / length;
                    for (int j = 0; j < i; j++)
                        if (Math.Abs(axes[i].Dot(axes[j])) > 1e-12)
                            throw new InvalidOperationException("Box axes must remain orthogonal.");
                }
                geometryTransform = transform;
            }
        }

        /// <summary>Finds the closest visible face, including exits from inside.</summary>
        public override bool Intersect(ref RenderRay ray)
        {
            lock (geometryLock)
            {
                if (!On)
                    return false;
                if (ray.Time != CurrentTime || geometryTransform == null ||
                    !ReferenceEquals(geometryTransform, Local2World))
                    AdvanceToTime(ray.Time);

                var interval = OBB.Intersect(ray, center, axes, halfLengths);
                if (!interval.Item1)
                    return false;
                foreach (double t in interval.Item2)
                    if (!double.IsInfinity(t) && IntersectFace(ref ray, t))
                        return true;
                return false;
            }
        }

        private bool IntersectFace(ref RenderRay ray, double t)
        {
            Vector offset = (Vector)(ray.Propagate(t) - center);
            int face = -1;
            double coordinate = 0;
            for (int i = 0; i < 3; i++)
            {
                // Ignore faces along which the ray slides. Prefer x, y, z in ties.
                if (Math.Abs(axes[i].Dot(ray.Dir)) <= 1e-14)
                    continue;
                double position = offset.Dot(axes[i]) / halfLengths[i];
                if (face < 0 || Math.Abs(position) > Math.Abs(coordinate) + 1e-12)
                {
                    face = i;
                    coordinate = position;
                }
            }
            if (face < 0)
                return false;

            double sign = coordinate < 0 ? -1 : 1;
            Normal normal = (Normal)(Point)(sign * axes[face]);
            double cosine = -ray.Dir.Dot(normal);
            if (cosine < 0 && !IntersectBackFaces)
                return false;

            // OBB widens its slabs to avoid cracks. Recover the exact face
            // distance before testing travel limits or computing the UVs.
            double travel = (((Vector)(ray.Origin - center)).Dot(normal) -
                halfLengths[face]) / cosine;
            if (!(travel > ray.MinimumTravel && travel < ray.IntersectData.Travel))
                return false;

            Point point = ray.Propagate(travel);
            offset = (Vector)(point - center);
            int horizontal = face == 0 ? 1 : 0;
            int vertical = face == 2 ? 1 : 2;
            double u = 0.5 + (face == 1 ? -sign : sign) *
                offset.Dot(axes[horizontal]) / (2 * halfLengths[horizontal]);
            double v = 0.5 + offset.Dot(axes[vertical]) / (2 * halfLengths[vertical]);
            u = Math.Max(0, Math.Min(1, u));
            v = Math.Max(0, Math.Min(1, v));
            if (UnwrapUV)
            {
                u = (face + u) / 3;
                v = (sign > 0 ? 1 + v : v) / 2;
            }
            if (!getAlpha(u, v))
                return false;

            var data = new ShapeSpecificData(normal, cosine, u, v);
            ray.IntersectData = new IntersectData(true, travel, point, this, data)
                { HitTransform = geometryTransform };
            return true;
        }

        /// <summary>Copies the box and its transform timeline, materials and alpha.</summary>
        public new Box Clone()
        {
            return (Box)CloneImp();
        }

        /// <inheritdoc/>
        protected override Item CloneImp()
        {
            lock (geometryLock)
            {
                Box copy = (Box)MemberwiseClone();
                copy.geometryLock = new object();
                Shape shape = copy;
                DeepCopyOverride(ref shape);
                copy.localCenter = localCenter.Clone();
                copy.size = (double[])size.Clone();
                copy.geometryTransform = null;
                if (!double.IsNaN(CurrentTime))
                    copy.AdvanceToTime(CurrentTime, true);
                return copy;
            }
        }
    }
}
