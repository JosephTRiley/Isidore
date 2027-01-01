namespace Isidore.Render
{
    /// <summary>
    /// Scene is used to layout out the scenario to be rendered.
    /// </summary>
    public class Scene
    {
        #region Fields & Properties      

        /// <summary>
        /// The scene's current simulation time [sec]
        /// </summary>
        public double CurrentTime { get { return currentTime; } }
        private double currentTime = double.NaN; // Current scene time

        /// <summary>
        /// The scene's projectors. I.e. cameras, lasers, etc.
        /// </summary>
        public Projectors Projectors;

        /// <summary>
        /// The scene's bodies.  A body is any
        /// physical boundary object that affects a ray.
        /// </summary>
        public Bodies Bodies;

        /// <summary>
        /// The Scene's light sources.  These are indirect light sources such as point sources.
        /// </summary>
        public Sources Sources;

        /// <summary>
        /// Signals whether to use multiple cores
        /// </summary>
        public bool UseMultiCores { get; set; } = true;

        /// <summary>
        /// Signals whether to search meshes on the GPU when the job is large
        /// enough to gain from it. This turns itself off, leaving the search
        /// to the CPU, if there is no GPU with double precision OpenCL or if
        /// it fails.
        /// </summary>
        public bool UseGPU { get; set; } = true;
        private readonly GpuTracer gpu = new GpuTracer();


        #endregion Fields & Properties
        #region Constructors

        /// <summary>
        /// Scene default constructor.
        /// </summary>
        public Scene()
        {
            Projectors = new Projectors();
            Bodies = new Bodies();
            Sources = new Sources();
        }

        #endregion Constructors
        #region Methods

        /// <summary>
        /// Advances the scene time to "now" by advancing every item, then
        /// ray-tracing through the projectors in order of array position
        /// </summary>
        /// <param name="now"> Current simulation time </param>
        /// <param name="force"> Forces AdvanceToTime to run even if the time is the same </param>
        public void AdvanceToTime(double now, bool force = false)
        {
            if (!force && now == currentTime)
                return;

            // Sets current time to now
            currentTime = now;

            // Sets all shapes to now
            //Bodies.ForEach(body => body.AdvanceToTime(now, force));
            // Used a for loop so I can step into the loop
            for (int idx = 0; idx < Bodies.Count; idx++)
                Bodies[idx].AdvanceToTime(now, force);

            // Advance source timelines even in a scene with no bodies.
            for (int idx = 0; idx < Sources.Count; idx++)
                Sources[idx].AdvanceToTime(now, force);

            // Sets all projectors to now
            //Projectors.ForEach(proj => proj.AdvanceToTime(now, force));
            // Used a for loop so I can step into the loop
            for (int idx = 0; idx < Projectors.Count; idx++)
                Projectors[idx].AdvanceToTime(now, force);

            // Checks if there are any bodies present, if not, skips the trace
            if (Bodies.Count == 0)
                return;

            // Applies ray-tracing for each projection with every object
            for (int idx = 0; idx < Projectors.Count; idx++)
            {
                // Projector instance
                Projector proj = Projectors[idx];
                // Continues until all raytrees are closed
                while (proj.AnyOpenRayTrees())
                    Render(ref proj);
            }
        }
        /// <summary>
        /// Produces intersection data tree for the projector
        /// </summary>
        /// <param name="proj"> Projector instance </param>
        /// <returns> Intersection data tree array </returns>
        public void Render(ref Projector proj)
        {
            // Finds the mesh facets hit first, which the meshes then use
            if (UseGPU)
                UseGPU = gpu.Search(Bodies, proj.rays, UseMultiCores);

            // Accesses each surface's intersection application
            // Lambda operations aren't permitted with references
            for (int idx = 0; idx < Bodies.Count; idx++)
                if(UseMultiCores)
                    Bodies[idx].MultiCoreIntersect(ref proj);
                else
                    Bodies[idx].OneCoreIntersect(ref proj);
            gpu.Release();

            // Updates the ray tree associated with each pixel
            proj.UpdateRayTrees();

            // Shader
            //for (int idx = 0; idx < Sources.Count; idx++)
            //    if (Sources.Count > 0)
            //    Shade(scene, ref iData);
        }

        #endregion Methods
    }
}
