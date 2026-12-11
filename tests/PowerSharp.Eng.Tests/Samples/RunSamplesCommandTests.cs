// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Samples;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Samples;

/// <summary>
/// <c>powersharp-eng run-samples</c> with a fake executor, so that no process or nested build is started: the verdict for
/// each kind of result, the report, the exit codes and the options that reach the executor.
/// </summary>
[TestClass]
public sealed class RunSamplesCommandTests
{
    private sealed class Recorder
    {
        public List<string> Ran { get; } = [];

        public SampleRunOptions? Options { get; private set; }

        public Func<SampleProject, SampleExecution> Behavior { get; set; } = static _ => SampleExecution.Completed(0, string.Empty, string.Empty);

        public SampleExecution Execute(SampleProject sample, SampleRunOptions options)
        {
            Ran.Add(sample.Name);
            Options = options;
            return Behavior(sample);
        }
    }

    private static string AddSample(TempFolder folder, string name, string? expected)
    {
        string leaf = name.Split('/')[^1];
        folder.Write($"samples/{name}/{leaf}.csproj", "<Project />");
        if (expected is not null)
        {
            folder.Write($"samples/{name}/{leaf}.expected.txt", expected);
        }

        return folder.Combine("samples");
    }

    private static (int ExitCode, string Output, string Error) Run(Recorder recorder, params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new RunSamplesCommand(recorder.Execute).Run(arguments, output, error);
        return (exitCode, output.ToString().Replace("\r\n", "\n", StringComparison.Ordinal), error.ToString());
    }

    [TestMethod]
    public void MatchingOutput_PassesAndExitsWithZero()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "hello\nworld\n");
        Recorder recorder = new() { Behavior = static _ => SampleExecution.Completed(0, "hello\nworld\n", string.Empty) };

        (int exitCode, string output, string error) = Run(recorder, "--samples", samples);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, error);
        Assert.AreEqual(
            "run-samples: 1 samples, configuration Release, build first\nPASS Area/One\nrun-samples: 1 samples, 1 passed, 0 failed\n",
            output);
    }

    [TestMethod]
    public void LineEndingsAndTrailingNewlinesDoNotMatter()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "hello\r\nworld");
        Recorder recorder = new() { Behavior = static _ => SampleExecution.Completed(0, "hello\nworld\n\n", string.Empty) };

        (int exitCode, _, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(0, exitCode);
    }

    [TestMethod]
    public void DifferentOutput_FailsWithTheFirstDifference()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "a\nb\nc\n");
        Recorder recorder = new() { Behavior = static _ => SampleExecution.Completed(0, "a\nB\nc\n", string.Empty) };

        (int exitCode, string output, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(output, "FAIL (output differs) Area/One\n", StringComparison.Ordinal);
        StringAssert.Contains(output, "    --- One.expected.txt\n    +++ standard output of One.csproj\n    @@ line 2:", StringComparison.Ordinal);
        StringAssert.Contains(output, "    -b\n    +B\n", StringComparison.Ordinal);
        StringAssert.Contains(output, "run-samples: 1 samples, 0 passed, 1 failed\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void MissingExpectedFile_FailsWithoutRunningTheSample()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", expected: null);
        Recorder recorder = new();

        (int exitCode, string output, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(1, exitCode);
        Assert.IsEmpty(recorder.Ran);
        StringAssert.Contains(output, "FAIL (no expected file) Area/One\n", StringComparison.Ordinal);
        StringAssert.Contains(output, "One.expected.txt does not exist", StringComparison.Ordinal);
    }

    [TestMethod]
    public void NonZeroExitCode_IsACrashEvenWhenTheOutputMatches()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "ok\n");
        Recorder recorder = new() { Behavior = static _ => SampleExecution.Completed(134, "ok\n", "Unhandled exception. System.InvalidOperationException: boom\n   at Program.Main()\n") };

        (int exitCode, string output, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(output, "FAIL (crashed) Area/One\n    the sample exited with code 134:\n", StringComparison.Ordinal);
        StringAssert.Contains(output, "        Unhandled exception. System.InvalidOperationException: boom\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void OutputOnStandardErrorIsNotComparedWhenTheSampleSucceeds()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "ok\n");
        Recorder recorder = new() { Behavior = static _ => SampleExecution.Completed(0, "ok\n", "warning: something\n") };

        (int exitCode, _, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(0, exitCode);
    }

    [TestMethod]
    [DataRow("BuildFailed", "FAIL (build failed)", "the build failed:\n        error CS1002")]
    [DataRow("TimedOut", "FAIL (timed out)", "the sample did not finish within 300 seconds")]
    [DataRow("CannotStart", "FAIL (cannot start)", "dotnet could not be started")]
    public void ExecutionProblems_Fail(string status, string label, string detail)
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "ok\n");
        Recorder recorder = new() { Behavior = _ => new SampleExecution(Enum.Parse<SampleExecutionStatus>(status), -1, "error CS1002: ; expected", "error CS1002: ; expected") };

        (int exitCode, string output, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(1, exitCode);
        StringAssert.Contains(output, label + " Area/One\n", StringComparison.Ordinal);
        StringAssert.Contains(output, detail, StringComparison.Ordinal);
    }

    [TestMethod]
    public void LongErrorOutput_IsCutToTheLastTwentyLines()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", "ok\n");
        string lines = string.Join('\n', Enumerable.Range(1, 30).Select(static i => $"line {i}"));
        Recorder recorder = new() { Behavior = _ => SampleExecution.Completed(1, string.Empty, lines) };

        (_, string output, _) = Run(recorder, "--samples", samples);

        StringAssert.Contains(output, "        ... 10 earlier lines omitted\n        line 11\n", StringComparison.Ordinal);
        StringAssert.Contains(output, "        line 30\n", StringComparison.Ordinal);
        Assert.DoesNotContain("line 10\n", output, StringComparison.Ordinal);
    }

    [TestMethod]
    public void OneFailureDoesNotStopTheOtherSamples_AndTheyRunInOrdinalOrder()
    {
        using TempFolder folder = new();
        AddSample(folder, "Zeta/Last", "z\n");
        AddSample(folder, "Alpha/First", "a\n");
        string samples = AddSample(folder, "Mid/Second", "m\n");
        Recorder recorder = new()
        {
            Behavior = static sample => SampleExecution.Completed(0, sample.Name == "Alpha/First" ? "wrong\n" : sample.Name[0] switch { 'M' => "m\n", _ => "z\n" }, string.Empty),
        };

        (int exitCode, string output, _) = Run(recorder, "--samples", samples);

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("Alpha/First|Mid/Second|Zeta/Last", string.Join('|', recorder.Ran));
        StringAssert.Contains(output, "run-samples: 3 samples, 2 passed, 1 failed\n", StringComparison.Ordinal);
        Assert.IsLessThan(output.IndexOf("PASS Mid/Second", StringComparison.Ordinal), output.IndexOf("FAIL (output differs) Alpha/First", StringComparison.Ordinal));
        Assert.IsLessThan(output.IndexOf("PASS Zeta/Last", StringComparison.Ordinal), output.IndexOf("PASS Mid/Second", StringComparison.Ordinal));
    }

    [TestMethod]
    public void NoSamples_IsASuccess()
    {
        using TempFolder folder = new();
        Directory.CreateDirectory(folder.Combine("samples"));
        Recorder recorder = new();

        (int exitCode, string output, _) = Run(recorder, "--samples", folder.Combine("samples"));

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output, "run-samples: 0 samples, 0 passed, 0 failed\n", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Options_ReachTheExecutor()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", string.Empty);
        Recorder recorder = new();

        (int exitCode, string output, _) = Run(recorder, "-c", "Debug", "--no-build", "--timeout", "42", "--samples", samples);

        Assert.AreEqual(0, exitCode);
        Assert.IsNotNull(recorder.Options);
        Assert.AreEqual("Debug", recorder.Options.Configuration);
        Assert.IsTrue(recorder.Options.NoBuild);
        Assert.AreEqual(TimeSpan.FromSeconds(42), recorder.Options.Timeout);
        StringAssert.Contains(output, "configuration Debug, no build", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Defaults_AreReleaseAndBuildFirst()
    {
        using TempFolder folder = new();
        string samples = AddSample(folder, "Area/One", string.Empty);
        Recorder recorder = new();

        Run(recorder, "--samples", samples);

        Assert.IsNotNull(recorder.Options);
        Assert.AreEqual("Release", recorder.Options.Configuration);
        Assert.IsFalse(recorder.Options.NoBuild);
        Assert.AreEqual(TimeSpan.FromSeconds(RunSamplesCommand.DefaultTimeoutSeconds), recorder.Options.Timeout);
    }

    [TestMethod]
    public void Help_ListsTheOptionsAndExitsWithZero()
    {
        (int exitCode, string output, _) = Run(new Recorder(), "--help");

        Assert.AreEqual(0, exitCode);
        StringAssert.Contains(output, "--no-build", StringComparison.Ordinal);
        StringAssert.Contains(output, "expected.txt", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("--bogus")]
    [DataRow("--timeout", "abc")]
    [DataRow("--timeout", "0")]
    [DataRow("--timeout", "-5")]
    [DataRow("--configuration")]
    [DataRow("--samples")]
    public void BadArguments_AreAUsageError(params string[] arguments)
    {
        Recorder recorder = new();

        (int exitCode, string output, string error) = Run(recorder, arguments);

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(string.Empty, output);
        StringAssert.Contains(error, "powersharp-eng run-samples:", StringComparison.Ordinal);
        Assert.IsEmpty(recorder.Ran);
    }

    [TestMethod]
    public void MissingSamplesFolder_IsAUsageError()
    {
        using TempFolder folder = new();

        (int exitCode, _, string error) = Run(new Recorder(), "--samples", folder.Combine("nothing-here"));

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(error, "does not exist", StringComparison.Ordinal);
    }
}
