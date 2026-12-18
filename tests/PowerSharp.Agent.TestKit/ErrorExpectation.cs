// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>
/// The expectations about one error of an <see cref="ApplyResult"/> (FR-AIX-034): code, JSON Pointer, target, expected, found and
/// hint. Get one from <see cref="OperationOutcome.Error(string)"/>; every method asserts at once and returns the same object, so a case
/// reads as one chain, for example <c>outcome.Error("PSA3803").At("/ops/0/target").Target(missing).Expected(...)</c>.
/// </summary>
/// <remarks>
/// Expected values are the test's own: write the pointer, the refs and the texts by hand from the spec instead of reading them from
/// the code under test, or the check proves nothing.
/// </remarks>
public sealed class ErrorExpectation
{
    private readonly OperationOutcome _outcome;
    private readonly OpError _error;

    internal ErrorExpectation(OperationOutcome outcome, OpError error)
    {
        _outcome = outcome;
        _error = error;
    }

    /// <summary>Gets the error the expectations are about.</summary>
    public OpError Error => _error;

    /// <summary>Gets the outcome the error belongs to, to go on with the expectations about the batch.</summary>
    public OperationOutcome And => _outcome;

    /// <summary>Asserts the JSON Pointer of the offending location, such as <c>/ops/3/bounds/width</c>.</summary>
    /// <param name="jsonPointer">The pointer, as RFC 6901 writes it.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation At(string jsonPointer)
    {
        Check("JSON Pointer", jsonPointer, _error.JsonPointer);
        return this;
    }

    /// <summary>Asserts the zero-based index of the operation in the batch.</summary>
    /// <param name="operationIndex">The index, or <see langword="null"/> for an error of the request as a whole.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation Operation(int? operationIndex)
    {
        Check(
            "operation index",
            operationIndex?.ToString(CultureInfo.InvariantCulture) ?? "(none)",
            _error.OperationIndex?.ToString(CultureInfo.InvariantCulture) ?? "(none)");
        return this;
    }

    /// <summary>Asserts the caller's <c>id</c> of the operation that the error repeats.</summary>
    /// <param name="operationId">The <c>id</c>, or <see langword="null"/> for none.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation OperationId(string? operationId)
    {
        Check("operation id", operationId ?? "(none)", _error.OperationId ?? "(none)");
        return this;
    }

    /// <summary>Asserts the canonical text of the target ref the error is about.</summary>
    /// <param name="target">The ref text, or <see langword="null"/> for an error without a target.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation Target(string? target)
    {
        Check("target", target ?? "(none)", _error.Target ?? "(none)");
        return this;
    }

    /// <summary>Asserts the whole list of what was expected, in order, such as the valid range or the closest names.</summary>
    /// <param name="expected">The entries; none asserts that the list is empty.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation Expected(params string[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Check("expected", Format(expected), Format(_error.Expected));
        return this;
    }

    /// <summary>Asserts that what was expected includes an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation ExpectedIncludes(string entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!_error.Expected.Contains(entry, StringComparer.Ordinal))
        {
            Fail("expected to include '" + entry + "', found " + Format(_error.Expected));
        }

        return this;
    }

    /// <summary>Asserts what was found.</summary>
    /// <param name="found">The text, or <see langword="null"/> when the error reports nothing found.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation Found(string? found)
    {
        Check("found", found ?? "(none)", _error.Found ?? "(none)");
        return this;
    }

    /// <summary>Asserts that the error has a hint, its own or the default one of its code (FR-AIX-141).</summary>
    /// <returns>This object.</returns>
    public ErrorExpectation HasHint()
    {
        if (string.IsNullOrWhiteSpace(_error.Hint))
        {
            Fail("expected a hint, found none");
        }

        return this;
    }

    /// <summary>Asserts the hint exactly.</summary>
    /// <param name="hint">The hint text.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation Hint(string hint)
    {
        ArgumentNullException.ThrowIfNull(hint);
        Check("hint", hint, _error.Hint ?? "(none)");
        return this;
    }

    /// <summary>Asserts that the message contains a text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>This object.</returns>
    public ErrorExpectation MessageContains(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!_error.Message.Contains(text, StringComparison.Ordinal))
        {
            Fail("expected the message to contain '" + text + "', found '" + _error.Message + "'");
        }

        return this;
    }

    /// <summary>Asserts that the error of an internal failure (<c>PSA3809</c>) carries a correlation ID and the exception for the log.</summary>
    /// <returns>This object.</returns>
    public ErrorExpectation HasCorrelationId()
    {
        if (string.IsNullOrEmpty(_error.CorrelationId))
        {
            Fail("expected a correlation ID, found none");
        }
        else if (!_error.Message.Contains(_error.CorrelationId, StringComparison.Ordinal))
        {
            Fail("expected the message to quote the correlation ID '" + _error.CorrelationId + "', found '" + _error.Message + "'");
        }

        return this;
    }

    private static string Format(IReadOnlyList<string> values)
    {
        return "[" + string.Join(", ", values.Select(static value => "'" + value + "'")) + "]";
    }

    private void Check(string what, string expected, string actual)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            Fail(what + ": expected '" + expected + "', found '" + actual + "'");
        }
    }

    private void Fail(string problem)
    {
        Assert.Fail("Error " + _error.Code + " at " + (_error.JsonPointer.Length == 0 ? "/" : _error.JsonPointer) + ": " + problem + Environment.NewLine + _outcome.Describe());
    }
}
