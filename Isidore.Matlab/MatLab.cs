using System;
using System.Collections.Generic;
using System.IO;
using Isidore.Maths;

namespace Isidore.Matlab
{
    /// <summary>
    /// Facilitates a COM with MatLab
    /// </summary>
    public class MatLab
    {
        /// <summary>
        /// Passes a 2D array to MatLab, transposes array to match MatLab's 
        /// format
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in MatLab </param>
        /// <param name="Arr"> Data array to pass to MatLab </param>
        public static void Put<T>(MLApp.MLApp matlab, string name, T[,] Arr)
        {
            // Transposes array and pushes it to MatLab
            PutValue(matlab, name, Isidore.Maths.Arr.Transpose(Arr));
        }

        /// <summary>
        /// Passes a 1D array to MatLab
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in MatLab </param>
        /// <param name="Arr"> Data array to pass to MatLab </param>
        public static void Put<T>(MLApp.MLApp matlab, string name, T[] Arr)
        {
            PutValue(matlab, name, Arr);
        }

        /// <summary>
        /// Passes a single value to MatLab
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in MatLab </param>
        /// <param name="val"> Variable to pass to MatLab </param>
        public static void Put<T>(MLApp.MLApp matlab, string name, T val)
        {
            PutValue(matlab, name, val);
        }

        /// <summary>
        /// Uploads a rectangular numeric array as doubles without transposing
        /// any dimensions. A one-dimensional array becomes a column vector.
        /// Fractional decimal values are rounded to double precision.
        /// </summary>
        /// <param name="matlab">MATLAB COM instance.</param>
        /// <param name="name">Destination variable in the base workspace.</param>
        /// <param name="value">Array of integers, floats, doubles or decimals.</param>
        /// <exception cref="OverflowException">An integer cannot be represented
        /// exactly as a double.</exception>
        public static void Put2(MLApp.MLApp matlab, string name, Array value)
        {
            ValidateName(name);
            if (value == null)
                throw new ArgumentNullException(nameof(value));
            Type element = value.GetType().GetElementType();
            TypeCode code = Type.GetTypeCode(element);
            if (element.IsEnum || code < TypeCode.SByte || code > TypeCode.Decimal)
                throw new ArgumentException("Expected a rectangular numeric array.", nameof(value));
            if (matlab == null)
                throw new ArgumentNullException(nameof(matlab));

            int[] shape = new int[Math.Max(2, value.Rank)];
            shape[1] = 1;
            for (int axis = 0; axis < value.Rank; axis++)
                shape[axis] = value.GetLength(axis);
            string dimensions = string.Join(",", shape);

            // An empty COM array cannot reliably convey which axes are empty.
            if (value.Length == 0)
            {
                ExecuteChecked(matlab, $"{name}=zeros([{dimensions}]);");
                return;
            }

            // MATLAB reshape consumes the first index fastest. CLR array
            // enumeration would vary the last index fastest instead.
            var column = new double[value.Length, 1];
            var indices = new int[value.Rank];
            for (int axis = 0; axis < value.Rank; axis++)
                indices[axis] = value.GetLowerBound(axis);
            for (int i = 0; i < value.Length; i++)
            {
                object item = value.GetValue(indices);
                if (code == TypeCode.Int64 || code == TypeCode.UInt64 || code == TypeCode.Decimal)
                    CheckIntegerPrecision(Convert.ToDecimal(item));
                column[i, 0] = Convert.ToDouble(item);
                for (int axis = 0; axis < value.Rank; axis++)
                {
                    if (indices[axis] < value.GetUpperBound(axis))
                    {
                        indices[axis]++;
                        break;
                    }
                    indices[axis] = value.GetLowerBound(axis);
                }
            }

            string prefix = "isidorePut" + Guid.NewGuid().ToString("N");
            try
            {
                Upload(matlab, prefix, column, temp =>
                    $"{name}=reshape({temp},[{dimensions}]);");
            }
            finally
            {
                matlab.Execute($"clear {prefix}*;");
            }
        }

        private static void CheckIntegerPrecision(decimal number)
        {
            // Beyond 2^53, exact integers must have enough trailing zero bits
            // to fit the double significand. Still allow exact powers of two.
            if (decimal.Truncate(number) != number)
                return;
            decimal magnitude = Math.Abs(number);
            while (magnitude > 9007199254740992m)
            {
                if (magnitude % 2 != 0)
                    throw new OverflowException($"Cannot represent {number} exactly as a MATLAB double.");
                magnitude /= 2;
            }
        }

        /// <summary>
        /// Appends a data array to an existing array in MatLab, 
        /// transposes array to match MatLab's format
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in 
        /// MatLab </param>
        /// <param name="Arr"> Data array to append to the "name" 
        /// array </param>
        public static void Append<T>(MLApp.MLApp matlab, 
            string name, T[,] Arr)
        {
            ValidateName(name);
            string prefix = "isidoreFrame" + Guid.NewGuid().ToString("N");
            try
            {
                Upload(matlab, prefix, Isidore.Maths.Arr.Transpose(Arr), frame =>
                    $"if exist('{name}','var'), {name}=cat(3,{name},{frame}); " +
                    $"else, {name}={frame}; end;");
            }
            finally
            {
                matlab.Execute($"clear {prefix}*;");
            }
        }

        /// <summary>
        /// Appends a single value to an existing array in MatLab
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in 
        /// MatLab </param>
        /// <param name="Val"> Data variable to append to the "name" 
        /// array </param>
        public static void Append<T>(MLApp.MLApp matlab, string name,
            T Val)
        {
            ValidateName(name);
            string prefix = "isidoreValue" + Guid.NewGuid().ToString("N");
            try
            {
                Upload(matlab, prefix, Val, value =>
                    $"if exist('{name}','var'), {name}=[{name},{value}]; " +
                    $"else, {name}={value}; end;");
            }
            finally
            {
                matlab.Execute($"clear {prefix}*;");
            }
        }

        /// <summary>
        /// Passes a data array into MatLab, transposes 1st and 2nd 
        /// dimensions to match MatLab's format
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in 
        /// MatLab </param>
        /// <param name="Arr3D"> Data array to append to the "name" 
        /// array </param>
        public static void Put<T>(MLApp.MLApp matlab, string name, 
            T[,,] Arr3D)
        {
            Func<T, double> convert = Operator<T, double>.Convert;
            int xLen = Arr3D.GetLength(0);
            int yLen = Arr3D.GetLength(1);
            int fLen = Arr3D.GetLength(2);
            ValidateName(name);
            string id = Guid.NewGuid().ToString("N");
            string volume = "isidoreVolume" + id;
            string slice = "isidoreSlice" + id;
            try
            {
                ExecuteChecked(matlab, $"{volume}=zeros({yLen},{xLen},{fLen});");
                for (int fI = 0; fI < fLen; fI++)
                {
                    double[,] frame = new double[yLen, xLen];
                    for (int xI = 0; xI < xLen; xI++)
                        for (int yI = 0; yI < yLen; yI++)
                            frame[yI, xI] = convert(Arr3D[xI, yI, fI]);
                    // Pushes it to MatLab
                    int f = fI + 1;
                    Upload(matlab, $"{slice}f{fI}", frame, uploaded =>
                        $"{volume}(:,:,{f})={uploaded}; clear {uploaded};");
                }
                ExecuteChecked(matlab, $"{name}={volume};");
            }
            finally
            {
                matlab.Execute($"clear {volume} {slice}*;");
            }
        }

        /// <summary>
        /// Passes a data array into MatLab, keeping the order of all
        /// four dimensions (unlike the 3D overload, which transposes 
        /// the 1st and 2nd)
        /// </summary>
        /// <typeparam name="T"> Data type </typeparam>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="name"> Data variable name to use in 
        /// MatLab </param>
        /// <param name="Arr4D"> Data array to append to the "name" 
        /// array </param>
        public static void Put<T>(MLApp.MLApp matlab, string name,
            T[,,,] Arr4D)
        {
            Func < T, double> convert = Operator<T, double>.Convert;
            int len0 = Arr4D.GetLength(0);
            int len1 = Arr4D.GetLength(1);
            int len2 = Arr4D.GetLength(2);
            int len3 = Arr4D.GetLength(3);
            ValidateName(name);
            string id = Guid.NewGuid().ToString("N");
            string volume = "isidoreVolume" + id;
            string slice = "isidoreSlice" + id;
            try
            {
                ExecuteChecked(matlab, $"{volume}=zeros({len0},{len1},{len2},{len3});");
                for (int i3 = 0; i3 < len3; i3++)
                    for (int i2 = 0; i2 < len2; i2++)
                    {
                        double[,] frame = new double[len0, len1];
                        for (int i1 = 0; i1 < len1; i1++)
                            for (int i0 = 0; i0 < len0; i0++)
                                frame[i0, i1] = convert(Arr4D[i0, i1, i2, i3]);
                        // Pushes it to MatLab
                        int f2 = i2 + 1, f3 = i3 + 1;
                        Upload(matlab, $"{slice}f{i2}_{i3}", frame, uploaded =>
                            $"{volume}(:,:,{f2},{f3})={uploaded}; clear {uploaded};");
                    }
                ExecuteChecked(matlab, $"{name}={volume};");
            }
            finally
            {
                matlab.Execute($"clear {volume} {slice}*;");
            }
        }

        /// <summary>
        /// Retrieves an a 1D array from a MatLab secession
        /// </summary>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="variable"> Name of data in MatLab </param>
        /// <param name="workspace"> Workspace secession name </param>
        /// <returns> double type array </returns>
        public static double[] Get(MLApp.MLApp matlab, string variable, 
            string workspace)
        {
            // MatLab hands a one-element variable back as a plain double
            object result = matlab.GetVariable(variable, workspace);
            if (result is double scalar)
                return new double[] { scalar };
            double[,] m = (double[,])result;
            int d0 = m.GetLength(0);
            int d1 = m.GetLength(1);

            double[] v = null;
            switch (d0 > d1)
            {
                case true:
                    v = new double[d0];
                    for (int Idx = 0; Idx < d0; Idx++)
                        v[Idx] = m[Idx, 0];
                    break;

                case false:
                    v = new double[d1];
                    for (int Idx = 0; Idx < d1; Idx++)
                        v[Idx] = m[0, Idx];
                    break;
            }
            return v;
        }

        /// <summary>
        /// Reads a 2D array from a .mat file
        /// </summary>
        /// <param name="fileName"> .mat file name</param>
        /// <param name="variable">  Variable name</param>
        /// <returns> Array of data extracted in MatLab </returns>
        public static double[,] Read(string fileName, string variable)
        {
            string path = Path.GetFullPath(fileName).Replace("'", "''");
            string field = variable.Replace("'", "''");
            string temp = "isidoreMat" + Guid.NewGuid().ToString("N");
            var server = Type.GetTypeFromProgID("Matlab.Application.Single", true);
            var matlab = (MLApp.MLApp)Activator.CreateInstance(server);
            try
            {
                ExecuteChecked(matlab, $"{temp}=load('{path}','{field}'); {temp}={temp}.('{field}');");
                object result = matlab.GetVariable(temp, "base");
                if (result is double scalar)
                    return new double[,] { { scalar } };
                return (double[,])result;
            }
            finally
            {
                try { matlab.Quit(); }
                finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(matlab); }
            }
        }

        /// <summary>
        /// Collects one batch at a time and writes numbered MAT files in a
        /// private MATLAB session. Each file contains only the dictionary entries.
        /// Image volumes are saved in MATLAB row, column, frame order.
        /// </summary>
        /// <param name="basePath">File prefix, without the number or .mat extension.</param>
        /// <param name="times">Frame times in playback order.</param>
        /// <param name="batchSize">Maximum number of frames per file.</param>
        /// <param name="collect">Returns named int or double vectors and volumes
        /// for the given times.</param>
        public static void SaveAnimation(string basePath, double[] times, int batchSize,
            Func<double[], Dictionary<string, Array>> collect)
        {
            if (string.IsNullOrWhiteSpace(basePath) || string.IsNullOrEmpty(Path.GetFileName(basePath)))
                throw new ArgumentException("Expected a file prefix.", nameof(basePath));
            if (times == null) throw new ArgumentNullException(nameof(times));
            if (batchSize <= 0) throw new ArgumentOutOfRangeException(nameof(batchSize));
            if (collect == null) throw new ArgumentNullException(nameof(collect));
            if (times.Length == 0) return;

            string prefix = Path.GetFullPath(basePath);
            var server = Type.GetTypeFromProgID("Matlab.Application.Single", true);
            var matlab = (MLApp.MLApp)Activator.CreateInstance(server);
            try
            {
                SaveBatches(matlab, prefix, times, batchSize, collect);
            }
            finally
            {
                try { matlab.Quit(); }
                finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(matlab); }
            }
        }

        private static void SaveBatches(MLApp.MLApp matlab, string prefix, double[] times,
            int batchSize, Func<double[], Dictionary<string, Array>> collect)
        {
            int number = 1;
            for (int start = 0; start < times.Length; number++)
            {
                int count = Math.Min(batchSize, times.Length - start);
                var batch = new double[count];
                Array.Copy(times, start, batch, 0, count);
                SaveBatch(matlab, prefix + number + ".mat", collect(batch));
                start += count;
            }
        }

        private static void SaveBatch(MLApp.MLApp matlab, string fileName,
            Dictionary<string, Array> arrays)
        {
            if (arrays == null || arrays.Count == 0)
                throw new ArgumentException("Expected at least one animation variable.", nameof(arrays));
            foreach (string name in arrays.Keys)
                ValidateName(name);

            // A temporary struct keeps user names from shadowing MATLAB functions
            // and prevents unrelated workspace variables from entering the file.
            string group = "isidoreBatch" + Guid.NewGuid().ToString("N");
            string value = "isidoreData" + Guid.NewGuid().ToString("N");
            try
            {
                ExecuteChecked(matlab, $"{group}=struct();");
                foreach (var entry in arrays)
                {
                    string name = entry.Key;
                    ExecuteChecked(matlab, $"if ~isvarname('{name}'), error('Invalid MATLAB variable name.'); end;");
                    // Select the vector or volume overload before the array loses
                    // its rank to the generic scalar overload.
                    switch (entry.Value)
                    {
                        case double[] vector: Put<double>(matlab, value, vector); break;
                        case int[] ids: Put<int>(matlab, value, ids); break;
                        case double[,,] volume: Put<double>(matlab, value, volume); break;
                        case int[,,] labels: Put<int>(matlab, value, labels); break;
                        default: throw new ArgumentException($"Unsupported animation array '{name}'.", nameof(arrays));
                    }
                    ExecuteChecked(matlab, $"{group}.{name}={value}; clear {value};");
                }
                string path = fileName.Replace("'", "''");
                ExecuteChecked(matlab, $"save('{path}','-struct','{group}');");
            }
            finally
            {
                matlab.Execute($"clear {group} {value};");
            }
        }

        private const int UploadAttempts = 10;

        /// <summary>
        /// Puts a value into the MatLab base workspace under a temporary
        /// name and runs a command that uses it. While MatLab is still
        /// drawing figures, PutWorkspaceData can return without the
        /// variable being there when the next command runs. The command
        /// therefore runs only if the variable exists, checked in the same
        /// statement, and a missing upload is retried under a fresh name
        /// (so a late arrival cannot overwrite newer data).
        /// </summary>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="prefix"> Temporary variable name prefix </param>
        /// <param name="value"> Value to upload </param>
        /// <param name="command"> Builds the command from the temporary
        /// variable name </param>
        private static void Upload(MLApp.MLApp matlab, string prefix, object value,
            Func<string, string> command)
        {
            string done = "isidoreDone" + Guid.NewGuid().ToString("N");
            for (int attempt = 1; attempt <= UploadAttempts; attempt++)
            {
                string temp = prefix + "_" + attempt;
                matlab.PutWorkspaceData(temp, "base", value);
                string output = ExecuteChecked(matlab,
                    $"if exist('{temp}','var'), {command(temp)} disp('{done}'); end;");
                if (output.Contains(done))
                    return;
                matlab.Execute("drawnow;");
            }
            throw new InvalidOperationException(
                $"MATLAB did not receive the data after {UploadAttempts} attempts.");
        }

        private static void PutValue(MLApp.MLApp matlab, string name, object value)
        {
            ValidateName(name);
            string prefix = "isidorePut" + Guid.NewGuid().ToString("N");
            try
            {
                Upload(matlab, prefix, value, temp => $"{name}={temp};");
            }
            finally
            {
                matlab.Execute($"clear {prefix}*;");
            }
        }

        private static void ValidateName(string name)
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z][A-Za-z0-9_]*\z"))
                throw new ArgumentException("Expected a MATLAB variable name.", nameof(name));
        }

        /// <summary>
        /// Runs a command, throwing if it raises a MatLab error
        /// </summary>
        /// <returns> The command's output </returns>
        private static string ExecuteChecked(MLApp.MLApp matlab, string command)
        {
            string exception = "isidoreError" + Guid.NewGuid().ToString("N");
            string output = matlab.Execute($"try, {command} catch {exception}, " +
                $"disp(['{exception}' {exception}.message]); clear {exception}; end;") ?? "";
            int at = output.IndexOf(exception, StringComparison.Ordinal);
            if (at >= 0)
                throw new InvalidOperationException(output.Substring(at + exception.Length).Trim());
            return output;
        }
    }
}
