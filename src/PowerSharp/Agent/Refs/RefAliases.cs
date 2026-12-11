// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Agent.Refs;

/// <summary>
/// Turns the input aliases of spec 38 section 4.1 into canonical refs (FR-AIX-004, FR-AIX-102): <c>slide#3</c>, <c>slide:257/shape#2</c>
/// and <c>slide:257/shape[name="Title 1"]</c>. Aliases are accepted on input only; the result is always the canonical ref, made of ids.
/// </summary>
/// <remarks>
/// <para>
/// The accepted forms, on top of the canonical grammar of <see cref="ElementRef"/>:
/// </para>
/// <list type="bullet">
/// <item><description><c>slide#n</c> as the scope: the n-th slide by position, one-based, so <c>slide#1</c> is the first slide.</description></item>
/// <item><description>
/// <c>shape#n</c> as the first step after a slide, layout, master or notes master: the n-th top-level shape of the page in z-order,
/// one-based, backmost first. Shapes inside groups have their own z-order and are addressed by ID or by name.
/// </description></item>
/// <item><description>
/// <c>shape[name="…"]</c> in the same place: the shape of the page, at any depth, whose name equals the quoted text ordinally. Inside the
/// quotes, <c>\"</c> stands for a quote and <c>\\</c> for a backslash; every other backslash is an error. A name that more than one
/// shape has is <see cref="RefErrorReason.Ambiguous"/> and the message lists the canonical refs of the shapes; a name that no shape
/// has is <see cref="RefErrorReason.NotFound"/> with up to three closest names in <see cref="RefError.ClosestNames"/>, closest first.
/// </description></item>
/// </list>
/// <para>
/// An alias after any other step, or any other <c>#</c> or <c>[</c> form (<c>layout#2</c>, <c>node#3</c>), is not accepted in this build and
/// is reported as a syntax error at the position of the character. Text without aliases is parsed exactly as
/// <see cref="ElementRef.Parse(string)"/> does, so a canonical ref passes through unchanged. Normalizing does not check that the rest of
/// the ref resolves; resolve the result with <see cref="ElementRef.Resolve(Presentation)"/>.
/// </para>
/// <para>
/// Failures are values. A syntax error has a position in the text as written. A well-formed alias that does not resolve is a
/// <see cref="RefError"/> whose <see cref="RefError.Ref"/> is the canonical prefix before the alias (the deck for a scope alias), whose
/// <see cref="RefError.StepIndex"/> is the index the alias step would have, and whose message never quotes the name that was asked
/// for or any document text. Normalizing reads the model and never changes it.
/// </para>
/// </remarks>
public static class RefAliases
{
    // The canonical stand-ins that the alias tokens are replaced with before the canonical parser reads the text.
    private const string ScopePlaceholder = "slide:1";
    private const string StepPlaceholder = "shape:0";

    // How many canonical refs an ambiguity message lists.
    private const int MaxListedRefs = 5;

    private const string AliasHint =
        "; the aliases are slide#<n> as the scope and shape#<n> or shape[name=\"...\"] as the first step after a slide, layout or master";

    /// <summary>Normalizes a ref that may use input aliases to its canonical form.</summary>
    /// <param name="presentation">The presentation the aliases are looked up in.</param>
    /// <param name="text">The text, for example <c>slide#3/shape[name="Title 1"]/text</c>.</param>
    /// <returns>The canonical ref, or the syntax error or <see cref="RefError"/> that says why there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    public static RefAliasResult Normalize(Presentation presentation, string text)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(text);
        return NormalizeCore(presentation, text, text);
    }

    /// <summary>Normalizes a ref that may use input aliases to its canonical form.</summary>
    /// <param name="presentation">The presentation the aliases are looked up in.</param>
    /// <param name="text">The text.</param>
    /// <returns>The canonical ref, or the syntax error or <see cref="RefError"/> that says why there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static RefAliasResult Normalize(Presentation presentation, ReadOnlySpan<char> text)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return NormalizeCore(presentation, text, null);
    }

    /// <summary>Tries to normalize a ref that may use input aliases to its canonical form.</summary>
    /// <param name="presentation">The presentation the aliases are looked up in.</param>
    /// <param name="text">The text, or <see langword="null"/>.</param>
    /// <param name="reference">The canonical ref, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when the text is a canonical ref or an alias that resolves to one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static bool TryNormalize(Presentation presentation, string? text, [NotNullWhen(true)] out ElementRef? reference)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (text is null)
        {
            reference = null;
            return false;
        }

        reference = NormalizeCore(presentation, text, text).Ref;
        return reference is not null;
    }

    private static RefAliasResult NormalizeCore(Presentation presentation, ReadOnlySpan<char> text, string? source)
    {
        if (text.IndexOfAny('#', '[') < 0)
        {
            return RefParser.TryParse(text, source, out ElementRef? plain, out RefSyntaxError? plainError)
                ? new RefAliasResult(plain, null, null)
                : new RefAliasResult(null, plainError, null);
        }

        var forms = new Forms();
        if (!TryLex(text, ref forms, out RefSyntaxError? lexError))
        {
            return new RefAliasResult(null, lexError, null);
        }

        string skeleton = forms.HasAlias ? Skeletonize(text, in forms) : source ?? new string(text);
        if (!RefParser.TryParse(skeleton, skeleton, out ElementRef? parsed, out RefSyntaxError? parseError))
        {
            int position = MapPosition(in forms, parseError.Position);
            string message = parseError.Message;
            if (position < text.Length && text[position] is '#' or '[')
            {
                message += AliasHint;
            }

            return new RefAliasResult(null, new RefSyntaxError(position, message), null);
        }

        if (!forms.HasAlias)
        {
            return new RefAliasResult(parsed, null, null);
        }

        return Substitute(presentation, text, in forms, parsed);
    }

    // ---- Lexing: finds the alias tokens and checks their own syntax ----

    private static bool TryLex(ReadOnlySpan<char> text, ref Forms forms, [NotNullWhen(false)] out RefSyntaxError? error)
    {
        error = null;
        int index = 0;
        if (text.StartsWith("slide#", StringComparison.Ordinal))
        {
            index = "slide#".Length;
            if (!TryReadPosition(text, ref index, "slide", out forms.ScopePosition, out error))
            {
                return false;
            }

            forms.ScopeAlias = true;
            forms.ScopeEnd = index;
        }
        else
        {
            int slash = text.IndexOfAny('/', '@');
            if (slash < 0)
            {
                return true;
            }

            index = slash;
        }

        if (index >= text.Length || text[index] != '/')
        {
            return true;
        }

        int start = index + 1;
        ReadOnlySpan<char> rest = text[start..];
        if (rest.StartsWith("shape#", StringComparison.Ordinal))
        {
            index = start + "shape#".Length;
            if (!TryReadPosition(text, ref index, "shape", out forms.StepPosition, out error))
            {
                return false;
            }

            forms.Step = StepAlias.Position;
        }
        else if (rest.StartsWith("shape[name=", StringComparison.Ordinal))
        {
            index = start + "shape[name=".Length;
            if (!TryReadName(text, ref index, ref forms, out error))
            {
                return false;
            }

            forms.Step = StepAlias.Name;
        }
        else
        {
            return true;
        }

        forms.StepStart = start;
        forms.StepEnd = index;
        return true;
    }

    // Reads the one-based position after '#': decimal digits, no leading zero, from 1 to int.MaxValue.
    private static bool TryReadPosition(ReadOnlySpan<char> text, ref int index, string owner, out int position, [NotNullWhen(false)] out RefSyntaxError? error)
    {
        position = 0;
        int start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index]))
        {
            index++;
        }

        ReadOnlySpan<char> digits = text[start..index];
        if (digits.IsEmpty)
        {
            error = new RefSyntaxError(start, "expected the " + owner + " position as decimal digits after '#'" + Found(text, start));
            return false;
        }

        if (digits.Length > 1 && digits[0] == '0')
        {
            error = new RefSyntaxError(start, "the " + owner + " position has a leading zero; write numbers without leading zeros");
            return false;
        }

        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out position))
        {
            error = new RefSyntaxError(start, "the " + owner + " position is greater than 2147483647");
            return false;
        }

        if (position == 0)
        {
            error = new RefSyntaxError(start, "the " + owner + " position is one-based; the first is " + owner + "#1");
            return false;
        }

        error = null;
        return true;
    }

    // Reads "name" and the closing bracket after 'shape[name=': a quoted text in which \" and \\ are the only escapes.
    private static bool TryReadName(ReadOnlySpan<char> text, ref int index, ref Forms forms, [NotNullWhen(false)] out RefSyntaxError? error)
    {
        int at = index;
        if (at >= text.Length || text[at] != '"')
        {
            error = new RefSyntaxError(at, "expected '\"' to open the shape name, as in shape[name=\"Title 1\"]" + Found(text, at));
            return false;
        }

        at++;
        forms.NameStart = at;
        forms.NameEscaped = false;
        while (true)
        {
            if (at >= text.Length)
            {
                error = new RefSyntaxError(text.Length, "the shape name is not closed; expected '\"' and ']', but the ref ends");
                return false;
            }

            char c = text[at];
            if (c == '"')
            {
                break;
            }

            if (c == '\\')
            {
                if (at + 1 >= text.Length || text[at + 1] is not ('"' or '\\'))
                {
                    error = new RefSyntaxError(at, "a backslash in a shape name escapes only '\"' or '\\'; write \\\\ for a backslash");
                    return false;
                }

                forms.NameEscaped = true;
                at += 2;
                continue;
            }

            at++;
        }

        forms.NameEnd = at;
        at++;
        if (at >= text.Length || text[at] != ']')
        {
            error = new RefSyntaxError(at, "expected ']' after the shape name" + Found(text, at));
            return false;
        }

        index = at + 1;
        error = null;
        return true;
    }

    private static string Found(ReadOnlySpan<char> text, int position)
    {
        if (position >= text.Length)
        {
            return ", but the ref ends";
        }

        int length = char.IsHighSurrogate(text[position]) && position + 1 < text.Length && char.IsLowSurrogate(text[position + 1]) ? 2 : 1;
        return ", found '" + MessageText.Sanitize(text.Slice(position, length)) + "'";
    }

    // ---- The canonical skeleton: the alias tokens replaced by valid placeholders, so that the canonical parser checks the rest ----

    private static string Skeletonize(ReadOnlySpan<char> text, in Forms forms)
    {
        var builder = new StringBuilder(text.Length);
        int at = 0;
        if (forms.ScopeAlias)
        {
            builder.Append(ScopePlaceholder);
            at = forms.ScopeEnd;
        }

        if (forms.Step != StepAlias.None)
        {
            builder.Append(text[at..forms.StepStart]);
            builder.Append(StepPlaceholder);
            at = forms.StepEnd;
        }

        builder.Append(text[at..]);
        return builder.ToString();
    }

    // Maps a position in the skeleton back to the text as written; a position inside a placeholder is the start of its token.
    private static int MapPosition(in Forms forms, int position)
    {
        int shift = 0;
        if (forms.ScopeAlias)
        {
            if (position < ScopePlaceholder.Length)
            {
                return 0;
            }

            shift = forms.ScopeEnd - ScopePlaceholder.Length;
        }

        if (forms.Step != StepAlias.None)
        {
            int start = forms.StepStart - shift;
            if (position >= start && position < start + StepPlaceholder.Length)
            {
                return forms.StepStart;
            }

            if (position >= start + StepPlaceholder.Length)
            {
                shift += forms.StepEnd - forms.StepStart - StepPlaceholder.Length;
            }
        }

        return position + shift;
    }

    // ---- Substitution: the aliases looked up in the presentation ----

    private static RefAliasResult Substitute(Presentation presentation, ReadOnlySpan<char> text, in Forms forms, ElementRef parsed)
    {
        RefScope scope = parsed.Scope;
        if (forms.ScopeAlias)
        {
            SlideCollection slides = presentation.Slides;
            if (forms.ScopePosition > slides.Count)
            {
                string detail = slides.Count == 0
                    ? "The deck has no slides."
                    : "The deck has " + Number(slides.Count) + (slides.Count == 1 ? " slide" : " slides") + "; positions are 1 to " + Number(slides.Count) + ".";
                return new RefAliasResult(
                    null,
                    null,
                    RefError.ForAliasScope("slide#" + Number(forms.ScopePosition), RefErrorReason.IndexOutOfRange, detail));
            }

            scope = RefScope.Slide(slides[forms.ScopePosition - 1].Id);
        }

        ReadOnlySpan<RefStep> steps = parsed.StepSpan;
        if (forms.Step == StepAlias.None)
        {
            return new RefAliasResult(new ElementRef(scope, steps).WithRange(parsed.Range), null, null);
        }

        var prefix = new ElementRef(scope);
        if (!RefResolver.Default.TryResolve(presentation, prefix, out object? parent, out RefError? scopeError))
        {
            return new RefAliasResult(null, null, scopeError);
        }

        string alias = forms.Step == StepAlias.Position ? "shape#" + Number(forms.StepPosition) : "shape[name=\"...\"]";
        if (parent is not SlideBase page)
        {
            return new RefAliasResult(
                null,
                null,
                RefError.ForAliasStep(prefix, alias, RefErrorReason.StepNotApplicable, "'shape' cannot follow " + Describe(parent) + "."));
        }

        RefAliasResult failure = default;
        Shape? shape = forms.Step == StepAlias.Position
            ? ShapeAtPosition(page, prefix, alias, forms.StepPosition, ref failure)
            : ShapeNamed(page, prefix, alias, NameOf(text, in forms), ref failure);
        if (shape is null)
        {
            return failure;
        }

        RefStep[] resolved = steps.ToArray();
        resolved[0] = RefStep.Shape(shape.Id);
        return new RefAliasResult(new ElementRef(scope, resolved).WithRange(parsed.Range), null, null);
    }

    private static Shape? ShapeAtPosition(SlideBase page, ElementRef prefix, string alias, int position, ref RefAliasResult failure)
    {
        ShapeCollection shapes = page.Shapes.Shapes;
        if (position <= shapes.Count)
        {
            return shapes[position - 1];
        }

        string detail = shapes.Count == 0
            ? "The page has no shapes."
            : "The page has " + Number(shapes.Count) + (shapes.Count == 1 ? " top-level shape" : " top-level shapes") + "; positions are 1 to " + Number(shapes.Count) + ".";
        failure = new RefAliasResult(null, null, RefError.ForAliasStep(prefix, alias, RefErrorReason.IndexOutOfRange, detail, null));
        return null;
    }

    private static Shape? ShapeNamed(SlideBase page, ElementRef prefix, string alias, ReadOnlySpan<char> name, ref RefAliasResult failure)
    {
        Shape? first = null;
        int matches = 0;
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (name.SequenceEqual(shape.Name))
            {
                first ??= shape;
                matches++;
            }
        }

        if (matches == 1)
        {
            return first;
        }

        if (matches == 0)
        {
            IReadOnlyList<string> closest = ClosestShapeNames(page, name);
            failure = new RefAliasResult(
                null,
                null,
                RefError.ForAliasStep(prefix, alias, RefErrorReason.NotFound, "The page has no shape with that name.", closest));
            return null;
        }

        var listed = new StringBuilder();
        int count = 0;
        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (!name.SequenceEqual(shape.Name))
            {
                continue;
            }

            if (count == MaxListedRefs)
            {
                _ = listed.Append(" and ").Append(Number(matches - MaxListedRefs)).Append(" more");
                break;
            }

            _ = listed.Append(count == 0 ? string.Empty : ", ").Append(prefix.ToString()).Append("/shape:").Append(Number(shape.Id));
            count++;
        }

        failure = new RefAliasResult(
            null,
            null,
            RefError.ForAliasStep(
                prefix,
                alias,
                RefErrorReason.Ambiguous,
                Number(matches) + " shapes have that name; address one of them by ID: " + listed + ".",
                null));
        return null;
    }

    private static ReadOnlySpan<char> NameOf(ReadOnlySpan<char> text, in Forms forms)
    {
        ReadOnlySpan<char> written = text[forms.NameStart..forms.NameEnd];
        if (!forms.NameEscaped)
        {
            return written;
        }

        var builder = new StringBuilder(written.Length);
        for (int i = 0; i < written.Length; i++)
        {
            if (written[i] == '\\')
            {
                i++;
            }

            _ = builder.Append(written[i]);
        }

        return builder.ToString();
    }

    // Up to three names of the shapes of the page, at any depth, that are closest to the name asked for, closest first.
    private static string[] ClosestShapeNames(SlideBase page, ReadOnlySpan<char> name)
    {
        var closest = new NameSuggestions();
        foreach (Shape shape in page.Shapes.Descendants())
        {
            closest.Offer(shape.Name, name);
        }

        return closest.ToArray();
    }

    private static string Describe(object node)
    {
        return node is Presentation ? "the deck scope" : "a node of type " + node.GetType().Name;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Number(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private enum StepAlias
    {
        None,
        Position,
        Name,
    }

    // Where the alias tokens are in the text as written; offsets, not copies.
    private struct Forms
    {
        public bool ScopeAlias;
        public int ScopePosition;
        public int ScopeEnd;
        public StepAlias Step;
        public int StepStart;
        public int StepEnd;
        public int StepPosition;
        public int NameStart;
        public int NameEnd;
        public bool NameEscaped;

        public readonly bool HasAlias => ScopeAlias || Step != StepAlias.None;
    }

    /// <summary>
    /// Keeps the three names closest to a requested name: an edit distance on UTF-16 code units in which an insertion, a deletion or a
    /// substitution costs 2 and a substitution that only changes the case costs 1, so that <c>title 1</c> is nearer to <c>Title 1</c>
    /// than to <c>Title 2</c>. Ties go to the name offered first, which is paint order, and the same name is kept once. Empty names are
    /// never suggested. Only the first 64 code units of a name take part, which bounds the work of one comparison.
    /// </summary>
    private sealed class NameSuggestions
    {
        private const int MaxResults = 3;
        private const int MaxCompared = 64;

        private readonly string?[] _names = new string?[MaxResults];
        private readonly int[] _distances = new int[MaxResults];
        private int _count;

        public void Offer(string candidate, ReadOnlySpan<char> requested)
        {
            if (candidate.Length == 0)
            {
                return;
            }

            for (int i = 0; i < _count; i++)
            {
                if (string.Equals(_names[i], candidate, StringComparison.Ordinal))
                {
                    return;
                }
            }

            Span<int> scratch = stackalloc int[2 * (MaxCompared + 1)];
            int distance = Distance(requested[..Math.Min(requested.Length, MaxCompared)], candidate.AsSpan(0, Math.Min(candidate.Length, MaxCompared)), scratch);
            if (_count == MaxResults && distance >= _distances[MaxResults - 1])
            {
                return;
            }

            int position = _count < MaxResults ? _count : MaxResults - 1;
            while (position > 0 && _distances[position - 1] > distance)
            {
                _names[position] = _names[position - 1];
                _distances[position] = _distances[position - 1];
                position--;
            }

            _names[position] = candidate;
            _distances[position] = distance;
            if (_count < MaxResults)
            {
                _count++;
            }
        }

        public string[] ToArray()
        {
            string[] result = new string[_count];
            for (int i = 0; i < _count; i++)
            {
                result[i] = _names[i]!;
            }

            return result;
        }

        private static int Distance(ReadOnlySpan<char> a, ReadOnlySpan<char> b, Span<int> scratch)
        {
            Span<int> previous = scratch[..(b.Length + 1)];
            Span<int> current = scratch.Slice(b.Length + 1, b.Length + 1);
            for (int j = 0; j <= b.Length; j++)
            {
                previous[j] = 2 * j;
            }

            for (int i = 1; i <= a.Length; i++)
            {
                current[0] = 2 * i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int substitute = previous[j - 1] + Substitution(a[i - 1], b[j - 1]);
                    int delete = previous[j] + 2;
                    int insert = current[j - 1] + 2;
                    current[j] = Math.Min(substitute, Math.Min(delete, insert));
                }

                Span<int> swap = previous;
                previous = current;
                current = swap;
            }

            return previous[b.Length];
        }

        private static int Substitution(char x, char y)
        {
            if (x == y)
            {
                return 0;
            }

            return char.ToUpperInvariant(x) == char.ToUpperInvariant(y) ? 1 : 2;
        }
    }
}

/// <summary>
/// The outcome of <see cref="RefAliases.Normalize(Presentation, string)"/>: the canonical ref, or why there is none: a syntax error in the
/// text as written, or a well-formed alias that does not resolve (spec 38 FR-AIX-004, FR-AIX-102).
/// </summary>
/// <remarks><c>default(RefAliasResult)</c> has neither a ref nor an error and is not <see cref="Succeeded"/>.</remarks>
public readonly struct RefAliasResult : IEquatable<RefAliasResult>
{
    /// <summary>Initializes a result.</summary>
    /// <param name="reference">The canonical ref, or <see langword="null"/>.</param>
    /// <param name="syntaxError">The syntax error, or <see langword="null"/>.</param>
    /// <param name="error">The resolution error, or <see langword="null"/>.</param>
    internal RefAliasResult(ElementRef? reference, RefSyntaxError? syntaxError, RefError? error)
    {
        Ref = reference;
        SyntaxError = syntaxError;
        Error = error;
    }

    /// <summary>Gets the canonical ref, or <see langword="null"/> when the text is not a ref or an alias does not resolve.</summary>
    public ElementRef? Ref { get; }

    /// <summary>Gets where the text, as written, is not a canonical ref or an alias, or <see langword="null"/> when it is well-formed.</summary>
    public RefSyntaxError? SyntaxError { get; }

    /// <summary>
    /// Gets where and why a well-formed alias does not resolve (an unknown position or name, an ambiguous name, an alias after a
    /// node that is not a page), or <see langword="null"/>.
    /// </summary>
    public RefError? Error { get; }

    /// <summary>Gets a value indicating whether the text normalized to <see cref="Ref"/>.</summary>
    [MemberNotNullWhen(true, nameof(Ref))]
    public bool Succeeded => Ref is not null;

    /// <summary>Gets a message for a failure that a person or a model can act on, or <see langword="null"/> when the text normalized.</summary>
    public string? Message => Error?.Message ?? (SyntaxError is null ? null : "The text is not an element ref: " + SyntaxError + ".");

    /// <summary>Tells whether two results are equal.</summary>
    /// <param name="left">The left result.</param>
    /// <param name="right">The right result.</param>
    /// <returns><see langword="true"/> when they have the same ref and errors (by reference).</returns>
    public static bool operator ==(RefAliasResult left, RefAliasResult right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two results differ.</summary>
    /// <param name="left">The left result.</param>
    /// <param name="right">The right result.</param>
    /// <returns><see langword="true"/> when they differ in ref or error.</returns>
    public static bool operator !=(RefAliasResult left, RefAliasResult right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this result equals another: the same ref and the same errors, all by reference.</summary>
    /// <param name="other">The other result.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    public bool Equals(RefAliasResult other)
    {
        return ReferenceEquals(Ref, other.Ref) && ReferenceEquals(SyntaxError, other.SyntaxError) && ReferenceEquals(Error, other.Error);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RefAliasResult other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Ref, SyntaxError, Error);
    }

    /// <summary>Returns the canonical ref, or the message of the failure.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return Ref?.ToString() ?? Message ?? "not normalized";
    }
}
