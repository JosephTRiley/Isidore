using System;
using System.Collections.Generic;
using System.Linq;

namespace Isidore.Render
{
    /// <summary>Selects a material stack per texel using zero-based integer IDs.</summary>
    public class MaterialMap : Material
    {
        /// <summary>Nearest-texel stack indices in UV space.</summary>
        public MapTexture Map { get; private set; }

        /// <summary>Stack choices, in ID order.</summary>
        public IReadOnlyList<MaterialStack> Stacks { get; private set; }

        /// <summary>Creates a material selector and validates every texel.</summary>
        public MaterialMap(MapTexture map, IEnumerable<MaterialStack> stacks)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (stacks == null) throw new ArgumentNullException(nameof(stacks));
            Map = map.Clone();
            Stacks = stacks.ToList().AsReadOnly();
            if (Map.map.Length == 0 || Stacks.Count == 0 || Stacks.Any(stack => stack == null))
                throw new ArgumentException("Supply a nonempty ID map and material stacks.");
            foreach (double id in Map.map)
                Index(id);
        }

        private int Index(double id)
        {
            if (!(id >= 0 && id < Stacks.Count && id == Math.Truncate(id)))
                throw new ArgumentOutOfRangeException(nameof(id), id, "Expected a zero-based stack index.");
            return (int)id;
        }

        internal MaterialStack StackAt(RenderRay ray)
        {
            var surface = ray.IntersectData.BodySpecificData as ShapeSpecificData;
            if (surface == null) return null;
            if (double.IsNaN(surface.U) || double.IsNaN(surface.V))
                throw new InvalidOperationException("Material maps require surface UV coordinates.");
            return Stacks[Index(Map.GetVal(surface.U, surface.V))];
        }

        /// <summary>Applies just the stack selected by the hit coordinates.</summary>
        public override bool ProcessIntersectData(ref RenderRay ray)
        {
            MaterialStack stack = StackAt(ray);
            if (stack == null) return false;
            stack.Apply(ref ray);
            return true;
        }

        /// <inheritdoc/>
        protected override Material CloneImp()
        {
            var copy = (MaterialMap)base.CloneImp();
            copy.Map = Map.Clone();
            copy.Stacks = Stacks.Select(stack => stack.Clone()).ToList().AsReadOnly();
            return copy;
        }
    }
}
