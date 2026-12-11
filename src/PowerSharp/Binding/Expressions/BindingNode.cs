// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Binding.Expressions;

/// <summary>The kinds of binding node.</summary>
internal enum BindingNodeKind
{
    /// <summary>Literal text.</summary>
    Text,

    /// <summary>A value tag <c>{{path | filter}}</c>.</summary>
    Value,

    /// <summary>The open tag <c>{{#each path}}</c>.</summary>
    Each,

    /// <summary>The open tag <c>{{#if path}}</c>.</summary>
    If,

    /// <summary>The tag <c>{{else}}</c>.</summary>
    Else,

    /// <summary>A close tag <c>{{/each}}</c> or <c>{{/if}}</c>.</summary>
    Close,
}

/// <summary>The block constructs of the binding language.</summary>
internal enum BindingBlockKind
{
    /// <summary><c>#each</c>.</summary>
    Each,

    /// <summary><c>#if</c>.</summary>
    If,
}

/// <summary>The loop variables a path can name instead of data (FR-ENH-047).</summary>
internal enum BindingLoopVariable
{
    /// <summary>The path names data, not a loop variable.</summary>
    None,

    /// <summary><c>@index</c>, the zero-based position inside <c>#each</c>.</summary>
    Index,

    /// <summary><c>@first</c>, true for the first item.</summary>
    First,

    /// <summary><c>@last</c>, true for the last item.</summary>
    Last,
}

/// <summary>The kinds of filter argument.</summary>
internal enum BindingArgumentKind
{
    /// <summary>A quoted string.</summary>
    String,

    /// <summary>A decimal number.</summary>
    Number,
}

/// <summary>
/// A node of a parsed binding template. Nodes are flat and keep their source position: the nodes of one parse
/// tile the input without gaps, so a consumer can map every node back to the text it came from. Blocks are not
/// nested in the node list; open, <c>else</c> and close nodes appear in source order (T40.06.01).
/// </summary>
internal abstract class BindingNode
{
    private protected BindingNode(int offset, int length)
    {
        Offset = offset;
        Length = length;
    }

    /// <summary>Gets the kind of the node.</summary>
    public abstract BindingNodeKind Kind { get; }

    /// <summary>Gets the zero-based UTF-16 offset of the node in the source text.</summary>
    public int Offset { get; }

    /// <summary>Gets the length of the node in the source text, in UTF-16 code units.</summary>
    public int Length { get; }

    /// <summary>Gets the offset just after the node.</summary>
    public int End => Offset + Length;

    /// <summary>Returns the canonical source text of the node, which parses back to an equivalent node.</summary>
    /// <returns>The canonical source text.</returns>
    public sealed override string ToString()
    {
        var builder = new StringBuilder();
        AppendTo(builder);
        return builder.ToString();
    }

    /// <summary>Appends the canonical source text of the node.</summary>
    /// <param name="builder">The builder to append to.</param>
    internal abstract void AppendTo(StringBuilder builder);

    /// <summary>Appends the text of the block keyword (<c>each</c> or <c>if</c>).</summary>
    /// <param name="builder">The builder to append to.</param>
    /// <param name="block">The block kind.</param>
    private protected static void AppendKeyword(StringBuilder builder, BindingBlockKind block)
    {
        builder.Append(KeywordOf(block));
    }

    /// <summary>Gets the keyword of a block kind.</summary>
    /// <param name="block">The block kind.</param>
    /// <returns><c>each</c> or <c>if</c>.</returns>
    internal static string KeywordOf(BindingBlockKind block)
    {
        return block == BindingBlockKind.Each ? "each" : "if";
    }
}

/// <summary>Literal text between tags, with <c>\{{</c> already replaced by <c>{{</c>.</summary>
internal sealed class BindingTextNode : BindingNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset.</param>
    /// <param name="length">The source length, including the backslashes of escapes.</param>
    /// <param name="text">The literal text.</param>
    public BindingTextNode(int offset, int length, string text)
        : base(offset, length)
    {
        Text = text;
    }

    /// <inheritdoc/>
    public override BindingNodeKind Kind => BindingNodeKind.Text;

    /// <summary>Gets the literal text, with escapes resolved.</summary>
    public string Text { get; }

    /// <inheritdoc/>
    internal override void AppendTo(StringBuilder builder)
    {
        // Every "{{" in literal text came from an escape (a tag start is never text), so it is printed escaped.
        int index = 0;
        while (index < Text.Length)
        {
            if (Text[index] == '{' && index + 1 < Text.Length && Text[index + 1] == '{')
            {
                builder.Append("\\{{");
                index += 2;
            }
            else
            {
                builder.Append(Text[index]);
                index++;
            }
        }
    }
}

/// <summary>A value tag: a path followed by zero or more filters.</summary>
internal sealed class BindingValueNode : BindingNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset of the opening braces.</param>
    /// <param name="length">The source length of the whole tag.</param>
    /// <param name="path">The path.</param>
    /// <param name="filters">The filters in application order.</param>
    public BindingValueNode(int offset, int length, BindingPath path, IReadOnlyList<BindingFilterCall> filters)
        : base(offset, length)
    {
        Path = path;
        Filters = filters;
    }

    /// <inheritdoc/>
    public override BindingNodeKind Kind => BindingNodeKind.Value;

    /// <summary>Gets the path of the value.</summary>
    public BindingPath Path { get; }

    /// <summary>Gets the filters in application order.</summary>
    public IReadOnlyList<BindingFilterCall> Filters { get; }

    /// <inheritdoc/>
    internal override void AppendTo(StringBuilder builder)
    {
        builder.Append("{{");
        Path.AppendTo(builder);
        foreach (BindingFilterCall filter in Filters)
        {
            builder.Append(" | ");
            filter.AppendTo(builder);
        }

        builder.Append("}}");
    }
}

/// <summary>The open tag of a block: <c>{{#each path}}</c> or <c>{{#if path}}</c>.</summary>
internal sealed class BindingBlockOpenNode : BindingNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset of the opening braces.</param>
    /// <param name="length">The source length of the whole tag.</param>
    /// <param name="block">The block kind.</param>
    /// <param name="path">The path the block iterates or tests.</param>
    public BindingBlockOpenNode(int offset, int length, BindingBlockKind block, BindingPath path)
        : base(offset, length)
    {
        Block = block;
        Path = path;
    }

    /// <inheritdoc/>
    public override BindingNodeKind Kind => Block == BindingBlockKind.Each ? BindingNodeKind.Each : BindingNodeKind.If;

    /// <summary>Gets the block kind.</summary>
    public BindingBlockKind Block { get; }

    /// <summary>Gets the path the block iterates or tests.</summary>
    public BindingPath Path { get; }

    /// <inheritdoc/>
    internal override void AppendTo(StringBuilder builder)
    {
        builder.Append("{{#");
        AppendKeyword(builder, Block);
        builder.Append(' ');
        Path.AppendTo(builder);
        builder.Append("}}");
    }
}

/// <summary>The tag <c>{{else}}</c>.</summary>
internal sealed class BindingElseNode : BindingNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset of the opening braces.</param>
    /// <param name="length">The source length of the whole tag.</param>
    public BindingElseNode(int offset, int length)
        : base(offset, length)
    {
    }

    /// <inheritdoc/>
    public override BindingNodeKind Kind => BindingNodeKind.Else;

    /// <inheritdoc/>
    internal override void AppendTo(StringBuilder builder)
    {
        builder.Append("{{else}}");
    }
}

/// <summary>A close tag: <c>{{/each}}</c> or <c>{{/if}}</c>.</summary>
internal sealed class BindingCloseNode : BindingNode
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset of the opening braces.</param>
    /// <param name="length">The source length of the whole tag.</param>
    /// <param name="block">The kind of block the tag closes.</param>
    public BindingCloseNode(int offset, int length, BindingBlockKind block)
        : base(offset, length)
    {
        Block = block;
    }

    /// <inheritdoc/>
    public override BindingNodeKind Kind => BindingNodeKind.Close;

    /// <summary>Gets the kind of block the tag closes.</summary>
    public BindingBlockKind Block { get; }

    /// <inheritdoc/>
    internal override void AppendTo(StringBuilder builder)
    {
        builder.Append("{{/");
        AppendKeyword(builder, Block);
        builder.Append("}}");
    }
}

/// <summary>One step of a data path: an object key or an array index.</summary>
internal sealed class BindingPathSegment
{
    private BindingPathSegment(string? key, int index)
    {
        Key = key;
        Index = index;
    }

    /// <summary>Gets a value indicating whether the segment is an array index.</summary>
    public bool IsIndex => Key is null;

    /// <summary>Gets the object key, or <see langword="null"/> for an index segment.</summary>
    public string? Key { get; }

    /// <summary>Gets the zero-based array index, or -1 for a key segment.</summary>
    public int Index { get; }

    /// <summary>Creates a key segment.</summary>
    /// <param name="key">The object key.</param>
    /// <returns>The segment.</returns>
    public static BindingPathSegment FromKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return new BindingPathSegment(key, -1);
    }

    /// <summary>Creates an index segment.</summary>
    /// <param name="index">The zero-based array index.</param>
    /// <returns>The segment.</returns>
    public static BindingPathSegment FromIndex(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new BindingPathSegment(null, index);
    }
}

/// <summary>
/// A path: zero or more <c>../</c> parent steps, then either a loop variable (<c>@index</c>, <c>@first</c>,
/// <c>@last</c>) or data segments such as <c>a.b[0]["x y"]</c>.
/// </summary>
internal sealed class BindingPath
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset of the first token of the path.</param>
    /// <param name="length">The source length of the path.</param>
    /// <param name="parents">The number of leading <c>../</c> steps.</param>
    /// <param name="variable">The loop variable, or <see cref="BindingLoopVariable.None"/>.</param>
    /// <param name="segments">The data segments; empty exactly when <paramref name="variable"/> is not <see cref="BindingLoopVariable.None"/>.</param>
    public BindingPath(int offset, int length, int parents, BindingLoopVariable variable, IReadOnlyList<BindingPathSegment> segments)
    {
        Offset = offset;
        Length = length;
        Parents = parents;
        Variable = variable;
        Segments = segments;
    }

    /// <summary>Gets the source offset of the path.</summary>
    public int Offset { get; }

    /// <summary>Gets the source length of the path.</summary>
    public int Length { get; }

    /// <summary>Gets the number of leading <c>../</c> steps (scopes to walk up).</summary>
    public int Parents { get; }

    /// <summary>Gets the loop variable the path names, or <see cref="BindingLoopVariable.None"/>.</summary>
    public BindingLoopVariable Variable { get; }

    /// <summary>Gets the data segments (empty for a loop variable).</summary>
    public IReadOnlyList<BindingPathSegment> Segments { get; }

    /// <summary>Returns the canonical source text of the path.</summary>
    /// <returns>The canonical source text.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        AppendTo(builder);
        return builder.ToString();
    }

    internal void AppendTo(StringBuilder builder)
    {
        for (int i = 0; i < Parents; i++)
        {
            builder.Append("../");
        }

        switch (Variable)
        {
            case BindingLoopVariable.Index:
                builder.Append("@index");
                return;
            case BindingLoopVariable.First:
                builder.Append("@first");
                return;
            case BindingLoopVariable.Last:
                builder.Append("@last");
                return;
        }

        for (int i = 0; i < Segments.Count; i++)
        {
            BindingPathSegment segment = Segments[i];
            if (segment.IsIndex)
            {
                builder.Append('[').Append(segment.Index.ToString(CultureInfo.InvariantCulture)).Append(']');
            }
            else if (BindingLexer.IsIdentifier(segment.Key!) && !(i == 0 && segment.Key == "else"))
            {
                if (i > 0)
                {
                    builder.Append('.');
                }

                builder.Append(segment.Key);
            }
            else
            {
                builder.Append('[');
                AppendQuoted(builder, segment.Key!);
                builder.Append(']');
            }
        }
    }

    internal static void AppendQuoted(StringBuilder builder, string value)
    {
        builder.Append('"');
        foreach (char c in value)
        {
            if (c is '\\' or '"')
            {
                builder.Append('\\');
            }

            builder.Append(c);
        }

        builder.Append('"');
    }
}

/// <summary>A literal filter argument: a string or a decimal number.</summary>
internal sealed class BindingArgument
{
    private BindingArgument(BindingArgumentKind kind, string? text, decimal number, int offset, int length)
    {
        Kind = kind;
        Text = text;
        Number = number;
        Offset = offset;
        Length = length;
    }

    /// <summary>Gets the kind of the argument.</summary>
    public BindingArgumentKind Kind { get; }

    /// <summary>Gets the string value, or <see langword="null"/> for a number.</summary>
    public string? Text { get; }

    /// <summary>Gets the numeric value (zero for a string).</summary>
    public decimal Number { get; }

    /// <summary>Gets the source offset of the argument.</summary>
    public int Offset { get; }

    /// <summary>Gets the source length of the argument.</summary>
    public int Length { get; }

    /// <summary>Creates a string argument.</summary>
    /// <param name="value">The unescaped string.</param>
    /// <param name="offset">The source offset.</param>
    /// <param name="length">The source length.</param>
    /// <returns>The argument.</returns>
    public static BindingArgument FromString(string value, int offset, int length)
    {
        return new BindingArgument(BindingArgumentKind.String, value, 0m, offset, length);
    }

    /// <summary>Creates a number argument.</summary>
    /// <param name="value">The number.</param>
    /// <param name="offset">The source offset.</param>
    /// <param name="length">The source length.</param>
    /// <returns>The argument.</returns>
    public static BindingArgument FromNumber(decimal value, int offset, int length)
    {
        return new BindingArgument(BindingArgumentKind.Number, null, value, offset, length);
    }

    /// <summary>Returns the canonical source text of the argument.</summary>
    /// <returns>The canonical source text.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        AppendTo(builder);
        return builder.ToString();
    }

    internal void AppendTo(StringBuilder builder)
    {
        if (Kind == BindingArgumentKind.String)
        {
            BindingPath.AppendQuoted(builder, Text!);
        }
        else
        {
            builder.Append(Number.ToString(CultureInfo.InvariantCulture));
        }
    }
}

/// <summary>A filter application: a name and its literal arguments.</summary>
internal sealed class BindingFilterCall
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="offset">The source offset of the filter name.</param>
    /// <param name="length">The source length of the filter, including its arguments.</param>
    /// <param name="name">The filter name.</param>
    /// <param name="arguments">The literal arguments.</param>
    public BindingFilterCall(int offset, int length, string name, IReadOnlyList<BindingArgument> arguments)
    {
        Offset = offset;
        Length = length;
        Name = name;
        Arguments = arguments;
    }

    /// <summary>Gets the source offset of the filter name.</summary>
    public int Offset { get; }

    /// <summary>Gets the source length of the filter, including its arguments.</summary>
    public int Length { get; }

    /// <summary>Gets the filter name. The parser does not know which filters exist; unknown names are reported when filters run.</summary>
    public string Name { get; }

    /// <summary>Gets the literal arguments.</summary>
    public IReadOnlyList<BindingArgument> Arguments { get; }

    /// <summary>Returns the canonical source text of the filter.</summary>
    /// <returns>The canonical source text.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        AppendTo(builder);
        return builder.ToString();
    }

    internal void AppendTo(StringBuilder builder)
    {
        builder.Append(Name);
        if (Arguments.Count == 0)
        {
            return;
        }

        builder.Append('(');
        for (int i = 0; i < Arguments.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(", ");
            }

            Arguments[i].AppendTo(builder);
        }

        builder.Append(')');
    }
}
