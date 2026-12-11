// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Eng.Native;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>
/// T02.07.02: the double-build check builds the workspace twice at different paths and compares the artifacts. The
/// tests without a category use a stand-in for cargo; the <c>Slow</c> tests run the real build and need the pinned
/// toolchain, which they use only when <c>RUSTUP_TOOLCHAIN</c> selects an installed one (so that rustup never installs
/// the 21 targets of rust-toolchain.toml on a developer machine).
/// </summary>
[TestClass]
public sealed class DoubleBuildTests
{
    private const long Epoch = 1700000000;

    // The limit of a Slow test: 4 minutes (spec 36 FR-TST-007; TestTimeouts.Slow in PowerSharp.TestUtilities, which this project does not reference).
    private const int SlowTimeout = 240_000;

    private static DoubleBuildOptions Options(string workspace, string work, string rid = "linux-x64")
    {
        return new DoubleBuildOptions(NativeRids.Find(rid)!, workspace, work, Epoch, Path.Combine(work, "cargo-home"), Path.Combine(work, "rustup-home"));
    }

    private static string MakeWorkspace(TempFolder folder)
    {
        folder.Write("source/Cargo.toml", "[workspace]\n");
        folder.Write("source/rust-toolchain.toml", "[toolchain]\nchannel = \"1.100.1\"\n");
        folder.Write("source/.cargo/config.toml", "[term]\n");
        folder.Write("source/crates/a/src/lib.rs", "// a\n");
        folder.Write("source/target/release/old.bin", "stale build output");
        folder.Write("source/fuzz/Cargo.toml", "[package]\n");
        folder.Write("source/fuzz/target/debug/old.bin", "stale fuzz output");
        folder.Write("source/.git/HEAD", "ref: refs/heads/main");
        return folder.Combine("source");
    }

    private static int FakeBuild(NativeBuildPlan plan, Func<NativeBuildPlan, byte[]> artifact)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(plan.ArtifactPath)!);
        File.WriteAllBytes(plan.ArtifactPath, artifact(plan));
        return 0;
    }

    [TestMethod]
    public void IdenticalArtifacts_AreReportedAsIdentical()
    {
        using TempFolder folder = new();
        string workspace = MakeWorkspace(folder);

        DoubleBuildResult result = DoubleBuild.Run(Options(workspace, folder.Combine("work")), plan => FakeBuild(plan, static _ => Encoding.UTF8.GetBytes("library")), TextWriter.Null);

        Assert.IsNotNull(result.Comparison);
        Assert.IsTrue(result.Comparison.Identical);
        Assert.IsNull(result.FailedBuild);
        Assert.HasCount(0, result.Leaks);
    }

    [TestMethod]
    public void TheCopiesLiveAtDifferentPathsOfDifferentLengthsAndStartClean()
    {
        using TempFolder folder = new();
        string workspace = MakeWorkspace(folder);
        List<NativeBuildPlan> plans = [];
        List<bool> stale = [];

        DoubleBuild.Run(
            Options(workspace, folder.Combine("work")),
            plan =>
            {
                plans.Add(plan);
                stale.Add(Directory.Exists(Path.Combine(plan.WorkingDirectory, "target")) || Directory.Exists(Path.Combine(plan.WorkingDirectory, "fuzz", "target")) || Directory.Exists(Path.Combine(plan.WorkingDirectory, ".git")));
                Assert.IsTrue(File.Exists(Path.Combine(plan.WorkingDirectory, "crates", "a", "src", "lib.rs")));
                Assert.IsTrue(File.Exists(Path.Combine(plan.WorkingDirectory, ".cargo", "config.toml")));
                Assert.IsTrue(File.Exists(Path.Combine(plan.WorkingDirectory, "rust-toolchain.toml")));
                return FakeBuild(plan, static _ => [1]);
            },
            TextWriter.Null);

        Assert.HasCount(2, plans);
        Assert.AreNotEqual(plans[0].WorkingDirectory, plans[1].WorkingDirectory);
        Assert.AreNotEqual(plans[0].WorkingDirectory.Length, plans[1].WorkingDirectory.Length);
        Assert.AreNotEqual(workspace, plans[0].WorkingDirectory);
        Assert.IsFalse(stale[0] || stale[1], "a copy must not contain target, fuzz/target or .git");
        Assert.AreEqual(plans[0].Environment["SOURCE_DATE_EPOCH"], plans[1].Environment["SOURCE_DATE_EPOCH"]);
    }

    [TestMethod]
    public void AnEmbeddedCheckoutPath_FailsTheComparisonAndIsNamed()
    {
        using TempFolder folder = new();
        string workspace = MakeWorkspace(folder);

        // A build that embeds env!("CARGO_MANIFEST_DIR") behaves like this: the artifact carries the checkout path.
        DoubleBuildResult result = DoubleBuild.Run(
            Options(workspace, folder.Combine("work")),
            plan => FakeBuild(plan, static p => Encoding.UTF8.GetBytes("MZ" + p.WorkingDirectory + "\0tail")),
            TextWriter.Null);

        Assert.IsNotNull(result.Comparison);
        Assert.IsFalse(result.Comparison.Identical);
        Assert.IsGreaterThanOrEqualTo(0, result.Comparison.FirstDifference);
        Assert.IsNotEmpty(result.Leaks);
        Assert.IsTrue(result.Leaks.All(static leak => leak.EndsWith(Path.DirectorySeparatorChar + "a", StringComparison.Ordinal) || leak.EndsWith("build-with-a-longer-checkout-path", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ADifferenceThatIsNotAPath_IsReportedWithoutALeak()
    {
        using TempFolder folder = new();
        string workspace = MakeWorkspace(folder);
        int call = 0;

        DoubleBuildResult result = DoubleBuild.Run(Options(workspace, folder.Combine("work")), plan => FakeBuild(plan, _ => [(byte)Interlocked.Increment(ref call)]), TextWriter.Null);

        Assert.IsFalse(result.Comparison!.Identical);
        Assert.HasCount(0, result.Leaks);
    }

    [TestMethod]
    public void AFailedBuild_StopsTheCheckAndNamesTheBuild()
    {
        using TempFolder folder = new();
        string workspace = MakeWorkspace(folder);
        int call = 0;

        DoubleBuildResult result = DoubleBuild.Run(
            Options(workspace, folder.Combine("work")),
            plan => ++call == 1 ? FakeBuild(plan, static _ => [1]) : 101,
            TextWriter.Null);

        Assert.IsNull(result.Comparison);
        Assert.AreEqual("B", result.FailedBuild);
        Assert.AreEqual(101, result.FailedExitCode);
    }

    // ----- the real build (Slow) -----

    private static bool CargoWithAPinnedToolchainIsAvailable(out string reason)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RUSTUP_TOOLCHAIN")))
        {
            reason = "RUSTUP_TOOLCHAIN is not set: the real native build only runs with an installed toolchain selected explicitly, because rust-toolchain.toml makes rustup install 21 targets";
            return false;
        }

        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = ToolProcess.Run("cargo", ["--version"], RepoPaths.Root, new Dictionary<string, string>(), [], output, error);
        reason = "cargo is not available: " + error;
        return exitCode == 0;
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(SlowTimeout)]
    public void TheRealWorkspaceBuildsTwiceWithIdenticalOutputOnTheHostRid()
    {
        if (!CargoWithAPinnedToolchainIsAvailable(out string reason))
        {
            Assert.Inconclusive(reason);
            return;
        }

        NativeRid? rid = NativeRids.ForHost();
        if (rid is null || !NativeRids.ReproducibleHostRids.Contains(rid.Rid))
        {
            Assert.Inconclusive("the host RID is not one of the reproducibility RIDs");
            return;
        }

        using TempFolder folder = new();
        DoubleBuildOptions options = new(rid, RepoPaths.Combine("native"), folder.Combine("work"), Epoch, NativeEnvironment.CargoHome(), NativeEnvironment.RustupHome());
        using StringWriter log = new();

        DoubleBuildResult result = DoubleBuild.Run(options, plan => NativeBuildRunner.Run(plan, log, log), log);

        Assert.IsNotNull(result.Comparison, log.ToString());
        Assert.IsTrue(result.Comparison.Identical, result.Comparison + Environment.NewLine + log);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(SlowTimeout)]
    public void ALibraryThatEmbedsItsCheckoutPath_FailsTheRealDoubleBuild()
    {
        if (!CargoWithAPinnedToolchainIsAvailable(out string reason))
        {
            Assert.Inconclusive(reason);
            return;
        }

        NativeRid? rid = NativeRids.ForHost();
        if (rid is null || !NativeRids.ReproducibleHostRids.Contains(rid.Rid))
        {
            Assert.Inconclusive("the host RID is not one of the reproducibility RIDs");
            return;
        }

        using TempFolder folder = new();
        string leaky = folder.Combine("leaky", "native");
        DoubleBuild.CopyWorkspace(RepoPaths.Combine("native"), leaky);

        // env!("CARGO_MANIFEST_DIR") is not touched by --remap-path-prefix, so the absolute checkout path ends up in the library.
        string library = Path.Combine(leaky, "crates", "powersharp-render", "src", "lib.rs");
        File.AppendAllText(library, "\n#[unsafe(no_mangle)]\npub extern \"C\" fn psr_leaked_path() -> *const u8 {\n    concat!(env!(\"CARGO_MANIFEST_DIR\"), \"\\0\").as_ptr()\n}\n");

        DoubleBuildOptions options = new(rid, leaky, folder.Combine("work"), Epoch, NativeEnvironment.CargoHome(), NativeEnvironment.RustupHome());
        using StringWriter log = new();

        DoubleBuildResult result = DoubleBuild.Run(options, plan => NativeBuildRunner.Run(plan, log, log), log);

        Assert.IsNotNull(result.Comparison, log.ToString());
        Assert.IsFalse(result.Comparison.Identical, "the unremapped path must make the two builds differ");
        Assert.IsNotEmpty(result.Leaks, "the scanner must name the checkout path found in the library");
    }
}
