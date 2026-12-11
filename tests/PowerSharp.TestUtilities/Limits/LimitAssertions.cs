// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Testing.Limits;

/// <summary>
/// The limit test kit (TR-DIA-005, FR-DIA-138): it exceeds a resource limit by exactly one unit and asserts what spec 05 promises for
/// that case, so that every epic that enforces a limit tests it the same way. Other epics call <see cref="ExceedsBy"/> from their tests.
/// </summary>
/// <remarks>
/// <para>
/// The kit first measures what the operation needs. It runs the operation with every limit at the <see cref="LimitAssertionOptions.Baseline"/>
/// (the <c>Server</c> preset unless the test says otherwise) and then searches the smallest value of the limit under test at which the
/// operation still completes, by halving the range, so the answer does not depend on how the operation accounts for the limit. That
/// value is the observed need. The kit then runs the operation once more with the limit one unit below the need and asserts the outcome.
/// A test that already knows the need passes it as <see cref="LimitAssertionOptions.KnownNeed"/> and the kit makes only two further runs.
/// </para>
/// <para>
/// For the action <see cref="LimitAction.Fail"/> the assertions are: the operation throws <see cref="ResourceLimitExceededException"/>
/// and nothing else; the exception names the limit, carries the configured value (one below the need) and an observed value above it;
/// its code is PS0511, or PS0512 for <c>MaxDuration</c>; exactly one diagnostic with that code was delivered before the throw (FR-DIA-112)
/// and says the same as the exception (FR-DIA-114); no clamp diagnostic was delivered; and the scope of the operation was left clean
/// (no pooled buffer rented, no failed cleanup). For <see cref="LimitAction.Clamp"/> the operation completes, PS0510 is delivered for the
/// limit with the configured value and an observed value above it, and neither PS0511 nor PS0512 is delivered. A failed assertion
/// throws <see cref="AssertFailedException"/> whose message lists every broken expectation.
/// </para>
/// <para>
/// The operation gets a <see cref="LimitRun"/> for each run: the limits to use, a scope that owns them, the recording sink, and a
/// <see cref="TestClock"/> that stands for time (time limits are tested with the clock, never with real waiting). The operation must be
/// repeatable and must report through the diagnostics of the run, otherwise the diagnostic assertions cannot see it
/// (<see cref="LimitAssertionOptions.RequireDiagnostic"/>). The kit does not call <see cref="ResourceLimits.Validate"/>; an operation
/// that does so rejects a limit that is lowered below the limit it bounds, and the test then sets
/// <see cref="LimitAssertionOptions.AdjustDependentLimits"/>.
/// </para>
/// <para>
/// Every call records the limit as exercised; <see cref="Exercised"/> and <see cref="LimitCoverageReport"/> show which limits of spec 05
/// section 8.1 have no test yet.
/// </para>
/// </remarks>
public static class LimitAssertions
{
    private const int MaxListedFailures = 12;
    private const long DefaultDurationCeilingMilliseconds = 24L * 60 * 60 * 1000;

    private static readonly Lock s_gate = new();
    private static readonly HashSet<string> s_exercised = new(StringComparer.Ordinal);
    private static readonly MethodInfo s_memberwiseClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("object.MemberwiseClone was not found.");

    /// <summary>Gets the limits for which <see cref="ExceedsBy"/> or <see cref="ExceedsByAsync"/> completed successfully in this process, in catalog order.</summary>
    public static IReadOnlyList<LimitId> Exercised
    {
        get
        {
            lock (s_gate)
            {
                return [.. LimitIds.All.Where(id => s_exercised.Contains(id.Name))];
            }
        }
    }

    /// <summary>
    /// Runs an operation with a limit one unit below what the operation needs and asserts the action, the code and the properties of the
    /// exception and the diagnostics (TR-DIA-005); see the type remarks.
    /// </summary>
    /// <param name="limit">The limit under test, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="operation">The operation; it runs several times and must be repeatable.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>What was measured and observed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limit"/> is not the identifier of a limit.</exception>
    /// <exception cref="AssertFailedException">The operation does not behave as the limit requires.</exception>
    public static LimitExceedance ExceedsBy(LimitId limit, Action<LimitRun> operation, LimitAssertionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return ExceedsByAsync(
                limit,
                run =>
                {
                    operation(run);
                    return Task.CompletedTask;
                },
                options)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>Runs an asynchronous operation with a limit one unit below what it needs; see <see cref="ExceedsBy"/>.</summary>
    /// <param name="limit">The limit under test, one of the members of <see cref="LimitIds"/>.</param>
    /// <param name="operation">The operation; it runs several times and must be repeatable.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>What was measured and observed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limit"/> is not the identifier of a limit.</exception>
    /// <exception cref="AssertFailedException">The operation does not behave as the limit requires.</exception>
    public static async Task<LimitExceedance> ExceedsByAsync(LimitId limit, Func<LimitRun, Task> operation, LimitAssertionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        options ??= new LimitAssertionOptions();
        ResourceLimits baseline = options.Baseline ?? ResourceLimits.Server;
        _ = baseline.Get(limit);

        LimitAction action = options.Action ?? baseline.GetAction(limit);
        ResourceLimits start = baseline;
        if (options.Action is { } requested)
        {
            start = WithAction(baseline, limit, requested);
        }

        var search = new Search(limit, action, start, options, operation);
        long need = await search.FindNeedAsync().ConfigureAwait(false);
        Outcome below = await search.RunAtAsync(need - 1).ConfigureAwait(false);

        var failures = new List<string>();
        Verify(limit, action, below, options, failures);
        if (failures.Count > 0)
        {
            Assert.Fail(FormatFailures(limit, action, need, failures));
        }

        lock (s_gate)
        {
            s_exercised.Add(limit.Name);
        }

        long observed = below.Exception?.ObservedValue ?? below.ClampObserved ?? 0;
        return new LimitExceedance(limit, action, need, need - 1, observed, below.Exception, below.Sink.Diagnostics, search.Runs);
    }

    private static void Verify(LimitId limit, LimitAction action, Outcome outcome, LimitAssertionOptions options, List<string> failures)
    {
        bool isTime = limit == LimitIds.MaxDuration;
        long configured = outcome.Limits.Get(limit);
        string name = limit.Name;
        var failCode = DiagnosticCode.Parse(isTime ? "PS0512" : "PS0511");
        var clampCode = DiagnosticCode.Parse("PS0510");
        IReadOnlyList<Diagnostic> recorded = outcome.Sink.Diagnostics;
        Diagnostic[] failDiagnostics = [.. recorded.Where(d => d.Code == failCode && Mentions(d, name, isTime))];
        Diagnostic[] clampDiagnostics = [.. recorded.Where(d => d.Code == clampCode && Mentions(d, name, false))];

        if (action == LimitAction.Fail)
        {
            VerifyFail(outcome, options, failures, limit, configured, isTime, failCode, failDiagnostics);
            if (clampDiagnostics.Length > 0)
            {
                failures.Add("PS0510 was delivered for " + name + " although its action is Fail.");
            }
        }
        else
        {
            VerifyClamp(outcome, options, failures, limit, configured, clampCode, clampDiagnostics);
            if (failDiagnostics.Length > 0)
            {
                failures.Add(failCode.Value + " was delivered for " + name + " although its action is Clamp.");
            }
        }

        if (options.RequireCleanScope)
        {
            OperationScope scope = outcome.Scope;
            if (scope.LeakedBuffers.Count > 0)
            {
                failures.Add(Number(scope.LeakedBuffers.Count) + " pooled buffers were still rented when the operation ended (" + string.Join(", ", scope.LeakedBuffers.Select(static buffer => buffer.ElementType + " x " + Number(buffer.Bytes) + " bytes")) + ").");
            }

            if (scope.CleanupFailures.Count > 0)
            {
                failures.Add("the cleanup of the operation failed: " + string.Join("; ", scope.CleanupFailures.Select(Describe)) + ".");
            }
        }
    }

    private static void VerifyFail(
        Outcome outcome,
        LimitAssertionOptions options,
        List<string> failures,
        LimitId limit,
        long configured,
        bool isTime,
        DiagnosticCode failCode,
        Diagnostic[] failDiagnostics)
    {
        string name = limit.Name;
        if (outcome.Exception is not { } exception)
        {
            failures.Add("expected ResourceLimitExceededException but the operation " + (outcome.Thrown is null ? "completed." : "threw " + Describe(outcome.Thrown) + "."));
        }
        else
        {
            if (exception.LimitId != limit)
            {
                failures.Add("the exception names the limit " + exception.LimitId.Name + " instead of " + name + ".");
            }

            if (exception.ConfiguredValue != configured)
            {
                failures.Add("the exception carries the configured value " + Number(exception.ConfiguredValue) + " but the limit was set to " + Number(configured) + ".");
            }

            bool observedAbove = isTime ? exception.ObservedValue >= configured : exception.ObservedValue > configured;
            if (!observedAbove)
            {
                failures.Add("the exception carries the observed value " + Number(exception.ObservedValue) + ", which does not exceed the configured value " + Number(configured) + ".");
            }

            if (options.ExpectedObservedValue is { } expectedObserved && exception.ObservedValue != expectedObserved)
            {
                failures.Add("the exception carries the observed value " + Number(exception.ObservedValue) + " but " + Number(expectedObserved) + " was expected.");
            }

            if (exception.Code != failCode)
            {
                failures.Add("the exception carries the code " + exception.Code.Value + " instead of " + failCode.Value + ".");
            }

            if (options.ExpectedLocation is { } expectedLocation && !Equals(exception.Location, expectedLocation))
            {
                failures.Add("the exception is located at " + DescribeLocation(exception.Location) + " instead of " + DescribeLocation(expectedLocation) + ".");
            }

            if (outcome.Thrown is not null && !ReferenceEquals(outcome.Thrown, exception))
            {
                failures.Add("the operation threw " + Describe(outcome.Thrown) + " instead of the plain ResourceLimitExceededException.");
            }
        }

        if (!options.RequireDiagnostic)
        {
            return;
        }

        if (failDiagnostics.Length != 1)
        {
            failures.Add("expected exactly one " + failCode.Value + " diagnostic for " + name + " before the exception, but " + Number(failDiagnostics.Length) + " were delivered.");
            return;
        }

        Diagnostic diagnostic = failDiagnostics[0];
        if (diagnostic.Severity != DiagnosticSeverity.Error)
        {
            failures.Add("the " + failCode.Value + " diagnostic has the severity " + diagnostic.Severity + " instead of Error.");
        }

        if (outcome.Exception is { } thrown)
        {
            if (!string.Equals(diagnostic.Message, thrown.Message, StringComparison.Ordinal))
            {
                failures.Add("the diagnostic says \"" + diagnostic.Message + "\" but the exception says \"" + thrown.Message + "\" (FR-DIA-114).");
            }

            if (!isTime)
            {
                CheckArgument(diagnostic, "configured", Number(thrown.ConfiguredValue), failures);
                CheckArgument(diagnostic, "observed", Number(thrown.ObservedValue), failures);
            }

            if (!Equals(diagnostic.Location, thrown.Location))
            {
                failures.Add("the diagnostic is located at " + DescribeLocation(diagnostic.Location) + " but the exception at " + DescribeLocation(thrown.Location) + ".");
            }
        }
    }

    private static void VerifyClamp(
        Outcome outcome,
        LimitAssertionOptions options,
        List<string> failures,
        LimitId limit,
        long configured,
        DiagnosticCode clampCode,
        Diagnostic[] clampDiagnostics)
    {
        string name = limit.Name;
        if (outcome.Thrown is not null)
        {
            failures.Add("the operation must complete when the action of " + name + " is Clamp, but it threw " + Describe(outcome.Thrown) + ".");
        }

        if (clampDiagnostics.Length == 0)
        {
            if (options.RequireDiagnostic)
            {
                failures.Add("expected at least one " + clampCode.Value + " diagnostic for " + name + " but none was delivered.");
            }

            return;
        }

        foreach (Diagnostic diagnostic in clampDiagnostics)
        {
            if (diagnostic.Severity != DiagnosticSeverity.Warning)
            {
                failures.Add("a " + clampCode.Value + " diagnostic has the severity " + diagnostic.Severity + " instead of Warning.");
            }

            CheckArgument(diagnostic, "configured", Number(configured), failures);
            long? observed = ArgumentNumber(diagnostic, "observed");
            if (observed is not { } value || value <= configured)
            {
                failures.Add("a " + clampCode.Value + " diagnostic carries the observed value " + (observed is null ? "(missing)" : Number(observed.Value)) + ", which does not exceed " + Number(configured) + ".");
            }

            if (options.ExpectedLocation is { } expectedLocation && !Equals(diagnostic.Location, expectedLocation))
            {
                failures.Add("a " + clampCode.Value + " diagnostic is located at " + DescribeLocation(diagnostic.Location) + " instead of " + DescribeLocation(expectedLocation) + ".");
            }
        }

        if (options.ExpectedObservedValue is { } expectedObserved && ArgumentNumber(clampDiagnostics[0], "observed") != expectedObserved)
        {
            failures.Add("the first " + clampCode.Value + " diagnostic does not carry the observed value " + Number(expectedObserved) + ".");
        }
    }

    private static void CheckArgument(Diagnostic diagnostic, string argument, string expected, List<string> failures)
    {
        string? actual = ArgumentText(diagnostic, argument);
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
        {
            failures.Add("the " + diagnostic.Code.Value + " diagnostic carries " + argument + " = " + (actual is null ? "(missing)" : actual) + " instead of " + expected + ".");
        }
    }

    private static string? ArgumentText(Diagnostic diagnostic, string name)
    {
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            if (string.Equals(argument.Key, name, StringComparison.Ordinal))
            {
                return argument.Value;
            }
        }

        return null;
    }

    private static long? ArgumentNumber(Diagnostic diagnostic, string name)
    {
        return long.TryParse(ArgumentText(diagnostic, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : null;
    }

    /// <summary>Tells whether a limit diagnostic belongs to the limit under test: PS0511 and PS0510 name it, PS0512 has no limit argument.</summary>
    private static bool Mentions(Diagnostic diagnostic, string name, bool timeLimit)
    {
        return timeLimit || string.Equals(ArgumentText(diagnostic, "limit"), name, StringComparison.Ordinal);
    }

    private static string DescribeLocation(DiagnosticLocation? location)
    {
        return location is null ? "(no location)" : location.ToString() ?? "(location)";
    }

    private static string Describe(Exception exception)
    {
        return exception.GetType().Name + " (" + exception.Message + ")";
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string FormatFailures(LimitId limit, LimitAction action, long need, List<string> failures)
    {
        var message = new StringBuilder();
        message.Append(CultureInfo.InvariantCulture, $"Limit assertion failed for {limit.Name} (action {action}, observed need {need}, run with {need - 1}): {failures.Count} problems.");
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

    private static ResourceLimits WithAction(ResourceLimits baseline, LimitId limit, LimitAction action)
    {
        var overrides = new Dictionary<LimitId, LimitAction>(baseline.ActionOverrides) { [limit] = action };
        try
        {
            return baseline with { ActionOverrides = overrides };
        }
        catch (ArgumentException exception)
        {
            Assert.Fail("The action " + action + " cannot be tested for " + limit.Name + ": " + exception.Message);
            throw;
        }
    }

    /// <summary>Gives a copy of the limits with one limit set to a value in the unit of the limit (milliseconds for <c>MaxDuration</c>).</summary>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failed reflective set is reported as a test failure.")]
    internal static ResourceLimits WithLimit(ResourceLimits baseline, LimitId limit, long value, bool adjustDependents)
    {
        ResourceLimits result = Set(baseline, limit.Name, value);
        if (adjustDependents)
        {
            if (limit == LimitIds.MaxTotalUncompressedBytes)
            {
                result = Set(result, nameof(ResourceLimits.MaxEntryUncompressedBytes), Math.Min(result.MaxEntryUncompressedBytes, value));
            }

            if (limit == LimitIds.MaxTotalUncompressedBytes || limit == LimitIds.MaxEntryUncompressedBytes)
            {
                result = Set(result, nameof(ResourceLimits.MaxXmlPartBytes), Math.Min(result.MaxXmlPartBytes, result.MaxEntryUncompressedBytes));
            }
        }

        return result;
    }

    private static ResourceLimits Set(ResourceLimits source, string name, long value)
    {
        PropertyInfo property = typeof(ResourceLimits).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
            ?? throw new ArgumentException("'" + name + "' is not a property of ResourceLimits.", nameof(name));
        object converted;
        if (property.PropertyType == typeof(long))
        {
            converted = value;
        }
        else if (property.PropertyType == typeof(int))
        {
            converted = (int)Math.Clamp(value, int.MinValue, int.MaxValue);
        }
        else if (property.PropertyType == typeof(double))
        {
            converted = (double)value;
        }
        else if (property.PropertyType == typeof(TimeSpan?))
        {
            converted = TimeSpan.FromMilliseconds(Math.Min(value, (long)TimeSpan.MaxValue.TotalMilliseconds));
        }
        else
        {
            throw new NotSupportedException("The limit " + name + " has the type " + property.PropertyType.Name + ", which the limit test kit does not know.");
        }

        var clone = (ResourceLimits)s_memberwiseClone.Invoke(source, null)!;
        property.SetValue(clone, converted);
        return clone;
    }

    /// <summary>One run of the operation: the limits it got, what it threw, and what its scope and sink hold afterwards.</summary>
    private sealed class Outcome(long value, ResourceLimits limits, OperationScope scope, RecordingDiagnosticsSink sink, Exception? thrown)
    {
        public long Value { get; } = value;

        public ResourceLimits Limits { get; } = limits;

        public OperationScope Scope { get; } = scope;

        public RecordingDiagnosticsSink Sink { get; } = sink;

        public Exception? Thrown { get; } = thrown;

        public ResourceLimitExceededException? Exception => Thrown as ResourceLimitExceededException;

        public long? ClampObserved { get; init; }
    }

    /// <summary>The measurement of the need: runs the operation with different values of the limit and remembers each run.</summary>
    private sealed class Search(LimitId limit, LimitAction action, ResourceLimits start, LimitAssertionOptions options, Func<LimitRun, Task> operation)
    {
        private readonly Dictionary<long, Outcome> _outcomes = [];

        public int Runs { get; private set; }

        public async Task<long> FindNeedAsync()
        {
            long ceiling = Ceiling();
            if (options.KnownNeed is { } known)
            {
                if (known < 2)
                {
                    Assert.Fail("KnownNeed of " + limit.Name + " is " + Number(known) + ", but the kit needs an operation that requires at least 2 so that it can run with the value one below it (a limit must be positive).");
                }

                await RequirePassAsync(known, "KnownNeed").ConfigureAwait(false);
                return known;
            }

            await RequirePassAsync(ceiling, "the baseline").ConfigureAwait(false);
            if (await PassesAsync(1).ConfigureAwait(false))
            {
                Assert.Fail("The operation completes with " + limit.Name + " set to 1, the smallest value a limit can have, so the limit cannot be exceeded by one unit. Use an operation that needs more than 1.");
            }

            long low = 2;
            long high = ceiling;
            while (low < high)
            {
                long middle = low + ((high - low) / 2);
                if (await PassesAsync(middle).ConfigureAwait(false))
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return low;
        }

        public async Task<Outcome> RunAtAsync(long value)
        {
            if (_outcomes.TryGetValue(value, out Outcome? known))
            {
                return known;
            }

            ResourceLimits limits = WithLimit(start, limit, value, options.AdjustDependentLimits);
            var sink = new RecordingDiagnosticsSink();
            var clock = new TestClock();
            var scope = new OperationScope(limits, new DiagnosticsReporter(sink), null, clock, null, null, CancellationToken.None);
            var run = new LimitRun(limit, limits, scope, sink, clock);

            Exception? thrown = null;
            try
            {
                await operation(run).ConfigureAwait(false);
                scope.Complete();
            }
            catch (Exception exception) when (exception is not AssertFailedException)
            {
                thrown = exception;
                scope.Fail(exception);
            }
            finally
            {
                scope.Dispose();
            }

            Runs++;
            var outcome = new Outcome(value, limits, scope, sink, thrown) { ClampObserved = ClampObservation(sink) };
            _outcomes[value] = outcome;
            return outcome;
        }

        private long Ceiling()
        {
            long ceiling = options.SearchCeiling ?? start.Get(limit);
            if (options.SearchCeiling is null && limit == LimitIds.MaxDuration && ceiling == long.MaxValue)
            {
                ceiling = DefaultDurationCeilingMilliseconds;
            }

            return ceiling;
        }

        private async Task RequirePassAsync(long value, string what)
        {
            if (!await PassesAsync(value).ConfigureAwait(false))
            {
                Outcome outcome = _outcomes[value];
                Assert.Fail("The operation does not complete with " + limit.Name + " set to " + Number(value) + " (" + what + "): " + DescribeNonPass(outcome) + (what == "the baseline" ? " Raise LimitAssertionOptions.Baseline or SearchCeiling, or give KnownNeed." : string.Empty));
            }
        }

        /// <summary>Tells whether the operation completed without exceeding the limit; fails the test when it went wrong in another way.</summary>
        private async Task<bool> PassesAsync(long value)
        {
            Outcome outcome = await RunAtAsync(value).ConfigureAwait(false);
            if (outcome.Thrown is ResourceLimitExceededException exceeded)
            {
                if (exceeded.LimitId != limit)
                {
                    Assert.Fail("The operation exceeded the limit " + exceeded.LimitId.Name + " (" + exceeded.Message + ") while " + limit.Name + " was set to " + Number(value) + ". Raise that limit in LimitAssertionOptions.Baseline.");
                }

                return false;
            }

            if (outcome.Thrown is not null)
            {
                Assert.Fail("The operation threw " + Describe(outcome.Thrown) + " with " + limit.Name + " set to " + Number(value) + " instead of completing or exceeding the limit.");
            }

            return action == LimitAction.Fail || outcome.ClampObserved is null;
        }

        private static string DescribeNonPass(Outcome outcome)
        {
            return outcome.Thrown is { } thrown ? "it threw " + Describe(thrown) + "." : "it completed but reported PS0510 for the limit.";
        }

        private long? ClampObservation(RecordingDiagnosticsSink sink)
        {
            foreach (Diagnostic diagnostic in sink.With("PS0510"))
            {
                if (Mentions(diagnostic, limit.Name, false))
                {
                    return ArgumentNumber(diagnostic, "observed") ?? 0;
                }
            }

            return null;
        }
    }
}

/// <summary>What the operation under test gets for one run of <see cref="LimitAssertions.ExceedsBy"/>.</summary>
public sealed class LimitRun
{
    internal LimitRun(LimitId limit, ResourceLimits limits, OperationScope scope, RecordingDiagnosticsSink sink, TestClock clock)
    {
        Limit = limit;
        Limits = limits;
        Scope = scope;
        Sink = sink;
        Clock = clock;
    }

    /// <summary>Gets the limit under test.</summary>
    public LimitId Limit { get; }

    /// <summary>Gets the limits of the run: the baseline with the limit under test set to the value of this run.</summary>
    public ResourceLimits Limits { get; }

    /// <summary>Gets the value of the limit under test in this run, in its unit (milliseconds for <c>MaxDuration</c>).</summary>
    public long Value => Limits.Get(Limit);

    /// <summary>Gets the scope of the run, which owns <see cref="Limits"/>; the kit completes or fails it when the operation ends.</summary>
    public OperationScope Scope { get; }

    /// <summary>Gets the budget of the run, for code that charges limits directly.</summary>
    public ResourceBudget Budget => Scope.Budget;

    /// <summary>Gets the reporter of the run; it delivers to <see cref="Sink"/>.</summary>
    public DiagnosticsReporter Diagnostics => Scope.Diagnostics;

    /// <summary>Gets the sink that records the diagnostics of the run, for code that takes a sink instead of a reporter.</summary>
    public RecordingDiagnosticsSink Sink { get; }

    /// <summary>Gets the clock of the run, which is also the clock of <see cref="Scope"/>; time limits are tested by advancing it.</summary>
    public TestClock Clock { get; }

    /// <summary>Gets the cancellation token of the run: the <c>MaxDuration</c> timer of the scope.</summary>
    public CancellationToken CancellationToken => Scope.Cancellation;
}

/// <summary>The options of <see cref="LimitAssertions.ExceedsBy"/>.</summary>
public sealed class LimitAssertionOptions
{
    /// <summary>Gets the limits that every limit other than the one under test keeps; <see langword="null"/> means <see cref="ResourceLimits.Server"/>.</summary>
    public ResourceLimits? Baseline { get; init; }

    /// <summary>
    /// Gets the action to test: <see cref="LimitAction.Clamp"/> overrides the action of a limit that allows it. <see langword="null"/>
    /// tests the action that the baseline gives the limit (the default of spec 05 section 8.1).
    /// </summary>
    public LimitAction? Action { get; init; }

    /// <summary>
    /// Gets the value of the limit that the operation needs (the smallest value at which it completes), when the test knows it. The kit
    /// then checks that the operation completes with it and asserts the run with one less, instead of searching. Must be at least 2.
    /// </summary>
    public long? KnownNeed { get; init; }

    /// <summary>
    /// Gets the largest value the search tries, in the unit of the limit; the operation must complete with it. The default is the value
    /// of the limit in <see cref="Baseline"/>, and 24 hours (in milliseconds) for an unset <c>MaxDuration</c>.
    /// </summary>
    public long? SearchCeiling { get; init; }

    /// <summary>Gets the observed value that the exception or the first PS0510 must carry, or <see langword="null"/> to require only that it exceeds the limit.</summary>
    public long? ExpectedObservedValue { get; init; }

    /// <summary>Gets the location that the exception and the diagnostics must carry, or <see langword="null"/> to leave the location unchecked.</summary>
    public DiagnosticLocation? ExpectedLocation { get; init; }

    /// <summary>Gets a value that says whether the diagnostic of the failure or clamp must have been delivered (FR-DIA-112); the default is <see langword="true"/>.</summary>
    public bool RequireDiagnostic { get; init; } = true;

    /// <summary>Gets a value that says whether the scope must end without a rented buffer and without a failed cleanup; the default is <see langword="true"/>.</summary>
    public bool RequireCleanScope { get; init; } = true;

    /// <summary>
    /// Gets a value that says whether lowering <c>MaxTotalUncompressedBytes</c> or <c>MaxEntryUncompressedBytes</c> also lowers the limits
    /// that <see cref="ResourceLimits.Validate"/> requires to stay below it (FR-DIA-133), for operations that validate their limits. The
    /// default is <see langword="false"/>, which leaves every other limit as the baseline has it.
    /// </summary>
    public bool AdjustDependentLimits { get; init; }
}

/// <summary>What <see cref="LimitAssertions.ExceedsBy"/> measured and observed, for a test that asserts more about the failure.</summary>
/// <param name="Limit">The limit under test.</param>
/// <param name="Action">The action that was tested.</param>
/// <param name="Need">The smallest value of the limit at which the operation completes, in the unit of the limit.</param>
/// <param name="ConfiguredValue">The value of the limit in the run that exceeded it: one below <paramref name="Need"/>.</param>
/// <param name="ObservedValue">The observed value that the exception or the first PS0510 carried, in the unit of the limit.</param>
/// <param name="Exception">The exception of the run for the action <see cref="LimitAction.Fail"/>; <see langword="null"/> for <see cref="LimitAction.Clamp"/>.</param>
/// <param name="Diagnostics">The diagnostics of the run that exceeded the limit, in report order.</param>
/// <param name="Runs">The number of times the operation ran, including the final one.</param>
public sealed record LimitExceedance(
    LimitId Limit,
    LimitAction Action,
    long Need,
    long ConfiguredValue,
    long ObservedValue,
    ResourceLimitExceededException? Exception,
    IReadOnlyList<Diagnostic> Diagnostics,
    int Runs);
