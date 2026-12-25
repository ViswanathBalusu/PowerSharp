// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Eng.Native;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng native-build --rid &lt;rid&gt; --out &lt;dir&gt;</c>: builds <c>powersharp-render</c> for one RID of the table of
/// spec 26 section 6.5 with the reproducible settings of T02.07.02 (<c>--locked</c>, path remapping for the workspace, cargo
/// home and rustup home, <c>SOURCE_DATE_EPOCH</c> from the commit time) and copies the native asset to <c>&lt;dir&gt;/&lt;rid&gt;/</c>.
/// </summary>
internal sealed class NativeBuildCommand : Command
{
    public override string Name => "native-build";

    public override string Summary => "build the native library for one RID with the reproducible settings";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? rid = null;
        string? outDirectory = null;
        string? workspace = null;
        string? targetDirectory = null;
        string? epochOption = null;
        string cargo = "cargo";
        bool dryRun = false;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--rid" or "--out" or "--workspace" or "--target-dir" or "--source-date-epoch" or "--cargo":
                    if (i + 1 >= args.Count)
                    {
                        error.WriteLine($"powersharp-eng native-build: {arg} needs a value");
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
                        case "--target-dir":
                            targetDirectory = args[i];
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
                    error.WriteLine($"powersharp-eng native-build: unknown argument '{arg}'");
                    return ExitUsage;
            }
        }

        if (rid is null || (outDirectory is null && !dryRun))
        {
            error.WriteLine("powersharp-eng native-build: --rid and --out are required");
            WriteUsage(error);
            return ExitUsage;
        }

        NativeRid? row = NativeRids.Find(rid);
        if (row is null)
        {
            error.WriteLine($"powersharp-eng native-build: unknown RID '{rid}' (see the table of spec 26 section 6.5)");
            return ExitUsage;
        }

        workspace ??= NativeEnvironment.FindWorkspace(Directory.GetCurrentDirectory());
        if (workspace is null || !File.Exists(Path.Combine(workspace, "Cargo.toml")))
        {
            error.WriteLine("powersharp-eng native-build: the native workspace was not found; run from the repository or pass --workspace");
            return ExitUsage;
        }

        workspace = NativeBuildPlanner.ResolveLinks(workspace);
        (long? epoch, string? problem) = NativeEnvironment.ResolveSourceDateEpoch(epochOption, workspace);
        if (epoch is null)
        {
            error.WriteLine($"powersharp-eng native-build: {problem}");
            return ExitUsage;
        }

        NativeBuildPlan plan;
        try
        {
            plan = NativeBuildPlanner.Create(new NativeBuildOptions(
                row,
                workspace,
                NativeBuildPlanner.ResolveLinks(targetDirectory ?? Path.Combine(workspace, "target")),
                NativeEnvironment.CargoHome(),
                NativeEnvironment.RustupHome(),
                epoch.Value,
                cargo));
        }
        catch (ArgumentException exception)
        {
            error.WriteLine($"powersharp-eng native-build: {exception.Message}");
            return ExitUsage;
        }

        if (dryRun)
        {
            WritePlan(plan, output);
            return ExitOk;
        }

        int exitCode = NativeBuildRunner.Run(plan, output, error);
        if (exitCode != 0)
        {
            error.WriteLine($"powersharp-eng native-build: cargo failed with exit code {exitCode.ToString(CultureInfo.InvariantCulture)}");
            return ExitFindings;
        }

        if (!File.Exists(plan.ArtifactPath))
        {
            error.WriteLine($"powersharp-eng native-build: the build did not produce {plan.ArtifactPath}");
            return ExitFindings;
        }

        string destinationFolder = Path.Combine(Path.GetFullPath(outDirectory!), row.Rid);
        Directory.CreateDirectory(destinationFolder);
        string destination = Path.Combine(destinationFolder, row.Artifact);
        File.Copy(plan.ArtifactPath, destination, overwrite: true);
        output.WriteLine($"native-build: {row.Rid} {row.Artifact} sha256 {HashOf(destination)} -> {destination}");
        return ExitOk;
    }

    /// <summary>The SHA-256 of a file as lowercase hex.</summary>
    internal static string HashOf(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    internal static void WritePlan(NativeBuildPlan plan, TextWriter output)
    {
        output.WriteLine("command:  " + plan.CommandLine);
        output.WriteLine("cwd:      " + plan.WorkingDirectory);
        foreach (KeyValuePair<string, string> variable in plan.Environment.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            output.WriteLine($"set:      {variable.Key}={variable.Value}");
        }

        foreach (string name in plan.RemovedVariables)
        {
            output.WriteLine("unset:    " + name);
        }

        output.WriteLine("artifact: " + plan.ArtifactPath);
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng native-build --rid <rid> --out <dir> [options]");
        output.WriteLine("  --rid <rid>                  a RID of the table of spec 26 section 6.5, for example win-x64");
        output.WriteLine("  --out <dir>                  receives <dir>/<rid>/<native asset>");
        output.WriteLine("  --workspace <dir>            the Cargo workspace (default: the native folder above the current directory)");
        output.WriteLine("  --target-dir <dir>           the cargo target directory (default: <workspace>/target)");
        output.WriteLine("  --source-date-epoch <n>      commit time in seconds (default: SOURCE_DATE_EPOCH, else the time of the last commit)");
        output.WriteLine("  --cargo <path>               the cargo executable (default: cargo)");
        output.WriteLine("  --dry-run                    print the command, environment and artifact path and do not build");
        output.WriteLine();
        output.WriteLine("The build uses --locked, remaps the workspace, CARGO_HOME and RUSTUP_HOME out of the artifact, and removes RUSTFLAGS.");
        output.WriteLine("Set RUSTUP_TOOLCHAIN to build with one installed toolchain instead of everything rust-toolchain.toml lists.");
    }
}
