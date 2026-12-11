// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Unicode;

/// <summary>
/// Enumerates the line break opportunities of UTF-16 text by the Unicode line breaking algorithm (UAX #14, chapter 12 section 6.9,
/// FR-LYT-106): the positions where a line may end, and those where it must.
/// </summary>
/// <remarks>
/// <para>
/// The rules are LB1 to LB31 of the UAX #14 revision that matches the Unicode version of <see cref="UnicodeData"/>, with the
/// default resolution of LB1 (AI, SG and XX are AL, SA is CM for marks and AL otherwise, CJ is NS) unless a
/// <see cref="LineBreakTailoring"/> is given (<see cref="LineBreakTailoring.PowerPoint"/> resolves CJ to ID), including the
/// quotation rules LB15a to LB15d and LB19a, the hyphen rules LB20a and LB21a, the numeric rule LB25, the Brahmic orthographic
/// syllables of LB28a, regional indicator pairs (LB30a) and emoji modifiers (LB30b). The enumerator is a forward-only
/// <see langword="ref struct"/> over the caller's memory: it keeps constant state, never allocates, and the same text always gives
/// the same opportunities.
/// </para>
/// <para>
/// Each opportunity is the UTF-16 index of the code unit that would start the next line. There is never one at index 0 (LB2) and
/// always one at the end of non-empty text (LB3); empty text has none. <see cref="IsMandatory"/> tells the breaks that LB4 and LB5
/// require, after BK, CR (unless an LF follows), LF and NL; the break at the end of text is mandatory when the text ends with one
/// of them. A surrogate code unit that is not part of a pair counts as SG, which LB1 makes AL.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var breaks = new LineBreakEnumerator(text);
/// while (breaks.MoveNext()) { /* breaks.Current, breaks.IsMandatory */ }
/// </code>
/// </example>
public ref struct LineBreakEnumerator
{
    private readonly ReadOnlySpan<char> _text;
    private LineBreakRules _rules;
    private int _next;
    private int _current;
    private bool _mandatory;

    /// <summary>Initializes an enumerator over text with the default of UAX #14 and no tailoring.</summary>
    /// <param name="text">The text, UTF-16.</param>
    public LineBreakEnumerator(ReadOnlySpan<char> text)
        : this(text, null)
    {
    }

    /// <summary>Initializes an enumerator over text with the PowerPoint tailorings of chapter 12 section 6.9 (FR-LYT-107).</summary>
    /// <param name="text">The text, UTF-16.</param>
    /// <param name="tailoring">
    /// The tailoring, or <see langword="null"/> for the default of UAX #14, which the conformance file tests. A kinsoku set of the
    /// tailoring applies to all of the text: the caller passes it only for text in the language of the set, see
    /// <see cref="KinsokuSet.AppliesTo"/>.
    /// </param>
    public LineBreakEnumerator(ReadOnlySpan<char> text, LineBreakTailoring? tailoring)
    {
        _text = text;
        _rules = new LineBreakRules(tailoring);
        _next = 0;
        _current = 0;
        _mandatory = false;
    }

    /// <summary>Gets the UTF-16 index of the current break opportunity: the text may break before the code unit at this index.</summary>
    public readonly int Current => _current;

    /// <summary>Gets whether the current opportunity is a mandatory break (LB4, LB5) rather than a permitted one.</summary>
    public readonly bool IsMandatory => _mandatory;

    /// <summary>Gets this enumerator, so that <see langword="foreach"/> works on it.</summary>
    /// <returns>This enumerator.</returns>
    public readonly LineBreakEnumerator GetEnumerator()
    {
        return this;
    }

    /// <summary>Moves to the next break opportunity.</summary>
    /// <returns><see langword="true"/> when there is a next opportunity.</returns>
    public bool MoveNext()
    {
        ReadOnlySpan<char> text = _text;
        while (_next < text.Length)
        {
            int index = _next;
            int codePoint = LineBreakRules.ReadCodePoint(text, index, out int length);
            _next = index + length;
            LineBreakDecision decision = _rules.Next(codePoint, text, _next);
            if (decision != LineBreakDecision.NoBreak)
            {
                _current = index;
                _mandatory = decision == LineBreakDecision.Mandatory;
                return true;
            }
        }

        // LB3: always break at the end of text.
        if (_next == text.Length && text.Length > 0)
        {
            _next = text.Length + 1;
            _current = text.Length;
            _mandatory = _rules.EndsWithMandatoryBreak;
            return true;
        }

        return false;
    }
}
