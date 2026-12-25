// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class TraceCaptureTests
{
    private static readonly string[] s_marker = ["dotnet", Path.Combine(AppContext.BaseDirectory, "powersharp-bench.dll"), "marker"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void StartInfo_IsTheCommandWithTheVariablesOfTheRuntime()
    {
        ProcessStartInfo start = TraceCapture.CreateStartInfo("a.nettrace", ["dotnet", "x.dll", "run"]);

        Assert.AreEqual("dotnet", start.FileName);
        CollectionAssert.AreEqual(new[] { "x.dll", "run" }, start.ArgumentList.ToArray());
        Assert.AreEqual("1", start.Environment["DOTNET_EnableEventPipe"]);
        Assert.AreEqual(TraceCapture.Providers, start.Environment["DOTNET_EventPipeConfig"]);
        Assert.AreEqual(Path.GetFullPath("a.nettrace"), start.Environment["DOTNET_EventPipeOutputPath"]);
    }

    [TestMethod]
    public void Capture_WritesATraceWithTheSamplesAndTheNamesOfTheMethods()
    {
        string file = Path.Combine(TestContext.TestRunDirectory!, Guid.NewGuid().ToString("N") + ".nettrace");
        using StringWriter error = new();

        Assert.AreEqual(0, TraceCapture.Capture(file, s_marker, error), error.ToString());

        byte[] trace = File.ReadAllBytes(file);
        Assert.IsTrue(trace.AsSpan().StartsWith("Nettrace"u8));
        Assert.IsTrue(Names(trace, "Microsoft-DotNETCore-SampleProfiler"), "no CPU samples");
        Assert.IsTrue(Names(trace, "Microsoft-Windows-DotNETRuntimeRundown"), "no names of methods");
    }

    [TestMethod]
    public void Capture_CommandThatFailsOrDoesNotExist_SaysSo()
    {
        string file = Path.Combine(TestContext.TestRunDirectory!, Guid.NewGuid().ToString("N") + ".nettrace");
        using StringWriter error = new();

        Assert.AreEqual(2, TraceCapture.Capture(file, [s_marker[0], s_marker[1], "no-such-command"], error));
        Assert.AreEqual(string.Empty, error.ToString());
        Assert.AreEqual(2, TraceCapture.Capture(file, ["powersharp-no-such-program"], error));
        Assert.Contains("powersharp-no-such-program", error.ToString());
    }

    // A provider is named in the file only when one of its events is in it.
    private static bool Names(byte[] trace, string provider)
    {
        return trace.AsSpan().IndexOf(Encoding.Unicode.GetBytes(provider + "\0")) >= 0;
    }
}
