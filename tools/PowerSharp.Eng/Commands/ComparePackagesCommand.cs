// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Packaging;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng compare-packages &lt;dirA&gt; &lt;dirB&gt;</c>: compares the packages of two pack runs of the same commit
/// (FR-PLT-043, T02.06.02). Packages are matched by file name; for each pair the entry lists and the SHA-256 of every
/// entry must be equal, except for the OPC core-properties entry name and its relationship ID
/// (<see cref="PackageComparer"/>). Prints one line per differing entry and exits with 1 when there is any. Two package
/// files may be given in place of two folders. An empty folder pair is an error: comparing nothing proves nothing.
/// </summary>
internal sealed class ComparePackagesCommand : Command
{
    public override string Name => "compare-packages";

    public override string Summary => "compare two pack runs for identical package contents";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        List<string> paths = [];
        foreach (string arg in args)
        {
            if (arg is "--help" or "-h")
            {
                WriteUsage(output);
                return ExitOk;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                error.WriteLine($"powersharp-eng compare-packages: unknown option '{arg}'");
                return ExitUsage;
            }

            paths.Add(arg);
        }

        if (paths.Count != 2)
        {
            error.WriteLine("powersharp-eng compare-packages: expected two folders (or two package files)");
            WriteUsage(error);
            return ExitUsage;
        }

        try
        {
            return File.Exists(paths[0]) && File.Exists(paths[1])
                ? CompareFiles(paths[0], paths[1], output)
                : CompareFolders(paths[0], paths[1], output, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            error.WriteLine($"powersharp-eng compare-packages: {exception.Message}");
            return ExitUsage;
        }
    }

    private static int CompareFiles(string first, string second, TextWriter output)
    {
        string name = Path.GetFileName(first);
        IReadOnlyList<PackageDifference> differences = PackageComparer.ComparePackages(name, first, second);
        return Report(new PackageComparison(1, differences), output);
    }

    private static int CompareFolders(string first, string second, TextWriter output, TextWriter error)
    {
        PackageComparison comparison = PackageComparer.CompareFolders(first, second);
        if (comparison.PackagesCompared == 0 && comparison.AreIdentical)
        {
            error.WriteLine($"powersharp-eng compare-packages: no .nupkg or .snupkg files in {first} and {second}");
            return ExitUsage;
        }

        return Report(comparison, output);
    }

    private static int Report(PackageComparison comparison, TextWriter output)
    {
        foreach (PackageDifference difference in comparison.Differences)
        {
            output.WriteLine(difference.ToString());
        }

        if (comparison.AreIdentical)
        {
            output.WriteLine($"compare-packages: {PackageComparer.Plural(comparison.PackagesCompared, "package")} identical");
            return ExitOk;
        }

        output.WriteLine($"compare-packages: {PackageComparer.Plural(comparison.Differences.Count, "difference")} in {PackageComparer.Plural(comparison.PackagesCompared, "compared package")}");
        return ExitFindings;
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng compare-packages <dirA> <dirB>");
        output.WriteLine("  Compares the .nupkg and .snupkg files of two folders by file name: entry lists and SHA-256 per entry.");
        output.WriteLine("  Ignored: zip time stamps and entry order, the name of the OPC core-properties entry and its relationship ID.");
        output.WriteLine("  Exit codes: 0 identical, 1 differences (one line each), 2 usage error or no packages.");
    }
}
