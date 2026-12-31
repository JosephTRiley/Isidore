using System;
using System.Collections.Generic;
using System.IO;
using Isidore.Maths;
using Isidore.Render;
using Rhino;
using Rhino.FileIO;
using RG = Rhino.Geometry;

namespace Isidore.Load
{
    /// <summary>Loads Rhino meshes and saved render meshes from 3DM files.</summary>
    public static class Rhino3D
    {
        /// <summary>
        /// Loads one shape per mesh, Brep face or extrusion, with positions
        /// in meters. Other object types are skipped.
        /// </summary>
        /// <param name="fileName">Path to a Rhino 3DM file.</param>
        /// <returns>Triangle meshes named after their Rhino objects.</returns>
        /// <exception cref="InvalidDataException">The file, its units or a mesh
        /// could not be converted.</exception>
        /// <exception cref="InvalidOperationException">A Brep face or extrusion
        /// has no saved render mesh.</exception>
        public static Polyshape Load(string fileName)
        {
            // Rhino3dmIO can return null both for a locked file and a bad archive.
            // Open for reading first to preserve the original file access error.
            using (File.OpenRead(fileName))
            using (var file = File3dm.Read(fileName))
            {
                if (file == null)
                    throw new InvalidDataException($"Could not parse '{fileName}'. " +
                        "For newer Rhino files, export a Rhino 5 .3dm file and try again.");

                double scale = MetersPerUnit(file.Settings.ModelUnitSystem);
                var result = new Polyshape();
                var missing = new List<string>();
                foreach (File3dmObject obj in file.Objects)
                {
                    var geometry = obj.Geometry;
                    string name = obj.Attributes.Name;
                    string label = string.IsNullOrWhiteSpace(name)
                        ? obj.Attributes.ObjectId.ToString() : name;

                    void AddMesh(RG.Mesh mesh, string part)
                    {
                        if (mesh == null)
                            missing.Add(part);
                        else
                            result.Add(ConvertMesh(mesh, scale, part, name));
                    }

                    if (geometry is RG.Mesh direct)
                        AddMesh(direct, label);
                    else if (geometry is RG.Brep brep)
                    {
                        foreach (var face in brep.Faces)
                            using (var saved = face.GetMesh(RG.MeshType.Render))
                                AddMesh(saved, $"{label} (face {face.FaceIndex})");
                    }
                    else if (geometry is RG.Extrusion extrusion)
                    {
                        using (var saved = extrusion.GetMesh(RG.MeshType.Render))
                            AddMesh(saved, label);
                    }
                }
                if (missing.Count > 0)
                    throw new InvalidOperationException("Missing saved render meshes for " +
                        string.Join(", ", missing) + ". Shade the model in Rhino and " +
                        "save it again without 'Save Small'.");
                return result;
            }
        }

        private static double MetersPerUnit(UnitSystem units)
        {
            // UnitScale returns 1 for unitless and custom models.
            if (units == UnitSystem.None)
                throw new InvalidDataException("Missing model units. Set the units in Rhino before saving.");
            if (units == UnitSystem.CustomUnitSystem || !Enum.IsDefined(typeof(UnitSystem), units))
                throw new InvalidDataException($"Unsupported Rhino model units: {units}.");

            double scale = RhinoMath.UnitScale(units, UnitSystem.Meters);
            if (!(scale > 0) || double.IsInfinity(scale))
                throw new InvalidDataException($"Cannot convert Rhino model units {units} to meters.");
            return scale;
        }

        private static Mesh ConvertMesh(RG.Mesh mesh, double scale, string part, string name)
        {
            int count = mesh.Vertices.Count;
            if (count < 3 || mesh.Faces.Count == 0)
                throw new InvalidDataException($"Empty mesh in '{part}'.");
            if (mesh.Faces.QuadCount > 0 && !mesh.Faces.ConvertQuadsToTriangles())
                throw new InvalidDataException($"Could not triangulate '{part}'.");

            var faces = new List<int[]>(mesh.Faces.Count);
            foreach (var face in mesh.Faces)
            {
                if (!face.IsTriangle || !face.IsValid(count))
                    throw new InvalidDataException($"Invalid triangle in '{part}'.");
                faces.Add(new[] { face.A, face.B, face.C });
            }

            if (mesh.Normals.Count != count &&
                (!mesh.Normals.ComputeNormals() || mesh.Normals.Count != count))
                throw new InvalidDataException($"Could not compute vertex normals for '{part}'.");

            bool hasUV = mesh.TextureCoordinates.Count == count;
            var vertices = new Vertices();
            for (int i = 0; i < count; i++)
            {
                var p = mesh.Vertices[i];
                var n = mesh.Normals[i];
                if (!p.IsValid || !RhinoMath.IsValidSingle(n.X) ||
                    !RhinoMath.IsValidSingle(n.Y) || !RhinoMath.IsValidSingle(n.Z))
                    throw new InvalidDataException($"Invalid vertex or normal {i} in '{part}'.");
                double[] uv = null;
                if (hasUV)
                {
                    var t = mesh.TextureCoordinates[i];
                    if (!t.IsValid)
                        throw new InvalidDataException($"Invalid texture coordinate {i} in '{part}'.");
                    uv = new double[] { t.X, t.Y };
                }
                vertices.Add(new Vertex(new Point(p.X * scale, p.Y * scale, p.Z * scale),
                    new Normal(n.X, n.Y, n.Z), uv));
            }
            return new Mesh(faces, vertices) { Name = name };
        }
    }
}
