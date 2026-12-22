// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The <c>expectText</c> and <c>expectValue</c> guards of operations with positional targets (spec 38 section 6.4, FR-AIX-033): a paragraph, run,
/// cell, series or point is addressed by its position, so an agent can say what it expects to find there, and an operation whose target is not what
/// the agent read is rejected with <c>PSA3802</c> and the actual value in <see cref="OpError.Found"/>.
/// </summary>
/// <remarks>
/// <para>
/// A validator calls a check after it resolved the target, with the guard member of the operation as it is; a guard that the request does not have is
/// <see langword="null"/> and always passes. The check runs against the state that the earlier operations of the batch left, as every check does
/// (FR-AIX-136).
/// </para>
/// <code>
/// if (context.TryResolveText(operation.Target, "/target", out TextRefTarget? text))
/// {
///     _ = context.CheckExpectText(operation.ExpectText, text, "/expectText", operation.Target);
/// }
/// </code>
/// <para>
/// <b>Exact or prefix.</b> The guard text passes when it is the whole text or the beginning of it, so that an agent can quote the first words of a
/// long paragraph. An empty guard text passes only for an empty text, because it is the beginning of every text. Texts are compared code unit by
/// code unit, without regard to the culture, in agent text (spec 11 section 6.5, FR-TXT-411): what <c>DeckView</c> shows.
/// </para>
/// </remarks>
public static class PositionalGuards
{
    /// <summary>The most characters of a text that <see cref="OpError.Found"/> and <see cref="OpError.Expected"/> of a guard error hold: 1,000; a longer text is cut and ends with an ellipsis.</summary>
    public const int MaxFoundLength = 1000;

    private const string Hint = "The target is not what the request expects, probably because positions shifted. Compare `found`, read the deck again if needed, then correct the target or the guard.";

    /// <summary>Checks an <c>expectText</c> guard against a text.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="expectText">The guard of the operation, or <see langword="null"/> when it has none.</param>
    /// <param name="actual">The actual text of the target, as <c>DeckView</c> shows it.</param>
    /// <param name="relativePointer">The pointer of the guard member relative to the operation, such as <c>/expectText</c>.</param>
    /// <param name="target">The text of the target ref for the error, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when there is no guard or it passes; otherwise <c>PSA3802</c> was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="actual"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool CheckExpectText(this ValidationContext context, string? expectText, string actual, string relativePointer, string? target)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(relativePointer);
        if (expectText is null || (expectText.Length == 0 ? actual.Length == 0 : actual.StartsWith(expectText, StringComparison.Ordinal)))
        {
            return true;
        }

        string detail = expectText.Length == 0
            ? "The expected text is empty, which matches only an empty text"
            : "The expected text is neither the whole text of the target nor the beginning of it; they differ from character " + Number(CommonPrefix(expectText, actual)) + " on";
        detail += ". The text of the target has " + Number(actual.Length) + " characters"
            + (actual.Length > MaxFoundLength ? ", of which `found` holds the first " + Number(MaxFoundLength) : string.Empty) + ".";
        Mismatch(context, relativePointer, detail, target, Cut(expectText), Cut(actual));
        return false;
    }

    /// <summary>Checks an <c>expectText</c> guard against the text that a text ref addresses: a body, a paragraph, a run or a range of them.</summary>
    /// <param name="context">The validation context.</param>
    /// <param name="expectText">The guard of the operation, or <see langword="null"/> when it has none.</param>
    /// <param name="actual">The resolved target, from <see cref="CommonChecks.TryResolveText"/>.</param>
    /// <param name="relativePointer">The pointer of the guard member relative to the operation, such as <c>/expectText</c>.</param>
    /// <param name="target">The text of the target ref for the error, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when there is no guard or it passes; otherwise <c>PSA3802</c> was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="actual"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool CheckExpectText(this ValidationContext context, string? expectText, TextRefTarget actual, string relativePointer, string? target)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(relativePointer);
        return expectText is null || CheckExpectText(context, expectText, TextOf(actual.Range), relativePointer, target);
    }

    /// <summary>
    /// Checks an <c>expectValue</c> guard. Numbers are equal when they differ only by rounding (a billionth of the larger one), texts when they
    /// are the same code unit by code unit, and <see cref="GuardValue.Null"/> passes only when the target holds no value.
    /// </summary>
    /// <param name="context">The validation context.</param>
    /// <param name="expectValue">The guard of the operation, or <see langword="null"/> when it has none.</param>
    /// <param name="actual">The actual value of the target; <see cref="GuardValue.Null"/> when it holds none.</param>
    /// <param name="relativePointer">The pointer of the guard member relative to the operation, such as <c>/expectValue</c>.</param>
    /// <param name="target">The text of the target ref for the error, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when there is no guard or it passes; otherwise <c>PSA3802</c> was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="actual"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    public static bool CheckExpectValue(this ValidationContext context, GuardValue? expectValue, GuardValue actual, string relativePointer, string? target)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(relativePointer);
        if (expectValue is null || expectValue.Accepts(actual))
        {
            return true;
        }

        string detail = expectValue.Kind == actual.Kind
            ? "The expected value and the value of the target differ."
            : "The request expects " + KindOf(expectValue) + "; the target holds " + KindOf(actual) + ".";
        Mismatch(context, relativePointer, detail, target, Cut(expectValue.ToString()), Cut(actual.ToString()));
        return false;
    }

    private static void Mismatch(ValidationContext context, string relativePointer, string detail, string? target, string expected, string found)
    {
        context.Report(PsaCodes.GuardMismatch, relativePointer, PsaCodes.Format(PsaCodes.GuardMismatch, detail), target, [expected], found, Hint);
    }

    private static string TextOf(TextRange range)
    {
        string text = range.Paragraph is { } paragraph ? AgentText.GetText(paragraph) : AgentText.GetText(range.Body!);
        return text.Substring(range.Start, range.Length);
    }

    private static string KindOf(GuardValue value)
    {
        return value.Kind switch
        {
            System.Text.Json.JsonValueKind.Number => "a number",
            System.Text.Json.JsonValueKind.String => "a text",
            System.Text.Json.JsonValueKind.Null => "no value",
            _ => "the boolean " + value.ToString(),
        };
    }

    private static int CommonPrefix(string left, string right)
    {
        return left.AsSpan().CommonPrefixLength(right);
    }

    private static string Cut(string text)
    {
        if (text.Length <= MaxFoundLength)
        {
            return text;
        }

        // Do not leave half of a surrogate pair.
        int length = char.IsHighSurrogate(text[MaxFoundLength - 1]) ? MaxFoundLength - 1 : MaxFoundLength;
        return text[..length] + MessageText.Ellipsis;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
