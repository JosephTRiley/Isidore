using System;
using System.IO;
using Isidore.Load;
using Isidore.Maths;
using Isidore.Render;
using Rhino.DocObjects;
using Rhino.FileIO;
using RG = Rhino.Geometry;

namespace Isidore_Tests
{
    /// <summary>Checks the native Rhino reader and the resulting ray hit.</summary>
    public static class Rhino3D_Read
    {
        /// <summary>Round-trips a millimeter panel and a Brep with no render mesh.</summary>
        public static bool Run()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".3dm");
            try
            {
                using (var file = new File3dm())
                using (var panel = new RG.Mesh())
                {
                    file.Settings.ModelUnitSystem = Rhino.UnitSystem.Millimeters;
                    panel.Vertices.Add(-500, -500, 500);
                    panel.Vertices.Add(500, -500, 500);
                    panel.Vertices.Add(500, 500, 500);
                    panel.Vertices.Add(-500, 500, 500);
                    panel.Faces.AddFace(0, 1, 2, 3);
                    panel.TextureCoordinates.Add(0f, 0f);
                    panel.TextureCoordinates.Add(1f, 0f);
                    panel.TextureCoordinates.Add(1f, 1f);
                    panel.TextureCoordinates.Add(0f, 1f);
                    file.Objects.AddMesh(panel, new ObjectAttributes { Name = "panel" });
                    if (!file.Write(path, 5) || !CheckPanel(Rhino3D.Load(path)))
                        return false;

                    using (var ball = new RG.Sphere(RG.Point3d.Origin, 100).ToBrep())
                        file.Objects.AddBrep(ball, new ObjectAttributes { Name = "bare sphere" });
                    if (!file.Write(path, 5))
                        return false;
                    try
                    {
                        Rhino3D.Load(path);
                        return false;
                    }
                    catch (InvalidOperationException ex)
                    {
                        return ex.Message.Contains("bare sphere") && ex.Message.Contains("Save Small");
                    }
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static bool CheckPanel(Polyshape model)
        {
            if (model.Shapes.Count != 1 || model.Shapes[0].Name != "panel" ||
                !(model.Shapes[0] is Mesh mesh) || mesh.Facets.Count != 2)
                return false;

            model.IntersectBackFaces = true;
            model.AdvanceToTime(0, true);
            var ray = new RenderRay(new Point(0, 0, -1), new Vector(0, 0, 1));
            if (!model.Intersect(ref ray))
                return false;
            var hit = (ShapeSpecificData)ray.IntersectData.BodySpecificData;
            return Math.Abs(ray.IntersectData.Travel - 1.5) < 1e-9 &&
                Math.Abs(hit.U - 0.5) < 1e-9 && Math.Abs(hit.V - 0.5) < 1e-9;
        }
    }
}
