using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace Isidore_Tests
{
    class TopLevel
    {
        static void Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--stained-glass")
            {
                bool gpu = false;
                var image = StainedGlassTest.ImageMode.None;
                for (int i = 1; i < args.Length; i++)
                {
                    if (args[i] == "--gpu" && !gpu)
                        gpu = true;
                    else if (args[i] == "--preview" && image == StainedGlassTest.ImageMode.None)
                        image = StainedGlassTest.ImageMode.Preview;
                    else if (args[i] == "--full" && image == StainedGlassTest.ImageMode.None)
                        image = StainedGlassTest.ImageMode.Full;
                    else
                    {
                        Console.Error.WriteLine("Usage: Isidore_Test --stained-glass [--gpu] [--preview | --full]");
                        Environment.ExitCode = 2;
                        return;
                    }
                }
                Environment.ExitCode = StainedGlassTest.Run(gpu, image) ? 0 : 1;
                return;
            }
            
            // Closes any open MatLab figure windows
            MLApp.MLApp matlab = new MLApp.MLApp();
            String strAppDir = new FileInfo(System.Windows.Forms.Application.ExecutablePath).DirectoryName;
            String res = matlab.Execute("clear;close all");

            // This isn't part of the test suite, but instead provides examples
            // of common programming techniques that aren't used in 
            // scientific programming or scripting
            //CodingExamples.Run();

            Stopwatch totTime = new Stopwatch();
            totTime.Start();

            // error monitors
            List<bool> passed = new List<bool>();

            // Maths Tests
            passed.Add(Maths.Run());

            passed.Add(ImgProcessTests.Run());

            // MATLAB tests
            passed.Add(MatlabTests.Run());

            // Loader Tests
            passed.Add(Loader.Run());

            // Render Tests
            passed.Add(RenderTests.Run());

            // Models Tests
            passed.Add(ModelsTests.Run());

            totTime.Stop();
            Console.WriteLine("\nSuite total time = {0}s\n",
                totTime.ElapsedMilliseconds / 1000.0);

            //Checks if all passed assigns string
            string passStr = "All tests passed.";
            foreach (bool pass in passed)
                if (!pass) passStr = "At least one test failed.";
            Console.WriteLine(passStr);

            //Aids.WaitForKey("\n" + passStr + "\nPress any key to exit");

            // MATLAB started as an automation server exits when its last client
            // reference is released. Each test drops its own reference when it
            // returns, and an optimized build lets the collector free this one
            // early, so hold it until the suite ends.
            GC.KeepAlive(matlab);
        }
    }

    public class Aids
    {
        public static bool WaitForKey(String message)
        {
            Console.Error.Write(message);
            while (!Console.KeyAvailable)
            {
                System.Windows.Forms.Application.DoEvents();
                System.Threading.Thread.Sleep(500);
            }
            Console.ReadKey();
            return true;
        }

        /// <summary>
        /// Runs MATLAB commands one statement at a time, letting MATLAB
        /// finish drawing after each one. Chaining graphics commands in a
        /// single Execute call corrupts MATLAB's graphics state on newer
        /// releases (R2026b fails with "update traversal" errors and can
        /// crash). Separate statements and drawnow work on every release.
        /// The drawnow runs in the same Execute call as its statement: once
        /// the call returns with drawing still pending, the next command
        /// can run inside that drawing code, in its own workspace, so a
        /// "save" would save the drawing code's variables, not the test's.
        /// </summary>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="commands"> One or more MATLAB statements </param>
        /// <returns> Combined command output </returns>
        public static string MatlabRun(MLApp.MLApp matlab, string commands)
        {
            var output = new System.Text.StringBuilder();
            foreach (string statement in SplitStatements(commands))
            {
                // A statement without a separator keeps its displayed output
                string command = statement +
                    (statement.EndsWith(";") || statement.EndsWith(",") ? "" : ",") +
                    " drawnow;";
                string result = matlab.Execute(command);
                // A statement rejected while a redraw is still in progress
                // succeeds once MATLAB has finished drawing.
                for (int retry = 0; retry < 2 && IsUpdateConflict(result); retry++)
                {
                    matlab.Execute("drawnow;");
                    result = matlab.Execute(command);
                }
                output.Append(result);
            }
            return output.ToString();
        }

        /// <summary>
        /// Runs a MATLAB check script and reports whether it ran without
        /// error. MATLAB hands an error back as text rather than failing
        /// the call, so the script runs inside try/catch, and an error is
        /// printed and counted as a failure. MATLAB finishes drawing the
        /// script's figures (drawnow) before the call returns; otherwise
        /// the next command can run inside that drawing code, in its own
        /// workspace, where the test's data are not defined.
        /// </summary>
        /// <param name="matlab"> MatLab COM instance </param>
        /// <param name="script"> Name of the script to run </param>
        /// <returns> True if the script ran without error </returns>
        public static bool MatlabScript(MLApp.MLApp matlab, string script)
        {
            string result = matlab.Execute("try, " + script + "; drawnow; " +
                "catch isidoreScriptErr, fprintf('" + ScriptErrorTag +
                "%s\\n', getReport(isidoreScriptErr, 'extended', " +
                "'hyperlinks', 'off')); clear isidoreScriptErr; end");
            int tag = (result == null) ? -1 : result.IndexOf(ScriptErrorTag);
            if (tag < 0)
                return true;
            Console.WriteLine("\nMATLAB script {0} failed:\n{1}", script,
                result.Substring(tag + ScriptErrorTag.Length).Trim());
            return false;
        }

        private const string ScriptErrorTag = "Isidore script error: ";

        private static bool IsUpdateConflict(string result)
        {
            return result != null && result.TrimStart().StartsWith("???") &&
                result.IndexOf("update traversal", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Splits MATLAB code into statements at top-level semicolons and
        /// commas, keeping each terminator. Separators inside strings,
        /// brackets, braces and parentheses are left alone.
        /// </summary>
        public static List<string> SplitStatements(string commands)
        {
            var statements = new List<string>();
            int depth = 0, start = 0;
            bool inString = false;
            char quote = '\0';
            for (int i = 0; i < commands.Length; i++)
            {
                char c = commands[i];
                if (inString)
                {
                    if (c == quote)
                    {
                        if (i + 1 < commands.Length && commands[i + 1] == quote) i++; // escaped quote
                        else inString = false;
                    }
                    continue;
                }
                if (c == '"' || (c == '\'' && !IsTranspose(commands, i)))
                {
                    inString = true;
                    quote = c;
                }
                else if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}') depth--;
                else if ((c == ';' || c == ',') && depth == 0)
                {
                    AddStatement(statements, commands.Substring(start, i - start + 1));
                    start = i + 1;
                }
            }
            AddStatement(statements, commands.Substring(start));
            return statements;
        }

        // A quote directly after a name, number, closing bracket, dot or
        // another transpose is MATLAB's transpose operator, not a string.
        private static bool IsTranspose(string text, int index)
        {
            if (index == 0) return false;
            char prev = text[index - 1];
            return char.IsLetterOrDigit(prev) || prev == '_' || prev == ')' ||
                prev == ']' || prev == '}' || prev == '.' || prev == '\'';
        }

        private static void AddStatement(List<string> statements, string statement)
        {
            string trimmed = statement.Trim();
            if (trimmed.Length > 0 && trimmed != ";" && trimmed != ",")
                statements.Add(trimmed);
        }

        /// <summary>
        /// Finds the test project folder (ending in a separator) from the
        /// folder the test executable runs in. It cuts the path at the
        /// last "bin" folder, so other folder names containing "bin"
        /// do not matter.
        /// </summary>
        /// <param name="exeDir"> Folder of the test executable </param>
        /// <returns> Test project folder </returns>
        public static string ProjectDir(string exeDir)
        {
            int bin = (exeDir + "\\").LastIndexOf("\\bin\\",
                StringComparison.OrdinalIgnoreCase);
            if (bin < 0)
                throw new ArgumentException("No bin folder in " + exeDir);
            return exeDir.Substring(0, bin + 1);
        }

        public static double perErr(double val, double truth, double minVal = 0.000001)
        {
            if (truth == 0)
                return Math.Abs(val) <= minVal ? 0.0 : Math.Abs(val);
            return Math.Abs((val - truth) / truth);
        }
    }
}
