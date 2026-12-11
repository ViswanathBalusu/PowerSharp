// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Equations;

/// <summary>
/// A node of the syntax tree that <see cref="LatexParser"/> builds from LaTeX math input (spec 19 section 6.3). The mappers of chapter 19
/// section 6.3 turn the tree into math nodes; the tree itself only records what the input says and where.
/// </summary>
/// <remarks>
/// <para>
/// Every node knows its place in the input: <see cref="Start"/> is the zero-based UTF-16 offset of its first character and <see cref="Length"/>
/// covers it through its last character. A tree is at most <c>Math.MaxNestingDepth</c> groups deep, so the walks over it may recurse.
/// </para>
/// <para>
/// <see cref="ToString"/> gives a compact canonical form for tests, fuzzing and diagnostics: a braced or implicit group is <c>{…}</c>, an optional
/// argument <c>[…]</c>, a command <c>\name</c> followed by its arguments, scripts <c>(script base _{…} ^{…})</c>, an environment
/// <c>(\begin{name} (row {…} {…}))</c>, a delimited group <c>(\left( {…} \right))</c>, text <c>(\text "…")</c> and raw arguments <c>"…"</c>.
/// </para>
/// </remarks>
internal abstract class LatexSyntax
{
    /// <summary>Initializes a node.</summary>
    /// <param name="start">The offset of the first character of the node.</param>
    /// <param name="length">The number of UTF-16 code units of the node.</param>
    private protected LatexSyntax(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        Start = start;
        Length = length;
    }

    /// <summary>Gets the zero-based UTF-16 offset of the first character of the node in the input.</summary>
    public int Start { get; }

    /// <summary>Gets the number of UTF-16 code units the node covers.</summary>
    public int Length { get; }

    /// <summary>Gets the offset just after the node.</summary>
    public int End => Start + Length;

    /// <summary>Returns the canonical form of the node (see the remarks of <see cref="LatexSyntax"/>).</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        WriteTo(builder);
        return builder.ToString();
    }

    /// <summary>Appends the canonical form of the node.</summary>
    /// <param name="builder">The builder.</param>
    internal abstract void WriteTo(StringBuilder builder);

    /// <summary>Appends the canonical form of each node, separated by one space.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="nodes">The nodes.</param>
    private protected static void WriteAll(StringBuilder builder, IReadOnlyList<LatexSyntax> nodes)
    {
        for (int i = 0; i < nodes.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(' ');
            }

            nodes[i].WriteTo(builder);
        }
    }
}

/// <summary>The kinds of <see cref="LatexGroup"/>.</summary>
internal enum LatexGroupKind : byte
{
    /// <summary>The whole input.</summary>
    Formula,

    /// <summary>A group written with braces, <c>{…}</c>, as an atom or as an argument.</summary>
    Braced,

    /// <summary>
    /// A group the input did not brace: a single-token argument (<c>\frac12</c>, <c>x^2</c>), a cell of an environment, a part of a delimited
    /// group, or math inside text (<c>$…$</c>).
    /// </summary>
    Implicit,

    /// <summary>An optional argument, <c>[…]</c>.</summary>
    Optional,
}

/// <summary>A sequence of terms: the input, a braced group, an argument, a cell or a part of a delimited group.</summary>
internal sealed class LatexGroup : LatexSyntax
{
    /// <summary>Initializes a group.</summary>
    /// <param name="start">The offset of the first character, the opening brace or bracket included.</param>
    /// <param name="length">The length, the closing brace or bracket included.</param>
    /// <param name="kind">How the group was written.</param>
    /// <param name="items">The terms of the group, in input order.</param>
    internal LatexGroup(int start, int length, LatexGroupKind kind, IReadOnlyList<LatexSyntax> items)
        : base(start, length)
    {
        ArgumentNullException.ThrowIfNull(items);
        Kind = kind;
        Items = items;
    }

    /// <summary>Gets how the group was written.</summary>
    public LatexGroupKind Kind { get; }

    /// <summary>Gets the terms of the group, in input order.</summary>
    public IReadOnlyList<LatexSyntax> Items { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        switch (Kind)
        {
            case LatexGroupKind.Formula:
                WriteAll(builder, Items);
                break;
            case LatexGroupKind.Optional:
                builder.Append('[');
                WriteAll(builder, Items);
                builder.Append(']');
                break;
            default:
                builder.Append('{');
                WriteAll(builder, Items);
                builder.Append('}');
                break;
        }
    }
}

/// <summary>A character of the input: a letter, a digit, an operator, a bracket or any other code point, including <c>~</c> (a tie).</summary>
internal sealed class LatexCharacter : LatexSyntax
{
    /// <summary>Initializes a character.</summary>
    /// <param name="start">The offset of the character.</param>
    /// <param name="length">1, or 2 for a surrogate pair.</param>
    /// <param name="codePoint">The code point.</param>
    internal LatexCharacter(int start, int length, int codePoint)
        : base(start, length)
    {
        CodePoint = codePoint;
    }

    /// <summary>Gets the code point.</summary>
    public int CodePoint { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        if (CodePoint <= ' ' || CodePoint is (>= 0x7F and <= 0xA0) || (CodePoint <= 0xFFFF && char.IsWhiteSpace((char)CodePoint)))
        {
            builder.Append("U+").Append(CodePoint.ToString("X4", CultureInfo.InvariantCulture));
            return;
        }

        builder.Append(char.ConvertFromUtf32(CodePoint));
    }
}

/// <summary>How a <see cref="LatexCommand"/> was resolved.</summary>
internal enum LatexCommandKind : byte
{
    /// <summary>A command of the command table with its arguments (<see cref="LatexCommands"/>).</summary>
    Command,

    /// <summary>A symbol of the symbol table (<see cref="LatexSymbols"/>), which takes no argument.</summary>
    Symbol,

    /// <summary>An unknown command kept because the caller allowed unknown commands as text (FR-MTH-112); it takes no argument.</summary>
    Unknown,
}

/// <summary>A control word or control symbol with its arguments.</summary>
internal sealed class LatexCommand : LatexSyntax
{
    /// <summary>Initializes a command.</summary>
    /// <param name="start">The offset of the backslash.</param>
    /// <param name="length">The length through the last argument.</param>
    /// <param name="name">The name without the backslash (<c>frac</c>, <c>,</c>, a single space for a control space).</param>
    /// <param name="kind">How the command was resolved.</param>
    /// <param name="isStarred">Whether the star form was written (<c>\operatorname*</c>).</param>
    /// <param name="arguments">The arguments in the order of the command's signature; an absent optional argument is <see langword="null"/>.</param>
    /// <param name="codePoint">The code point of a <see cref="LatexCommandKind.Symbol"/>; 0 otherwise.</param>
    internal LatexCommand(int start, int length, string name, LatexCommandKind kind, bool isStarred, IReadOnlyList<LatexSyntax?> arguments, int codePoint = 0)
        : base(start, length)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(arguments);
        Name = name;
        Kind = kind;
        IsStarred = isStarred;
        Arguments = arguments;
        CodePoint = codePoint;
    }

    /// <summary>Gets the name without the backslash.</summary>
    public string Name { get; }

    /// <summary>Gets how the command was resolved.</summary>
    public LatexCommandKind Kind { get; }

    /// <summary>Gets a value indicating whether the star form was written.</summary>
    public bool IsStarred { get; }

    /// <summary>
    /// Gets the arguments in the order of the signature: a <see cref="LatexGroup"/> for a math argument, a <see cref="LatexText"/> for a text
    /// argument, a <see cref="LatexRaw"/> for a raw argument, a <see cref="LatexCharacter"/> or a symbol <see cref="LatexCommand"/> for a
    /// delimiter, and <see langword="null"/> for an absent optional argument.
    /// </summary>
    public IReadOnlyList<LatexSyntax?> Arguments { get; }

    /// <summary>Gets the code point of a symbol; 0 for other commands.</summary>
    public int CodePoint { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append('\\').Append(Name);
        if (IsStarred)
        {
            builder.Append('*');
        }

        if (Kind == LatexCommandKind.Unknown)
        {
            builder.Append('?');
        }

        foreach (LatexSyntax? argument in Arguments)
        {
            argument?.WriteTo(builder);
        }
    }
}

/// <summary>How a limits modifier after an operator places its scripts (FR-MTH-119).</summary>
internal enum LatexLimitsModifier : byte
{
    /// <summary>No modifier was written.</summary>
    None,

    /// <summary><c>\limits</c>: under and over the operator.</summary>
    Limits,

    /// <summary><c>\nolimits</c>: as subscript and superscript.</summary>
    NoLimits,

    /// <summary><c>\displaylimits</c>: the default of the operator.</summary>
    DisplayLimits,
}

/// <summary>An atom with scripts, primes or a limits modifier: <c>x_a^b</c>, <c>f''</c>, <c>\sum\limits_{i}</c>, or scripts without a base.</summary>
internal sealed class LatexScripts : LatexSyntax
{
    /// <summary>Initializes scripts.</summary>
    /// <param name="start">The offset of the base, or of the first script character when there is no base.</param>
    /// <param name="length">The length through the last script.</param>
    /// <param name="base">The atom the scripts attach to, or <see langword="null"/> when the input has none (<c>^2</c> at the start of a group).</param>
    /// <param name="subscript">The subscript, or <see langword="null"/>.</param>
    /// <param name="superscript">The superscript, or <see langword="null"/>.</param>
    /// <param name="primes">The number of primes written right after the base.</param>
    /// <param name="limits">The limits modifier written after the base.</param>
    internal LatexScripts(int start, int length, LatexSyntax? @base, LatexGroup? subscript, LatexGroup? superscript, int primes, LatexLimitsModifier limits)
        : base(start, length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(primes);
        Base = @base;
        Subscript = subscript;
        Superscript = superscript;
        Primes = primes;
        Limits = limits;
    }

    /// <summary>Gets the atom the scripts attach to, or <see langword="null"/>.</summary>
    public LatexSyntax? Base { get; }

    /// <summary>Gets the subscript, or <see langword="null"/>.</summary>
    public LatexGroup? Subscript { get; }

    /// <summary>Gets the superscript, or <see langword="null"/>.</summary>
    public LatexGroup? Superscript { get; }

    /// <summary>Gets the number of primes written right after the base (<c>f''</c> has 2).</summary>
    public int Primes { get; }

    /// <summary>Gets the limits modifier written after the base.</summary>
    public LatexLimitsModifier Limits { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append("(script ");
        if (Base is null)
        {
            builder.Append("()");
        }
        else
        {
            Base.WriteTo(builder);
        }

        switch (Limits)
        {
            case LatexLimitsModifier.Limits:
                builder.Append(@" \limits");
                break;
            case LatexLimitsModifier.NoLimits:
                builder.Append(@" \nolimits");
                break;
            case LatexLimitsModifier.DisplayLimits:
                builder.Append(@" \displaylimits");
                break;
            default:
                break;
        }

        if (Primes > 0)
        {
            builder.Append(' ').Append('\'', Primes);
        }

        if (Subscript is not null)
        {
            builder.Append(" _");
            Subscript.WriteTo(builder);
        }

        if (Superscript is not null)
        {
            builder.Append(" ^");
            Superscript.WriteTo(builder);
        }

        builder.Append(')');
    }
}

/// <summary>An environment, <c>\begin{name} … \end{name}</c>, with its rows of cells.</summary>
internal sealed class LatexEnvironment : LatexSyntax
{
    /// <summary>Initializes an environment.</summary>
    /// <param name="start">The offset of <c>\begin</c>.</param>
    /// <param name="length">The length through the closing brace of <c>\end{name}</c>.</param>
    /// <param name="name">The environment name, with its star (<c>align*</c>).</param>
    /// <param name="position">The raw optional position argument (<c>[t]</c>), or <see langword="null"/>.</param>
    /// <param name="columns">The raw column specification of <c>array</c>, or <see langword="null"/>.</param>
    /// <param name="rows">The rows; each holds at least one cell.</param>
    internal LatexEnvironment(int start, int length, string name, LatexRaw? position, LatexRaw? columns, IReadOnlyList<IReadOnlyList<LatexGroup>> rows)
        : base(start, length)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(rows);
        Name = name;
        Position = position;
        Columns = columns;
        Rows = rows;
    }

    /// <summary>Gets the environment name, with its star.</summary>
    public string Name { get; }

    /// <summary>Gets the raw optional position argument, or <see langword="null"/>.</summary>
    public LatexRaw? Position { get; }

    /// <summary>Gets the raw column specification, or <see langword="null"/>.</summary>
    public LatexRaw? Columns { get; }

    /// <summary>
    /// Gets the rows. Every row holds at least one cell; a row break right before <c>\end</c> does not start a row of its own, as in LaTeX.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<LatexGroup>> Rows { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append(@"(\begin{").Append(Name).Append('}');
        if (Position is not null)
        {
            builder.Append('[');
            Position.WriteTo(builder);
            builder.Append(']');
        }

        if (Columns is not null)
        {
            builder.Append('{');
            Columns.WriteTo(builder);
            builder.Append('}');
        }

        foreach (IReadOnlyList<LatexGroup> row in Rows)
        {
            builder.Append(" (row ");
            WriteAll(builder, row);
            builder.Append(')');
        }

        builder.Append(')');
    }
}

/// <summary>A delimited group, <c>\left( … \middle| … \right)</c> (FR-MTH-114).</summary>
internal sealed class LatexDelimited : LatexSyntax
{
    /// <summary>Initializes a delimited group.</summary>
    /// <param name="start">The offset of <c>\left</c>.</param>
    /// <param name="length">The length through the closing delimiter.</param>
    /// <param name="open">The opening delimiter: a <see cref="LatexCharacter"/> (<c>.</c> for none) or a symbol <see cref="LatexCommand"/>.</param>
    /// <param name="parts">The parts between the delimiters; one more than <paramref name="middles"/>.</param>
    /// <param name="middles">The <c>\middle</c> delimiters.</param>
    /// <param name="close">The closing delimiter.</param>
    internal LatexDelimited(int start, int length, LatexSyntax open, IReadOnlyList<LatexGroup> parts, IReadOnlyList<LatexSyntax> middles, LatexSyntax close)
        : base(start, length)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(middles);
        ArgumentNullException.ThrowIfNull(close);
        if (parts.Count != middles.Count + 1)
        {
            throw new ArgumentException("A delimited group has one more part than middle delimiters.", nameof(parts));
        }

        Open = open;
        Parts = parts;
        Middles = middles;
        Close = close;
    }

    /// <summary>Gets the opening delimiter.</summary>
    public LatexSyntax Open { get; }

    /// <summary>Gets the parts between the delimiters.</summary>
    public IReadOnlyList<LatexGroup> Parts { get; }

    /// <summary>Gets the <c>\middle</c> delimiters.</summary>
    public IReadOnlyList<LatexSyntax> Middles { get; }

    /// <summary>Gets the closing delimiter.</summary>
    public LatexSyntax Close { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append(@"(\left");
        Open.WriteTo(builder);
        for (int i = 0; i < Parts.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(@" \middle");
                Middles[i - 1].WriteTo(builder);
            }

            builder.Append(' ');
            Parts[i].WriteTo(builder);
        }

        builder.Append(@" \right");
        Close.WriteTo(builder);
        builder.Append(')');
    }
}

/// <summary>The argument of a text command (<c>\text{…}</c>, <c>\mbox{…}</c>, FR-MTH-116): text spans, nested text commands and math in <c>$…$</c>.</summary>
internal sealed class LatexText : LatexSyntax
{
    /// <summary>Initializes text.</summary>
    /// <param name="start">The offset of the opening brace, or of the single character of an unbraced argument.</param>
    /// <param name="length">The length through the closing brace.</param>
    /// <param name="parts">The parts: <see cref="LatexTextSpan"/>, <see cref="LatexCommand"/> of a nested text command, and <see cref="LatexGroup"/> of math.</param>
    internal LatexText(int start, int length, IReadOnlyList<LatexSyntax> parts)
        : base(start, length)
    {
        ArgumentNullException.ThrowIfNull(parts);
        Parts = parts;
    }

    /// <summary>
    /// Gets the parts in input order: <see cref="LatexTextSpan"/> for text, with escapes resolved and white space collapsed to one space;
    /// <see cref="LatexCommand"/> for a nested text command, whose argument is again a <see cref="LatexText"/>; and an implicit
    /// <see cref="LatexGroup"/> for math written in <c>$…$</c>.
    /// </summary>
    public IReadOnlyList<LatexSyntax> Parts { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append('(');
        WriteAll(builder, Parts);
        builder.Append(')');
    }
}

/// <summary>A run of text inside a text argument.</summary>
internal sealed class LatexTextSpan : LatexSyntax
{
    /// <summary>Initializes a span.</summary>
    /// <param name="start">The offset of the first character that produced the text.</param>
    /// <param name="length">The length through the last character that produced the text.</param>
    /// <param name="text">The text, with escapes resolved.</param>
    internal LatexTextSpan(int start, int length, string text)
        : base(start, length)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
    }

    /// <summary>Gets the text, with escapes resolved and white space collapsed.</summary>
    public string Text { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append('"').Append(Text).Append('"');
    }
}

/// <summary>A raw argument that is not a formula: an environment option, a column specification, a colour, a colour model or a label.</summary>
internal sealed class LatexRaw : LatexSyntax
{
    /// <summary>Initializes a raw argument.</summary>
    /// <param name="start">The offset of the first character inside the brackets or braces.</param>
    /// <param name="length">The length of the raw text.</param>
    /// <param name="value">The raw text, verbatim.</param>
    internal LatexRaw(int start, int length, string value)
        : base(start, length)
    {
        ArgumentNullException.ThrowIfNull(value);
        Value = value;
    }

    /// <summary>Gets the raw text, verbatim.</summary>
    public string Value { get; }

    /// <inheritdoc/>
    internal override void WriteTo(StringBuilder builder)
    {
        builder.Append('"').Append(Value).Append('"');
    }
}
