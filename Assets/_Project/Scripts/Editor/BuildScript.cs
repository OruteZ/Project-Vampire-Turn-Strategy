using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace VampireSpawn.Editor
{
    // Called by tools/build/build.sh: unity build --execute-method passes -buildOutput, the script passes BUILD_VERSION and BUILD_DEV.
    public static class BuildScript
    {
        public static void Windows()
        {
            var args = Environment.GetCommandLineArgs();
            var output = args[Array.IndexOf(args, "-buildOutput") + 1];
            PlayerSettings.bundleVersion = Environment.GetEnvironmentVariable("BUILD_VERSION");
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var report = BuildPipeline.BuildPlayer(scenes, output, BuildTarget.StandaloneWindows64,
                Environment.GetEnvironmentVariable("BUILD_DEV") == "1" ? BuildOptions.Development : BuildOptions.None);
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }

    // Names every Windows build, from the build window too, for the play logs (Game/PlayLog.cs): time and commit in <game>_Data/build.txt.
    public sealed class BuildStamp : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.StandaloneWindows64) Write(report.summary.outputPath);
        }

        public static void Write(string exe) =>
            File.WriteAllText(Path.Combine(Path.ChangeExtension(exe, null) + "_Data", "build.txt"), DateTime.Now.ToString("yyyyMMdd-HHmm") + "-" + Commit());

        static string Commit()
        {
            try
            {
                using var git = Process.Start(new ProcessStartInfo("git", "rev-parse --short HEAD") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                var hash = git.StandardOutput.ReadToEnd().Trim();
                return hash == "" ? "nogit" : hash;
            }
            catch (Win32Exception) { return "nogit"; }
        }
    }
}
