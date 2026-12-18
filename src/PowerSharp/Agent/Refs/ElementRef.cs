// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The stable, readable address of an element of a presentation (spec 38 section 4, FR-AIX-001, FR-AIX-104, FR-AIX-210): a scope, zero or
/// more steps and an optional text range, for example <c>slide:257/shape:4/text/para:1</c>, <c>slide:258/shape:3/chart/series:1/point:4</c>
/// or <c>slide:257/shape:4/text@10..25</c>.
/// </summary>
/// <remarks>
/// <para>
/// The grammar is <c>ref = scope *( "/" step ) [ range ]</c> (spec 38 section 4.1). <see cref="Parse(string)"/> and
/// <see cref="TryParse(ReadOnlySpan{char}, out ElementRef?, out RefSyntaxError?)"/> are strict and culture-invariant: they accept the
/// canonical form only (case-sensitive names, numbers without leading zeros, lowercase image hashes, no whitespace) and report the position of
/// the first error. <see cref="ToString"/> returns the canonical form, so <c>Parse(r.ToString()) == r</c> for every ref and
/// <c>Parse(s).ToString() == s</c> for every accepted text. Input aliases such as <c>slide#3</c> are rewritten to canonical refs before
/// this parser sees them (<see cref="RefAliases"/>, T38.01.03).
/// </para>
/// <para>
/// A ref is immutable and compares by value: two refs are equal when their canonical texts are equal (ordinal). In JSON it is its canonical
/// string (<see cref="ElementRefJsonConverter"/>, FR-AIX-104), which works with source-generated serializer contexts under NativeAOT and
/// trimming. <see cref="Resolve(Presentation)"/> resolves a ref against a presentation through <see cref="RefResolver.Default"/>; a
/// well-formed ref may still not resolve, and the failure is a <see cref="RefError"/> value.
/// </para>
/// </remarks>
[JsonConverter(typeof(ElementRefJsonConverter))]
public sealed class ElementRef : IEquatable<ElementRef>
{
    // Never mutated after construction; a parent may share the array of its child when only the range differs.
    private readonly RefStep[] _steps;

    // The canonical text, set by the parser and computed on first use otherwise.
    private string? _text;

    private ReadOnlyCollection<RefStep>? _stepsView;

    /// <summary>Creates a ref from a scope and steps.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="steps">The steps, in order from the scope down.</param>
    public ElementRef(RefScope scope, params ReadOnlySpan<RefStep> steps)
        : this(scope, steps.ToArray(), null, null)
    {
    }

    private ElementRef(RefScope scope, RefStep[] steps, RefRange? range, string? text)
    {
        Scope = scope;
        _steps = steps;
        Range = range;
        _text = text;
    }

    /// <summary>Gets the ref of the whole presentation, <c>deck</c>.</summary>
    public static ElementRef Deck { get; } = new(RefScope.Deck, [], null, "deck");

    /// <summary>Gets the scope: deck, slide, layout, master, notes, notes master, handout master, section, image or theme.</summary>
    public RefScope Scope { get; }

    /// <summary>Gets the steps after the scope, in order; empty for a ref to a scope.</summary>
    public IReadOnlyList<RefStep> Steps => _stepsView ??= new ReadOnlyCollection<RefStep>(_steps);

    /// <summary>Gets the text range, <c>@start..end</c>, or <see langword="null"/> when the ref addresses the whole element.</summary>
    public RefRange? Range { get; }

    /// <summary>
    /// Gets the ref one level up: the same ref without its range when it has one, otherwise without its last step;
    /// <see langword="null"/> for a ref that is only a scope.
    /// </summary>
    public ElementRef? Parent
    {
        get
        {
            if (Range is not null)
            {
                return new ElementRef(Scope, _steps, null, null);
            }

            return _steps.Length == 0 ? null : new ElementRef(Scope, _steps[..^1], null, null);
        }
    }

    /// <summary>Parses the canonical text of a ref.</summary>
    /// <param name="text">The text, for example <c>slide:257/shape:4/text/para:1</c>.</param>
    /// <returns>The ref.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not an element ref; the message gives the position and what was expected.</exception>
    public static ElementRef Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!RefParser.TryParse(text, text, out ElementRef? result, out RefSyntaxError? error))
        {
            throw CreateFormatException(text, error);
        }

        return result;
    }

    /// <summary>Parses the canonical text of a ref.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The ref.</returns>
    /// <exception cref="FormatException"><paramref name="text"/> is not an element ref; the message gives the position and what was expected.</exception>
    public static ElementRef Parse(ReadOnlySpan<char> text)
    {
        if (!RefParser.TryParse(text, null, out ElementRef? result, out RefSyntaxError? error))
        {
            throw CreateFormatException(text, error);
        }

        return result;
    }

    /// <summary>Tries to parse the canonical text of a ref.</summary>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="result">The ref, or <see langword="null"/> when the text is not an element ref.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is an element ref.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out ElementRef? result)
    {
        return TryParse(text, out result, out _);
    }

    /// <summary>Tries to parse the canonical text of a ref.</summary>
    /// <param name="text">The text.</param>
    /// <param name="result">The ref, or <see langword="null"/> when the text is not an element ref.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is an element ref.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out ElementRef? result)
    {
        return RefParser.TryParse(text, null, out result, out _);
    }

    /// <summary>Tries to parse the canonical text of a ref and reports where it fails.</summary>
    /// <param name="text">The text, or <see langword="null"/> (which fails like an empty text).</param>
    /// <param name="result">The ref, or <see langword="null"/> when the text is not an element ref.</param>
    /// <param name="error">The position and reason of the failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is an element ref.</returns>
    public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out ElementRef? result, [NotNullWhen(false)] out RefSyntaxError? error)
    {
        return RefParser.TryParse(text, text, out result, out error);
    }

    /// <summary>Tries to parse the canonical text of a ref and reports where it fails.</summary>
    /// <param name="text">The text.</param>
    /// <param name="result">The ref, or <see langword="null"/> when the text is not an element ref.</param>
    /// <param name="error">The position and reason of the failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is an element ref.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out ElementRef? result, [NotNullWhen(false)] out RefSyntaxError? error)
    {
        return RefParser.TryParse(text, null, out result, out error);
    }

    /// <summary>
    /// Returns the canonical ref of a model node, the inverse of <see cref="Resolve(Presentation)"/>: resolving the ref against the
    /// node's presentation returns the same node (spec 38 FR-AIX-100). Uses the core step resolvers of <see cref="RefResolver.Default"/>;
    /// <see cref="RefResolver.Of(object)"/> uses the resolvers of a resolver that has area steps registered.
    /// </summary>
    /// <param name="node">
    /// The presentation (<c>deck</c>), a page, or a node inside a page: a shape, a text body, a paragraph, a run or another inline item,
    /// a math item, a comment, a slide's timing or one of its time nodes. A math item is addressed as <c>math:k</c>, every other
    /// inline item as <c>run:j</c>, and a shape of a group directly under its page.
    /// </param>
    /// <returns>The canonical ref, made of ids and positions only.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The node is not addressable: it is detached, its page is not part of the presentation, or no step resolver addresses its type.
    /// </exception>
    public static ElementRef Of(object node)
    {
        return RefResolver.Default.Of(node);
    }

    /// <summary>Tries to create the canonical ref of a model node (see <see cref="Of(object)"/>).</summary>
    /// <param name="node">The node, or <see langword="null"/>.</param>
    /// <param name="reference">The ref, or <see langword="null"/> when the node is <see langword="null"/> or not addressable.</param>
    /// <returns><see langword="true"/> when the node has a canonical ref.</returns>
    public static bool TryOf(object? node, [NotNullWhen(true)] out ElementRef? reference)
    {
        return RefResolver.Default.TryOf(node, out reference);
    }

    /// <summary>Tells whether two refs are equal.</summary>
    /// <param name="left">The left ref, or <see langword="null"/>.</param>
    /// <param name="right">The right ref, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or their canonical texts are equal.</returns>
    public static bool operator ==(ElementRef? left, ElementRef? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two refs differ.</summary>
    /// <param name="left">The left ref, or <see langword="null"/>.</param>
    /// <param name="right">The right ref, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they are not equal.</returns>
    public static bool operator !=(ElementRef? left, ElementRef? right)
    {
        return !(left == right);
    }

    /// <summary>Returns a ref with one more step.</summary>
    /// <param name="step">The step to add after the last one.</param>
    /// <returns>The new ref, without a range.</returns>
    /// <exception cref="InvalidOperationException">This ref has a range; a range ends a ref, so remove it first with <see cref="WithRange"/>.</exception>
    public ElementRef Append(RefStep step)
    {
        if (Range is not null)
        {
            throw new InvalidOperationException("A ref with a text range cannot take more steps; the range ends the ref. Call WithRange(null) first.");
        }

        var steps = new RefStep[_steps.Length + 1];
        _steps.CopyTo(steps, 0);
        steps[^1] = step;
        return new ElementRef(Scope, steps, null, null);
    }

    /// <summary>Returns the same ref with another text range.</summary>
    /// <param name="range">The range, or <see langword="null"/> to address the whole element.</param>
    /// <returns>The new ref, or this ref when the range is the same.</returns>
    public ElementRef WithRange(RefRange? range)
    {
        return Nullable.Equals(range, Range) ? this : new ElementRef(Scope, _steps, range, null);
    }

    /// <summary>Resolves the ref against a presentation with the core step resolvers (<see cref="RefResolver.Default"/>, spec 38 section 4.2).</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The node the ref addresses, or the <see cref="RefError"/> that says where and why it does not resolve.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public RefResolution Resolve(Presentation presentation)
    {
        return RefResolver.Default.Resolve(presentation, this);
    }

    /// <summary>Tells whether this ref equals another: the canonical texts are equal (ordinal).</summary>
    /// <param name="other">The other ref, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when they address the same element and range.</returns>
    public bool Equals([NotNullWhen(true)] ElementRef? other)
    {
        return other is not null && (ReferenceEquals(this, other) || string.Equals(ToString(), other.ToString(), StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return Equals(obj as ElementRef);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return string.GetHashCode(ToString(), StringComparison.Ordinal);
    }

    /// <summary>Returns the canonical text of the ref, for example <c>slide:257/shape:4/text@10..25</c>.</summary>
    /// <returns>The text; the same instance on every call.</returns>
    public override string ToString()
    {
        return _text ??= Format();
    }

    /// <summary>Gets the steps without the read-only wrapper of <see cref="Steps"/>.</summary>
    internal ReadOnlySpan<RefStep> StepSpan => _steps;

    /// <summary>Creates a ref from parts that the parser has validated, keeping the parsed text as the canonical text.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="steps">The steps; the ref takes ownership of the array.</param>
    /// <param name="range">The range, or <see langword="null"/>.</param>
    /// <param name="text">The parsed text, which is canonical.</param>
    /// <returns>The ref.</returns>
    internal static ElementRef CreateParsed(RefScope scope, RefStep[] steps, RefRange? range, string text)
    {
        return new ElementRef(scope, steps, range, text);
    }

    private static FormatException CreateFormatException(ReadOnlySpan<char> text, RefSyntaxError error)
    {
        return new FormatException("The text '" + MessageText.Sanitize(text) + "' is not an element ref: " + error + ".");
    }

    private string Format()
    {
        int length = Scope.FormattedLength;
        foreach (RefStep step in _steps)
        {
            length += 1 + step.FormattedLength;
        }

        if (Range is RefRange range)
        {
            length += range.FormattedLength;
        }

        return string.Create(length, this, static (span, self) => self.WriteTo(span));
    }

    private void WriteTo(Span<char> destination)
    {
        int written = Scope.WriteTo(destination);
        foreach (RefStep step in _steps)
        {
            destination[written++] = '/';
            written += step.WriteTo(destination[written..]);
        }

        if (Range is RefRange range)
        {
            range.WriteTo(destination[written..]);
        }
    }
}
