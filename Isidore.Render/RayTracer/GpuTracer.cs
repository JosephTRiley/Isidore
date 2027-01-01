using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Isidore.Render
{
    /// <summary>
    /// Searches meshes on the GPU, through OpenCL, for the facet each ray
    /// hits first. The mesh evaluates the hit on that facet itself, so the
    /// results are those of its own search. (Except that of facets at the
    /// same travel, as on a shared edge, this always picks the first)
    /// </summary>
    internal class GpuTracer
    {
        #region Fields & Properties

        // Meshes in the current search
        private List<Mesh> meshes = new List<Mesh>();

        // Vertices the tree was built from (Meshes replace theirs when they
        // advance), and the mesh and index of each facet
        private List<Vertices> vertices = new List<Vertices>();
        private (Mesh mesh, int index)[] facets;

        // First corner, two edges and number of each facet in the tree, and
        // the lowest and negated highest corner of each box
        private double[] corners, boxes;

        #endregion Fields & Properties
        #region Methods

        /// <summary>
        /// Finds the first mesh hit of the next open ray in each tree. The
        /// meshes use these hits until Release is called.
        /// </summary>
        /// <param name="bodies"> Bodies to search for meshes </param>
        /// <param name="trees"> Ray trees to trace </param>
        /// <param name="multiCore"> Switch for using multiple cores </param>
        /// <returns> False if the GPU can't be used </returns>
        public bool Search(Bodies bodies, RayTree[] trees, bool multiCore)
        {
            return Search(bodies, () => trees.Where(tree => tree.Open)
                .Select(tree => tree.NextOpenRay()).ToArray(), multiCore);
        }

        /// <summary>
        /// Finds the first mesh hit within each ray's travel bound. This
        /// compacts the array in place when a facet rejects a hit.
        /// </summary>
        public bool Search(Bodies bodies, RenderRay[] rays, bool multiCore)
        {
            return Search(bodies, () => rays, multiCore);
        }

        // Avoid walking the projector's trees in scenes without meshes.
        [MethodImpl(MethodImplOptions.Synchronized)]
        private bool Search(Bodies bodies, Func<RenderRay[]> collect, bool multiCore)
        {
            try
            {
                meshes = Meshes(bodies).ToList();
                if (meshes.Count == 0)
                    return true;
                RenderRay[] rays = collect();
                var cores = new ParallelOptions
                { MaxDegreeOfParallelism = multiCore ? -1 : 1 };

                var current = meshes.Select(m => m.GlobalVertices).ToList();
                if (!current.SequenceEqual(vertices))
                {
                    // Leaves small jobs to the CPU, since starting the
                    // GPU takes 0.2 s. (Even one ray gains if there are
                    // enough facets, as an octree takes longer to build)
                    long count = meshes.Sum(m => (long)m.Facets.Count);
                    if (count * (rays.Length + 30) < 1000000)
                        return true;
                    vertices.Clear();
                    BuildTree(cores);
                    vertices = current;
                }

                // Origin, direction, and the travel and facet number to
                // search beyond, in whole groups of 64 rays (The GPU can
                // be ten times slower otherwise)
                var data = new double[8 * (rays.Length + 63 & ~63)];
                var pass = new object();
                Parallel.For(0, rays.Length, cores, i =>
                {
                    rays[i].Origin.Comp.CopyTo(data, 8 * i);
                    rays[i].Dir.Comp.CopyTo(data, 8 * i + 3);
                    data[8 * i + 6] = rays[i].MinimumTravel;
                    data[8 * i + 7] = -1;
                    rays[i].GpuPass = pass;
                    rays[i].GpuHit = null;
                });

                for (int left = rays.Length, next; left > 0; left = next)
                {
                    Run(left, data, corners, boxes);
                    Parallel.For(0, left, cores, i =>
                    {
                        if (data[8 * i + 6] < rays[i].IntersectData.Travel)
                        {
                            var facet = facets[(int)data[8 * i + 7]];
                            rays[i].GpuHit = facet.mesh.IntersectFacet(
                                rays[i], facet.index);
                        }
                    });

                    // Searches on beyond the facets that their mesh
                    // rejected (e.g. for their alpha)
                    next = 0;
                    for (int i = 0; i < left; i++)
                        if (rays[i].GpuHit == null &&
                            data[8 * i + 6] < rays[i].IntersectData.Travel)
                        {
                            Array.Copy(data, 8 * i, data, 8 * next, 8);
                            rays[next++] = rays[i];
                        }
                }
                meshes.ForEach(mesh => mesh.GpuPass = pass);
                return true;
            }
            // (Parallel.For's errors are the mesh's, not the GPU's)
            catch (Exception e) when (!(e is AggregateException))
            {
                return false;
            }
        }

        /// <summary>
        /// Returns the meshes to their own searches
        /// </summary>
        public void Release()
        {
            meshes.ForEach(mesh => mesh.GpuPass = null);
        }

        /// <summary>
        /// Lists the meshes among bodies in the order they are traced,
        /// leaving out derived classes, which can trace differently
        /// </summary>
        /// <param name="bodies"> Bodies to list </param>
        /// <returns> The meshes that are on </returns>
        private static IEnumerable<Mesh> Meshes(IEnumerable<Body> bodies)
        {
            return bodies.Where(body => body.On).SelectMany(body =>
                body.GetType() == typeof(Mesh) ? new[] { (Mesh)body } :
                body.GetType() == typeof(Polyshape) ?
                Meshes(((Polyshape)body).Shapes) : new Mesh[0]);
        }

        /// <summary>
        /// Builds a tree of boxes around the facets. Box n holds boxes 2n
        /// and 2n + 1, and each box of the last level holds one facet.
        /// </summary>
        /// <param name="cores"> Options for using multiple cores </param>
        private void BuildTree(ParallelOptions cores)
        {
            facets = meshes.SelectMany(mesh => Enumerable.Range(0,
                mesh.Facets.Count).Select(idx => (mesh, idx))).ToArray();
            int count = facets.Length, last = 1;
            while (last < count)
                last *= 2;
            boxes = new double[12 * last];
            corners = new double[10 * count];

            var data = new double[count][];
            Parallel.For(0, count, cores, i =>
            {
                Mesh mesh = facets[i].mesh;
                double[][] p = mesh.Facets[facets[i].index].Take(3).Select(
                    idx => mesh.GlobalVertices[idx].Position.Comp).ToArray();
                data[i] = new[] { p[0][0], p[0][1], p[0][2],
                    p[1][0] - p[0][0], p[1][1] - p[0][1], p[1][2] - p[0][2],
                    p[2][0] - p[0][0], p[2][1] - p[0][1], p[2][2] - p[0][2],
                    i };
            });

            // Places neighbors together by sorting the facets on the
            // interleaved bits of their center's coordinates (Morton code)
            var code = new ulong[count];
            for (int axis = 0; axis < 3; axis++)
            {
                double[] center = data.Select(d => 3 * d[axis] +
                    d[axis + 3] + d[axis + 6]).ToArray();
                double low = center.Min(), size = center.Max() - low;
                Parallel.For(0, count, cores, i =>
                {
                    ulong cell = size > 0 ? (ulong)((center[i] - low) /
                        size * 0x1FFFFF) : 0;
                    for (int bit = 0; bit < 21; bit++)
                        code[i] |= (cell >> bit & 1) << 3 * bit + axis;
                });
            }
            Array.Sort(code, data);

            // Fills the last level, then each one above it. (As the highest
            // corners are negated, every value is a minimum)
            for (int i = 0; i < boxes.Length; i++)
                boxes[i] = double.PositiveInfinity;
            Parallel.For(0, count, cores, i =>
            {
                data[i].CopyTo(corners, 10 * i);
                for (int axis = 0; axis < 3; axis++)
                {
                    double p0 = data[i][axis], edge1 = data[i][axis + 3],
                        edge2 = data[i][axis + 6];
                    int idx = 6 * (last + i) + axis;
                    boxes[idx] = p0 + Math.Min(0, Math.Min(edge1, edge2));
                    boxes[idx + 3] = -p0 - Math.Max(0, Math.Max(edge1, edge2));
                }
            });
            for (int i = 6 * last - 1; i > 5; i--)
                boxes[i] = Math.Min(boxes[2 * i - i % 6],
                    boxes[2 * i - i % 6 + 6]);

            // The kernel gets the last level's position in place of box 0
            boxes[0] = last;
        }

        #endregion Methods
        #region OpenCL

        // Replaces each ray's travel and facet number with those of the next
        // facet beyond them (an infinite travel if there is none). This uses
        // the arithmetic of Mesh.RayTriangleIntersect, to give equal travels.
        private const string source = @"
#pragma OPENCL EXTENSION cl_khr_fp64 : enable
#pragma OPENCL FP_CONTRACT OFF
#define CROSS(a, b) (a.yzx * b.zxy - a.zxy * b.yzx)
#define DOT(a, b) (a.x * b.x + a.y * b.y + a.z * b.z)

kernel void search(global double *rays, global const double *corners,
    global const double *boxes)
{
    global double *ray = rays + 8 * get_global_id(0);
    double3 o = vload3(0, ray), d = vload3(1, ray), inverse = 1 / d;
    double start = ray[6], after = ray[7], travel = INFINITY, facet = -1;
    int last = (int)boxes[0], box = 1;

    // Enters boxes early and leaves them late, to allow for rounding
    double3 size = fabs(o - vload3(2, boxes)) + fabs(o + vload3(3, boxes));
    double3 pad = copysign((double3)(1e-10 * (size.x + size.y + size.z)), d);
    double3 enter = o + pad, leave = o - pad;

    while (box > 0)
    {
        double3 low = vload3(2 * box, boxes), high = -vload3(2 * box + 1, boxes);
        double3 near = ((inverse > 0 ? low : high) - enter) * inverse;
        double3 far = ((inverse > 0 ? high : low) - leave) * inverse;
        if (fmax(fmax(near.x, near.y), fmax(near.z, start)) <=
            fmin(fmin(far.x, far.y), fmin(far.z, travel)))
        {
            if (box < last)
            {
                box *= 2;
                continue;
            }
            global const double *corner = corners + 10 * (box - last);
            double3 edge1 = vload3(1, corner), edge2 = vload3(2, corner);
            double3 s = o - vload3(0, corner);
            double3 p = CROSS(d, edge2), q = CROSS(s, edge1);
            double det = DOT(edge1, p), u = DOT(s, p), v = DOT(d, q);
            double t = 1 / det * DOT(edge2, q);
            if (det < 0)
            {
                det = -det;
                u = -u;
                v = -v;
            }
            if (det > 0 && u >= 0 && v >= 0 && u + v <= det &&
                (t > start || (t == start && corner[9] > after)) &&
                (t < travel || (t == travel && corner[9] < facet)))
            {
                travel = t;
                facet = corner[9];
            }
        }

        // Goes on to the second box of this pair or, after it, of the
        // nearest pair above
        while (box & 1)
            box >>= 1;
        box += box > 0;
    }
    ray[6] = travel;
    ray[7] = facet;
}";

        // Context, command queue and kernel, made when first used
        private static readonly Lazy<IntPtr[]> device =
            new Lazy<IntPtr[]>(OpenDevice);

        /// <summary>
        /// Prepares the kernel on a GPU with double precision, preferring
        /// one with its own memory, then the one with most compute units
        /// </summary>
        /// <returns> Context, command queue and kernel </returns>
        private static IntPtr[] OpenDevice()
        {
            clGetPlatformIDs(0, null, out int count);
            var platforms = new IntPtr[count];
            clGetPlatformIDs(count, platforms, out count);
            IntPtr[] gpu = platforms.SelectMany(platform =>
            {
                var ids = new IntPtr[16];
                clGetDeviceIDs(platform, 4 /* GPU */, 16, ids, out count);
                return ids;
            }).Where(id => id != IntPtr.Zero &&
                Info(id, 0x1032 /* DOUBLE_FP_CONFIG */) != 0)
            .OrderBy(id => Info(id, 0x1035 /* HOST_UNIFIED_MEMORY */))
            .ThenByDescending(id => Info(id, 0x1002 /* MAX_COMPUTE_UNITS */))
            .Take(1).ToArray();

            IntPtr context = clCreateContext(IntPtr.Zero, gpu.Length, gpu,
                IntPtr.Zero, IntPtr.Zero, out int error);
            Check(error);
            IntPtr queue = clCreateCommandQueue(context, gpu[0], 0, out error);
            Check(error);
            IntPtr program = clCreateProgramWithSource(context, 1,
                new[] { source }, IntPtr.Zero, out error);
            Check(error);
            Check(clBuildProgram(program, 0, null, null, IntPtr.Zero,
                IntPtr.Zero));
            IntPtr kernel = clCreateKernel(program, "search", out error);
            Check(error);
            return new[] { context, queue, kernel };
        }

        /// <summary>
        /// Runs the kernel, updating the rays in its first argument
        /// </summary>
        /// <param name="count"> Number of rays </param>
        /// <param name="args"> Kernel arguments </param>
        [MethodImpl(MethodImplOptions.Synchronized)]
        private static void Run(int count, params double[][] args)
        {
            IntPtr queue = device.Value[1], kernel = device.Value[2];
            var buffers = new IntPtr[args.Length];
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    buffers[i] = clCreateBuffer(device.Value[0],
                        33 /* READ_WRITE | COPY_HOST_PTR */,
                        (IntPtr)(8L * args[i].Length), args[i], out int error);
                    Check(error);
                    Check(clSetKernelArg(kernel, i, (IntPtr)IntPtr.Size,
                        ref buffers[i]));
                }

                // Runs in parts, as Windows resets a GPU that is busy for
                // more than two seconds
                const int part = 1 << 16;
                for (int start = 0; start < count; start += part)
                {
                    int size = Math.Min(part, count - start + 63 & ~63);
                    Check(clEnqueueNDRangeKernel(queue, kernel, 1,
                        new[] { (IntPtr)start }, new[] { (IntPtr)size }, null,
                        0, IntPtr.Zero, IntPtr.Zero));
                    Check(clEnqueueReadBuffer(queue, buffers[0], 1,
                        (IntPtr)(64L * start), (IntPtr)(64L * size),
                        ref args[0][8 * start], 0, IntPtr.Zero, IntPtr.Zero));
                }
            }
            finally
            {
                foreach (IntPtr buffer in buffers)
                    clReleaseMemObject(buffer);
            }
        }

        // Throws an exception for an OpenCL error
        private static void Check(int error)
        {
            if (error != 0)
                throw new ExternalException("OpenCL error", error);
        }

        // Value of a device property (0 if the device doesn't have it)
        private static long Info(IntPtr id, int property)
        {
            long value = 0;
            clGetDeviceInfo(id, property, (IntPtr)8, ref value, IntPtr.Zero);
            return value;
        }

        [DllImport("OpenCL")]
        private static extern int clGetPlatformIDs(int size, IntPtr[] ids,
            out int count);
        [DllImport("OpenCL")]
        private static extern int clGetDeviceIDs(IntPtr platform, long type,
            int size, IntPtr[] ids, out int count);
        [DllImport("OpenCL")]
        private static extern int clGetDeviceInfo(IntPtr id, int property,
            IntPtr size, ref long value, IntPtr sizeOut);
        [DllImport("OpenCL")]
        private static extern IntPtr clCreateContext(IntPtr properties,
            int count, IntPtr[] ids, IntPtr notify, IntPtr data,
            out int error);
        [DllImport("OpenCL")]
        private static extern IntPtr clCreateCommandQueue(IntPtr context,
            IntPtr id, long properties, out int error);
        [DllImport("OpenCL")]
        private static extern IntPtr clCreateProgramWithSource(IntPtr context,
            int count, string[] source, IntPtr lengths, out int error);
        [DllImport("OpenCL")]
        private static extern int clBuildProgram(IntPtr program, int count,
            IntPtr[] ids, string options, IntPtr notify, IntPtr data);
        [DllImport("OpenCL")]
        private static extern IntPtr clCreateKernel(IntPtr program,
            string name, out int error);
        [DllImport("OpenCL")]
        private static extern IntPtr clCreateBuffer(IntPtr context, long flags,
            IntPtr size, double[] data, out int error);
        [DllImport("OpenCL")]
        private static extern int clSetKernelArg(IntPtr kernel, int index,
            IntPtr size, ref IntPtr value);
        [DllImport("OpenCL")]
        private static extern int clEnqueueNDRangeKernel(IntPtr queue,
            IntPtr kernel, int dimensions, IntPtr[] offset, IntPtr[] size,
            IntPtr[] groupSize, int waitCount, IntPtr wait, IntPtr done);
        [DllImport("OpenCL")]
        private static extern int clEnqueueReadBuffer(IntPtr queue,
            IntPtr buffer, int blocking, IntPtr offset, IntPtr size,
            ref double data, int waitCount, IntPtr wait, IntPtr done);
        [DllImport("OpenCL")]
        private static extern int clReleaseMemObject(IntPtr buffer);

        #endregion OpenCL
    }
}
