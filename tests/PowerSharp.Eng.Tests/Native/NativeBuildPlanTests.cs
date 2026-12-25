// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Eng.Native;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>T02.07.02: the RID table, the reproducible build plan and the artifact comparison (FR-PLT-030, FR-PLT-033).</summary>
[TestClass]
public sealed class NativeBuildPlanTests
{
    private static string Base => Path.Combine(Path.GetTempPath(), "psharp-native-plan");

    private static NativeBuildOptions Options(NativeRid rid, string? target = null, long epoch = 1700000000)
    {
        string workspace = Path.Combine(Base, "checkout", "native");
        return new NativeBuildOptions(
            rid,
            workspace,
            target ?? Path.Combine(workspace, "target"),
            Path.Combine(Base, "cargo-home"),
            Path.Combine(Base, "rustup-home"),
            epoch);
    }

    // ----- the RID table (spec 26 section 6.5) -----

    [TestMethod]
    public void RidTable_MatchesTheSpecTableRowByRow()
    {
        string spec = File.ReadAllText(RepoPaths.Combine("docs", "spec", "26-native-core.md"));
        int start = spec.IndexOf("### 6.5 RIDs and Rust targets", StringComparison.Ordinal);
        int end = spec.IndexOf("\n## 7.", start, StringComparison.Ordinal);
        Assert.IsTrue(start >= 0 && end > start, "section 6.5 of spec 26 was not found");

        List<NativeRid> expected = [];
        foreach (string line in spec[start..end].Split('\n').Where(static line => line.StartsWith("| `", StringComparison.Ordinal)))
        {
            string[] cells = line.Split('|');
            string[] rids = Ticks(cells[1]);
            string[] triples = Ticks(cells[2]);
            string[] artifacts = Ticks(cells[3]);
            Assert.AreEqual(rids.Length, triples.Length, $"row '{line}'");
            Assert.HasCount(1, artifacts, $"row '{line}'");
            for (int i = 0; i < rids.Length; i++)
            {
                expected.Add(new NativeRid(rids[i], triples[i], artifacts[0]));
            }
        }

        Assert.HasCount(expected.Count, NativeRids.All);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.AreEqual(expected[i], NativeRids.All[i], $"row {i}: {expected[i].Rid}");
        }
    }

    [TestMethod]
    public void ReproducibleHostRids_AreRowsOfTheTable()
    {
        Expect.Sequence(NativeRids.ReproducibleHostRids, "linux-x64", "linux-arm64", "win-x64", "osx-arm64");
        foreach (string rid in NativeRids.ReproducibleHostRids)
        {
            Assert.IsNotNull(NativeRids.Find(rid), rid);
        }
    }

    [TestMethod]
    public void Find_ReturnsNullForAnUnknownRid()
    {
        Assert.IsNull(NativeRids.Find("win-x65"));
        Assert.IsNull(NativeRids.Find(string.Empty));
    }

    private static string[] Ticks(string cell)
    {
        return [.. Regex.Matches(cell, "`([^`]+)`").Select(static match => match.Groups[1].Value)];
    }

    // ----- the plan -----

    [TestMethod]
    public void Plan_BuildsTheLibraryLockedAndInRelease()
    {
        NativeRid rid = NativeRids.Find("linux-x64")!;
        NativeBuildPlan plan = NativeBuildPlanner.Create(Options(rid));

        Assert.AreEqual("cargo", plan.Executable);
        Assert.AreEqual("build", plan.Arguments[0]);
        foreach (string required in new[] { "--release", "--locked" })
        {
            CollectionAssert.Contains(plan.Arguments.ToList(), required);
        }

        AssertPair(plan.Arguments, "--target", "x86_64-unknown-linux-gnu");
        AssertPair(plan.Arguments, "--package", "powersharp-render");
        AssertPair(plan.Arguments, "--target-dir", Path.Combine(Base, "checkout", "native", "target"));
        Assert.AreEqual(Path.Combine(Base, "checkout", "native"), plan.WorkingDirectory);
        Assert.AreEqual(Path.Combine(Base, "checkout", "native", "target", "x86_64-unknown-linux-gnu", "release", "libpowersharp_render.so"), plan.ArtifactPath);
    }

    [TestMethod]
    public void Plan_RemapsTheWorkspaceCargoHomeAndRustupHome()
    {
        NativeBuildPlan plan = NativeBuildPlanner.Create(Options(NativeRids.Find("win-x64")!));

        string workspace = Path.Combine(Base, "checkout", "native");
        Expect.Sequence(
            plan.Remaps.Select(static remap => remap.Argument),
            "--remap-path-prefix=" + workspace + "=/powersharp/native",
            "--remap-path-prefix=" + Path.Combine(Base, "cargo-home") + "=/cargo-home",
            "--remap-path-prefix=" + Path.Combine(Base, "rustup-home") + "=/rustup-home");

        // The remapping goes in through --config, so it is joined with the rustflags of .cargo/config.toml.
        string config = plan.Arguments[plan.Arguments.ToList().IndexOf("--config") + 1];
        StringAssert.StartsWith(config, "target.x86_64-pc-windows-msvc.rustflags=[", StringComparison.Ordinal);
        foreach (PathRemap remap in plan.Remaps)
        {
            StringAssert.Contains(config, "'" + remap.Argument + "'", StringComparison.Ordinal);
        }

        CollectionAssert.DoesNotContain(plan.Arguments.ToList(), "RUSTFLAGS");
    }

    [TestMethod]
    [DataRow("osx-arm64", true)]
    [DataRow("osx-x64", true)]
    [DataRow("linux-x64", false)]
    [DataRow("win-x64", false)]
    public void Plan_MakesTheObjectPathsOfAppleRelative(string rid, bool isApple)
    {
        NativeBuildPlan plan = NativeBuildPlanner.Create(Options(NativeRids.Find(rid)!));

        string config = plan.Arguments[plan.Arguments.ToList().IndexOf("--config") + 1];
        Assert.AreEqual(isApple, config.Contains("'-Clink-arg=-Wl,-oso_prefix,.'", StringComparison.Ordinal));
        Assert.AreEqual("1", plan.Environment["ZERO_AR_DATE"]);
    }

    [TestMethod]
    public void ResolveLinks_FollowsEveryLinkOnTheWay()
    {
        if (OperatingSystem.IsWindows())
        {
            // A link needs a right that a user of Windows does not always have, and the paths of Windows stay as they are.
            Assert.AreEqual(Path.GetFullPath(Base), NativeBuildPlanner.ResolveLinks(Base));
            return;
        }

        using TempFolder folder = new();
        folder.Write("real/inner/file.txt", "x");
        File.CreateSymbolicLink(folder.Combine("real/second"), folder.Combine("real/inner"));
        File.CreateSymbolicLink(folder.Combine("first"), folder.Combine("real"));

        string real = NativeBuildPlanner.ResolveLinks(folder.Combine("real/inner"));
        Assert.AreEqual(real, NativeBuildPlanner.ResolveLinks(folder.Combine("first/second")));
        Assert.AreEqual(real + "/missing", NativeBuildPlanner.ResolveLinks(folder.Combine("first/second/missing")));
        Assert.EndsWith("/real/inner", real);
    }

    [TestMethod]
    public void Plan_RemapsATargetDirectoryOutsideTheWorkspaceAndOnlyThen()
    {
        NativeRid rid = NativeRids.Find("linux-arm64")!;
        string outside = Path.Combine(Base, "elsewhere", "target");

        NativeBuildPlan inside = NativeBuildPlanner.Create(Options(rid));
        NativeBuildPlan outsidePlan = NativeBuildPlanner.Create(Options(rid, outside));

        Assert.HasCount(3, inside.Remaps);
        Assert.HasCount(4, outsidePlan.Remaps);
        Assert.AreEqual(new PathRemap(outside, "/powersharp/target"), outsidePlan.Remaps[1]);
    }

    [TestMethod]
    public void Plan_SetsTheCommitTimeAndRemovesVariablesThatWouldReplaceTheFlags()
    {
        NativeBuildPlan plan = NativeBuildPlanner.Create(Options(NativeRids.Find("osx-arm64")!, epoch: 1234567890));

        Assert.AreEqual("1234567890", plan.Environment["SOURCE_DATE_EPOCH"]);
        Assert.AreEqual("0", plan.Environment["CARGO_INCREMENTAL"]);
        Assert.AreEqual(Path.Combine(Base, "cargo-home"), plan.Environment["CARGO_HOME"]);
        Assert.AreEqual(Path.Combine(Base, "rustup-home"), plan.Environment["RUSTUP_HOME"]);
        foreach (string removed in new[] { "RUSTFLAGS", "CARGO_ENCODED_RUSTFLAGS", "CARGO_BUILD_RUSTFLAGS", "CARGO_TARGET_AARCH64_APPLE_DARWIN_RUSTFLAGS", "CARGO_BUILD_TARGET", "CARGO_TARGET_DIR" })
        {
            CollectionAssert.Contains(plan.RemovedVariables.ToList(), removed);
        }
    }

    [TestMethod]
    public void Plan_IsTheSameForTheSameOptions()
    {
        NativeRid rid = NativeRids.Find("win-x64")!;

        Assert.AreEqual(NativeBuildPlanner.Create(Options(rid)).CommandLine, NativeBuildPlanner.Create(Options(rid)).CommandLine);
    }

    [TestMethod]
    [DataRow("quote'path")]
    [DataRow("equals=path")]
    public void Plan_RejectsAPathThatCannotBePassedToCargoConfig(string folder)
    {
        NativeBuildOptions options = Options(NativeRids.Find("win-x64")!) with { CargoHome = Path.Combine(Base, folder) };

        Assert.ThrowsExactly<ArgumentException>(() => NativeBuildPlanner.Create(options));
    }

    private static void AssertPair(IReadOnlyList<string> arguments, string name, string value)
    {
        int index = arguments.ToList().IndexOf(name);
        Assert.IsGreaterThanOrEqualTo(0, index, name + " is missing");
        Assert.AreEqual(value, arguments[index + 1], name);
    }

    // ----- the comparison -----

    [TestMethod]
    public void Comparison_ReportsIdenticalBytes()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("same bytes");

        ArtifactComparison result = ArtifactComparer.Compare("a.dll", bytes, bytes);

        Assert.IsTrue(result.Identical);
        Assert.AreEqual(-1, result.FirstDifference);
        Assert.AreEqual(result.Sha256A, result.Sha256B);
        Assert.AreEqual(64, result.Sha256A.Length);
    }

    [TestMethod]
    public void Comparison_ReportsTheOffsetOfTheFirstDifference()
    {
        byte[] a = new byte[200_000];
        byte[] b = new byte[200_000];
        b[150_001] = 7;
        b[199_999] = 9;

        ArtifactComparison result = ArtifactComparer.Compare("a.so", a, b);

        Assert.IsFalse(result.Identical);
        Assert.AreEqual(150_001, result.FirstDifference);
        Assert.AreNotEqual(result.Sha256A, result.Sha256B);
    }

    [TestMethod]
    public void Comparison_TreatsADifferentLengthAsADifference()
    {
        ArtifactComparison result = ArtifactComparer.Compare("a.so", new byte[] { 1, 2, 3 }, new byte[] { 1, 2, 3, 4 });

        Assert.IsFalse(result.Identical);
        Assert.AreEqual(3, result.FirstDifference);
        Assert.AreEqual(3, result.LengthA);
        Assert.AreEqual(4, result.LengthB);
    }

    [TestMethod]
    public void Comparison_HandlesEmptyAndBlockSizedFiles()
    {
        Assert.IsTrue(ArtifactComparer.Compare("empty", ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty).Identical);
        Assert.IsTrue(ArtifactComparer.Compare("block", new byte[81920], new byte[81920]).Identical);
        Assert.IsFalse(ArtifactComparer.Compare("block", new byte[81920], new byte[81921]).Identical);
    }

    [TestMethod]
    public void Comparison_OfFilesMatchesTheComparisonOfBytes()
    {
        using TempFolder folder = new();
        string a = folder.Write("a.bin", "first");
        string b = folder.Write("b.bin", "firsT");

        ArtifactComparison result = ArtifactComparer.Compare("x", a, b);

        Assert.IsFalse(result.Identical);
        Assert.AreEqual(4, result.FirstDifference);
        StringAssert.Contains(result.ToString(), "DIFFERENT", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LeakScanner_FindsAFolderAsUtf8AndUtf16WithEitherSeparator()
    {
        string folder = Path.Combine(Path.GetTempPath(), "leaky", "checkout-a");
        string other = Path.Combine(Path.GetTempPath(), "clean", "checkout-b");
        byte[] utf8 = [.. Encoding.UTF8.GetBytes("xx"), .. Encoding.UTF8.GetBytes(folder.Replace('\\', '/')), 0];
        byte[] utf16 = [.. Encoding.Unicode.GetBytes(folder.Replace('/', '\\')), 0, 0];

        Expect.Sequence(PathLeakScanner.FindLeaks(utf8, [folder, other]), folder);
        Expect.Sequence(PathLeakScanner.FindLeaks(utf16, [folder, other]), folder);
        Expect.Sequence(PathLeakScanner.FindLeaks(new byte[] { 1, 2, 3 }, [folder, other]));
    }
}
