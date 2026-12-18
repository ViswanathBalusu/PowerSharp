// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Threading;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx;

/// <summary>A repair that the reader performed, one per (code, part) (spec 21 section 6.10, FR-PPTX-240).</summary>
public sealed class LoadRepair
{
    internal LoadRepair(DiagnosticCode code, string name, DiagnosticSeverity severity, string partName, string description, bool strictFails, int occurrences)
    {
        Code = code;
        Name = name;
        Severity = severity;
        PartName = partName;
        Description = description;
        StrictFails = strictFails;
        Occurrences = occurrences;
    }

    /// <summary>Gets the code of the diagnostic that reports the repair, for example <c>PS2104</c>.</summary>
    public DiagnosticCode Code { get; }

    /// <summary>Gets the name of the diagnostic, for example <c>RelationshipTargetMissing</c>.</summary>
    public string Name { get; }

    /// <summary>Gets the default severity of the diagnostic.</summary>
    public DiagnosticSeverity Severity { get; }

    /// <summary>Gets the name of the part that was repaired.</summary>
    public string PartName { get; }

    /// <summary>Gets what the reader did, as the catalog of spec 21 section 6.10 words it.</summary>
    public string Description { get; }

    /// <summary>Gets a value indicating whether <c>RepairPolicy.Strict</c> refuses this repair, that is, whether a strict load of the file throws instead.</summary>
    public bool StrictFails { get; }

    /// <summary>Gets how many times the repair occurred in the part, the first one included; only the first is reported as a diagnostic.</summary>
    public int Occurrences { get; }
}

/// <summary>The kinds of content that the reader keeps without modelling it, which <see cref="LoadReport.Preserved"/> counts (spec 21 section 5.7).</summary>
public enum PreservedContentKind
{
    /// <summary>A whole part that no handler models: an unknown part with its relationships, or a part that a handler leaves raw.</summary>
    Part = 0,

    /// <summary>An element of a known part that has no registered handler, or an element in a namespace that is not understood.</summary>
    Element = 1,

    /// <summary>An attribute of a known element that the model does not read.</summary>
    Attribute = 2,

    /// <summary>An <c>extLst</c> extension that the extension table does not hand to an owner.</summary>
    Extension = 3,

    /// <summary>An <c>mc:AlternateContent</c> block that is kept for writing back.</summary>
    AlternateContent = 4,
}

/// <summary>How much content of one kind the reader preserved.</summary>
public sealed class PreservedCount
{
    internal PreservedCount(PreservedContentKind kind, int count)
    {
        Kind = kind;
        Count = count;
    }

    /// <summary>Gets the kind of the preserved content.</summary>
    public PreservedContentKind Kind { get; }

    /// <summary>Gets how many items of the kind were preserved; at least one.</summary>
    public int Count { get; }
}

/// <summary>A part that is parsed when somebody first asks for it (FR-PPTX-029), and whether that has happened.</summary>
public sealed class LazyPartStatus
{
    internal LazyPartStatus(string partName, string kind, bool isParsed)
    {
        PartName = partName;
        Kind = kind;
        IsParsed = isParsed;
    }

    /// <summary>Gets the name of the part.</summary>
    public string PartName { get; }

    /// <summary>Gets the kind of the part, for example <c>Chart</c>.</summary>
    public string Kind { get; }

    /// <summary>Gets a value indicating whether the part was parsed when the report was made.</summary>
    public bool IsParsed { get; }
}

/// <summary>The time that one stage of the load took.</summary>
public sealed class StageTiming
{
    internal StageTiming(string stage, TimeSpan elapsed)
    {
        Stage = stage;
        Elapsed = elapsed;
    }

    /// <summary>Gets the name of the stage; see the constants of the loader for the names (<c>container</c>, <c>graph</c>, <c>dispatch</c>, <c>parse</c>, <c>repair</c> and <c>model</c>).</summary>
    public string Stage { get; }

    /// <summary>Gets the time that the stage took, summed over its runs.</summary>
    public TimeSpan Elapsed { get; }
}

/// <summary>
/// What a load of a presentation did besides building the model (spec 21 FR-PPTX-242): the repairs that it performed, how much content it preserved,
/// the parts that it left to be parsed on demand, how long each stage took, and the conversion report of the load-side approximations of the binary and
/// OpenDocument readers (decision D-154). <see cref="Presentation.LoadReport"/> returns it; the CLI <c>validate</c> command and <c>DeckView</c> read it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Repairs.</b> One entry per (code, part), in the order in which they first occurred. The report of a load that used <c>RepairPolicy.Repair</c> says
/// through <see cref="LoadRepair.StrictFails"/> which repairs a strict load would have refused; <see cref="StrictViolations"/> counts them.
/// </para>
/// <para>
/// <b>Not deterministic.</b> <see cref="Timings"/> and <see cref="ParsedLazyPartCount"/> depend on the machine and on what has been accessed since the load; a
/// report is for inspection and is never written to a file. Everything else is a function of the input.
/// </para>
/// <para>A report is immutable. A presentation that was made in memory, or loaded by a reader that does not report, has <see cref="Empty"/>.</para>
/// </remarks>
public sealed class LoadReport
{
    private static readonly ConversionReport s_noConversion = new(DocumentFormat.Unknown, DocumentFormat.Unknown, []);

    private readonly ReadOnlyCollection<LoadRepair> _repairs;
    private readonly ReadOnlyCollection<PreservedCount> _preserved;
    private readonly ReadOnlyCollection<LazyPartStatus> _lazyParts;
    private readonly ReadOnlyCollection<StageTiming> _timings;

    internal LoadReport(
        ConversionReport conversion,
        ImmutableArray<LoadRepair> repairs,
        ImmutableArray<PreservedCount> preserved,
        ImmutableArray<LazyPartStatus> lazyParts,
        ImmutableArray<StageTiming> timings)
    {
        Conversion = conversion;
        _repairs = new ReadOnlyCollection<LoadRepair>(repairs.IsDefault ? [] : repairs);
        _preserved = new ReadOnlyCollection<PreservedCount>(preserved.IsDefault ? [] : preserved);
        _lazyParts = new ReadOnlyCollection<LazyPartStatus>(lazyParts.IsDefault ? [] : lazyParts);
        _timings = new ReadOnlyCollection<StageTiming>(timings.IsDefault ? [] : timings);
    }

    /// <summary>Gets the report of a load that recorded nothing: no repairs, nothing preserved, no lazy parts, no timings and no conversion losses.</summary>
    public static LoadReport Empty { get; } = new(s_noConversion, [], [], [], []);

    /// <summary>
    /// Gets the load-side conversion report (spec 22 IR-PPT-004, IR-ODP-004): the records of a binary or OpenDocument source that the model cannot hold and the
    /// approximations that the reader applied. Empty (no losses) for a PPTX load and when the reader was not asked to report. Never <see langword="null"/>.
    /// </summary>
    public ConversionReport Conversion { get; }

    /// <summary>Gets the repairs, one per (code, part), in the order in which they first occurred.</summary>
    public IReadOnlyList<LoadRepair> Repairs => _repairs;

    /// <summary>Gets how much content of each kind was preserved, for the kinds of which at least one item was, in the order of <see cref="PreservedContentKind"/>.</summary>
    public IReadOnlyList<PreservedCount> Preserved => _preserved;

    /// <summary>Gets the parts that the load left to be parsed on first access, in the order in which the loader attached them.</summary>
    public IReadOnlyList<LazyPartStatus> LazyParts => _lazyParts;

    /// <summary>Gets the time of each stage, in the order in which the stages first ran.</summary>
    public IReadOnlyList<StageTiming> Timings => _timings;

    /// <summary>Gets the time of all stages together.</summary>
    public TimeSpan TotalElapsed
    {
        get
        {
            TimeSpan total = TimeSpan.Zero;
            foreach (StageTiming timing in _timings)
            {
                total += timing.Elapsed;
            }

            return total;
        }
    }

    /// <summary>Gets how many of <see cref="LazyParts"/> were parsed when the report was made.</summary>
    public int ParsedLazyPartCount
    {
        get
        {
            int parsed = 0;
            foreach (LazyPartStatus part in _lazyParts)
            {
                if (part.IsParsed)
                {
                    parsed++;
                }
            }

            return parsed;
        }
    }

    /// <summary>Gets how many of <see cref="Repairs"/> a load with <c>RepairPolicy.Strict</c> would have refused.</summary>
    public int StrictViolations
    {
        get
        {
            int violations = 0;
            foreach (LoadRepair repair in _repairs)
            {
                if (repair.StrictFails)
                {
                    violations++;
                }
            }

            return violations;
        }
    }

    /// <summary>Gets how many items of a kind were preserved.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The count; zero when nothing of the kind was preserved.</returns>
    public int GetPreservedCount(PreservedContentKind kind)
    {
        foreach (PreservedCount entry in _preserved)
        {
            if (entry.Kind == kind)
            {
                return entry.Count;
            }
        }

        return 0;
    }

    /// <summary>Gets the time that a stage took.</summary>
    /// <param name="stage">The name of the stage, compared ordinally.</param>
    /// <returns>The elapsed time; zero when the stage did not run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stage"/> is <see langword="null"/>.</exception>
    public TimeSpan GetElapsed(string stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        foreach (StageTiming timing in _timings)
        {
            if (string.Equals(timing.Stage, stage, StringComparison.Ordinal))
            {
                return timing.Elapsed;
            }
        }

        return TimeSpan.Zero;
    }

    /// <summary>Makes the report that has the same repairs, counts, lazy parts and timings and another conversion report.</summary>
    /// <param name="conversion">The conversion report.</param>
    /// <returns>The new report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="conversion"/> is <see langword="null"/>.</exception>
    internal LoadReport WithConversion(ConversionReport conversion)
    {
        ArgumentNullException.ThrowIfNull(conversion);
        return new LoadReport(conversion, [.. _repairs], [.. _preserved], [.. _lazyParts], [.. _timings]);
    }
}

/// <summary>The names of the stages of a PPTX load that <see cref="LoadReport.Timings"/> reports (spec 21 section 3.2).</summary>
internal static class LoadStages
{
    /// <summary>Opening the container, reading the content types and the package relationships (steps 1 and 2).</summary>
    public const string Container = "container";

    /// <summary>Building the part graph (step 3).</summary>
    public const string Graph = "graph";

    /// <summary>Dispatching the parts and registering the binary and lazy ones (step 4).</summary>
    public const string Dispatch = "dispatch";

    /// <summary>Parsing the XML parts (step 5).</summary>
    public const string Parse = "parse";

    /// <summary>Running the cross-part and document-model repairs (step 6).</summary>
    public const string Repair = "repair";

    /// <summary>Recording the source parts and content hashes (step 7) and finishing the model.</summary>
    public const string Model = "model";
}

/// <summary>
/// Collects what <see cref="LoadReport"/> reports while a PPTX load runs: the repairs (through the <see cref="RepairLog"/> of the load), the preserved
/// counts, the lazy parts (through the <see cref="LazyPartRegistry"/>) and the time of each stage. <see cref="Build"/> makes the immutable report.
/// </summary>
/// <remarks>The builder is thread-safe; the report that <see cref="Build"/> makes is a snapshot, and the builder can go on collecting afterwards.</remarks>
internal sealed class LoadReportBuilder
{
    private static readonly PreservedContentKind[] s_kinds = Enum.GetValues<PreservedContentKind>();

    private readonly Lock _gate = new();
    private readonly RepairLog _repairs;
    private readonly LazyPartRegistry? _lazyParts;
    private readonly TimeProvider _time;
    private readonly int[] _preserved = new int[s_kinds.Length];
    private readonly List<string> _stageNames = [];
    private readonly Dictionary<string, TimeSpan> _stageTimes = new(StringComparer.Ordinal);

    /// <summary>Initializes a builder for one load.</summary>
    /// <param name="repairs">The repair log of the load.</param>
    /// <param name="lazyParts">The lazy-part registry of the load, or <see langword="null"/> for a load without lazy parts.</param>
    /// <param name="time">The clock of the stage timings, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="repairs"/> is <see langword="null"/>.</exception>
    public LoadReportBuilder(RepairLog repairs, LazyPartRegistry? lazyParts = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(repairs);
        _repairs = repairs;
        _lazyParts = lazyParts;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Gets the repair log that the reader reports repairs to.</summary>
    public RepairLog Repairs => _repairs;

    /// <summary>Counts preserved content.</summary>
    /// <param name="kind">The kind of the content.</param>
    /// <param name="count">How many items were preserved; at least one.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member of <see cref="PreservedContentKind"/>, or <paramref name="count"/> is below one.</exception>
    public void AddPreserved(PreservedContentKind kind, int count = 1)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a kind of preserved content.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        lock (_gate)
        {
            _preserved[(int)kind] = checked(_preserved[(int)kind] + count);
        }
    }

    /// <summary>Starts timing a stage; dispose the result to stop. A stage that runs several times is summed.</summary>
    /// <param name="stage">The name of the stage, one of <see cref="LoadStages"/>.</param>
    /// <returns>The running timer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stage"/> is <see langword="null"/>.</exception>
    public StageTimer Time(string stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        return new StageTimer(this, stage, _time.GetTimestamp());
    }

    /// <summary>Adds the time of a stage that was measured elsewhere.</summary>
    /// <param name="stage">The name of the stage.</param>
    /// <param name="elapsed">The time, not negative.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="elapsed"/> is negative.</exception>
    public void AddElapsed(string stage, TimeSpan elapsed)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        lock (_gate)
        {
            if (_stageTimes.TryGetValue(stage, out TimeSpan before))
            {
                _stageTimes[stage] = before + elapsed;
            }
            else
            {
                _stageNames.Add(stage);
                _stageTimes.Add(stage, elapsed);
            }
        }
    }

    /// <summary>Makes the report of what was collected so far.</summary>
    /// <param name="conversion">The load-side conversion report of the reader, or <see langword="null"/> for none.</param>
    /// <returns>The report.</returns>
    public LoadReport Build(ConversionReport? conversion = null)
    {
        ImmutableArray<PreservedCount>.Builder preserved = ImmutableArray.CreateBuilder<PreservedCount>();
        ImmutableArray<StageTiming>.Builder timings = ImmutableArray.CreateBuilder<StageTiming>();
        lock (_gate)
        {
            foreach (PreservedContentKind kind in s_kinds)
            {
                if (_preserved[(int)kind] > 0)
                {
                    preserved.Add(new PreservedCount(kind, _preserved[(int)kind]));
                }
            }

            foreach (string stage in _stageNames)
            {
                timings.Add(new StageTiming(stage, _stageTimes[stage]));
            }
        }

        ImmutableArray<LazyPartStatus>.Builder lazy = ImmutableArray.CreateBuilder<LazyPartStatus>();
        if (_lazyParts is not null)
        {
            foreach (LazyPart part in _lazyParts.Parts)
            {
                lazy.Add(new LazyPartStatus(part.Name.Value, part.Kind.ToString(), part.IsParsed));
            }
        }

        return new LoadReport(conversion ?? LoadReport.Empty.Conversion, _repairs.Snapshot(), preserved.ToImmutable(), lazy.ToImmutable(), timings.ToImmutable());
    }

    /// <summary>A running stage timer; <see cref="Dispose"/> adds the time since it started to the builder.</summary>
    internal readonly struct StageTimer : IDisposable
    {
        private readonly LoadReportBuilder _owner;
        private readonly string _stage;
        private readonly long _start;

        internal StageTimer(LoadReportBuilder owner, string stage, long start)
        {
            _owner = owner;
            _stage = stage;
            _start = start;
        }

        /// <summary>Stops the timer and adds the elapsed time to its stage.</summary>
        public void Dispose()
        {
            if (_owner is null)
            {
                return;
            }

            TimeSpan elapsed = _owner._time.GetElapsedTime(_start);
            _owner.AddElapsed(_stage, elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed);
        }
    }
}
