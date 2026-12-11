// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Testing.Cancellation;

/// <summary>
/// The cancellation test kit (TR-DIA-007, FR-DIA-191, FR-DIA-193): it runs an operation once to count its checkpoints, then runs it
/// again for each checkpoint index and cancels at that checkpoint. After every cancelled run it asserts that the operation threw the
/// expected exception, left no temporary file behind, left no pooled buffer rented, recorded no failure of the cleanup, and left the
/// target file of a path save unchanged. Other epics call it from their tests for every load, save, render and export.
/// </summary>
/// <remarks>
/// <para>
/// The operation gets a <see cref="CancellationSweepContext"/> for each run: a fresh working directory with a target file that holds
/// known bytes, an <see cref="OperationScope"/> whose cancellation token is the sweep's token and whose temporary files go to that
/// directory, and a <see cref="CheckpointCounter"/>. The operation calls <see cref="CheckpointCounter.Hit"/> (or
/// <see cref="CancellationSweepContext.Checkpoint"/>) wherever the code under test passes a checkpoint, for example from a test
/// double that wraps the parts of a package, or through <see cref="CheckpointCounter.AsProgress{T}"/> when progress reports are the
/// observable points. The sweep runs the operation inside the scope's lifetime the way a library entry point would: success
/// completes the scope, an exception fails it, and the cleanup of spec 05 section 6.7 runs.
/// </para>
/// <para>
/// Operations with more than <see cref="CancellationSweepOptions.MaxIndices"/> checkpoints are sampled: the first and the last
/// index are always run, the others are spread evenly, and the choice depends only on the count, so a failure reproduces. An
/// operation whose checkpoint count differs between runs, or that swallows the cancellation, fails the sweep.
/// </para>
/// <para>
/// A failed assertion throws <see cref="AssertFailedException"/> whose message lists every failed index with the reason. The sweep
/// reports a leak that the scope's cleanup repaired as well, because the cleanup is the safety net and the operation is expected to
/// release its own resources (<see cref="OperationScope.LeakedBuffers"/>).
/// </para>
/// </remarks>
public static class CancellationSweep
{
    private const int MaxListedFailures = 10;

    /// <summary>Runs an operation once and then cancelled at each of its checkpoints, asserting the cleanup after each.</summary>
    /// <param name="operation">The operation under test; it runs once for counting and once for each swept index, so it must be repeatable.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The number of checkpoints and the indices that were swept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="AssertFailedException">The counting run failed or passed no checkpoint, or a cancelled run broke an assertion.</exception>
    public static CancellationSweepResult Run(Action<CancellationSweepContext> operation, CancellationSweepOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return RunAsync(
                context =>
                {
                    operation(context);
                    return Task.CompletedTask;
                },
                options)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>Runs an asynchronous operation once and then cancelled at each of its checkpoints; see <see cref="Run"/>.</summary>
    /// <param name="operation">The operation under test; it must be repeatable.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>The number of checkpoints and the indices that were swept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="AssertFailedException">The counting run failed or passed no checkpoint, or a cancelled run broke an assertion.</exception>
    public static async Task<CancellationSweepResult> RunAsync(Func<CancellationSweepContext, Task> operation, CancellationSweepOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        options ??= new CancellationSweepOptions();
        options.Validate();

        var failures = new List<string>();
        int[] indices = [];
        int total = 0;
        var temp = new TestTempDirectory();
        try
        {
            RunReport counting = await ExecuteAsync(operation, options, temp, 0, 0).ConfigureAwait(false);
            total = counting.Context.Checkpoints.Count;
            if (counting.Thrown is { } thrown)
            {
                failures.Add("counting run: the operation must complete when it is not cancelled, but threw " + Describe(thrown) + ".");
            }
            else
            {
                AddResourceFailures(counting, failures, "counting run");
                if (total == 0)
                {
                    failures.Add("counting run: the operation passed no checkpoint (CheckpointCounter.Hit was never called), so there is nothing to cancel.");
                }
            }

            if (failures.Count == 0)
            {
                indices = SelectIndices(total, options.MaxIndices);
                for (int run = 0; run < indices.Length; run++)
                {
                    RunReport report = await ExecuteAsync(operation, options, temp, indices[run], run + 1).ConfigureAwait(false);
                    VerifyCancelledRun(report, options, failures);
                }
            }
        }
        finally
        {
            try
            {
                temp.Dispose();
            }
            catch (IOException exception)
            {
                failures.Add("the working directory could not be deleted, so a file is still open: " + exception.Message);
            }
        }

        if (failures.Count > 0)
        {
            Assert.Fail(FormatFailures(failures, total, indices.Length));
        }

        return new CancellationSweepResult(total, indices);
    }

    /// <summary>Selects the indices to sweep: all of them up to the limit, otherwise an even spread that includes the first and the last.</summary>
    internal static int[] SelectIndices(int total, int maxIndices)
    {
        if (total <= maxIndices)
        {
            return [.. Enumerable.Range(1, total)];
        }

        int[] indices = new int[maxIndices];
        for (int k = 0; k < maxIndices; k++)
        {
            indices[k] = 1 + (int)((long)k * (total - 1) / (maxIndices - 1));
        }

        return indices;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The sweep inspects whatever the operation throws.")]
    private static async Task<RunReport> ExecuteAsync(
        Func<CancellationSweepContext, Task> operation,
        CancellationSweepOptions options,
        TestTempDirectory temp,
        int index,
        int runNumber)
    {
        string directory = temp.GetPath("run-" + runNumber.ToString("D4", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, options.TargetFileName);
        File.WriteAllBytes(target, options.TargetContent);

        using var source = new CancellationTokenSource();
        var counter = new CheckpointCounter(source, index);
        var sink = new RecordingDiagnosticsSink();
        var scope = new OperationScope(
            ResourceLimits.Server,
            new DiagnosticsReporter(sink),
            progress: null,
            timeProvider: null,
            temporaryDirectory: directory,
            activity: null,
            cancellation: source.Token);
        var context = new CancellationSweepContext(scope, counter, directory, target, sink, index);

        Exception? thrown = null;
        try
        {
            await operation(context).ConfigureAwait(false);
            scope.Complete();
        }
        catch (Exception exception)
        {
            thrown = exception;
            scope.Fail(exception);
        }
        finally
        {
            scope.Dispose();
        }

        return new RunReport(context, thrown);
    }

    private static void VerifyCancelledRun(RunReport report, CancellationSweepOptions options, List<string> failures)
    {
        CancellationSweepContext context = report.Context;
        string label = "index " + context.Index.ToString(CultureInfo.InvariantCulture);
        CheckpointCounter counter = context.Checkpoints;

        if (!counter.CancellationTriggered)
        {
            failures.Add(label + ": the operation passed only " + counter.Count.ToString(CultureInfo.InvariantCulture)
                + " checkpoints in this run, fewer than in the counting run, so the checkpoint count is not deterministic.");
            return;
        }

        if (report.Thrown is not { } thrown)
        {
            failures.Add(label + ": the operation completed although the token was cancelled at this checkpoint; it swallowed the cancellation or never looked at it again.");
        }
        else
        {
            if (!options.ExpectedExceptionType.IsInstanceOfType(thrown))
            {
                failures.Add(label + ": expected " + options.ExpectedExceptionType.Name + " but the operation threw " + Describe(thrown) + ".");
            }
            else if (options.RequireCallerToken && thrown is OperationCanceledException cancelled && cancelled.CancellationToken != context.CancellationToken)
            {
                failures.Add(label + ": the OperationCanceledException does not carry the caller's token (FR-DIA-192).");
            }
        }

        AddResourceFailures(report, failures, label);

        string[] leftovers = [.. Directory.EnumerateFiles(context.WorkingDirectory, "*", SearchOption.AllDirectories)
            .Where(path => !string.Equals(path, context.TargetPath, StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(context.WorkingDirectory, path))
            .Order(StringComparer.Ordinal)];
        if (leftovers.Length > 0)
        {
            failures.Add(label + ": temporary files remain after the cancellation: " + string.Join(", ", leftovers) + ".");
        }

        if (options.RequireTargetUnchanged)
        {
            if (!File.Exists(context.TargetPath))
            {
                failures.Add(label + ": the target file was deleted.");
            }
            else if (!File.ReadAllBytes(context.TargetPath).AsSpan().SequenceEqual(options.TargetContent))
            {
                failures.Add(label + ": the target file changed although the save was cancelled.");
            }
        }
    }

    private static void AddResourceFailures(RunReport report, List<string> failures, string label)
    {
        OperationScope scope = report.Context.Scope;
        if (scope.LeakedBuffers.Count > 0)
        {
            failures.Add(label + ": " + scope.LeakedBuffers.Count.ToString(CultureInfo.InvariantCulture)
                + " pooled buffers were still rented when the operation ended (" + string.Join(", ", scope.LeakedBuffers.Select(static buffer => buffer.ElementType + " x " + buffer.Bytes.ToString(CultureInfo.InvariantCulture) + " bytes")) + ").");
        }

        if (scope.CleanupFailures.Count > 0)
        {
            failures.Add(label + ": the cleanup failed: " + string.Join("; ", scope.CleanupFailures.Select(Describe)) + ".");
        }
    }

    private static string Describe(Exception exception)
    {
        return exception.GetType().Name + " (" + exception.Message + ")";
    }

    private static string FormatFailures(List<string> failures, int total, int swept)
    {
        var message = new StringBuilder();
        message.Append(CultureInfo.InvariantCulture, $"Cancellation sweep failed: {failures.Count} problems ({total} checkpoints, {swept} indices swept).");
        for (int i = 0; i < failures.Count && i < MaxListedFailures; i++)
        {
            message.AppendLine().Append("  - ").Append(failures[i]);
        }

        if (failures.Count > MaxListedFailures)
        {
            message.AppendLine().Append(CultureInfo.InvariantCulture, $"  ... and {failures.Count - MaxListedFailures} more.");
        }

        return message.ToString();
    }

    private sealed record RunReport(CancellationSweepContext Context, Exception? Thrown);
}

/// <summary>What the operation under test gets for one run of a <see cref="CancellationSweep"/>.</summary>
public sealed class CancellationSweepContext
{
    internal CancellationSweepContext(
        OperationScope scope,
        CheckpointCounter checkpoints,
        string workingDirectory,
        string targetPath,
        RecordingDiagnosticsSink diagnostics,
        int index)
    {
        Scope = scope;
        Checkpoints = checkpoints;
        WorkingDirectory = workingDirectory;
        TargetPath = targetPath;
        Diagnostics = diagnostics;
        Index = index;
    }

    /// <summary>Gets the scope of the run; its token is <see cref="CancellationToken"/> and its temporary directory is <see cref="WorkingDirectory"/>.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets the counter whose <see cref="CheckpointCounter.Hit"/> marks a checkpoint of the operation.</summary>
    public CheckpointCounter Checkpoints { get; }

    /// <summary>Gets the caller's token of the run: cancelled at the checkpoint with <see cref="Index"/>, never cancelled in the counting run.</summary>
    public CancellationToken CancellationToken => Checkpoints.Token;

    /// <summary>
    /// Gets the directory of the run. It is empty except for <see cref="TargetPath"/>; the operation writes the files it makes here,
    /// and every file other than the target that is left after a cancelled run is reported as a leaked temporary file.
    /// </summary>
    public string WorkingDirectory { get; }

    /// <summary>Gets the path of the target file for a path save; it holds <see cref="CancellationSweepOptions.TargetContent"/> before the run.</summary>
    public string TargetPath { get; }

    /// <summary>Gets the sink that receives the diagnostics of the run.</summary>
    public RecordingDiagnosticsSink Diagnostics { get; }

    /// <summary>Gets the 1-based index of the checkpoint that cancels in this run, or 0 in the counting run.</summary>
    public int Index { get; }

    /// <summary>Marks a checkpoint of the operation; see <see cref="CheckpointCounter.Hit"/>.</summary>
    /// <exception cref="OperationCanceledException">This is the checkpoint at which the run is cancelled, or an earlier one was.</exception>
    public void Checkpoint()
    {
        Checkpoints.Hit();
    }
}

/// <summary>The options of a <see cref="CancellationSweep"/>.</summary>
public sealed class CancellationSweepOptions
{
    /// <summary>The default for <see cref="MaxIndices"/>.</summary>
    public const int DefaultMaxIndices = 200;

    /// <summary>Gets the most indices that are swept; an operation with more checkpoints is sampled. At least 2; the default is 200.</summary>
    public int MaxIndices { get; init; } = DefaultMaxIndices;

    /// <summary>Gets the type that the exception of a cancelled run must be, or derive from; <see cref="OperationCanceledException"/> by default.</summary>
    public Type ExpectedExceptionType { get; init; } = typeof(OperationCanceledException);

    /// <summary>Gets a value indicating whether an <see cref="OperationCanceledException"/> must carry the caller's token (FR-DIA-192); on by default.</summary>
    public bool RequireCallerToken { get; init; } = true;

    /// <summary>Gets a value indicating whether the target file must be unchanged after a cancelled run (FR-DIA-195); on by default.</summary>
    public bool RequireTargetUnchanged { get; init; } = true;

    /// <summary>Gets the name of the target file in the working directory.</summary>
    public string TargetFileName { get; init; } = "target.bin";

    /// <summary>Gets the bytes of the target file before each run.</summary>
    public byte[] TargetContent { get; init; } = Encoding.UTF8.GetBytes("original target content");

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxIndices, 2);
        ArgumentNullException.ThrowIfNull(ExpectedExceptionType);
        ArgumentNullException.ThrowIfNull(TargetContent);
        ArgumentException.ThrowIfNullOrWhiteSpace(TargetFileName);
        if (!typeof(Exception).IsAssignableFrom(ExpectedExceptionType))
        {
            throw new ArgumentException("The expected type must be an exception type.", nameof(ExpectedExceptionType));
        }

        if (TargetFileName != Path.GetFileName(TargetFileName))
        {
            throw new ArgumentException("The target name must be a plain file name.", nameof(TargetFileName));
        }
    }
}

/// <summary>The outcome of a passed <see cref="CancellationSweep"/>.</summary>
/// <param name="CheckpointCount">The number of checkpoints that the counting run passed.</param>
/// <param name="SweptIndices">The 1-based checkpoint indices at which a cancelled run was made, in ascending order.</param>
public sealed record CancellationSweepResult(int CheckpointCount, IReadOnlyList<int> SweptIndices)
{
    /// <summary>Gets a value indicating whether only some of the indices were swept because there were more than <see cref="CancellationSweepOptions.MaxIndices"/>.</summary>
    public bool Sampled => SweptIndices.Count < CheckpointCount;
}
