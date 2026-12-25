using System;
using System.IO;
using Isidore.Load;

namespace Isidore_Tests
{
    class NASTRAN_Read
    {

        public static bool Run()
        {
            // File location, in the test project folder
            String strAppDir = new FileInfo(System.Windows.Forms.Application.ExecutablePath).DirectoryName;
            String fileName = Aids.ProjectDir(strAppDir) + "Inputs\\NASTRAN Files\\Sphere-000.dat";

            // Loads data
            Data.NAS geomData = Load.NAS(fileName);

            // MatLab Exchange
            MLApp.MLApp matlab = new MLApp.MLApp();
            String res = Aids.MatlabRun(matlab, "clear;");
            res = Aids.MatlabRun(matlab, "cd('" + strAppDir + "');");
            matlab.PutWorkspaceData("gridID", "base", geomData.Grid.ID);
            matlab.PutWorkspaceData("gridPos", "base", geomData.Grid.Position);
            matlab.PutWorkspaceData("nodesID", "base", geomData.Node.ID);
            matlab.PutWorkspaceData("nodeModelID", "base", geomData.Node.ModelID);
            matlab.PutWorkspaceData("nodeVertexID", "base", geomData.Node.Vertices);
            Aids.MatlabRun(matlab, "figure;plot3(gridPos(:,1),gridPos(:,2),gridPos(:,3),'.')");
            Aids.MatlabRun(matlab, "save NASTRAN_Read.mat");

            return true;
        }
    }
}
