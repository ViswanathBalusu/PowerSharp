// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Workers;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz;

/// <summary>
/// A fuzzing engine: runs a campaign against one target. The in-house engine is <see cref="Engine"/> (ADR-0004 option B); a SharpFuzz
/// backend with libFuzzer's coverage feedback implements this interface too if decision D-004 approves it (FR-TST-210), so that the
/// runner, the oracle and the finding store stay the same.
/// </summary>
public interface IFuzzEngine
{
    /// <summary>Gets the engine name that findings record (SR-TST-006).</summary>
    string Name { get; }

    /// <summary>Gets the engine version that findings record; it changes whenever the same seed would produce other inputs.</summary>
    string Version { get; }

    /// <summary>Runs a campaign.</summary>
    /// <param name="target">The target.</param>
    /// <param name="options">The seed, the stop conditions and the oracle options.</param>
    /// <param name="cancellation">Stops the campaign between two inputs.</param>
    /// <returns>The result, with the findings de-duplicated by stack signature.</returns>
    FuzzCampaignResult Run(IFuzzTarget target, FuzzCampaignOptions options, CancellationToken cancellation = default);
}

/// <summary>The settings of one campaign.</summary>
public sealed class FuzzCampaignOptions
{
    /// <summary>The input count of the PR smoke run (FR-TST-218).</summary>
    public const long DefaultMaxInputs = 100_000;

    /// <summary>The longest input the engine produces by default.</summary>
    public const int DefaultMaxInputLength = 4096;

    /// <summary>The most inputs the corpus keeps by default; inputs with new behaviour beyond it are counted but not kept.</summary>
    public const int DefaultMaxCorpusSize = 2048;

    /// <summary>The number of distinct findings after which a campaign stops by default.</summary>
    public const int DefaultMaxFindings = 32;

    /// <summary>The duration of the PR smoke run (FR-TST-218).</summary>
    public static readonly TimeSpan DefaultMaxDuration = TimeSpan.FromSeconds(30);

    private readonly long _maxInputs = DefaultMaxInputs;
    private readonly TimeSpan _maxDuration = DefaultMaxDuration;
    private readonly int _maxInputLength = DefaultMaxInputLength;
    private readonly int _maxCorpusSize = DefaultMaxCorpusSize;
    private readonly int _maxFindings = DefaultMaxFindings;

    /// <summary>Gets the seed of the random generator: the same seed, target, options and engine version produce the same inputs.</summary>
    public long Seed { get; init; }

    /// <summary>Gets the most inputs to run, seeds included; at least 1.</summary>
    public long MaxInputs
    {
        get => _maxInputs;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L);
            _maxInputs = value;
        }
    }

    /// <summary>Gets the longest time the campaign runs, or <see cref="Timeout.InfiniteTimeSpan"/> for no limit.</summary>
    public TimeSpan MaxDuration
    {
        get => _maxDuration;
        init
        {
            if (value != Timeout.InfiniteTimeSpan)
            {
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            }

            _maxDuration = value;
        }
    }

    /// <summary>Gets the longest input the engine runs, in bytes; longer seeds and mutations are cut. A target that needs more (<see cref="IFuzzTarget.RequiredInputLength"/>) gets it.</summary>
    public int MaxInputLength
    {
        get => _maxInputLength;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxInputLength = value;
        }
    }

    /// <summary>Gets the most inputs the corpus keeps.</summary>
    public int MaxCorpusSize
    {
        get => _maxCorpusSize;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxCorpusSize = value;
        }
    }

    /// <summary>Gets the number of distinct findings after which the campaign stops.</summary>
    public int MaxFindings
    {
        get => _maxFindings;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxFindings = value;
        }
    }

    /// <summary>Gets the oracle's rules (FR-TST-213).</summary>
    public OracleOptions Oracle { get; init; } = OracleOptions.Default;

    /// <summary>Gets the mutators, or <see langword="null"/> for <see cref="DefaultMutators.All"/>. Their order is part of what a seed reproduces.</summary>
    public IReadOnlyList<IMutator>? Mutators { get; init; }

    /// <summary>Gets the clock of <see cref="MaxDuration"/> and of the times that findings record.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the settings of the worker processes that run the inputs (FR-TST-217), or <see langword="null"/> to run them in this process.
    /// The command line runs campaigns in workers; tests of the engine loop run in process.
    /// </summary>
    public WorkerOptions? Workers { get; init; }
}

/// <summary>Why a campaign stopped.</summary>
public enum CampaignStopReason
{
    /// <summary>It ran <see cref="FuzzCampaignOptions.MaxInputs"/> inputs.</summary>
    InputLimit,

    /// <summary>It ran for <see cref="FuzzCampaignOptions.MaxDuration"/>.</summary>
    TimeLimit,

    /// <summary>It made <see cref="FuzzCampaignOptions.MaxFindings"/> distinct findings.</summary>
    FindingLimit,

    /// <summary>The caller cancelled it.</summary>
    Cancelled,
}

/// <summary>The result of a campaign.</summary>
public sealed class FuzzCampaignResult
{
    internal FuzzCampaignResult(
        string target,
        string engine,
        string engineVersion,
        long seed,
        long executions,
        int behaviours,
        IReadOnlyList<ReadOnlyMemory<byte>> corpus,
        IReadOnlyList<Finding> findings,
        TimeSpan elapsed,
        CampaignStopReason stopReason,
        int workerRestarts = 0)
    {
        Target = target;
        Engine = engine;
        EngineVersion = engineVersion;
        Seed = seed;
        Executions = executions;
        Behaviours = behaviours;
        Corpus = corpus;
        Findings = findings;
        Elapsed = elapsed;
        StopReason = stopReason;
        WorkerRestarts = workerRestarts;
    }

    /// <summary>Gets the target name.</summary>
    public string Target { get; }

    /// <summary>Gets the engine name.</summary>
    public string Engine { get; }

    /// <summary>Gets the engine version.</summary>
    public string EngineVersion { get; }

    /// <summary>Gets the seed of the campaign.</summary>
    public long Seed { get; }

    /// <summary>Gets the number of inputs that ran, seeds included (a determinism check runs an input twice and counts once).</summary>
    public long Executions { get; }

    /// <summary>Gets the number of distinct behaviour signatures that the campaign saw.</summary>
    public int Behaviours { get; }

    /// <summary>Gets the corpus at the end: the seeds, then every input that showed a new behaviour, in the order found.</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> Corpus { get; }

    /// <summary>Gets the findings, one per stack signature, in the order found.</summary>
    public IReadOnlyList<Finding> Findings { get; }

    /// <summary>Gets how long the campaign ran.</summary>
    public TimeSpan Elapsed { get; }

    /// <summary>Gets why it stopped.</summary>
    public CampaignStopReason StopReason { get; }

    /// <summary>Gets the number of worker processes started to replace one that crashed or was killed; 0 for a campaign in process.</summary>
    public int WorkerRestarts { get; }
}

/// <summary>The outcome of one input: what the engine observed, the oracle's verdict and the behaviour signature.</summary>
public sealed class FuzzExecution
{
    internal FuzzExecution(RunObservation observation, OracleVerdict verdict, FuzzRunResult result, string behaviour, WorkerEvent worker = WorkerEvent.None)
    {
        Observation = observation;
        Verdict = verdict;
        Result = result;
        Behaviour = behaviour;
        Worker = worker;
    }

    /// <summary>
    /// Gets what the engine observed. For an input that ran in a worker the observation has no exception object, only
    /// <see cref="RunObservation.ExceptionTypeName"/>, and for a worker that ended the text of its standard error as the stack trace.
    /// </summary>
    public RunObservation Observation { get; }

    /// <summary>Gets what happened to the worker process: <see cref="WorkerEvent.None"/> for a run in process or a worker that answered.</summary>
    public WorkerEvent Worker { get; }

    /// <summary>Gets the oracle's verdict.</summary>
    public OracleVerdict Verdict { get; }

    /// <summary>Gets what the target returned; the default value when it threw.</summary>
    public FuzzRunResult Result { get; }

    /// <summary>
    /// Gets the behaviour signature of spec 36 section 6.7: how the run ended (the target's outcome label, or the accepted exception type,
    /// its diagnostic code and the limit it hit), the bucket of the element count and the set of diagnostic codes raised.
    /// </summary>
    public string Behaviour { get; }
}

/// <summary>
/// The in-house, structure-aware, behaviour-guided engine of spec 36 section 6.7 (FR-TST-210). Each step picks a seed from the corpus
/// (weighted toward recent and small inputs), applies a chain of one to five mutators (structure-aware ones for the target's format, byte
/// mutators with a lower probability), runs the result inside an <see cref="OperationScope"/> with <see cref="ResourceLimits.Untrusted"/>
/// (FR-TST-211), and lets the oracle judge it (FR-TST-213). An input whose behaviour signature is new joins the corpus; a failing input
/// becomes a finding, one per stack signature.
/// </summary>
/// <remarks>
/// <para>
/// The engine is deterministic: the same seed, target, options and <see cref="EngineVersion"/> give the same sequence of inputs, as long as
/// the target behaves deterministically and the campaign stops at <see cref="FuzzCampaignOptions.MaxInputs"/> (a time limit cuts the same
/// sequence at another point). Timing and memory never enter the behaviour signature.
/// </para>
/// <para>
/// With <see cref="FuzzCampaignOptions.Workers"/> set, inputs run in a child worker process (<see cref="WorkerHost"/>, FR-TST-217): a
/// crash, a stack overflow, a hang past the deadline or a memory overrun becomes a finding for the input that caused it, and the campaign
/// goes on in a new worker. Without it, inputs run in this process, where a hang is reported only after it returns and a crash ends the
/// campaign. The remarks of <see cref="WorkerHost"/> say what of a campaign in workers depends on timing.
/// </para>
/// <para>
/// A failed <see cref="Debug.Assert(bool)"/> in a debug build of the library is a finding (FR-TST-213): the engine installs a
/// trace listener for the process, ahead of the others, that records the assertion and throws instead of ending the process.
/// </para>
/// </remarks>
public sealed class Engine : IFuzzEngine
{
    /// <summary>The engine name that findings record.</summary>
    public const string EngineName = "powersharp-fuzz";

    /// <summary>The engine version that findings record; bump it when a seed would produce other inputs than before.</summary>
    public const string EngineVersion = "1.1";

    private const int MaxChainLength = 5;
    private const int MaxOutcomeLength = 64;

    /// <summary>Initializes a new instance and installs the assertion capture.</summary>
    public Engine()
    {
        AssertionCapture.EnsureInstalled();
    }

    /// <inheritdoc/>
    public string Name => EngineName;

    /// <inheritdoc/>
    public string Version => EngineVersion;

    /// <inheritdoc/>
    public FuzzCampaignResult Run(IFuzzTarget target, FuzzCampaignOptions options, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(options);
        string name = FindingLayout.ValidateTargetName(target.Name);

        var oracle = new Oracle(options.Oracle);
        var random = new FuzzRandom(options.Seed);
        IReadOnlyList<IMutator> mutators = options.Mutators ?? DefaultMutators.All;
        IMutator[] structure = [.. mutators.Where(mutator => mutator.Kind == MutatorKind.Structure && mutator.AppliesTo(target.InputFormat))];
        IMutator[] generic = [.. mutators.Where(mutator => mutator.Kind == MutatorKind.Byte && mutator.AppliesTo(target.InputFormat))];
        if (structure.Length + generic.Length == 0)
        {
            throw new ArgumentException($"No mutator applies to the format {target.InputFormat} of target '{name}'.", nameof(options));
        }

        int maxInputLength = Math.Max(options.MaxInputLength, target.RequiredInputLength);
        var context = new MutationContext(random, maxInputLength, [.. target.Dictionary.Select(static token => Encoding.UTF8.GetBytes(token))]);
        var corpus = new WeightedCorpus(options.MaxCorpusSize);
        HashSet<string> behaviours = new(StringComparer.Ordinal);
        Dictionary<string, Finding> findingsBySignature = new(StringComparer.Ordinal);
        List<Finding> findings = [];
        TimeProvider clock = options.TimeProvider;
        using WorkerHost? workers = options.Workers is { } isolation ? new WorkerHost(target, options.Oracle, isolation) : null;
        long started = clock.GetTimestamp();
        long executions = 0;

        CampaignStopReason? Stop()
        {
            if (cancellation.IsCancellationRequested)
            {
                return CampaignStopReason.Cancelled;
            }

            if (findings.Count >= options.MaxFindings)
            {
                return CampaignStopReason.FindingLimit;
            }

            if (executions >= options.MaxInputs)
            {
                return CampaignStopReason.InputLimit;
            }

            return options.MaxDuration != Timeout.InfiniteTimeSpan && clock.GetElapsedTime(started) >= options.MaxDuration
                ? CampaignStopReason.TimeLimit
                : null;
        }

        InputOutcome Execute(byte[] input)
        {
            executions++;
            FuzzExecution execution = workers is null ? RunInput(target, input, oracle) : workers.Run(input);
            if (execution.Verdict.Primary is { } violation)
            {
                if (!findingsBySignature.ContainsKey(violation.Signature.Hash))
                {
                    var finding = Finding.Create(name, violation, input, options.Seed, EngineName, EngineVersion, clock.GetUtcNow());
                    findingsBySignature.Add(violation.Signature.Hash, finding);
                    findings.Add(finding);
                }

                return InputOutcome.Failed;
            }

            return behaviours.Add(execution.Behaviour) ? InputOutcome.NewBehaviour : InputOutcome.KnownBehaviour;
        }

        // The seeds run first and stay in the corpus whatever their behaviour, unless they fail.
        CampaignStopReason? reason = null;
        foreach (ReadOnlyMemory<byte> seed in target.Seeds.Count > 0 ? target.Seeds : [ReadOnlyMemory<byte>.Empty])
        {
            if ((reason = Stop()) is not null)
            {
                break;
            }

            byte[] input = seed.Span[..Math.Min(seed.Length, maxInputLength)].ToArray();
            if (Execute(input) != InputOutcome.Failed)
            {
                corpus.Add(input);
            }
        }

        if (corpus.Count == 0)
        {
            corpus.Add([]);
        }

        while (reason is null && (reason = Stop()) is null)
        {
            byte[] input = corpus.Pick(random);
            int chain = 1 + random.Next(MaxChainLength);
            for (int i = 0; i < chain; i++)
            {
                IMutator mutator = structure.Length > 0 && (generic.Length == 0 || !random.OneIn(4))
                    ? structure[random.Next(structure.Length)]
                    : generic[random.Next(generic.Length)];
                input = mutator.Mutate(input, context);
                if (input.Length > maxInputLength)
                {
                    input = input[..maxInputLength];
                }
            }

            if (Execute(input) == InputOutcome.NewBehaviour)
            {
                corpus.Add(input);
            }
        }

        return new FuzzCampaignResult(name, EngineName, EngineVersion, options.Seed, executions, behaviours.Count, corpus.Snapshot(), findings, clock.GetElapsedTime(started), reason.Value, workers?.Restarts ?? 0);
    }

    /// <summary>
    /// Runs one input as a campaign does: inside a new <see cref="OperationScope"/> with <see cref="ResourceLimits.Untrusted"/>, twice when the
    /// target asks for a determinism check, and judged by the oracle. The regression runner (T36.06.08) and the workers (T36.06.03) use it.
    /// </summary>
    /// <param name="target">The target.</param>
    /// <param name="input">The input.</param>
    /// <param name="oracle">The oracle, or <see langword="null"/> for one with <see cref="OracleOptions.Default"/>.</param>
    /// <returns>What happened.</returns>
    public static FuzzExecution RunInput(IFuzzTarget target, ReadOnlySpan<byte> input, Oracle? oracle = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        oracle ??= new Oracle();
        AssertionCapture.EnsureInstalled();

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        SingleRun first = RunOnce(target, input);
        TimeSpan elapsed = Stopwatch.GetElapsedTime(started);
        long memory = GC.GetAllocatedBytesForCurrentThread() - allocated;

        DeterminismCheck? determinism = null;
        if (target.CheckDeterminism && first.Assertion is null)
        {
            SingleRun second = RunOnce(target, input);
            determinism = new DeterminismCheck(first.Digest, second.Digest);
        }

        var observation = new RunObservation
        {
            Exception = first.Assertion is null ? first.Exception : null,
            AssertionMessage = first.Assertion?.Message,
            StackTraceText = first.Assertion?.StackTrace,
            Elapsed = elapsed,
            MemoryBytes = memory,
            Determinism = determinism,
        };
        OracleVerdict verdict = oracle.Evaluate(observation);
        return new FuzzExecution(observation, verdict, first.Result, BehaviourOf(first, verdict));
    }

    /// <summary>The bucket of a count: 0 for none, then one bucket per power of two (1, 2 to 3, 4 to 7 and so on).</summary>
    /// <param name="count">The count.</param>
    /// <returns>The bucket.</returns>
    internal static int Bucket(int count)
    {
        return count <= 0 ? 0 : 1 + BitOperations.Log2((uint)count);
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every exception of a target is an observation for the oracle.")]
    private static SingleRun RunOnce(IFuzzTarget target, ReadOnlySpan<byte> input)
    {
        var reporter = new DiagnosticsReporter(DiagnosticsSinks.Null) { EmitTelemetry = false };
        FuzzRunResult result = default;
        Exception? failure = null;
        AssertionCapture.Reset();
        using (var scope = new OperationScope(ResourceLimits.Untrusted, reporter))
        {
            try
            {
                result = target.Run(input, scope);
                scope.Complete();
            }
            catch (Exception exception)
            {
                scope.Fail(exception);
                failure = exception;
            }

            return new SingleRun(result, failure, AssertionCapture.Take(), CodesOf(scope.Summary));
        }
    }

    private static string[] CodesOf(DiagnosticSummary? summary)
    {
        if (summary is null)
        {
            return [];
        }

        return [.. summary.Entries.Select(static entry => entry.Code.Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static string BehaviourOf(SingleRun run, OracleVerdict verdict)
    {
        var text = new StringBuilder();
        if (run.Exception is null)
        {
            string outcome = run.Result.Outcome ?? string.Empty;
            _ = text.Append("r:").Append(outcome.Length <= MaxOutcomeLength ? outcome : outcome[..MaxOutcomeLength]);
        }
        else
        {
            _ = text.Append("x:").Append(verdict.AcceptedExceptionType ?? run.Exception.GetType().Name);
            Exception root = StackSignature.Unwrap(run.Exception);
            if (root is PowerSharpException powerSharp)
            {
                _ = text.Append(':').Append(powerSharp.Code.Value);
            }

            if (root is ResourceLimitExceededException limit)
            {
                _ = text.Append(':').Append(limit.LimitId.Name);
            }
        }

        _ = text.Append("|e").Append(Bucket(run.Result.Elements).ToString(CultureInfo.InvariantCulture));
        _ = text.Append("|d").AppendJoin(',', run.Codes);
        return text.ToString();
    }

    private enum InputOutcome
    {
        Failed,
        KnownBehaviour,
        NewBehaviour,
    }

    /// <summary>One run of the target inside its own scope.</summary>
    private sealed record SingleRun(FuzzRunResult Result, Exception? Exception, CapturedAssertion? Assertion, string[] Codes)
    {
        /// <summary>The text that the determinism check compares: the result's digest, or the accepted failure's type and code.</summary>
        public string? Digest => Exception is null
            ? "ok:" + Result.Digest
            : string.Concat("ex:", Exception.GetType().FullName, ":", (StackSignature.Unwrap(Exception) as PowerSharpException)?.Code.Value);
    }

    /// <summary>
    /// The corpus with the seed selection of spec 36 section 6.7: an entry's weight grows with its position (recent entries are picked
    /// more often) and shrinks with the logarithm of its length (small entries are picked more often). Integer weights keep the choice
    /// identical on every platform.
    /// </summary>
    private sealed class WeightedCorpus(int capacity)
    {
        private readonly List<byte[]> _entries = [];
        private readonly List<long> _cumulative = [];

        public int Count => _entries.Count;

        public void Add(byte[] input)
        {
            if (_entries.Count >= capacity)
            {
                return;
            }

            long weight = ((long)_entries.Count + 1) * 64 / (1 + BitOperations.Log2((uint)input.Length + 1));
            _cumulative.Add((_cumulative.Count == 0 ? 0 : _cumulative[^1]) + Math.Max(weight, 1));
            _entries.Add(input);
        }

        public byte[] Pick(FuzzRandom random)
        {
            long point = random.Next(_cumulative[^1]);
            int index = _cumulative.BinarySearch(point);

            // BinarySearch gives the index of an equal value (the entry ends there, so the next entry owns the point) or the complement
            // of the first larger value (the entry that owns the point).
            index = index >= 0 ? index + 1 : ~index;
            return _entries[index];
        }

        public IReadOnlyList<ReadOnlyMemory<byte>> Snapshot()
        {
            return [.. _entries.Select(static entry => new ReadOnlyMemory<byte>(entry))];
        }
    }
}

/// <summary>A failed debug assertion that <see cref="AssertionCapture"/> recorded.</summary>
/// <param name="Message">The assertion message and its detail.</param>
/// <param name="StackTrace">The stack trace of the assertion.</param>
internal sealed record CapturedAssertion(string Message, string StackTrace);

/// <summary>
/// Turns a failed <see cref="Debug.Assert(bool)"/> into an observation. Debug and trace share their listeners, and a failed assertion goes to
/// <see cref="TraceListener.Fail(string, string)"/> of each; the listener that this class puts first records the first assertion of the current
/// run on the thread and throws, so the run ends instead of the process (the default listener would end it). The record survives a library
/// <c>catch</c> that swallows the exception.
/// </summary>
internal static class AssertionCapture
{
    [ThreadStatic]
    private static CapturedAssertion? s_assertion;

    private static int s_installed;

    /// <summary>Installs the listener once per process, as the first listener.</summary>
    public static void EnsureInstalled()
    {
        if (Interlocked.Exchange(ref s_installed, 1) == 0)
        {
            Trace.Listeners.Insert(0, new CapturingListener());
        }
    }

    /// <summary>Forgets the assertion of the previous run on this thread.</summary>
    public static void Reset()
    {
        s_assertion = null;
    }

    /// <summary>Returns and forgets the assertion of the current run on this thread.</summary>
    /// <returns>The assertion, or <see langword="null"/>.</returns>
    public static CapturedAssertion? Take()
    {
        CapturedAssertion? assertion = s_assertion;
        s_assertion = null;
        return assertion;
    }

    private sealed class CapturingListener : TraceListener
    {
        public CapturingListener()
            : base("PowerSharp.Fuzz.Assertions")
        {
        }

        public override void Fail(string? message)
        {
            Fail(message, null);
        }

        public override void Fail(string? message, string? detailMessage)
        {
            string text = string.IsNullOrEmpty(detailMessage) ? message ?? string.Empty : string.Concat(message, " ", detailMessage);
            s_assertion ??= new CapturedAssertion(text, new StackTrace(1, fNeedFileInfo: false).ToString());
            throw new DebugAssertionFailedException(text);
        }

        public override void Write(string? message)
        {
            // Trace output is not an observation.
        }

        public override void WriteLine(string? message)
        {
            // Trace output is not an observation.
        }
    }

    /// <summary>The exception that unwinds a run after a failed assertion; the engine reports the assertion, not this exception.</summary>
    private sealed class DebugAssertionFailedException(string message) : Exception(message);
}
