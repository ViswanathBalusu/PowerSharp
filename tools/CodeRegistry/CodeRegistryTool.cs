// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace PowerSharp.CodeRegistry;

/// <summary>The command line of CodeRegistry (see the header of CodeRegistry.cs).</summary>
internal static class CodeRegistryTool
{
    private const int Success = 0;
    private const int Failed = 1;
    private const int UsageError = 2;

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Returns the path of the entry source file (resolved at compile time), used to find the repository when run from elsewhere.</summary>
    /// <param name="path">Filled in by the compiler.</param>
    /// <returns>The source path.</returns>
    public static string ScriptPath([CallerFilePath] string path = "")
    {
        return path;
    }

    /// <summary>Runs the tool.</summary>
    /// <param name="args">The arguments after the script name.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="scriptPath">The path of the entry source file.</param>
    /// <returns>The exit code: 0 success, 1 a failed check or an invalid registry, 2 a usage error.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error, string scriptPath)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        string command = "generate";
        bool check = false;
        string? rootOption = null;
        string? previousOption = null;
        bool commandSeen = false;
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg == "--check")
            {
                check = true;
            }
            else if (arg == "--root" && i + 1 < args.Length)
            {
                rootOption = args[++i];
            }
            else if (arg == "--previous" && i + 1 < args.Length)
            {
                previousOption = args[++i];
            }
            else if (arg is "generate" or "validate" or "help" && !commandSeen)
            {
                command = arg;
                commandSeen = true;
            }
            else
            {
                error.WriteLine("CodeRegistry: unknown argument '" + arg + "'; try 'help'");
                return UsageError;
            }
        }

        if (command == "help")
        {
            output.WriteLine("Usage: dotnet run tools/CodeRegistry/CodeRegistry.cs -- [generate] [--check] [--root <dir>]");
            output.WriteLine("       dotnet run tools/CodeRegistry/CodeRegistry.cs -- validate [--previous <registry.json of the main branch>] [--root <dir>]");
            output.WriteLine("See the header of tools/CodeRegistry/CodeRegistry.cs.");
            return Success;
        }

        if ((previousOption is not null && command != "validate") || (check && command == "validate"))
        {
            error.WriteLine("CodeRegistry: --previous belongs to 'validate' and --check to 'generate'; try 'help'");
            return UsageError;
        }

        string? root = rootOption is null ? FindRoot(Directory.GetCurrentDirectory(), scriptPath) : Path.GetFullPath(rootOption);
        if (root is null || !File.Exists(Path.Combine(root, "PowerSharp.slnx")))
        {
            error.WriteLine("CodeRegistry: repository root not found (use --root)");
            return UsageError;
        }

        try
        {
            return command == "validate" ? ValidateRegistry(root, previousOption, output, error) : Generate(root, check, output, error);
        }
        catch (RegistryException ex)
        {
            error.WriteLine("CodeRegistry: " + ex.Message);
            return Failed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error.WriteLine("CodeRegistry: a file could not be read or written: " + ex.Message);
            return Failed;
        }
    }

    private static int ValidateRegistry(string root, string? previousPath, TextWriter output, TextWriter error)
    {
        ValidationResult result = RegistryValidator.Validate(root, previousPath is null ? null : Path.GetFullPath(previousPath));
        foreach (string note in result.Notes)
        {
            output.WriteLine("CodeRegistry: validate: " + note);
        }

        const int WarningsShown = 5;
        foreach (string warning in result.Warnings.Take(WarningsShown))
        {
            output.WriteLine("CodeRegistry: validate: warning: " + warning);
        }

        if (result.Warnings.Count > WarningsShown)
        {
            output.WriteLine("CodeRegistry: validate: warning: " + (result.Warnings.Count - WarningsShown).ToString(System.Globalization.CultureInfo.InvariantCulture) + " more warnings are not shown (" + result.Warnings.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " in all).");
        }

        if (result.Findings.Count == 0)
        {
            output.WriteLine("CodeRegistry: validate: passed.");
            return Success;
        }

        error.WriteLine("CodeRegistry: validate: " + result.Findings.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " findings:");
        foreach (ValidationFinding finding in result.Findings)
        {
            error.WriteLine("  [" + finding.Rule + "] " + finding.Message);
        }

        return Failed;
    }

    private static int Generate(string root, bool check, TextWriter output, TextWriter error)
    {
        string registryPath = Path.Combine(root, "eng", "diagnostics", "registry.json");
        if (!File.Exists(registryPath))
        {
            error.WriteLine("CodeRegistry: eng/diagnostics/registry.json does not exist");
            return Failed;
        }

        var registry = RegistryFile.Parse(File.ReadAllText(registryPath, s_utf8));
        GeneratorSettings settings = RepositoryProbe.ReadSettings(root);
        IReadOnlyList<GeneratedFile> files = RegistryGenerator.Generate(registry, settings);
        var expected = new HashSet<string>(files.Select(f => f.Path), StringComparer.Ordinal);
        var stale = new List<string>();
        int written = 0;
        foreach (GeneratedFile file in files)
        {
            string path = Path.Combine(root, file.Path.Replace('/', Path.DirectorySeparatorChar));
            byte[] bytes = s_utf8.GetBytes(file.Content);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            if (check)
            {
                stale.Add(file.Path);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
            written++;
            output.WriteLine("CodeRegistry: wrote " + file.Path);
        }

        foreach (string leftover in RepositoryProbe.FindDescriptorFiles(root).Where(p => !expected.Contains(p)))
        {
            if (check)
            {
                stale.Add(leftover + " (no assembly is assigned to it any more)");
            }
            else
            {
                File.Delete(Path.Combine(root, leftover.Replace('/', Path.DirectorySeparatorChar)));
                written++;
                output.WriteLine("CodeRegistry: removed " + leftover);
            }
        }

        foreach (string skipped in RegistryGenerator.SkippedAssemblies(registry, settings))
        {
            output.WriteLine("CodeRegistry: no descriptors for " + skipped + " (no project under src/ that references PowerSharp.Primitives)");
        }

        if (stale.Count > 0)
        {
            error.WriteLine("CodeRegistry: the generated files are stale; run 'dotnet run tools/CodeRegistry/CodeRegistry.cs -- generate':");
            foreach (string path in stale)
            {
                error.WriteLine("  " + path);
            }

            return Failed;
        }

        output.WriteLine(check
            ? "CodeRegistry: " + files.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " generated files are up to date."
            : "CodeRegistry: " + written.ToString(System.Globalization.CultureInfo.InvariantCulture) + " files changed, " + (files.Count - written).ToString(System.Globalization.CultureInfo.InvariantCulture) + " up to date.");
        return Success;
    }

    private static string? FindRoot(string startDirectory, string scriptPath)
    {
        foreach (string start in new[] { startDirectory, Path.GetDirectoryName(scriptPath) ?? string.Empty })
        {
            DirectoryInfo? directory = start.Length == 0 ? null : new DirectoryInfo(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }
}

/// <summary>Reads what the generated files depend on from the repository: version, repository URL, projects and spec chapter files.</summary>
internal static class RepositoryProbe
{
    private static readonly Regex s_versionPrefix = new(@"<VersionPrefix>\s*(?<v>\d+\.\d+\.\d+)\s*</VersionPrefix>", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);
    private static readonly Regex s_repositoryUrl = new(@"<PowerSharpRepositoryUrl\b[^>]*>\s*(?<u>[^<\s]+)\s*</PowerSharpRepositoryUrl>", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);
    private static readonly Regex s_projectReference = new(@"<ProjectReference\s+Include=""(?<p>[^""]+)""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);
    private static readonly Regex s_chapterFile = new(@"^(?<n>\d{2})-.+\.md$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    /// <summary>Reads the settings of the generated files.</summary>
    /// <param name="root">The repository root.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="RegistryException">The version or the repository URL cannot be read.</exception>
    public static GeneratorSettings ReadSettings(string root)
    {
        string version = ReadMatch(Path.Combine(root, "eng", "Version.props"), s_versionPrefix, "v") ?? throw new RegistryException("eng/Version.props has no VersionPrefix.");
        string url = ReadMatch(Path.Combine(root, "eng", "Packaging.props"), s_repositoryUrl, "u") ?? throw new RegistryException("eng/Packaging.props has no PowerSharpRepositoryUrl.");
        return new GeneratorSettings(version, url, EligibleAssemblies(root), ChapterFiles(root));
    }

    /// <summary>Finds the assemblies that get a descriptor class: projects <c>src/X/X.csproj</c> that are PowerSharp.Primitives or reference it, directly or through other projects.</summary>
    /// <param name="root">The repository root.</param>
    /// <returns>The assembly names in ordinal order.</returns>
    public static IReadOnlyList<string> EligibleAssemblies(string root)
    {
        string src = Path.Combine(root, "src");
        if (!Directory.Exists(src))
        {
            return [];
        }

        var references = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (string directory in Directory.GetDirectories(src))
        {
            string name = Path.GetFileName(directory);
            string project = Path.Combine(directory, name + ".csproj");
            if (File.Exists(project))
            {
                references[name] = [.. s_projectReference.Matches(File.ReadAllText(project)).Select(m => Path.GetFileNameWithoutExtension(m.Groups["p"].Value.Replace('\\', '/')))];
            }
        }

        var eligible = new List<string>();
        foreach (string name in references.Keys.Order(StringComparer.Ordinal))
        {
            if (name == RegistryGenerator.PrimitivesAssembly || ReachesPrimitives(name, references, new HashSet<string>(StringComparer.Ordinal)))
            {
                eligible.Add(name);
            }
        }

        return eligible;
    }

    /// <summary>Lists the descriptor files that exist under <c>src</c>, as paths relative to the root with '/' separators.</summary>
    /// <param name="root">The repository root.</param>
    /// <returns>The paths in ordinal order.</returns>
    public static IReadOnlyList<string> FindDescriptorFiles(string root)
    {
        string src = Path.Combine(root, "src");
        if (!Directory.Exists(src))
        {
            return [];
        }

        return
        [
            .. Directory.GetDirectories(src)
                .Select(d => RegistryGenerator.DescriptorsPath(Path.GetFileName(d)))
                .Where(p => File.Exists(Path.Combine(root, p.Replace('/', Path.DirectorySeparatorChar))))
                .Order(StringComparer.Ordinal),
        ];
    }

    private static Dictionary<int, string> ChapterFiles(string root)
    {
        var files = new Dictionary<int, string>();
        string spec = Path.Combine(root, "docs", "spec");
        if (Directory.Exists(spec))
        {
            foreach (string file in Directory.GetFiles(spec, "*.md").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
            {
                Match match = s_chapterFile.Match(file);
                if (match.Success)
                {
                    files.TryAdd(int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture), file);
                }
            }
        }

        return files;
    }

    private static bool ReachesPrimitives(string name, Dictionary<string, string[]> references, HashSet<string> visited)
    {
        if (!visited.Add(name) || !references.TryGetValue(name, out string[]? direct))
        {
            return false;
        }

        foreach (string reference in direct)
        {
            if (reference == RegistryGenerator.PrimitivesAssembly || ReachesPrimitives(reference, references, visited))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ReadMatch(string path, Regex pattern, string group)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        Match match = pattern.Match(File.ReadAllText(path));
        return match.Success ? match.Groups[group].Value : null;
    }
}
