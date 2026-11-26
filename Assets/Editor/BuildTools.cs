using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace ParaglidingSim.EditorTools
{
    /// <summary>Windows için bağımsız exe derler: menü ParaglidingSim > Build Windows.</summary>
    public static class BuildTools
    {
        const string RequestFlag = "Logs/BuildRequest.flag";
        const string ResultPath = "Logs/BuildResult.txt";
        const string OutputExe = "Build/ParaglidingSim.exe";

        [InitializeOnLoadMethod]
        static void CheckRequest()
        {
            if (!File.Exists(RequestFlag)) return;
            EditorApplication.delayCall += RunRequested;
        }

        static void RunRequested()
        {
            if (!File.Exists(RequestFlag)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += RunRequested;
                return;
            }
            File.Delete(RequestFlag);
            BuildWindows();
        }

        [MenuItem("ParaglidingSim/Build Windows (Build klasörü)")]
        public static void BuildWindows()
        {
            try
            {
                BuildPlayerOptions opts = new BuildPlayerOptions();
                opts.scenes = new[] { "Assets/Scenes/Main.unity" };
                opts.locationPathName = OutputExe;
                opts.target = BuildTarget.StandaloneWindows64;
                opts.options = BuildOptions.None;
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                BuildSummary s = report.summary;
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " result=" + s.result
                    + " errors=" + s.totalErrors + " warnings=" + s.totalWarnings + " bytes=" + s.totalSize
                    + " out=" + s.outputPath + "\n");
            }
            catch (Exception e)
            {
                File.WriteAllText(ResultPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " exception " + e + "\n");
            }
        }
    }
}
