// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using PowerSharp.Bombs;
using PowerSharp.Imaging;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Bombs;

/// <summary>
/// The preset matrix of the bomb corpus (T05.13.02, TR-DIA-006, NFR-DIA-008, NFR-DIA-009; spec 05 section 10): every bomb of
/// <c>tools/bombs/GenerateBombs.cs</c> is loaded under each of the three presets of <c>ResourceLimits</c> in a child process that a memory and
/// time watchdog observes, and the result must be one that <c>corpus/bombs/manifest.json</c> lists for that bomb and preset: the expected limit
/// exception or diagnostic fires (or, where the manifest says <c>completes</c>, nothing does), the peak working set of the child stays below its
/// bound (2 GiB for <c>Untrusted</c>), and the operation ends within <c>MaxDuration</c> plus one second.
/// </summary>
/// <remarks>
/// <para>
/// The child is this test assembly started again with a filter that selects <see cref="ChildWorker_RunsTheOperationThatTheMatrixAsksFor"/>,
/// and the environment variables below tell it what to do; it writes a small JSON report next to the bomb and exits. A crash of the child (a
/// stack overflow, an out of memory failure) leaves no report and fails the case. The parent polls the working set of the child every 25 ms and kills
/// it when the bound is passed, so a reader without a limit cannot take the machine down.
/// </para>
/// <para>
/// A bomb loads with the readers that exist: a package (ZIP central directory pre-scan, then every XML part through the safe XML reader), a compound
/// file (header, FAT, directory, then every stream), and an image decoder. A case whose limit is enforced by a reader that does not exist yet is
/// pending (<see cref="PendingReason"/>) and is reported as inconclusive, never as a result: the timing tree reader (chapter 20), the SVG interpreter
/// (chapter 14) and the agile encryption descriptor reader (chapter 32).
/// </para>
/// </remarks>
[TestClass]
[DoNotParallelize]
[Requirement("TR-DIA-006")]
[Requirement("NFR-DIA-008")]
[Requirement("NFR-DIA-009")]
public sealed class BombPresetMatrixTests
{
    private const string EnvMode = "POWERSHARP_BOMB_CHILD_MODE";
    private const string EnvFile = "POWERSHARP_BOMB_CHILD_FILE";
    private const string EnvPreset = "POWERSHARP_BOMB_CHILD_PRESET";
    private const string EnvReport = "POWERSHARP_BOMB_CHILD_REPORT";
    private const string ModeBomb = "bomb";
    private const string ModeSelfTestMemory = "selftest-memory";
    private const string ModeSelfTestHang = "selftest-hang";
    private const string ModeSelfTestExit = "selftest-exit";

    /// <summary>The peak working set that <c>Untrusted</c> must stay below (NFR-DIA-008).</summary>
    private const long UntrustedMemoryBound = 2L * 1024 * 1024 * 1024;

    /// <summary>The bound that the harness applies to the other presets, which the spec gives none: twice that of <c>Untrusted</c>.</summary>
    private const long OtherMemoryBound = 4L * 1024 * 1024 * 1024;

    /// <summary>The bound of the whole child under the watchdog, on top of the time bound of the operation: the start of the test host on a loaded machine.</summary>
    private static readonly TimeSpan s_startupAllowance = TimeSpan.FromSeconds(60);

    /// <summary>The slack that NFR-DIA-009 allows on top of <c>MaxDuration</c>.</summary>
    private static readonly TimeSpan s_slack = TimeSpan.FromSeconds(1);

    /// <summary>The time bound that the harness uses for the presets that have no <c>MaxDuration</c>: the one of <c>Untrusted</c>.</summary>
    private static readonly TimeSpan s_noDurationBound = TimeSpan.FromSeconds(60);

    private static readonly string[] s_presetOrder = ["Untrusted", "Server", "TrustedDesktop"];

    private static readonly string[] s_limitCodes = ["PS0511", "PS0512"];

    private static readonly Lazy<TestTempDirectory> s_files = new(static () => new TestTempDirectory());

    private static readonly ConcurrentDictionary<string, Lazy<string>> s_written = new(StringComparer.Ordinal);

    /// <summary>The cases of the matrix: every bomb under every preset.</summary>
    public static IEnumerable<object[]> Cases => BombGenerator.Ids.SelectMany(static id => BombGenerator.Presets.Select(preset => new object[] { id, preset }));

    [ClassCleanup]
    public static void CleanUpFiles()
    {
        if (s_files.IsValueCreated)
        {
            s_files.Value.Dispose();
        }
    }

    // ---- the matrix ----

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [DynamicData(nameof(Cases))]
    [Timeout(TestTimeouts.Slow)]
    public void Bomb_UnderPreset_EndsAsTheManifestExpects_WithinTheMemoryAndTimeBounds(string id, string preset)
    {
        if (PendingReason(id, preset) is { } reason)
        {
            Assert.Inconclusive("Pending: " + reason);
            return;
        }

        Bomb bomb = BombGenerator.Generate(id);
        BombExpectation expectation = bomb.Expected.Single(e => e.Presets.Contains(preset, StringComparer.Ordinal));
        ResourceLimits limits = PresetLimits(preset);
        TimeSpan bound = TimeBound(limits);
        long memoryBound = MemoryBound(preset);

        ChildRun run = RunChild(
            ModeBomb,
            FileFor(bomb),
            preset,
            memoryBound,
            bound + s_slack + s_startupAllowance);

        Assert.IsFalse(run.KilledForMemory, id + " under " + preset + ": the watchdog killed the child at a working set of " + Megabytes(run.PeakWorkingSet) + " MiB (bound " + Megabytes(memoryBound) + " MiB).");
        Assert.IsFalse(run.KilledForTime, id + " under " + preset + ": the watchdog killed the child after " + run.Wall.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + " s.");
        Assert.IsNotNull(run.Report, id + " under " + preset + ": the child ended with exit code " + run.ExitCode.ToString(CultureInfo.InvariantCulture) + " and no report (a crash is never an accepted result).\n" + run.Output);

        ChildReport report = run.Report;
        long peak = Math.Max(run.PeakWorkingSet, report.PeakWorkingSet);
        Assert.IsLessThan(memoryBound, peak, id + " under " + preset + ": the peak working set was " + Megabytes(peak) + " MiB (NFR-DIA-008).");
        Assert.IsLessThanOrEqualTo((long)(bound + s_slack).TotalMilliseconds, report.ElapsedMilliseconds, id + " under " + preset + ": the operation took " + report.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture) + " ms (NFR-DIA-009).");
        string? verdict = Verify(expectation, report);
        Assert.IsNull(verdict, id + " under " + preset + ": " + verdict);
    }

    /// <summary>
    /// The child of the matrix: a test of this assembly that does its work only when the matrix started the process with <see cref="EnvMode"/> set.
    /// It is a test because the assembly is the only host that has the readers, the test utilities and the platform; a plain run skips it.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ChildWorker_RunsTheOperationThatTheMatrixAsksFor()
    {
        string? mode = Environment.GetEnvironmentVariable(EnvMode);
        if (mode is null)
        {
            Assert.Inconclusive("This test is the child process of the matrix; it runs only when the matrix starts it.");
            return;
        }

        string reportPath = Environment.GetEnvironmentVariable(EnvReport)!;
        switch (mode)
        {
            case ModeBomb:
                string file = Environment.GetEnvironmentVariable(EnvFile)!;
                string preset = Environment.GetEnvironmentVariable(EnvPreset)!;
                File.WriteAllText(reportPath, LoadBomb(file, PresetLimits(preset)).ToJson());
                break;
            case ModeSelfTestMemory:
                // Allocates and touches memory without end; only the watchdog stops it.
                List<byte[]> blocks = [];
                while (true)
                {
                    byte[] block = new byte[16 * 1024 * 1024];
                    Array.Fill(block, (byte)1);
                    blocks.Add(block);
                    Thread.Sleep(5);
                }

            case ModeSelfTestHang:
                Thread.Sleep(TimeSpan.FromMinutes(3));
                break;
            case ModeSelfTestExit:
                Environment.Exit(3);
                break;
            default:
                Assert.Fail("Unknown mode " + mode);
                break;
        }
    }

    // ---- what is pending ----

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Pending_ListsExactlyTheCasesWhoseReaderDoesNotExistYet()
    {
        List<string> pending = [];
        foreach (string id in BombGenerator.Ids)
        {
            foreach (string preset in BombGenerator.Presets)
            {
                if (PendingReason(id, preset) is { } reason)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(reason), id + "/" + preset);
                    pending.Add(id + "/" + preset);
                }
            }
        }

        // Independent of the code: the encryption descriptor and the SVG interpreter have no reader under any preset; the timing tree has one
        // for Untrusted only, where the part is stopped by its size or its ratio before a time node is counted.
        string[] expected =
        [
            "svg-recursive-references/Untrusted",
            "svg-recursive-references/Server",
            "svg-recursive-references/TrustedDesktop",
            "timing-tree-10m-nodes/Server",
            "timing-tree-10m-nodes/TrustedDesktop",
            "encryption-agile-spin-count/Untrusted",
            "encryption-agile-spin-count/Server",
            "encryption-agile-spin-count/TrustedDesktop",
        ];
        CollectionAssert.AreEquivalent(expected, pending);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void TheMatrix_CoversElevenBombsUnderThreePresets()
    {
        Assert.HasCount(33, Cases.ToArray());
        CollectionAssert.AreEqual(s_presetOrder, BombGenerator.Presets);
        foreach (string preset in BombGenerator.Presets)
        {
            Assert.IsNotNull(PresetLimits(preset));
        }

        Assert.AreEqual(TimeSpan.FromSeconds(60) + s_slack, TimeBound(ResourceLimits.Untrusted) + s_slack, "Untrusted has MaxDuration of 60 s.");
        Assert.AreEqual(2L * 1024 * 1024 * 1024, MemoryBound("Untrusted"));
    }

    // ---- the verdict ----

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Verify_AcceptsTheListedExceptionAndNothingElse()
    {
        BombExpectation expectation = new(
            ["Untrusted"],
            "bounded",
            [
                new BombAcceptance("exception", "ResourceLimitExceededException", "PS0511", "MaxXmlDepth"),
                new BombAcceptance("exception", "CorruptDocumentException", "PS0610", null),
            ]);

        Assert.IsNull(Verify(expectation, Threw("ResourceLimitExceededException", "PS0511", "MaxXmlDepth")));
        Assert.IsNull(Verify(expectation, Threw("CorruptDocumentException", "PS0610", null)));
        Assert.IsNotNull(Verify(expectation, Threw("ResourceLimitExceededException", "PS0511", "MaxXmlAttributesPerElement")), "Another limit.");
        Assert.IsNotNull(Verify(expectation, Threw("ResourceLimitExceededException", "PS0512", null)), "The time limit is not the depth limit.");
        Assert.IsNotNull(Verify(expectation, Threw("XmlException", null, null)), "A foreign exception.");
        Assert.IsNotNull(Verify(expectation, Completed([])), "Completing is not bounded.");
        Assert.IsNotNull(Verify(expectation, Completed([new ReportedDiagnostic("PS0511", "MaxXmlDepth")])), "A diagnostic without the exception is not an exception.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Verify_AcceptsTheListedDiagnostic_AlsoWhenTheOperationThrowsAPowerSharpException()
    {
        BombExpectation expectation = new(
            ["Server"],
            "bounded",
            [new BombAcceptance("diagnostic", null, "PS1416", "MaxImagePixels")]);

        Assert.IsNull(Verify(expectation, Completed([new ReportedDiagnostic("PS1416", "MaxImagePixels")])));
        Assert.IsNull(Verify(expectation, Threw("ImageDecodeException", "PS1416", null, [new ReportedDiagnostic("PS1416", "MaxImagePixels")])));
        Assert.IsNotNull(Verify(expectation, Completed([new ReportedDiagnostic("PS1416", "MaxImageDimension")])), "Another limit.");
        Assert.IsNotNull(Verify(expectation, Completed([new ReportedDiagnostic("PS1417", "MaxImagePixels")])), "Another code.");
        Assert.IsNotNull(Verify(expectation, Completed([])));
        Assert.IsNotNull(Verify(expectation, Threw("InvalidOperationException", null, null, [new ReportedDiagnostic("PS1416", "MaxImagePixels")], isPowerSharp: false)), "A crash-like exception is never an accepted result.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Verify_Completes_MeansNoExceptionAndNoLimitDiagnostic()
    {
        BombExpectation expectation = new(["TrustedDesktop"], "completes", []);

        Assert.IsNull(Verify(expectation, Completed([])));
        Assert.IsNull(Verify(expectation, Completed([new ReportedDiagnostic("PS0690", null)])), "Other diagnostics do not matter.");
        Assert.IsNotNull(Verify(expectation, Completed([new ReportedDiagnostic("PS0511", "MaxXmlDepth")])));
        Assert.IsNotNull(Verify(expectation, Completed([new ReportedDiagnostic("PS0512", null)])));
        Assert.IsNotNull(Verify(expectation, Threw("CorruptDocumentException", "PS0610", null)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void Report_RoundTripsThroughJson()
    {
        var report = new ChildReport(
            Threw: true,
            ExceptionType: "ResourceLimitExceededException",
            Code: "PS0511",
            Limit: "MaxXmlDepth",
            IsPowerSharp: true,
            Message: "a \"quoted\" message\nwith a line break",
            Diagnostics: [new ReportedDiagnostic("PS0511", "MaxXmlDepth"), new ReportedDiagnostic("PS0611", null)],
            ElapsedMilliseconds: 1234,
            PeakWorkingSet: 987_654_321);

        Assert.AreEqual(report, ChildReport.FromJson(report.ToJson()) with { Diagnostics = report.Diagnostics }, "Every scalar survives.");
        CollectionAssert.AreEqual(report.Diagnostics.ToArray(), ChildReport.FromJson(report.ToJson()).Diagnostics.ToArray());
    }

    // ---- the watchdog itself ----

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Watchdog_KillsAChildThatPassesItsMemoryBound()
    {
        const long Bound = 400L * 1024 * 1024;

        ChildRun run = RunChild(ModeSelfTestMemory, string.Empty, string.Empty, Bound, TimeSpan.FromMinutes(3));

        Assert.IsTrue(run.KilledForMemory, "A child that allocates without end must be killed. Exit code " + run.ExitCode.ToString(CultureInfo.InvariantCulture) + "\n" + run.Output);
        Assert.IsGreaterThan(Bound, run.PeakWorkingSet, "The kill happens after the bound was seen.");
        Assert.IsLessThan(Bound * 4, run.PeakWorkingSet, "and soon after: the poll is 25 ms.");
        Assert.IsNull(run.Report);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Watchdog_KillsAChildThatPassesItsTimeBound()
    {
        ChildRun run = RunChild(ModeSelfTestHang, string.Empty, string.Empty, OtherMemoryBound, TimeSpan.FromSeconds(8));

        Assert.IsTrue(run.KilledForTime, "A child that sleeps for minutes must be killed. Exit code " + run.ExitCode.ToString(CultureInfo.InvariantCulture) + "\n" + run.Output);
        Assert.IsLessThan(TimeSpan.FromSeconds(60), run.Wall);
        Assert.IsNull(run.Report);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Watchdog_ReportsAChildThatEndsWithoutAReport()
    {
        ChildRun run = RunChild(ModeSelfTestExit, string.Empty, string.Empty, OtherMemoryBound, TimeSpan.FromMinutes(3));

        Assert.IsFalse(run.KilledForMemory);
        Assert.IsFalse(run.KilledForTime);
        Assert.AreEqual(3, run.ExitCode, run.Output);
        Assert.IsNull(run.Report);
    }

    // ---- the bounds and the cases ----

    private static ResourceLimits PresetLimits(string preset)
    {
        return preset switch
        {
            "Untrusted" => ResourceLimits.Untrusted,
            "Server" => ResourceLimits.Server,
            "TrustedDesktop" => ResourceLimits.TrustedDesktop,
            _ => throw new ArgumentException("Unknown preset " + preset, nameof(preset)),
        };
    }

    private static TimeSpan TimeBound(ResourceLimits limits)
    {
        return limits.MaxDuration ?? s_noDurationBound;
    }

    private static long MemoryBound(string preset)
    {
        return preset == "Untrusted" ? UntrustedMemoryBound : OtherMemoryBound;
    }

    private static string Megabytes(long bytes)
    {
        return (bytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Says why a case cannot run yet: the reader that enforces the expected limit does not exist. <see langword="null"/> for a case that runs.</summary>
    private static string? PendingReason(string id, string preset)
    {
        return id switch
        {
            "svg-recursive-references" =>
                "the expected PS1411 is reported when an SVG is interpreted (chapter 14, FR-IMG-522); SvgDocument.Load builds the element tree and follows no reference, and there is no interpreter yet.",
            "timing-tree-10m-nodes" when preset != "Untrusted" =>
                "the expected MaxTimingNodes failure is enforced by the timing reader of chapter 20, which does not exist yet; the XML reader of the packaging layer counts no time nodes. Under Untrusted the part is stopped by its size or its ratio first.",
            "encryption-agile-spin-count" =>
                "the expected MaxEncryptionSpinCount failure is enforced when the agile encryption descriptor is read (chapter 32, FR-SEC-230), which does not exist yet.",
            _ => null,
        };
    }

    private static string FileFor(Bomb bomb)
    {
        return s_written.GetOrAdd(
                bomb.Id,
                id => new Lazy<string>(() =>
                {
                    Bomb generated = BombGenerator.Generate(id);
                    string path = s_files.Value.GetPath(generated.FileName);
                    File.WriteAllBytes(path, generated.Bytes);
                    return path;
                }))
            .Value;
    }

    // ---- the verdict on a report ----

    /// <summary>Compares what the child saw with what the manifest expects; gives <see langword="null"/> when it agrees, otherwise the reason.</summary>
    private static string? Verify(BombExpectation expectation, ChildReport report)
    {
        string observed = Describe(report);
        if (expectation.Outcome == "completes")
        {
            if (report.Threw)
            {
                return "expected the bomb to complete, but it " + observed;
            }

            ReportedDiagnostic? limit = report.Diagnostics.FirstOrDefault(static d => s_limitCodes.Contains(d.Code, StringComparer.Ordinal));
            return limit is null ? null : "expected the bomb to complete, but " + limit.Code + " was reported for " + (limit.Limit ?? "the time limit") + ".";
        }

        foreach (BombAcceptance accept in expectation.Accept)
        {
            if (accept.Result == "exception")
            {
                if (report.Threw
                    && report.ExceptionType == accept.Exception
                    && report.Code == accept.Code
                    && (accept.Limit is null || report.Limit == accept.Limit))
                {
                    return null;
                }
            }
            else if (report.Diagnostics.Any(d => d.Code == accept.Code && (accept.Limit is null || d.Limit == accept.Limit))
                && (!report.Threw || report.IsPowerSharp))
            {
                return null;
            }
        }

        return "expected one of [" + string.Join("; ", expectation.Accept.Select(DescribeAcceptance)) + "] but it " + observed;
    }

    private static string DescribeAcceptance(BombAcceptance accept)
    {
        return (accept.Result == "exception" ? accept.Exception + " " : "diagnostic ") + accept.Code + (accept.Limit is null ? string.Empty : " (" + accept.Limit + ")");
    }

    private static string Describe(ChildReport report)
    {
        string diagnostics = report.Diagnostics.Count == 0
            ? "no diagnostic"
            : "diagnostics " + string.Join(", ", report.Diagnostics.Select(static d => d.Code + (d.Limit is null ? string.Empty : "(" + d.Limit + ")")));
        return report.Threw
            ? "threw " + report.ExceptionType + " " + report.Code + (report.Limit is null ? string.Empty : " (" + report.Limit + ")") + ": " + report.Message + "; " + diagnostics + "."
            : "completed with " + diagnostics + ".";
    }

    private static ChildReport Threw(string type, string? code, string? limit, ReportedDiagnostic[]? diagnostics = null, bool isPowerSharp = true)
    {
        return new ChildReport(true, type, code, limit, isPowerSharp, "message", diagnostics ?? [], 1, 1);
    }

    private static ChildReport Completed(ReportedDiagnostic[] diagnostics)
    {
        return new ChildReport(false, null, null, null, false, null, diagnostics, 1, 1);
    }

    // ---- the child process ----

    private sealed record ChildRun(int ExitCode, bool KilledForMemory, bool KilledForTime, long PeakWorkingSet, TimeSpan Wall, ChildReport? Report, string Output);

    /// <summary>Starts this test assembly as the child, watches its working set and its time, and reads its report.</summary>
    private static ChildRun RunChild(string mode, string file, string preset, long memoryBound, TimeSpan wallBound)
    {
        string assemblyPath = typeof(BombPresetMatrixTests).Assembly.Location;
        string reportPath = s_files.Value.GetPath(Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture) + ".report.json");
        var start = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(assemblyPath)!,
        };
        string host = Environment.ProcessPath ?? "dotnet";
        string hostName = Path.GetFileNameWithoutExtension(host);
        string apphost = Path.ChangeExtension(assemblyPath, OperatingSystem.IsWindows() ? ".exe" : null);
        if (string.Equals(hostName, Path.GetFileNameWithoutExtension(assemblyPath), StringComparison.OrdinalIgnoreCase))
        {
            start.FileName = host;
        }
        else if (!string.Equals(hostName, "dotnet", StringComparison.OrdinalIgnoreCase) && File.Exists(apphost))
        {
            start.FileName = apphost;
        }
        else
        {
            start.FileName = host;
            start.ArgumentList.Add(assemblyPath);
        }

        start.ArgumentList.Add("--filter");
        start.ArgumentList.Add("FullyQualifiedName=" + typeof(BombPresetMatrixTests).FullName + "." + nameof(ChildWorker_RunsTheOperationThatTheMatrixAsksFor));
        start.ArgumentList.Add("--progress");
        start.ArgumentList.Add("off");
        start.ArgumentList.Add("--no-ansi");
        start.Environment[EnvMode] = mode;
        start.Environment[EnvFile] = file;
        start.Environment[EnvPreset] = preset;
        start.Environment[EnvReport] = reportPath;

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("The child process did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        var clock = Stopwatch.StartNew();
        long peak = 0;
        bool killedForMemory = false;
        bool killedForTime = false;
        while (!process.WaitForExit(25))
        {
            try
            {
                process.Refresh();
                peak = Math.Max(peak, Math.Max(process.WorkingSet64, process.PeakWorkingSet64));
            }
            catch (InvalidOperationException)
            {
                break;
            }

            if (peak > memoryBound)
            {
                killedForMemory = true;
                process.Kill(entireProcessTree: true);
                break;
            }

            if (clock.Elapsed > wallBound)
            {
                killedForTime = true;
                process.Kill(entireProcessTree: true);
                break;
            }
        }

        process.WaitForExit();
        clock.Stop();
        string text = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
        ChildReport? report = File.Exists(reportPath) ? ChildReport.FromJson(File.ReadAllText(reportPath)) : null;
        return new ChildRun(process.ExitCode, killedForMemory, killedForTime, peak, clock.Elapsed, report, text.Length > 2000 ? text[^2000..] : text);
    }

    // ---- inside the child: load a bomb with the readers that exist ----

    private static ChildReport LoadBomb(string file, ResourceLimits limits)
    {
        var sink = new CollectingDiagnosticsSink();
        Exception? thrown = null;
        var clock = Stopwatch.StartNew();
        try
        {
            using var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
            scope.Run(s => LoadFile(file, limits, s, sink));
        }
        catch (Exception exception)
        {
            thrown = exception;
        }

        clock.Stop();
        using var self = Process.GetCurrentProcess();
        var diagnostics = new List<ReportedDiagnostic>();
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            string? limit = diagnostic.Arguments.FirstOrDefault(static a => a.Key == "limit").Value;
            var reported = new ReportedDiagnostic(diagnostic.Code.Value, limit);
            if (!diagnostics.Contains(reported))
            {
                diagnostics.Add(reported);
            }
        }

        return new ChildReport(
            thrown is not null,
            thrown?.GetType().Name,
            (thrown as PowerSharpException)?.Code.Value,
            (thrown as ResourceLimitExceededException)?.LimitId.Name,
            thrown is PowerSharpException,
            thrown?.Message,
            diagnostics,
            clock.ElapsedMilliseconds,
            self.PeakWorkingSet64);
    }

    private static void LoadFile(string file, ResourceLimits limits, OperationScope scope, CollectingDiagnosticsSink sink)
    {
        using FileStream stream = File.OpenRead(file);
        switch (Path.GetExtension(file))
        {
            case ".pptx":
                LoadPackage(stream, scope);
                break;
            case ".ppt":
                LoadCompoundFile(stream, scope);
                break;
            case ".png":
                LoadImage(stream, limits, sink);
                break;
            default:
                throw new NotSupportedException("No reader loads " + file);
        }
    }

    /// <summary>The package as far as the packaging layer goes: the ZIP pre-scan and every XML part read to its end through the safe XML reader.</summary>
    private static void LoadPackage(FileStream stream, OperationScope scope)
    {
        using var reader = ZipPackageReader.Open(stream, scope);
        foreach (ZipPackageEntry entry in reader.Entries)
        {
            if (!entry.IsReadable || entry.IsFolder || !(entry.Name.EndsWith(".xml", StringComparison.Ordinal) || entry.Name.EndsWith(".rels", StringComparison.Ordinal)))
            {
                continue;
            }

            using XmlReader xml = reader.CreateXmlReader(entry, new SafeXmlReaderOptions());
            while (xml.Read())
            {
            }
        }
    }

    /// <summary>The compound file: header, FAT, directory and tree, then every stream read to its end.</summary>
    private static void LoadCompoundFile(FileStream stream, OperationScope scope)
    {
        using var file = CompoundFile.Open(stream, scope);
        Stack<CfbStorage> pending = new();
        pending.Push(file.Root);
        while (pending.TryPop(out CfbStorage? storage))
        {
            foreach (CfbEntry entry in storage.Entries)
            {
                if (entry is CfbStorage child)
                {
                    pending.Push(child);
                }
                else if (entry is CfbStreamEntry content)
                {
                    using Stream data = content.OpenRead();
                    data.CopyTo(Stream.Null);
                }
            }
        }
    }

    /// <summary>
    /// Decodes the image under strict limits: the action of <c>MaxImagePixels</c> and <c>MaxImageDimension</c> is <c>Fail</c>, which is the setting that
    /// FR-IMG-700 and the manifest give for the exception (PS0511). With the default action <c>Clamp</c> the decoder reduces the image and reports PS0510.
    /// </summary>
    private static void LoadImage(FileStream stream, ResourceLimits limits, CollectingDiagnosticsSink sink)
    {
        ResourceLimits strict = limits with
        {
            ActionOverrides = new Dictionary<LimitId, LimitAction>(limits.ActionOverrides)
            {
                [LimitIds.MaxImagePixels] = LimitAction.Fail,
                [LimitIds.MaxImageDimension] = LimitAction.Fail,
            },
        };
        using var image = RasterImage.Decode(stream, new DecodeOptions { Limits = ImageLimits.From(strict), Diagnostics = sink });
        GC.KeepAlive(image);
    }

    // ---- the report of the child ----

    private sealed record ReportedDiagnostic(string Code, string? Limit);

    private sealed record ChildReport(
        bool Threw,
        string? ExceptionType,
        string? Code,
        string? Limit,
        bool IsPowerSharp,
        string? Message,
        IReadOnlyList<ReportedDiagnostic> Diagnostics,
        long ElapsedMilliseconds,
        long PeakWorkingSet)
    {
        public string ToJson()
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteBoolean("threw", Threw);
                writer.WriteString("exceptionType", ExceptionType);
                writer.WriteString("code", Code);
                writer.WriteString("limit", Limit);
                writer.WriteBoolean("isPowerSharp", IsPowerSharp);
                writer.WriteString("message", Message is { Length: > 400 } ? Message[..400] : Message);
                writer.WriteStartArray("diagnostics");
                foreach (ReportedDiagnostic diagnostic in Diagnostics)
                {
                    writer.WriteStartObject();
                    writer.WriteString("code", diagnostic.Code);
                    writer.WriteString("limit", diagnostic.Limit);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteNumber("elapsedMilliseconds", ElapsedMilliseconds);
                writer.WriteNumber("peakWorkingSet", PeakWorkingSet);
                writer.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        public static ChildReport FromJson(string json)
        {
            using var document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            string? Text(string name)
            {
                JsonElement element = root.GetProperty(name);
                return element.ValueKind == JsonValueKind.Null ? null : element.GetString();
            }

            return new ChildReport(
                root.GetProperty("threw").GetBoolean(),
                Text("exceptionType"),
                Text("code"),
                Text("limit"),
                root.GetProperty("isPowerSharp").GetBoolean(),
                Text("message"),
                [.. root.GetProperty("diagnostics").EnumerateArray().Select(static d => new ReportedDiagnostic(
                    d.GetProperty("code").GetString()!,
                    d.GetProperty("limit").ValueKind == JsonValueKind.Null ? null : d.GetProperty("limit").GetString()))],
                root.GetProperty("elapsedMilliseconds").GetInt64(),
                root.GetProperty("peakWorkingSet").GetInt64());
        }
    }
}
