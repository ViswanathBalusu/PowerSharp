// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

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
        Root = Path.Combine(RealTempPath.Value, "psharp-eng-" + Guid.NewGuid().ToString("N")[..12]);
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

        // The inline task of eng/Packaging.targets (T02.06.04).
        File.Copy(RepoPaths.Combine("eng", "EmbedSbomTask.cs"), Path.Combine(Root, "eng", "EmbedSbomTask.cs"));

        // The banned-API list is an AdditionalFile of every library project (T01.02.02).
        File.Copy(RepoPaths.Combine("eng", "BannedSymbols.txt"), Path.Combine(Root, "eng", "BannedSymbols.txt"));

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

        // A library under src/ keeps its public API baseline next to the project file (PSBLD006, T01.03.01).
        if (folder.Equals("src", StringComparison.Ordinal) || folder.StartsWith("src/", StringComparison.Ordinal))
        {
            AddPublicApiFiles(directory);
        }

        return project;
    }

    /// <summary>
    /// Creates <c>folder/name/name.csproj</c> (no unique sub-folder) and returns the project path, for layouts in which
    /// projects reference their siblings by relative path, such as the meta-package. Two calls with the same arguments
    /// overwrite each other.
    /// </summary>
    public string AddProjectIn(string folder, string name, string body = "")
    {
        string directory = Path.Combine(Root, folder, name);
        Directory.CreateDirectory(directory);
        string project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\">" + Environment.NewLine + body + Environment.NewLine + "</Project>" + Environment.NewLine);
        if (folder.Equals("src", StringComparison.Ordinal) || folder.StartsWith("src/", StringComparison.Ordinal))
        {
            AddPublicApiFiles(directory);
        }

        return project;
    }

    /// <summary>Creates empty <c>PublicAPI.Shipped.txt</c> and <c>PublicAPI.Unshipped.txt</c> files in <paramref name="directory"/>.</summary>
    public static void AddPublicApiFiles(string directory)
    {
        File.WriteAllText(Path.Combine(directory, "PublicAPI.Shipped.txt"), "#nullable enable\n");
        File.WriteAllText(Path.Combine(directory, "PublicAPI.Unshipped.txt"), "#nullable enable\n");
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
