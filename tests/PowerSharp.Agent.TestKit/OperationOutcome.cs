// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>
/// The outcome of one batch that <see cref="OperationTestKit"/> applied, with fluent expectations (FR-AIX-142): that the batch was applied
/// and which refs it reported, which errors it found, and whether the model and its version are as they were before. Every method
/// asserts at once, fails with the MSTest assertion exception and a description of the whole result, and returns the same outcome.
/// </summary>
/// <remarks>
/// The kit captured the state of the model before it applied the batch, so <see cref="ModelUnchanged"/> compares with what the test passed
/// in, not with what the engine reports.
/// </remarks>
public sealed class OperationOutcome
{
    private readonly Func<Presentation, string> _snapshot;
    private readonly string _stateBefore;

    internal OperationOutcome(Presentation deck, ApplyResult result, Func<Presentation, string> snapshot, string stateBefore, long versionBefore)
    {
        Deck = deck;
        Result = result;
        _snapshot = snapshot;
        _stateBefore = stateBefore;
        VersionBefore = versionBefore;
    }

    /// <summary>Gets the presentation the batch was applied to.</summary>
    public Presentation Deck { get; }

    /// <summary>Gets the result the engine returned.</summary>
    public ApplyResult Result { get; }

    /// <summary>Gets the version of the deck before the batch was applied, as the test passed the deck in.</summary>
    public long VersionBefore { get; }

    /// <summary>Asserts that the batch was applied: status <see cref="ApplyStatus.Applied"/>, every operation applied and no error. A dry run that would apply passes too.</summary>
    /// <returns>This outcome.</returns>
    public OperationOutcome Applied()
    {
        if (Result.Status != ApplyStatus.Applied
            || Result.Errors.Count != 0
            || Result.Operations.Any(static operation => operation.Status != OperationStatus.Applied))
        {
            Fail("expected the batch to be applied without errors");
        }

        return this;
    }

    /// <summary>Asserts that the batch was rejected: no operation of it stays applied (<see cref="ApplyStatus.Rejected"/>).</summary>
    /// <returns>This outcome.</returns>
    public OperationOutcome Rejected()
    {
        if (Result.Status != ApplyStatus.Rejected)
        {
            Fail("expected the batch to be rejected");
        }

        if (Result.Errors.Count == 0)
        {
            Fail("a rejected batch must report at least one error");
        }

        return this;
    }

    /// <summary>Asserts that a batch with <see cref="ApplyOptions.Atomic"/> false was applied in part (<see cref="ApplyStatus.Partial"/>).</summary>
    /// <returns>This outcome.</returns>
    public OperationOutcome Partial()
    {
        if (Result.Status != ApplyStatus.Partial)
        {
            Fail("expected the batch to be applied in part");
        }

        return this;
    }

    /// <summary>Asserts that the batch was a dry run.</summary>
    /// <returns>This outcome.</returns>
    public OperationOutcome DryRun()
    {
        if (!Result.IsDryRun)
        {
            Fail("expected a dry run");
        }

        return this;
    }

    /// <summary>Asserts the status of each operation of the batch, in batch order.</summary>
    /// <param name="statuses">One status per operation.</param>
    /// <returns>This outcome.</returns>
    public OperationOutcome Statuses(params OperationStatus[] statuses)
    {
        ArgumentNullException.ThrowIfNull(statuses);
        string expected = string.Join(", ", statuses);
        string actual = string.Join(", ", Result.Operations.Select(static operation => operation.Status));
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            Fail("expected the operation statuses [" + expected + "], found [" + actual + "]");
        }

        return this;
    }

    /// <summary>Asserts the refs that an operation created, in the order its applier reported them.</summary>
    /// <param name="operationIndex">The zero-based index of the operation in the batch.</param>
    /// <param name="refs">The canonical refs; none asserts that the operation created nothing.</param>
    /// <returns>This outcome.</returns>
    public OperationOutcome Created(int operationIndex, params string[] refs)
    {
        return CheckRefs("created", operationIndex, refs, static operation => operation.Created);
    }

    /// <summary>Asserts the refs that an operation changed, in the order its applier reported them.</summary>
    /// <param name="operationIndex">The zero-based index of the operation in the batch.</param>
    /// <param name="refs">The canonical refs; none asserts that the operation changed nothing.</param>
    /// <returns>This outcome.</returns>
    public OperationOutcome Changed(int operationIndex, params string[] refs)
    {
        return CheckRefs("changed", operationIndex, refs, static operation => operation.Changed);
    }

    /// <summary>Asserts the refs that an operation deleted, as the elements had them before they were deleted.</summary>
    /// <param name="operationIndex">The zero-based index of the operation in the batch.</param>
    /// <param name="refs">The canonical refs; none asserts that the operation deleted nothing.</param>
    /// <returns>This outcome.</returns>
    public OperationOutcome Deleted(int operationIndex, params string[] refs)
    {
        return CheckRefs("deleted", operationIndex, refs, static operation => operation.Deleted);
    }

    /// <summary>Asserts the codes of all errors, in the order the result lists them.</summary>
    /// <param name="codes">The codes, such as <c>PSA3803</c>; none asserts that the result has no error.</param>
    /// <returns>This outcome.</returns>
    public OperationOutcome Errors(params string[] codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        string expected = string.Join(", ", codes);
        string actual = string.Join(", ", Result.Errors.Select(static error => error.Code));
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            Fail("expected the error codes [" + expected + "], found [" + actual + "]");
        }

        return this;
    }

    /// <summary>Gets the first error with a code, to assert its pointer, target, expected, found and hint.</summary>
    /// <param name="code">The code, such as <c>PSA3803</c>.</param>
    /// <returns>The expectations about the error.</returns>
    /// <exception cref="AssertFailedException">The result has no error with the code.</exception>
    public ErrorExpectation Error(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        OpError? error = Result.Errors.FirstOrDefault(candidate => string.Equals(candidate.Code, code, StringComparison.Ordinal));
        if (error is null)
        {
            Fail("expected an error " + code + ", found [" + string.Join(", ", Result.Errors.Select(static e => e.Code)) + "]");
        }

        return new ErrorExpectation(this, error!);
    }

    /// <summary>Gets an error by its position in <see cref="ApplyResult.Errors"/>.</summary>
    /// <param name="position">The zero-based position.</param>
    /// <returns>The expectations about the error.</returns>
    /// <exception cref="AssertFailedException">The result has fewer errors.</exception>
    public ErrorExpectation ErrorAt(int position)
    {
        if (position < 0 || position >= Result.Errors.Count)
        {
            Fail("expected an error at position " + position.ToString(CultureInfo.InvariantCulture) + ", the result has " + Result.Errors.Count.ToString(CultureInfo.InvariantCulture));
        }

        return new ErrorExpectation(this, Result.Errors[position]);
    }

    /// <summary>
    /// Asserts that the model is exactly as it was before the batch and that the version is the one before, which is what a dry run, a
    /// rejected batch and a rolled-back batch promise (FR-AIX-031, FR-AIX-032, FR-AIX-139, FR-AIX-140). The result must agree: its
    /// <see cref="ApplyResult.VersionAfter"/> is the version before.
    /// </summary>
    /// <returns>This outcome.</returns>
    public OperationOutcome ModelUnchanged()
    {
        DeckStateDump.AssertSame(_stateBefore, _snapshot(Deck), "The model changed although the batch must leave it as it was.");
        if (Deck.Version != VersionBefore)
        {
            Fail("the deck version is " + Deck.Version.ToString(CultureInfo.InvariantCulture) + " after the batch, expected the version before, " + VersionBefore.ToString(CultureInfo.InvariantCulture));
        }

        if (Result.VersionBefore != VersionBefore || Result.VersionAfter != VersionBefore)
        {
            Fail("the result reports versions " + Result.VersionBefore.ToString(CultureInfo.InvariantCulture) + " -> " + Result.VersionAfter.ToString(CultureInfo.InvariantCulture)
                + ", expected both " + VersionBefore.ToString(CultureInfo.InvariantCulture));
        }

        return this;
    }

    /// <summary>
    /// Asserts that the batch changed the model and raised the version, and that the result reports the version of the deck as it is.
    /// </summary>
    /// <returns>This outcome.</returns>
    public OperationOutcome ModelChanged()
    {
        if (string.Equals(_stateBefore, _snapshot(Deck), StringComparison.Ordinal))
        {
            Fail("expected the batch to change the model, which is as it was");
        }

        if (Deck.Version <= VersionBefore)
        {
            Fail("expected the deck version to rise above " + VersionBefore.ToString(CultureInfo.InvariantCulture) + ", it is " + Deck.Version.ToString(CultureInfo.InvariantCulture));
        }

        if (Result.VersionAfter != Deck.Version)
        {
            Fail("the result reports version " + Result.VersionAfter.ToString(CultureInfo.InvariantCulture) + " after the batch, the deck has " + Deck.Version.ToString(CultureInfo.InvariantCulture));
        }

        return this;
    }

    internal string Describe()
    {
        return ApplyResultText.Summary(Result);
    }

    private OperationOutcome CheckRefs(string what, int operationIndex, string[] refs, Func<OperationResult, IReadOnlyList<ElementRef>> select)
    {
        ArgumentNullException.ThrowIfNull(refs);
        if (operationIndex < 0 || operationIndex >= Result.Operations.Count)
        {
            Fail("expected an operation at index " + operationIndex.ToString(CultureInfo.InvariantCulture) + ", the batch has " + Result.Operations.Count.ToString(CultureInfo.InvariantCulture));
        }

        string expected = string.Join(",", refs);
        string actual = ApplyResultText.Refs(select(Result.Operations[operationIndex]));
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            Fail("operation " + operationIndex.ToString(CultureInfo.InvariantCulture) + " " + what + ": expected [" + expected + "], found [" + actual + "]");
        }

        return this;
    }

    private void Fail(string problem)
    {
        Assert.Fail(problem + Environment.NewLine + Describe());
    }
}
