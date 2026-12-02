using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds the game for the web (WebGL) so it can be embedded in the portfolio website.
///
/// From Unity: menu "Realistic Driving > Build for Portfolio (WebGL)" builds into the
/// "Builds/WebGL" folder next to Assets (ignored by Git).
///
/// From the command line (no editor window):
///   Unity.exe -batchmode -quit -projectPath "&lt;this project&gt;" -buildTarget WebGL
///             -executeMethod PortfolioBuild.BuildFromCommandLine -portfolioOut "&lt;folder&gt;"
/// </summary>
public static class PortfolioBuild
{
    const string DefaultOutput = "Builds/WebGL";

    [MenuItem("Realistic Driving/Build for Portfolio (WebGL)", false, 40)]
    static void BuildFromMenu()
    {
        Build(Path.GetFullPath(DefaultOutput));
        EditorUtility.RevealInFinder(DefaultOutput);
    }

    // Called with -executeMethod. Exits with code 1 on failure so scripts notice.
    public static void BuildFromCommandLine()
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-portfolioOut");
        string output = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath(DefaultOutput);
        if (!Build(output)) EditorApplication.Exit(1);
    }

    static bool Build(string outputFolder)
    {
        // Brotli-compressed files: smallest download. The portfolio's server.ps1 sends the
        // matching "Content-Encoding: br" header, so no decompression fallback is needed.
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
        PlayerSettings.WebGL.decompressionFallback = false;

        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = outputFolder,
            target = BuildTarget.WebGL,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        Debug.Log($"[PortfolioBuild] {summary.result}: {summary.totalErrors} error(s), " +
                  $"{summary.totalSize / (1024f * 1024f):F1} MB, output: {outputFolder}");
        return summary.result == BuildResult.Succeeded;
    }
}
