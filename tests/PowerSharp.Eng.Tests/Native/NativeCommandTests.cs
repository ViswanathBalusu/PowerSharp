// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Native;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Native;

/// <summary>T02.07.02: <c>powersharp-eng native-build</c> and <c>native-double-build</c> check their arguments and print the plan without running cargo.</summary>
[TestClass]
public sealed class NativeCommandTests
{
    private static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = CommandDispatcher.CreateDefault().Run(arguments, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    private static string FakeWorkspace(TempFolder folder)
    {
        folder.Write("native/Cargo.toml", "[workspace]\n");
        folder.Write("native/rust-toolchain.toml", "[toolchain]\nchannel = \"1.100.1\"\n");
        return folder.Combine("native");
    }

    [TestMethod]
    [DataRow("native-build")]
    [DataRow("native-double-build")]
    public void Help_ListsTheOptionsAndExitsWithZero(string command)
    {
        (int exitCode, string output, _) = Run(command, "--help");

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output, "--rid", StringComparison.Ordinal);
        StringAssert.Contains(output, "--source-date-epoch", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("native-build", "--out", "x")]
    [DataRow("native-double-build", "--out", "x")]
    public void MissingRid_IsAUsageError(string command, string option, string value)
    {
        (int exitCode, _, string error) = Run(command, option, value);

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "--rid", StringComparison.Ordinal);
    }

    [TestMethod]
    public void NativeBuildWithoutOut_IsAUsageErrorUnlessItIsADryRun()
    {
        (int exitCode, _, string error) = Run("native-build", "--rid", "linux-x64");

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "--out", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("native-build")]
    [DataRow("native-double-build")]
    public void UnknownRid_IsAUsageError(string command)
    {
        (int exitCode, _, string error) = Run(command, "--rid", "dos-286", "--out", "x");

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "unknown RID 'dos-286'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void UnknownOptionAndMissingValue_AreUsageErrors()
    {
        Assert.AreEqual(2, Run("native-build", "--frobnicate").ExitCode);
        Assert.AreEqual(2, Run("native-build", "--rid").ExitCode);
        Assert.AreEqual(2, Run("native-double-build", "--frobnicate").ExitCode);
        Assert.AreEqual(2, Run("native-double-build", "--rid").ExitCode);
    }

    [TestMethod]
    public void BadCommitTime_IsAUsageError()
    {
        using TempFolder folder = new();

        (int exitCode, _, string error) = Run("native-build", "--rid", "linux-x64", "--dry-run", "--workspace", FakeWorkspace(folder), "--source-date-epoch", "yesterday");

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "not a number of seconds", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DryRun_PrintsTheReproducibleCommandWithoutBuilding()
    {
        using TempFolder folder = new();
        string workspace = FakeWorkspace(folder);

        (int exitCode, string output, string error) = Run("native-build", "--rid", "win-x64", "--dry-run", "--workspace", workspace, "--source-date-epoch", "1700000000");

        Assert.AreEqual(0, exitCode, error);
        StringAssert.Contains(output, "build --release --locked --target x86_64-pc-windows-msvc --package powersharp-render", StringComparison.Ordinal);
        StringAssert.Contains(output, "--remap-path-prefix=" + NativeBuildPlanner.ResolveLinks(workspace) + "=/powersharp/native", StringComparison.Ordinal);
        StringAssert.Contains(output, "SOURCE_DATE_EPOCH=1700000000", StringComparison.Ordinal);
        StringAssert.Contains(output, "unset:    RUSTFLAGS", StringComparison.Ordinal);
        StringAssert.Contains(output, "powersharp_render.dll", StringComparison.Ordinal);
        Assert.IsFalse(Directory.Exists(Path.Combine(workspace, "target")), "a dry run builds nothing");
    }

    [TestMethod]
    public void TheDoubleBuildRefusesANonEmptyWorkDirectory()
    {
        using TempFolder folder = new();
        string workspace = FakeWorkspace(folder);
        folder.Write("work/leftover.txt", "x");

        (int exitCode, _, string error) = Run("native-double-build", "--rid", "linux-x64", "--workspace", workspace, "--work", folder.Combine("work"), "--source-date-epoch", "1");

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "is not empty", StringComparison.Ordinal);
    }

    [TestMethod]
    public void AMissingCargo_FailsTheBuildWithoutAnException()
    {
        using TempFolder folder = new();
        string workspace = FakeWorkspace(folder);

        (int exitCode, _, string error) = Run("native-build", "--rid", "linux-x64", "--out", folder.Combine("out"), "--workspace", workspace, "--source-date-epoch", "1", "--cargo", "psharp-no-such-cargo");

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(error, "cannot start", StringComparison.Ordinal);
    }
}
