// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>One finding of <c>dotnet format --verify-no-changes --report</c>.</summary>
internal sealed class FormatFinding
{
    public FormatFinding(string file, int line, int character, string id)
    {
        File = file;
        Line = line;
        Character = character;
        Id = id;
    }

    /// <summary>The file path relative to the formatted folder, with <c>/</c>.</summary>
    public string File { get; }

    public int Line { get; }

    public int Character { get; }

    public string Id { get; }
}

/// <summary>
/// Runs <c>dotnet format</c> over a throwaway project in a temporary folder. The project is a plain library with
/// nullable annotations and implicit usings off; EnforceCodeStyleInBuild is on so that the IDExxxx style analyzers run,
/// exactly as in the repository (Directory.Build.props).
/// </summary>
internal static class DotnetFormatRunner
{
    private const string ProjectFile = "Fx.csproj";

    private const string ProjectXml =
        "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Library</OutputType>"
        + "<Nullable>disable</Nullable><ImplicitUsings>disable</ImplicitUsings><EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>"
        + "</PropertyGroup></Project>";

    /// <summary>Creates a temporary folder holding the project file of the formatting runs.</summary>
    public static string CreateWorkspace()
    {
        string directory = Path.Combine(RealTempPath.Value, "psharp-fmt-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, ProjectFile), ProjectXml);
        return directory;
    }

    /// <summary>
    /// Runs <c>dotnet format --verify-no-changes</c> in <paramref name="workspace"/> and returns the distinct findings
    /// (the report lists a style finding once per analysis pass).
    /// </summary>
    public static IReadOnlyList<FormatFinding> Run(string workspace)
    {
        string reportDirectory = Path.Combine(workspace, ".report");
        ProcessResult result = ProcessRunner.Dotnet(["format", ProjectFile, "--verify-no-changes", "--report", reportDirectory, "--verbosity", "quiet"], workspace);
        string reportFile = Path.Combine(reportDirectory, "format-report.json");
        if (!File.Exists(reportFile))
        {
            Assert.AreEqual(0, result.ExitCode, "dotnet format produced no report:" + Environment.NewLine + result.AllOutput);
            return [];
        }

        List<FormatFinding> findings = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(File.ReadAllText(reportFile));
        foreach (JsonElement entry in document.RootElement.EnumerateArray())
        {
            string file = Path.GetRelativePath(workspace, entry.GetProperty("FilePath").GetString()!).Replace('\\', '/');
            foreach (JsonElement change in entry.GetProperty("FileChanges").EnumerateArray())
            {
                int line = change.GetProperty("LineNumber").GetInt32();
                int character = change.GetProperty("CharNumber").GetInt32();
                string id = change.GetProperty("DiagnosticId").GetString()!;
                if (seen.Add($"{file}|{line}|{character}|{id}"))
                {
                    findings.Add(new FormatFinding(file, line, character, id));
                }
            }
        }

        return findings;
    }

    /// <summary>Deletes a workspace created by <see cref="CreateWorkspace"/>.</summary>
    public static void Delete(string workspace)
    {
        try
        {
            Directory.Delete(workspace, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary folder does not fail a test.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }
}
