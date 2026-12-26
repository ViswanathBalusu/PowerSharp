// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Fuzz.Seeds;

namespace PowerSharp.Fuzz.Campaign;

/// <summary>
/// The settings of a long campaign over many targets, such as the nightly run (T36.23.01, FR-TST-240). The command line <c>campaign</c> fills
/// them from its options.
/// </summary>
public sealed class CampaignSettings
{
    /// <summary>The total time of a nightly campaign: the four hours of FR-TST-240.</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(4);

    /// <summary>The window in which a finding counts as recent for <see cref="CampaignPlanner"/> by default.</summary>
    public static readonly TimeSpan DefaultRecentWindow = TimeSpan.FromDays(14);

    private readonly TimeSpan _duration = DefaultDuration;
    private readonly TimeSpan _recentWindow = DefaultRecentWindow;
    private readonly int _maxInputLength = FuzzCampaignOptions.DefaultMaxInputLength;
    private readonly int _maxCorpusSize = FuzzCampaignOptions.DefaultMaxCorpusSize;

    /// <summary>Gets the folder of the evolved corpora, <c>&lt;corpus root&gt;/&lt;target&gt;/&lt;hash&gt;.bin</c>, and of the campaign state; the run restores from it and saves to it.</summary>
    public required string CorpusRoot { get; init; }

    /// <summary>Gets the folder of the committed seed corpora (<c>fuzz/seeds</c>), or <see langword="null"/> for the built-in seeds only.</summary>
    public string? SeedsRoot { get; init; }

    /// <summary>Gets the finding store root, or <see langword="null"/> to report findings without storing them.</summary>
    public string? FindingsRoot { get; init; }

    /// <summary>Gets the names of the targets to run, or empty for every registered target.</summary>
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>Gets the seed of the random generator; a nightly run changes it every night so that the mutations differ.</summary>
    public long Seed { get; init; } = Program.DefaultSeed;

    /// <summary>Gets the total time that the campaign spreads over its targets; unspent time of a target goes to the targets after it.</summary>
    public TimeSpan Duration
    {
        get => _duration;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            _duration = value;
        }
    }

    /// <summary>Gets the longest input in bytes.</summary>
    public int MaxInputLength
    {
        get => _maxInputLength;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxInputLength = value;
        }
    }

    /// <summary>Gets the most inputs that a target's corpus keeps; the evolved corpus on disk never has more.</summary>
    public int MaxCorpusSize
    {
        get => _maxCorpusSize;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxCorpusSize = value;
        }
    }

    /// <summary>Gets how long a finding counts as recent when the time is weighted: only findings made within it raise a target's share.</summary>
    public TimeSpan RecentWindow
    {
        get => _recentWindow;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            _recentWindow = value;
        }
    }

    /// <summary>Gets a value indicating whether each finding is minimized before it is stored; the campaign minimizes by default.</summary>
    public bool Minimize { get; init; } = true;

    /// <summary>Gets the most runs of the target per minimized finding.</summary>
    public int MinimizeBudget { get; init; } = MinimizerOptions.DefaultMaxExecutions;

    /// <summary>Gets the longest time per minimized finding, or <see cref="Timeout.InfiniteTimeSpan"/> for no limit.</summary>
    public TimeSpan MinimizeDuration { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Gets the worker processes that run the inputs (FR-TST-217), or <see langword="null"/> to run them in this process.</summary>
    public Workers.WorkerOptions? Workers { get; init; }

    /// <summary>Gets the clock of the campaign's times and of the targets' time slices.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;
}

/// <summary>
/// How a campaign spreads its time over the targets (FR-TST-240). A target's weight is its size units times one plus its recent findings:
/// the size units are one plus the base-2 logarithm of the number of its inputs (built-in seeds, committed seeds and the evolved corpus),
/// because a parser that has grown a large set of distinct behaviours has more to explore; a target with findings in the recent window gets
/// proportionally more time (at most <see cref="MaxFindingBoost"/> findings count), because a place where bugs were found tends to have more.
/// Every weight is at least a quarter of the mean weight, so no target is starved.
/// </summary>
/// <remarks>
/// The plan is dynamic: each target gets its weight's share of the time that is left, in name order. A target that stops early (its finding
/// limit) leaves its time to the targets after it, so the campaign uses the whole budget unless every remaining target stops early. The
/// calculation uses integers only.
/// </remarks>
public static class CampaignPlanner
{
    /// <summary>The most recent findings of a target that raise its weight.</summary>
    public const int MaxFindingBoost = 8;

    /// <summary>The floor of a weight, as a divisor of the mean weight.</summary>
    public const int FloorDivisor = 4;

    /// <summary>Gets the size units of a target.</summary>
    /// <param name="inputCount">The number of its seeds and stored corpus inputs.</param>
    /// <returns>One plus the base-2 logarithm of one plus the count.</returns>
    public static int SizeUnits(int inputCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inputCount);
        return 1 + BitOperations.Log2((uint)inputCount + 1);
    }

    /// <summary>Gets the raw weight of a target, before the floor.</summary>
    /// <param name="inputCount">The number of its seeds and stored corpus inputs.</param>
    /// <param name="recentFindings">The findings made in the recent window.</param>
    /// <returns>The size units times one plus the (capped) recent findings.</returns>
    public static long RawWeight(int inputCount, int recentFindings)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(recentFindings);
        return (long)SizeUnits(inputCount) * (1 + Math.Min(recentFindings, MaxFindingBoost));
    }

    /// <summary>Applies the floor: no weight is below a quarter of the mean.</summary>
    /// <param name="raw">The raw weights.</param>
    /// <returns>The weights to plan with, in the same order.</returns>
    public static long[] Weights(IReadOnlyList<long> raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        if (raw.Count == 0)
        {
            return [];
        }

        long floor = Math.Max(1, raw.Sum() / raw.Count / FloorDivisor);
        return [.. raw.Select(weight => Math.Max(weight, floor))];
    }

    /// <summary>Gets the time slice of the next target.</summary>
    /// <param name="remaining">The time left for this target and the ones after it.</param>
    /// <param name="weight">The weight of this target.</param>
    /// <param name="remainingWeight">The sum of the weights of this target and the ones after it.</param>
    /// <returns>The share of <paramref name="remaining"/> that is <paramref name="weight"/> of <paramref name="remainingWeight"/>, rounded down to a millisecond.</returns>
    public static TimeSpan Slice(TimeSpan remaining, long weight, long remainingWeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(remaining.Ticks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weight);
        ArgumentOutOfRangeException.ThrowIfLessThan(remainingWeight, weight);
        long milliseconds = (long)((Int128)(remaining.Ticks / TimeSpan.TicksPerMillisecond) * weight / remainingWeight);
        return TimeSpan.FromMilliseconds(milliseconds);
    }
}

/// <summary>
/// The nightly campaign (T36.23.01, FR-TST-240, NFR-TST-006): spreads a time budget of at least four hours over the registered targets
/// weighted by recent findings and size (<see cref="CampaignPlanner"/>), restores each target's evolved corpus before its slice and saves it
/// after (<see cref="CampaignCorpus"/>), minimizes and stores the findings, and records the executions per second of each target
/// (<see cref="CampaignReport"/>).
/// </summary>
/// <remarks>
/// <para>
/// A target runs on the engine with the built-in seeds, the committed seeds of <see cref="CampaignSettings.SeedsRoot"/> and the evolved
/// corpus, in that order. What the corpus saves is what the target found beyond its seeds: the inputs of the final corpus that are not a
/// seed. So the corpus folder holds exactly the evolved inputs, is bounded by <see cref="CampaignSettings.MaxCorpusSize"/> and does not copy
/// the committed seeds.
/// </para>
/// <para>
/// The corpus and the state are saved after every target, so a campaign that is cancelled or whose machine is lost keeps what the finished
/// targets learned. The campaign runs the targets one after the other; it does not use more than one core of the runner for the fuzzer
/// itself (a worker process runs the inputs, FR-TST-217).
/// </para>
/// </remarks>
public sealed class CampaignRunner
{
    private readonly IFuzzEngine _engine;
    private readonly TargetRegistry _registry;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="registry">The registered targets.</param>
    public CampaignRunner(IFuzzEngine engine, TargetRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(registry);
        _engine = engine;
        _registry = registry;
    }

    /// <summary>Runs the campaign.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="log">Receives one line per target, or <see langword="null"/>.</param>
    /// <param name="cancellation">Stops the campaign: the target that runs stops, saves, and the rest are skipped.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentException">A named target is not registered, or the registry has no target.</exception>
    public CampaignReport Run(CampaignSettings settings, TextWriter? log = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        List<IFuzzTarget> targets = SelectTargets(settings);
        TimeProvider clock = settings.TimeProvider;
        DateTimeOffset started = clock.GetUtcNow();
        long startedStamp = clock.GetTimestamp();

        var state = CampaignState.Load(settings.CorpusRoot);
        FindingStore? store = settings.FindingsRoot is null ? null : new FindingStore(settings.FindingsRoot);

        // The inputs of each target: the built-in and committed seeds, then the evolved corpus.
        List<PreparedTarget> prepared = [];
        foreach (IFuzzTarget target in targets)
        {
            prepared.Add(Prepare(target, settings, state, started));
        }

        long[] weights = CampaignPlanner.Weights([.. prepared.Select(static item => item.RawWeight)]);
        long remainingWeight = weights.Sum();
        TimeSpan remaining = settings.Duration;
        List<CampaignTargetReport> reports = [];
        bool cancelled = false;

        for (int i = 0; i < prepared.Count; i++)
        {
            PreparedTarget item = prepared[i];
            if (cancellation.IsCancellationRequested)
            {
                cancelled = true;
                reports.Add(item.Skipped(weights[i], "cancelled before it started"));
                continue;
            }

            TimeSpan slice = CampaignPlanner.Slice(remaining, weights[i], remainingWeight);
            remainingWeight -= weights[i];
            if (slice <= TimeSpan.Zero)
            {
                reports.Add(item.Skipped(weights[i], "no time left"));
                continue;
            }

            CampaignTargetReport report = RunTarget(item, weights[i], slice, settings, state, store, cancellation);
            reports.Add(report);
            remaining -= report.Elapsed < slice ? report.Elapsed : slice;
            log?.WriteLine(report.ToLogLine());
            if (report.StopReason == CampaignStopReason.Cancelled)
            {
                cancelled = true;
            }
        }

        TimeSpan elapsed = clock.GetElapsedTime(startedStamp);
        return new CampaignReport(
            _engine.Name,
            _engine.Version,
            settings.Seed,
            settings.Duration,
            started,
            started + elapsed,
            elapsed,
            cancelled,
            reports);
    }

    private static string DescribeRestoreProblem(CorpusRestore restore)
    {
        return restore.Skipped == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{restore.Skipped} corpus files skipped (too large)");
    }

    private List<IFuzzTarget> SelectTargets(CampaignSettings settings)
    {
        List<IFuzzTarget> targets = [];
        if (settings.Targets.Count == 0)
        {
            targets.AddRange(_registry.Targets);
        }
        else
        {
            foreach (string name in settings.Targets.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                if (!_registry.TryGet(name, out IFuzzTarget? target))
                {
                    throw new ArgumentException($"Unknown target '{name}'.", nameof(settings));
                }

                targets.Add(target);
            }
        }

        if (targets.Count == 0)
        {
            throw new ArgumentException("There is no target to run.", nameof(settings));
        }

        return targets;
    }

    private static PreparedTarget Prepare(IFuzzTarget target, CampaignSettings settings, CampaignState state, DateTimeOffset now)
    {
        IFuzzTarget seeded = target;
        if (settings.SeedsRoot is not null)
        {
            // A committed seed that is too large is a corrupt seed folder: the campaign fails, as `run --seeds` does.
            IReadOnlyList<ReadOnlyMemory<byte>> files = SeedCorpus.Load(SeedCorpus.GetDirectory(settings.SeedsRoot, target.Name));
            seeded = files.Count == 0 ? target : new SeededTarget(target, files);
        }

        HashSet<string> seedHashes = new(StringComparer.Ordinal);
        foreach (ReadOnlyMemory<byte> seed in seeded.Seeds)
        {
            _ = seedHashes.Add(SeedCorpus.HashOf(Cut(seed.Span, Math.Max(settings.MaxInputLength, target.RequiredInputLength))));
        }

        CorpusRestore restore = CampaignCorpus.Restore(settings.CorpusRoot, target.Name);
        IFuzzTarget runnable = restore.Inputs.Count == 0 ? seeded : new SeededTarget(seeded, restore.Inputs);
        int inputCount = runnable.Seeds.Count;
        int recent = state.RecentFindings(target.Name, now, settings.RecentWindow);
        return new PreparedTarget(target, runnable, seedHashes, restore, inputCount, recent, CampaignPlanner.RawWeight(inputCount, recent));
    }

    private static ReadOnlySpan<byte> Cut(ReadOnlySpan<byte> input, int maxLength)
    {
        return input[..Math.Min(input.Length, maxLength)];
    }

    private CampaignTargetReport RunTarget(
        PreparedTarget item,
        long weight,
        TimeSpan slice,
        CampaignSettings settings,
        CampaignState state,
        FindingStore? store,
        CancellationToken cancellation)
    {
        var options = new FuzzCampaignOptions
        {
            Seed = settings.Seed,
            MaxInputs = long.MaxValue,
            MaxDuration = slice,
            MaxInputLength = settings.MaxInputLength,
            MaxCorpusSize = settings.MaxCorpusSize,
            TimeProvider = settings.TimeProvider,
            Workers = settings.Workers,
        };
        FuzzCampaignResult result = _engine.Run(item.Runnable, options, cancellation);

        // The evolved part of the corpus: what is not a seed. It is saved before the findings are processed, so a failure in the
        // minimizer or the store does not lose what the target learned.
        List<ReadOnlyMemory<byte>> evolved = [.. result.Corpus.Where(input => !item.SeedHashes.Contains(SeedCorpus.HashOf(input.Span)))];
        CorpusSave save = CampaignCorpus.Save(settings.CorpusRoot, item.Target.Name, evolved, settings.MaxCorpusSize);

        int newFindings = 0;
        DateTimeOffset now = settings.TimeProvider.GetUtcNow();
        foreach (Finding found in result.Findings)
        {
            Finding finding = settings.Minimize ? MinimizeFinding(item.Target, found, settings, cancellation) : found;
            if (store is null || store.Add(finding).Action == FindingStoreAction.Created)
            {
                newFindings++;
            }

            state.AddFinding(item.Target.Name, now);
        }

        state.Save(settings.CorpusRoot, now, settings.RecentWindow);
        string note = DescribeRestoreProblem(item.Restore);
        return new CampaignTargetReport(
            item.Target.Name,
            item.Target.InputFormat,
            weight,
            item.RecentFindings,
            slice,
            result,
            item.Restore.Inputs.Count,
            save,
            newFindings,
            note);
    }

    private static Finding MinimizeFinding(IFuzzTarget target, Finding finding, CampaignSettings settings, CancellationToken cancellation)
    {
        if (settings.Workers is null && Minimizer.RequiresWorkers(finding.Kind))
        {
            // A crash or a hang cannot be minimized in this process; the finding is stored as found.
            return finding;
        }

        var options = new MinimizerOptions
        {
            MaxExecutions = settings.MinimizeBudget,
            MaxDuration = settings.MinimizeDuration,
            Workers = settings.Workers,
        };
        MinimizationResult result = Minimizer.Minimize(target, finding, options, cancellation);
        return result.Reproduced ? result.ApplyTo(finding) : finding;
    }

    private sealed record PreparedTarget(
        IFuzzTarget Target,
        IFuzzTarget Runnable,
        HashSet<string> SeedHashes,
        CorpusRestore Restore,
        int InputCount,
        int RecentFindings,
        long RawWeight)
    {
        public CampaignTargetReport Skipped(long weight, string reason)
        {
            return CampaignTargetReport.NotRun(Target.Name, Target.InputFormat, weight, RecentFindings, Restore.Inputs.Count, reason);
        }
    }
}
