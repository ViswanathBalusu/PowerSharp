// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Eng.Native;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng native-double-build --rid &lt;rid&gt;</c>: copies the native workspace to two folders at different paths, builds
/// <c>powersharp-render</c> in each as <c>native-build</c> does and compares the two native assets byte for byte (T02.07.02,
/// FR-PLT-033). Exit code 0 when they are identical, 1 when they differ or a build fails.
/// </summary>
internal sealed class NativeDoubleBuildCommand : Command
{
    public override string Name => "native-double-build";

    public override string Summary => "build the native library twice at different paths and compare the bytes";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? rid = null;
        string? outDirectory = null;
        string? workspace = null;
        string? workDirectory = null;
        string? epochOption = null;
        string cargo = "cargo";
        bool keep = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--keep":
                    keep = true;
                    break;
                case "--rid" or "--out" or "--workspace" or "--work" or "--source-date-epoch" or "--cargo":
                    if (i + 1 >= args.Count)
                    {
                        error.WriteLine($"powersharp-eng native-double-build: {arg} needs a value");
                        return ExitUsage;
                    }

                    i++;
                    switch (arg)
                    {
                        case "--rid":
                            rid = args[i];
                            break;
                        case "--out":
                            outDirectory = args[i];
                            break;
                        case "--workspace":
                            workspace = args[i];
                            break;
                        case "--work":
                            workDirectory = args[i];
                            break;
                        case "--source-date-epoch":
                            epochOption = args[i];
                            break;
                        default:
                            cargo = args[i];
                            break;
                    }

                    break;
                default:
                    error.WriteLine($"powersharp-eng native-double-build: unknown argument '{arg}'");
                    return ExitUsage;
            }
        }

        if (rid is null)
        {
            error.WriteLine("powersharp-eng native-double-build: --rid is required");
            WriteUsage(error);
            return ExitUsage;
        }

        NativeRid? row = NativeRids.Find(rid);
        if (row is null)
        {
            error.WriteLine($"powersharp-eng native-double-build: unknown RID '{rid}' (see the table of spec 26 section 6.5)");
            return ExitUsage;
        }

        workspace ??= NativeEnvironment.FindWorkspace(Directory.GetCurrentDirectory());
        if (workspace is null || !File.Exists(Path.Combine(workspace, "Cargo.toml")))
        {
            error.WriteLine("powersharp-eng native-double-build: the native workspace was not found; run from the repository or pass --workspace");
            return ExitUsage;
        }

        workspace = Path.GetFullPath(workspace);
        (long? epoch, string? problem) = NativeEnvironment.ResolveSourceDateEpoch(epochOption, workspace);
        if (epoch is null)
        {
            error.WriteLine($"powersharp-eng native-double-build: {problem}");
            return ExitUsage;
        }

        bool ownsWork = workDirectory is null;
        workDirectory = Path.GetFullPath(workDirectory ?? Path.Combine(Path.GetTempPath(), "powersharp-native-" + Guid.NewGuid().ToString("N")[..8]));
        if (Directory.Exists(workDirectory) && Directory.EnumerateFileSystemEntries(workDirectory).Any())
        {
            error.WriteLine($"powersharp-eng native-double-build: the work directory '{workDirectory}' is not empty");
            return ExitUsage;
        }

        try
        {
            DoubleBuildResult result;
            try
            {
                DoubleBuildOptions options = new(row, workspace, workDirectory, epoch.Value, NativeEnvironment.CargoHome(), NativeEnvironment.RustupHome(), cargo);
                result = DoubleBuild.Run(options, plan => NativeBuildRunner.Run(plan, output, error), output);
            }
            catch (ArgumentException exception)
            {
                error.WriteLine($"powersharp-eng native-double-build: {exception.Message}");
                return ExitUsage;
            }

            return Report(result, row, outDirectory, output, error);
        }
        finally
        {
            if (ownsWork && !keep)
            {
                TryDelete(workDirectory);
            }
            else
            {
                output.WriteLine($"native-double-build: work directory kept at {workDirectory}");
            }
        }
    }

    private static int Report(DoubleBuildResult result, NativeRid row, string? outDirectory, TextWriter output, TextWriter error)
    {
        if (result.Comparison is null)
        {
            error.WriteLine($"powersharp-eng native-double-build: build {result.FailedBuild} failed with exit code {result.FailedExitCode.ToString(CultureInfo.InvariantCulture)}");
            return ExitFindings;
        }

        ArtifactComparison comparison = result.Comparison;
        output.WriteLine($"native-double-build: {row.Rid} {comparison}");
        if (outDirectory is not null)
        {
            string folder = Path.Combine(Path.GetFullPath(outDirectory), row.Rid);
            Directory.CreateDirectory(folder);
            File.Copy(result.ArtifactA, Path.Combine(folder, row.Artifact), overwrite: true);
            File.WriteAllText(Path.Combine(folder, row.Artifact + ".sha256"), comparison.Sha256A + "  " + row.Artifact + "\n");
            if (!comparison.Identical)
            {
                File.Copy(result.ArtifactB, Path.Combine(folder, row.Artifact + ".second-build"), overwrite: true);
            }
        }

        if (comparison.Identical)
        {
            return ExitOk;
        }

        foreach (string leak in result.Leaks.Distinct(StringComparer.Ordinal))
        {
            output.WriteLine($"native-double-build: the artifact contains the checkout path {leak}; remap it with --remap-path-prefix or stop embedding it");
        }

        error.WriteLine($"powersharp-eng native-double-build: the two builds of {row.Rid} differ");
        return ExitFindings;
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary folder does not fail the check.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng native-double-build --rid <rid> [options]");
        output.WriteLine("  --rid <rid>                  a RID of the table of spec 26 section 6.5, for example linux-x64");
        output.WriteLine("  --out <dir>                  receives <dir>/<rid>/<native asset> and its .sha256 (and the second build when they differ)");
        output.WriteLine("  --workspace <dir>            the Cargo workspace to copy (default: the native folder above the current directory)");
        output.WriteLine("  --work <dir>                 an empty folder for the two copies (default: a temporary folder, deleted afterwards)");
        output.WriteLine("  --keep                       do not delete the temporary folder");
        output.WriteLine("  --source-date-epoch <n>      commit time in seconds (default: SOURCE_DATE_EPOCH, else the time of the last commit)");
        output.WriteLine("  --cargo <path>               the cargo executable (default: cargo)");
        output.WriteLine();
        output.WriteLine("exit codes: 0 identical, 1 the builds differ or one failed, 2 usage error");
    }
}
