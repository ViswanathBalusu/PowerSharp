// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using PowerSharp.Fuzz.Workers;

namespace PowerSharp.Fuzz;

/// <summary>The settings of the minimizer (FR-TST-214).</summary>
public sealed class MinimizerOptions
{
    /// <summary>The default execution budget.</summary>
    public const int DefaultMaxExecutions = 2000;

    /// <summary>The default number of times the original input is run to see whether it reproduces.</summary>
    public const int DefaultReproductionAttempts = 3;

    private readonly int _maxExecutions = DefaultMaxExecutions;
    private readonly int _reproductionAttempts = DefaultReproductionAttempts;

    /// <summary>
    /// Gets the most runs of the target that the minimizer makes, the runs that check the original input included; at least 1. Runs of an input
    /// that was run before (the minimizer remembers the verdicts) do not count. The result depends on this budget and on nothing else
    /// (<see cref="MaxDuration"/> aside), so the same finding, target and budget always give the same minimized input.
    /// </summary>
    public int MaxExecutions
    {
        get => _maxExecutions;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxExecutions = value;
        }
    }

    /// <summary>Gets how many times the original input may be run to see whether it reproduces the signature (it stops at the first run that does); at least 1.</summary>
    public int ReproductionAttempts
    {
        get => _reproductionAttempts;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _reproductionAttempts = value;
        }
    }

    /// <summary>
    /// Gets the longest time the minimizer runs, or <see cref="Timeout.InfiniteTimeSpan"/> for no limit. A limit makes the result depend on
    /// the speed of the machine, so repeatable results use <see cref="MaxExecutions"/> only; a hang takes the whole time budget of the oracle
    /// on every run, which only a time limit bounds in practice.
    /// </summary>
    public TimeSpan MaxDuration { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>Gets a value indicating whether the structure-aware passes (ZIP entries, XML nodes, CFB entries, records, text lines) run before the byte-level passes.</summary>
    public bool Structural { get; init; } = true;

    /// <summary>Gets the oracle's rules; the minimizer must judge with the rules that found the finding.</summary>
    public OracleOptions Oracle { get; init; } = OracleOptions.Default;

    /// <summary>
    /// Gets the settings of the worker processes that run the candidates (FR-TST-217), or <see langword="null"/> to run them in this process.
    /// A finding of a kind that ends or kills a process (<see cref="FindingKind.WorkerCrash"/>, <see cref="FindingKind.StackOverflow"/>,
    /// <see cref="FindingKind.TimeBudgetExceeded"/>, <see cref="FindingKind.MemoryBudgetExceeded"/>) cannot be minimized in process.
    /// </summary>
    public WorkerOptions? Workers { get; init; }
}

/// <summary>Why the minimizer stopped.</summary>
public enum MinimizationStop
{
    /// <summary>It reached a fixpoint: no pass can remove or simplify anything more within the passes it has.</summary>
    Completed,

    /// <summary>It used <see cref="MinimizerOptions.MaxExecutions"/>.</summary>
    ExecutionBudget,

    /// <summary>It ran for <see cref="MinimizerOptions.MaxDuration"/>.</summary>
    TimeLimit,

    /// <summary>The caller cancelled it.</summary>
    Cancelled,
}

/// <summary>What one pass of the minimizer did to the input.</summary>
/// <param name="Pass">The name of the pass: <c>zip-entries</c>, <c>xml-nodes</c>, <c>cfb-entries</c>, <c>records</c>, <c>lines</c>, <c>bytes</c>, <c>simplify</c> and others.</param>
/// <param name="BytesBefore">The length of the input before the pass.</param>
/// <param name="BytesAfter">The length of the input after the pass; equal to <paramref name="BytesBefore"/> for a pass that only simplified bytes.</param>
public sealed record MinimizationStep(string Pass, int BytesBefore, int BytesAfter);

/// <summary>The outcome of <see cref="Minimizer.Minimize(IFuzzTarget, Finding, MinimizerOptions?, CancellationToken)"/>.</summary>
public sealed class MinimizationResult
{
    internal MinimizationResult(
        ReadOnlyMemory<byte> original,
        ReadOnlyMemory<byte> minimized,
        bool reproduced,
        int executions,
        MinimizationStop stop,
        IReadOnlyList<MinimizationStep> steps)
    {
        Original = original;
        Minimized = minimized;
        Reproduced = reproduced;
        Executions = executions;
        Stop = stop;
        Steps = steps;
    }

    /// <summary>Gets the input that was minimized.</summary>
    public ReadOnlyMemory<byte> Original { get; }

    /// <summary>
    /// Gets the minimized input. It reproduces the signature of the finding (the minimizer ran it), except when <see cref="Reproduced"/> is
    /// <see langword="false"/>: then it is the original input.
    /// </summary>
    public ReadOnlyMemory<byte> Minimized { get; }

    /// <summary>Gets a value indicating whether the original input reproduced the signature of the finding. A finding that does not (a timing-dependent hang, a crash charged to the wrong input) is not minimized.</summary>
    public bool Reproduced { get; }

    /// <summary>Gets the number of runs of the target.</summary>
    public int Executions { get; }

    /// <summary>Gets why the minimizer stopped.</summary>
    public MinimizationStop Stop { get; }

    /// <summary>Gets the passes that changed the input, in the order they ran, with the length before and after each.</summary>
    public IReadOnlyList<MinimizationStep> Steps { get; }

    /// <summary>Gets the length of the original input.</summary>
    public int OriginalLength => Original.Length;

    /// <summary>Gets the length of the minimized input.</summary>
    public int MinimizedLength => Minimized.Length;

    /// <summary>Gets the finding with <see cref="Finding.Minimized"/> set to the result, or the finding as it is when the input did not reproduce.</summary>
    /// <param name="finding">The finding that was minimized.</param>
    /// <returns>The finding with the minimized input.</returns>
    public Finding ApplyTo(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return Reproduced ? finding with { Minimized = Minimized } : finding;
    }
}

/// <summary>
/// The minimizer of failing inputs (FR-TST-214): shrinks an input while the run still gives the same stack signature, first with the
/// structure-aware passes of the input format (ZIP entries and their content, XML nodes and attributes, CFB directory entries and sectors,
/// records, text lines), then with byte-level delta debugging (ddmin), then by turning bytes into zeros, and again until nothing changes.
/// </summary>
/// <remarks>
/// <para>
/// The minimizer is deterministic: it uses no random numbers, it visits candidates in a fixed order, and it stops by the execution budget
/// (<see cref="MinimizerOptions.MaxExecutions"/>). It remembers the verdict of every candidate it ran, so a candidate that two passes both
/// build costs one run.
/// </para>
/// <para>
/// "The same signature" means that the run of a candidate has a violation whose normalized stack signature (<see cref="StackSignature"/>)
/// equals that of the finding. A candidate that fails in another way, or not at all, is rejected, so the minimized input shows the same
/// bug and not a neighbouring one.
/// </para>
/// <para>
/// Candidates run in worker processes (<see cref="MinimizerOptions.Workers"/>) when the finding is a crash or a hang, so that the tool
/// survives them (FR-TST-217).
/// </para>
/// </remarks>
public static class Minimizer
{
    private const int MaxRounds = 4;

    /// <summary>Minimizes the input of a finding.</summary>
    /// <param name="target">The target that found it; its name must be the finding's.</param>
    /// <param name="finding">The finding. Its <see cref="Finding.Input"/> is minimized.</param>
    /// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellation">Stops the minimizer between two runs; the result then holds what was reached.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">The target is not the finding's.</exception>
    /// <exception cref="InvalidOperationException">The finding ends or kills a process and <see cref="MinimizerOptions.Workers"/> is not set.</exception>
    public static MinimizationResult Minimize(IFuzzTarget target, Finding finding, MinimizerOptions? options = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(finding);
        options ??= new MinimizerOptions();
        if (!string.Equals(target.Name, finding.Target, StringComparison.Ordinal))
        {
            throw new ArgumentException($"The finding is of target '{finding.Target}', not '{target.Name}'.", nameof(target));
        }

        if (options.Workers is null && RequiresWorkers(finding.Kind))
        {
            throw new InvalidOperationException($"A finding of kind {finding.Kind} ends or kills the process that runs it; set MinimizerOptions.Workers to minimize it.");
        }

        var oracle = new Oracle(options.Oracle);
        using WorkerHost? host = options.Workers is { } isolation ? new WorkerHost(target, options.Oracle, isolation) : null;
        StackSignature signature = finding.Signature;

        bool Reproduces(ReadOnlySpan<byte> candidate)
        {
            FuzzExecution execution = host is null ? Engine.RunInput(target, candidate, oracle) : host.Run(candidate);
            foreach (OracleViolation violation in execution.Verdict.Violations)
            {
                if (violation.Signature.Equals(signature))
                {
                    return true;
                }
            }

            return false;
        }

        return Minimize(finding.Input, target.InputFormat, Reproduces, options, cancellation);
    }

    /// <summary>Minimizes an input against a test that says whether a candidate still shows the bug.</summary>
    /// <param name="input">The input; the test must accept it for the minimizer to start.</param>
    /// <param name="format">The input format, which selects the structure-aware passes.</param>
    /// <param name="reproduces">The test: <see langword="true"/> when the candidate still fails with the signature of the finding.</param>
    /// <param name="options">The settings.</param>
    /// <param name="cancellation">Stops the minimizer between two runs.</param>
    /// <returns>The result.</returns>
    internal static MinimizationResult Minimize(ReadOnlyMemory<byte> input, FuzzInputFormat format, Func<ReadOnlySpan<byte>, bool> reproduces, MinimizerOptions options, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(reproduces);
        ArgumentNullException.ThrowIfNull(options);
        byte[] original = input.ToArray();
        var session = new MinimizationSession(reproduces, options.MaxExecutions, options.MaxDuration, cancellation);

        bool reproduced = false;
        for (int attempt = 0; attempt < options.ReproductionAttempts && !reproduced && !session.Exhausted; attempt++)
        {
            reproduced = session.Run(original);
        }

        if (!reproduced)
        {
            return new MinimizationResult(original, original, reproduced: false, session.Executions, session.StopReason ?? MinimizationStop.Completed, []);
        }

        session.Remember(original, reproduces: true);
        List<MinimizationStep> steps = [];
        byte[] current = original;
        for (int round = 0; round < MaxRounds && !session.Exhausted; round++)
        {
            byte[] before = current;
            current = MinimizerPasses.Pipeline(current, format, options.Structural, session.Test, session, steps);
            if (current.Length >= before.Length && MinimizerPasses.NonZeroCount(current) >= MinimizerPasses.NonZeroCount(before))
            {
                break;
            }
        }

        return new MinimizationResult(original, current, reproduced: true, session.Executions, session.StopReason ?? MinimizationStop.Completed, steps);
    }

    /// <summary>Tells whether a finding of a kind can be minimized only in worker processes: the runs end or kill the process that makes them.</summary>
    /// <param name="kind">The kind of the finding.</param>
    /// <returns><see langword="true"/> for crashes, stack overflows, hangs and memory overruns.</returns>
    public static bool RequiresWorkers(FindingKind kind)
    {
        return kind is FindingKind.WorkerCrash or FindingKind.StackOverflow or FindingKind.TimeBudgetExceeded or FindingKind.MemoryBudgetExceeded;
    }
}

/// <summary>The runs of one minimization: the budget, the clock, and the verdicts of the candidates that ran.</summary>
internal sealed class MinimizationSession
{
    private readonly Func<ReadOnlySpan<byte>, bool> _reproduces;
    private readonly int _maxExecutions;
    private readonly TimeSpan _maxDuration;
    private readonly CancellationToken _cancellation;
    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly Dictionary<string, bool> _verdicts = new(StringComparer.Ordinal);

    public MinimizationSession(Func<ReadOnlySpan<byte>, bool> reproduces, int maxExecutions, TimeSpan maxDuration, CancellationToken cancellation)
    {
        _reproduces = reproduces;
        _maxExecutions = maxExecutions;
        _maxDuration = maxDuration;
        _cancellation = cancellation;
    }

    public int Executions { get; private set; }

    /// <summary>Gets why the session cannot run more candidates, or <see langword="null"/> while it can.</summary>
    public MinimizationStop? StopReason
    {
        get
        {
            if (_cancellation.IsCancellationRequested)
            {
                return MinimizationStop.Cancelled;
            }

            if (Executions >= _maxExecutions)
            {
                return MinimizationStop.ExecutionBudget;
            }

            return _maxDuration != Timeout.InfiniteTimeSpan && Stopwatch.GetElapsedTime(_started) >= _maxDuration ? MinimizationStop.TimeLimit : null;
        }
    }

    public bool Exhausted => StopReason is not null;

    /// <summary>Runs a candidate for real and counts the run; does not look at the verdicts that are remembered.</summary>
    public bool Run(byte[] candidate)
    {
        Executions++;
        return _reproduces(candidate);
    }

    public void Remember(byte[] candidate, bool reproduces)
    {
        _verdicts[KeyOf(candidate)] = reproduces;
    }

    /// <summary>Tells whether a candidate still shows the bug: the remembered verdict, or a run when the session has budget left; <see langword="false"/> without budget.</summary>
    public bool Test(byte[] candidate)
    {
        string key = KeyOf(candidate);
        if (_verdicts.TryGetValue(key, out bool known))
        {
            return known;
        }

        if (Exhausted)
        {
            return false;
        }

        bool result = Run(candidate);
        _verdicts[key] = result;
        return result;
    }

    private static string KeyOf(byte[] candidate)
    {
        return Convert.ToHexString(SHA256.HashData(candidate));
    }
}

/// <summary>The passes that every format shares, and the order of the passes (the structure-aware ones are in <see cref="MinimizerStructure"/>).</summary>
internal static class MinimizerPasses
{
    /// <summary>The number of bytes that are not zero.</summary>
    public static int NonZeroCount(byte[] data)
    {
        return data.Length - data.AsSpan().Count((byte)0);
    }

    /// <summary>
    /// Runs the passes of a format on an input: the structure-aware ones, then ddmin on the bytes, then the simplification of bytes to zero
    /// (not for text and XML, where a zero byte is not a simpler character).
    /// </summary>
    /// <param name="input">The input; <paramref name="test"/> accepts it.</param>
    /// <param name="format">The input format.</param>
    /// <param name="structural">Whether the structure-aware passes run.</param>
    /// <param name="test">Whether a candidate still shows the bug.</param>
    /// <param name="session">The session, for its budget.</param>
    /// <param name="steps">Where the passes that changed the input are recorded, or <see langword="null"/> for none (a nested input).</param>
    /// <returns>The reduced input; <paramref name="test"/> accepted it.</returns>
    public static byte[] Pipeline(byte[] input, FuzzInputFormat format, bool structural, Func<byte[], bool> test, MinimizationSession session, List<MinimizationStep>? steps)
    {
        byte[] current = input;

        void Apply(string name, Func<byte[], byte[]> pass)
        {
            if (session.Exhausted)
            {
                return;
            }

            byte[] before = current;
            byte[] after = pass(before);
            if (!after.AsSpan().SequenceEqual(before))
            {
                steps?.Add(new MinimizationStep(name, before.Length, after.Length));
                current = after;
            }
        }

        if (structural)
        {
            switch (format)
            {
                case FuzzInputFormat.Zip:
                case FuzzInputFormat.Pptx:
                    Apply("zip-entries", bytes => MinimizerStructure.ZipEntries(bytes, test, session));
                    Apply("zip-fields", bytes => MinimizerStructure.ZipFields(bytes, test, session));
                    Apply("zip-content", bytes => MinimizerStructure.ZipContent(bytes, test, session));
                    break;
                case FuzzInputFormat.Xml:
                    Apply("xml-nodes", bytes => MinimizerStructure.XmlNodes(bytes, test, session));
                    Apply("xml-attributes", bytes => MinimizerStructure.XmlAttributes(bytes, test, session));
                    Apply("xml-unwrap", bytes => MinimizerStructure.XmlUnwrap(bytes, test, session));
                    break;
                case FuzzInputFormat.Cfb:
                case FuzzInputFormat.Ppt:
                    Apply("cfb-entries", bytes => MinimizerStructure.CfbEntries(bytes, test, session));
                    Apply("cfb-sectors", bytes => MinimizerStructure.CfbSectors(bytes, test, session));
                    break;
                case FuzzInputFormat.BinaryRecords:
                case FuzzInputFormat.Metafile:
                    Apply("records", bytes => MinimizerStructure.Records(bytes, test, session));
                    break;
                case FuzzInputFormat.Text:
                    Apply("lines", bytes => MinimizerStructure.Lines(bytes, test, session));
                    break;
                default:
                    break;
            }
        }

        Apply("bytes", bytes => DeltaDebugBytes(bytes, test, session));
        if (format is not (FuzzInputFormat.Text or FuzzInputFormat.Xml))
        {
            Apply("simplify", bytes => ZeroBytes(bytes, test, session));
        }

        return current;
    }

    /// <summary>
    /// Zeller's ddmin, with complements only: removes chunks of the list while the test still passes, with chunks of half the list first and
    /// then smaller ones, until no single item can be removed (a 1-minimal list) or the session has no budget left. After a removal the
    /// pass goes on at the same position, so a list that shrinks a lot needs few runs.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    /// <param name="items">The items.</param>
    /// <param name="test">Whether the list of items that is left still shows the bug.</param>
    /// <param name="session">The session, for its budget.</param>
    /// <returns>The items that were left at the last accepted candidate.</returns>
    public static List<T> DdMin<T>(IReadOnlyList<T> items, Func<List<T>, bool> test, MinimizationSession session)
    {
        List<T> current = [.. items];
        if (current.Count == 0 || session.Exhausted)
        {
            return current;
        }

        if (test([]))
        {
            return [];
        }

        int n = 2;
        while (current.Count >= 2 && !session.Exhausted)
        {
            int chunk = Math.Max(1, current.Count / n);
            bool reduced = false;
            int start = 0;
            while (start < current.Count && !session.Exhausted)
            {
                int length = Math.Min(chunk, current.Count - start);
                List<T> complement = [.. current.Take(start), .. current.Skip(start + length)];
                if (test(complement))
                {
                    current = complement;
                    reduced = true;
                }
                else
                {
                    start += length;
                }
            }

            if (reduced)
            {
                n = Math.Max(n - 1, 2);
            }
            else if (chunk == 1)
            {
                break;
            }
            else
            {
                n = Math.Min(current.Count, n * 2);
            }
        }

        return current;
    }

    private static byte[] DeltaDebugBytes(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        List<byte> kept = DdMin(input, subset => test([.. subset]), session);
        return kept.Count == input.Length ? input : [.. kept];
    }

    /// <summary>Turns bytes into zeros, in chunks from half the input down to single bytes, keeping each change that still shows the bug.</summary>
    private static byte[] ZeroBytes(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        byte[] current = input;
        if (current.Length == 0)
        {
            return current;
        }

        for (int chunk = Math.Max(1, (int)(BitOperations.RoundUpToPowerOf2((uint)current.Length) / 2)); chunk >= 1 && !session.Exhausted; chunk /= 2)
        {
            for (int start = 0; start < current.Length && !session.Exhausted; start += chunk)
            {
                int length = Math.Min(chunk, current.Length - start);
                if (!current.AsSpan(start, length).ContainsAnyExcept((byte)0))
                {
                    continue;
                }

                byte[] candidate = [.. current];
                candidate.AsSpan(start, length).Clear();
                if (test(candidate))
                {
                    current = candidate;
                }
            }
        }

        return current;
    }
}
