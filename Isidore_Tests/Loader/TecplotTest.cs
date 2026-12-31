using System;
using System.IO;
using System.Linq;

namespace Isidore_Tests
{
    public static class TecplotTest
    {
        public static bool Run()
        {
            var point = Read("POINT", "1 11 2 12 3 13 4 14 5 15 6 16");
            var block = Read("BLOCK", "1 2 3 4 5 6 11 12 13 14 15 16");
            foreach (var zone in new[] { point, block })
            {
                if (!zone.Variables.SequenceEqual(new[] { "A", "B" }) || zone.Data.Length != 2)
                    return false;
                for (int v = 0; v < 2; v++)
                {
                    double[,,] values = zone.Data[v];
                    if (values.GetLength(0) != 2 || values.GetLength(1) != 3 || values.GetLength(2) != 1)
                        return false;
                    for (int j = 0; j < 3; j++)
                        for (int i = 0; i < 2; i++)
                            if (values[i, j, 0] != 1 + i + 2 * j + 10 * v)
                                return false;
                }
            }
            return true;
        }

        private static Isidore.Load.Data.Tecplot Read(string packing, string values)
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".dat");
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "VARIABLES = \"A\" \"B\"",
                    "ZONE I=2, J=3, K=1, DATAPACKING=" + packing,
                    "DT=(DOUBLE DOUBLE)",
                    values
                });
                return Isidore.Load.Load.Tecplot(path);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
