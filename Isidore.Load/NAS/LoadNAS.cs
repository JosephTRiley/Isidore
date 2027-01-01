using System;
using System.Collections.Generic;
using System.Linq;
using Isidore.Maths;

namespace Isidore.Load
{
    /// <summary>
    /// Loading class
    /// </summary>
    public partial class Load
    {
        
        /// <summary>
        /// NASTRAN Dat file loader
        /// </summary>
        /// <param name="fileName"> NAS Dat filename </param>
        /// <returns> Structure containing NAS data </returns>
        public static Data.NAS NAS(String fileName)
        {
            String[] lines = Text.Load(fileName);
            return NAS(lines);
        }

        /// <summary>
        /// NASTRAN Dat data formatter
        /// </summary>
        /// <param name="lines"> Lines containing NAS data </param>
        /// <returns> Structure containing NAS data </returns>
        public static Data.NAS NAS(String[] lines)
        {
            // Retrieves all data entry types useful for the 
            // geometric model
            Type enumType = typeof(FileRef.NAS.dataType); // 
            string[] entryNames = Enum.GetNames(enumType);
            
            // Records points as a list, will convert at end
            List<int> gridID = new List<int>();
            List<double[]> gridList = new List<double[]>();
            List<int> nodeModelID = new List<int>();
            List<int> nodeID = new List<int>();
            List<int[]> nodeList = new List<int[]>();
            List<string> modelList = new List<string>();

            // String for indicating a model name
            string modelStr = "$*  NX Mesh Collector: ";  

            // Looks for grid points and ctetra points, can add more  
            for (int idx = 0; idx < lines.Length; idx++ )
            {
                // Checks for any model information
                if (lines[idx].StartsWith(modelStr))
                {
                    modelList.Add(lines[idx].Substring(modelStr.Length).
                        TrimEnd(' '));
                    continue;
                }

                // Skips comment lines
                if(lines[idx].StartsWith("$")) continue;

                // Checks to see if type matches a geometry entry
                FileRef.NAS.dataType dataType = new 
                    FileRef.NAS.dataType();
                string entryName = EntryName(lines[idx]);
                for (int eIdx = 1; eIdx < entryNames.Length; eIdx++ )
                {
                    // If the name matches (GRIDB is not a GRID)
                    if (entryName == entryNames[eIdx]) 
                    {
                        // Assigns dataType the value of the text, 
                        // this method maintains increments > 1
                        dataType = (FileRef.NAS.dataType)
                            Enum.Parse(enumType, entryNames[eIdx]); 
                        eIdx = entryNames.Length;
                    }
                }
                
                // Returns if entry isn't on the useful geometric list
                if (dataType == FileRef.NAS.dataType.None) continue;
                
                // Separates data entry into text string
                String[] fields = 
                    FileRef.NAS.Format.Separate(lines[idx]);

                // Checks for line continuations: a trailing "+" or "*"
                // field is a marker only when a continuation line 
                // follows; otherwise it is data such as "+3.5". A
                // blank last field (field 10, or 6 in large field) is
                // continued by an unmarked line, such as one starting
                // with a blank field
                fields = PadFreeLine(fields, 0, lines, idx);
                int last = fields.Length-1;
                while((fields[last].StartsWith("+") || 
                    fields[last].StartsWith("*") ||
                    string.IsNullOrWhiteSpace(fields[last])) &&
                    IsContinuationLine(lines, idx + 1))
                {
                    idx++; // Increments to next line
                    String[] nextFields = 
                        FileRef.NAS.Format.Separate(lines[idx]);

                    List<string> fieldsList = fields.ToList();
                    List<string> nextList = nextFields.ToList();
                    fieldsList.RemoveAt(last);
                    nextList.RemoveAt(0);
                    fieldsList.AddRange(nextList);
                    fields = fieldsList.ToArray();
                    // The merged line may be continued in turn (its
                    // first field would sit just before index last)
                    fields = PadFreeLine(fields, last - 1, lines, idx);
                    last = fields.Length - 1;
                }

                // Grid point extraction
                if (dataType == FileRef.NAS.dataType.GRID)
                {
                    gridID.Add(int.Parse(
                        fields[FileRef.NAS.GRID.DataField.ID]));
                    gridList.Add(
                        FileRef.NAS.GRID.Location(fields));
                }

                // CTETRA patch extraction
                if (dataType == FileRef.NAS.dataType.CTETRA)
                {
                    nodeID.Add(int.Parse(
                        fields[FileRef.NAS.CTETRA.DataField.ID]));
                    nodeModelID.Add(int.Parse(
                        fields[FileRef.NAS.CTETRA.DataField.PSOLID]));
                    nodeList.Add(FileRef.NAS.CTETRA.Patch(fields));
                }

            }

            // Data for geometric data
            Data.NAS GeomModel = new Data.NAS();
            GeomModel.Grid.ID = gridID.ToArray();
            GeomModel.Grid.Position = 
                Function.Jagged2Array(gridList.ToArray());
            GeomModel.Node.ID = nodeID.ToArray();
            GeomModel.Node.ModelID = nodeModelID.ToArray();
            GeomModel.Node.Vertices = 
                Function.Jagged2Array(nodeList.ToArray());
            GeomModel.Node.ModelList = modelList.ToArray();

            return GeomModel;
        }

        /// <summary>
        /// Whether a line exists at this index and continues the
        /// previous entry (it starts with a "+" or "*" marker, or with
        /// a blank first field)
        /// </summary>
        /// <param name="lines"> NAS file lines </param>
        /// <param name="idx"> Index of the line to check </param>
        /// <returns> True when the line is a continuation </returns>
        private static bool IsContinuationLine(String[] lines, int idx)
        {
            if (idx >= lines.Length || lines[idx].Length == 0)
                return false;
            char first = lines[idx][0];
            return first == '+' || first == '*' || first == ',' ||
                first == ' ' || first == '\t';
        }

        /// <summary>
        /// The name of the entry on this line, without the "*" that
        /// marks large field: the text before the comma in free 
        /// field, otherwise the first 8 columns
        /// </summary>
        /// <param name="line"> NAS file line </param>
        /// <returns> Entry name </returns>
        private static string EntryName(String line)
        {
            string name = FileRef.NAS.Format.WhichFormat(line) == 
                FileRef.NAS.Format.fType.Free ?
                line.Substring(0, line.IndexOf(',')) :
                line.PadRight(8).Substring(0, 8);
            return name.Trim().TrimEnd('*');
        }

        /// <summary>
        /// A free-field line stands for a whole card of 10 fields (6
        /// in large field). When it is continued but gives fewer
        /// fields and does not end with a "+" or "*" marker, its
        /// missing fields are blank, up to its continuation field.
        /// </summary>
        /// <param name="fields"> Entry fields, ending with this 
        /// line's fields </param>
        /// <param name="lineStart"> Index in fields of this line's
        /// first field (its name or continuation marker) </param>
        /// <param name="lines"> NAS file lines </param>
        /// <param name="idx"> Index of this line </param>
        /// <returns> The fields, padded when needed </returns>
        private static String[] PadFreeLine(String[] fields, 
            int lineStart, String[] lines, int idx)
        {
            if (FileRef.NAS.Format.WhichFormat(lines[idx]) != 
                FileRef.NAS.Format.fType.Free ||
                !IsContinuationLine(lines, idx + 1))
                return fields;
            string lastField = fields[fields.Length - 1];
            if (lastField.StartsWith("+") || lastField.StartsWith("*"))
                return fields;
            string name = lines[idx].Substring(0, 
                lines[idx].IndexOf(',')).Trim();
            int cardLength = (name.EndsWith("*") || 
                name.StartsWith("*")) ? 6 : 10;
            if (fields.Length >= lineStart + cardLength)
                return fields;
            String[] padded = new String[lineStart + cardLength];
            for (int fIdx = 0; fIdx < padded.Length; fIdx++)
                padded[fIdx] = fIdx < fields.Length ? fields[fIdx] : "";
            return padded;
        }


# region References

# endregion
    }
}