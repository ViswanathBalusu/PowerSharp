// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Native;

// T02.07.02 (FR-PLT-033, spec 26 FR-NAT-213, TR-NAT-007): builds one RID twice from two copies of the workspace that live
// at different paths of different lengths and compares the artifacts byte for byte.

/// <summary>Settings of the double build.</summary>
/// <param name="Rid">The RID to build.</param>
/// <param name="WorkspaceDirectory">The <c>native</c> folder to copy (without <c>target</c>).</param>
/// <param name="WorkDirectory">An empty or missing folder that receives the two copies.</param>
/// <param name="SourceDateEpoch">The commit time, the same for both builds.</param>
/// <param name="CargoHome"><c>CARGO_HOME</c>.</param>
/// <param name="RustupHome"><c>RUSTUP_HOME</c>.</param>
/// <param name="CargoExecutable">The cargo to run.</param>
internal sealed record DoubleBuildOptions(
    NativeRid Rid,
    string WorkspaceDirectory,
    string WorkDirectory,
    long SourceDateEpoch,
    string CargoHome,
    string RustupHome,
    string CargoExecutable = "cargo");

/// <summary>The outcome of the double build.</summary>
/// <param name="Comparison">The comparison of the artifact of build A with that of build B, or <see langword="null"/> when a build failed.</param>
/// <param name="Leaks">The checkout folders found inside the artifact when the builds differ.</param>
/// <param name="ArtifactA">The path of the artifact of build A.</param>
/// <param name="ArtifactB">The path of the artifact of build B.</param>
/// <param name="FailedBuild">The label of the build that failed (<c>A</c> or <c>B</c>), or <see langword="null"/>.</param>
/// <param name="FailedExitCode">The exit code of the failed build.</param>
internal sealed record DoubleBuildResult(
    ArtifactComparison? Comparison,
    IReadOnlyList<string> Leaks,
    string ArtifactA,
    string ArtifactB,
    string? FailedBuild,
    int FailedExitCode);

/// <summary>Runs the double build.</summary>
internal static class DoubleBuild
{
    /// <summary>The checkout folders below the work directory; their lengths differ, so a path that leaks into an artifact changes its size or content.</summary>
    public static readonly IReadOnlyList<string> CheckoutNames = ["a", "build-with-a-longer-checkout-path"];

    /// <summary>The name of the workspace folder inside each checkout.</summary>
    public const string WorkspaceFolder = "native";

    /// <summary>
    /// Copies the workspace twice, builds each copy with <paramref name="runPlan"/> (cargo in production) and compares the
    /// artifacts. Both builds use the same commit time and the same <c>CARGO_HOME</c> and <c>RUSTUP_HOME</c>.
    /// </summary>
    public static DoubleBuildResult Run(DoubleBuildOptions options, Func<NativeBuildPlan, int> runPlan, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(runPlan);
        ArgumentNullException.ThrowIfNull(output);

        List<NativeBuildPlan> plans = [];
        List<string> roots = [];
        foreach (string name in CheckoutNames)
        {
            string checkout = NativeBuildPlanner.ResolveLinks(Path.Combine(options.WorkDirectory, name));
            string workspace = Path.Combine(checkout, WorkspaceFolder);
            CopyWorkspace(options.WorkspaceDirectory, workspace);
            roots.Add(checkout);
            plans.Add(NativeBuildPlanner.Create(new NativeBuildOptions(
                options.Rid,
                workspace,
                Path.Combine(workspace, "target"),
                options.CargoHome,
                options.RustupHome,
                options.SourceDateEpoch,
                options.CargoExecutable)));
        }

        string[] labels = ["A", "B"];
        for (int i = 0; i < plans.Count; i++)
        {
            output.WriteLine($"native-double-build: build {labels[i]} in {roots[i]}");
            int exitCode = runPlan(plans[i]);
            if (exitCode != 0)
            {
                return new DoubleBuildResult(null, [], plans[0].ArtifactPath, plans[1].ArtifactPath, labels[i], exitCode);
            }
        }

        string artifactA = plans[0].ArtifactPath;
        string artifactB = plans[1].ArtifactPath;
        ArtifactComparison comparison = ArtifactComparer.Compare(options.Rid.Artifact, artifactA, artifactB);
        IReadOnlyList<string> leaks = [];
        if (!comparison.Identical)
        {
            leaks = [.. PathLeakScanner.FindLeaks(File.ReadAllBytes(artifactA), roots), .. PathLeakScanner.FindLeaks(File.ReadAllBytes(artifactB), roots)];
        }

        return new DoubleBuildResult(comparison, leaks, artifactA, artifactB, null, 0);
    }

    /// <summary>Copies the workspace folder without <c>.git</c> and without the <c>target</c> folder of any cargo project (a <c>target</c> next to a <c>Cargo.toml</c>), so a copy starts from a clean build.</summary>
    public static void CopyWorkspace(string source, string destination)
    {
        string fullSource = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source));
        Directory.CreateDirectory(destination);
        Copy(fullSource, destination);
    }

    private static void Copy(string source, string destination)
    {
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }

        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            string name = Path.GetFileName(directory);
            if (name is ".git" || (name is "target" && File.Exists(Path.Combine(source, "Cargo.toml"))))
            {
                continue;
            }

            string child = Path.Combine(destination, name);
            Directory.CreateDirectory(child);
            Copy(directory, child);
        }
    }
}
