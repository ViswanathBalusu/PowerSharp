// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>
/// A temporary copy of the build infrastructure of the repository (root props and targets, eng/, the props
/// of src/ and tests/, central package versions, nuget.config, global.json) in which tests create projects
/// in any folder. It exercises the real files without adding projects to the real tree.
/// </summary>
internal sealed class SyntheticRepository : IDisposable
{
    private static readonly string[] s_rootFiles =
    [
        "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "nuget.config", "global.json",
    ];

    private int _counter;

    public SyntheticRepository()
    {
        Root = Path.Combine(Path.GetTempPath(), "psharp-eng-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Root);

        foreach (string file in s_rootFiles)
        {
            File.Copy(RepoPaths.Combine(file), Path.Combine(Root, file));
        }

        Directory.CreateDirectory(Path.Combine(Root, "eng"));
        foreach (string file in Directory.EnumerateFiles(RepoPaths.Combine("eng"), "*.*"))
        {
            string extension = Path.GetExtension(file);
            if (extension is ".props" or ".targets")
            {
                File.Copy(file, Path.Combine(Root, "eng", Path.GetFileName(file)));
            }
        }

        foreach (string folder in new[] { "src", "tests" })
        {
            Directory.CreateDirectory(Path.Combine(Root, folder));
            File.Copy(RepoPaths.Combine(folder, "Directory.Build.props"), Path.Combine(Root, folder, "Directory.Build.props"));
        }
    }

    /// <summary>The temporary repository root.</summary>
    public string Root { get; }

    /// <summary>
    /// Creates <c>folder/pN/name/name.csproj</c> (N is unique per call, so equal names never collide) and returns
    /// the project path. <paramref name="body"/> is placed inside the Project element.
    /// </summary>
    public string AddProject(string folder, string name, string body = "")
    {
        string unique = "p" + Interlocked.Increment(ref _counter).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string directory = Path.Combine(Root, folder, unique, name);
        Directory.CreateDirectory(directory);
        string project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">" + Environment.NewLine + body + Environment.NewLine + "</Project>" + Environment.NewLine);
        return project;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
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
