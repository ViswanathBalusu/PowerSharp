// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;

namespace PowerSharp.Localization;

/// <summary>
/// An XLIFF 2.x document as <see cref="XliffReader"/> read it (spec 40 FR-ENH-141): the languages, the files and the translation units
/// with their source, target and inline codes. It is a plain in-memory model of what the document says; it does not touch a
/// presentation, and the import task applies it.
/// </summary>
internal sealed class XliffDocument
{
    internal XliffDocument(string version, string sourceLanguage, string? targetLanguage, XliffFileInfo[] files, XliffReadUnit[] units)
    {
        Version = version;
        SourceLanguage = sourceLanguage;
        TargetLanguage = targetLanguage;
        Files = new ReadOnlyCollection<XliffFileInfo>(files);
        Units = new ReadOnlyCollection<XliffReadUnit>(units);
    }

    /// <summary>Gets the <c>version</c> of the document, for example <c>2.1</c>.</summary>
    internal string Version { get; }

    /// <summary>Gets <c>srcLang</c>, as the document spells it.</summary>
    internal string SourceLanguage { get; }

    /// <summary>Gets <c>trgLang</c>, or <see langword="null"/> when the document declares none.</summary>
    internal string? TargetLanguage { get; }

    /// <summary>Gets the <c>file</c> elements in document order; at least one.</summary>
    internal IReadOnlyList<XliffFileInfo> Files { get; }

    /// <summary>Gets every unit of every file in document order, the units of nested groups included.</summary>
    internal IReadOnlyList<XliffReadUnit> Units { get; }
}

/// <summary>A <c>file</c> element of an XLIFF document.</summary>
internal sealed class XliffFileInfo
{
    internal XliffFileInfo(string id, string? original)
    {
        Id = id;
        Original = original;
    }

    /// <summary>Gets the <c>id</c> of the file. Unit IDs are unique within a file, not across files.</summary>
    internal string Id { get; }

    /// <summary>Gets the <c>original</c> attribute (the name of the document the file was made from), or <see langword="null"/>.</summary>
    internal string? Original { get; }
}

/// <summary>A <c>group</c> element of an XLIFF document, with the group that holds it.</summary>
internal sealed class XliffGroupInfo
{
    internal XliffGroupInfo(string id, string? name, string? type, XliffGroupInfo? parent)
    {
        Id = id;
        Name = name;
        Type = type;
        Parent = parent;
    }

    /// <summary>Gets the <c>id</c> of the group.</summary>
    internal string Id { get; }

    /// <summary>Gets the <c>name</c> attribute, or <see langword="null"/>.</summary>
    internal string? Name { get; }

    /// <summary>Gets the <c>type</c> attribute (the export writes <c>ps:slide</c>, <c>ps:notes</c> and so on), or <see langword="null"/>.</summary>
    internal string? Type { get; }

    /// <summary>Gets the group that holds this one, or <see langword="null"/> for a group directly in a file.</summary>
    internal XliffGroupInfo? Parent { get; }
}

/// <summary>One entry of the <c>originalData</c> of a unit: what the codes that point at it stand for (<c>data</c>).</summary>
internal sealed class XliffReadData
{
    internal XliffReadData(string id, string value)
    {
        Id = id;
        Value = value;
    }

    /// <summary>Gets the <c>id</c> of the entry.</summary>
    internal string Id { get; }

    /// <summary>Gets the content with its <c>cp</c> elements turned back into the characters they stand for.</summary>
    internal string Value { get; }
}

/// <summary>A translation unit as read from a document: its source, its target when there is one, and the data its codes point at.</summary>
internal sealed class XliffReadUnit
{
    internal XliffReadUnit(
        string id,
        string? name,
        string? type,
        bool translatable,
        XliffFileInfo file,
        XliffGroupInfo? group,
        XliffReadData[] data,
        XliffReadSegment[] segments)
    {
        Id = id;
        Name = name;
        Type = type;
        Translatable = translatable;
        File = file;
        Group = group;
        Data = new ReadOnlyCollection<XliffReadData>(data);
        Segments = new ReadOnlyCollection<XliffReadSegment>(segments);
    }

    /// <summary>Gets the <c>id</c> of the unit.</summary>
    internal string Id { get; }

    /// <summary>Gets the <c>name</c> attribute, or <see langword="null"/>.</summary>
    internal string? Name { get; }

    /// <summary>Gets the <c>type</c> attribute, or <see langword="null"/>.</summary>
    internal string? Type { get; }

    /// <summary>
    /// Gets whether the unit is to be translated: <see langword="false"/> when the unit, or the closest group or the file around it that
    /// says so, has <c>translate="no"</c>.
    /// </summary>
    internal bool Translatable { get; }

    /// <summary>Gets the file that holds the unit.</summary>
    internal XliffFileInfo File { get; }

    /// <summary>Gets the innermost group that holds the unit, or <see langword="null"/> for a unit directly in a file.</summary>
    internal XliffGroupInfo? Group { get; }

    /// <summary>Gets the entries of the <c>originalData</c> of the unit in document order; empty when it has none.</summary>
    internal IReadOnlyList<XliffReadData> Data { get; }

    /// <summary>Gets the segments and ignorables of the unit in document order.</summary>
    internal IReadOnlyList<XliffReadSegment> Segments { get; }

    /// <summary>Finds an entry of the original data.</summary>
    /// <param name="id">The <c>id</c> that a code refers to.</param>
    /// <returns>The entry, or <see langword="null"/> when the unit has none with that ID.</returns>
    internal XliffReadData? FindData(string id)
    {
        foreach (XliffReadData data in Data)
        {
            if (string.Equals(data.Id, id, StringComparison.Ordinal))
            {
                return data;
            }
        }

        return null;
    }
}

/// <summary>A <c>segment</c> (or <c>ignorable</c>) of a unit: its source and, when the tool translated it, its target.</summary>
internal sealed class XliffReadSegment
{
    internal XliffReadSegment(string? id, bool isIgnorable, string? state, string? subState, XliffReadContent source, XliffReadContent? target)
    {
        Id = id;
        IsIgnorable = isIgnorable;
        State = state;
        SubState = subState;
        Source = source;
        Target = target;
    }

    /// <summary>Gets the <c>id</c> of the segment, or <see langword="null"/> when it has none.</summary>
    internal string? Id { get; }

    /// <summary>Gets whether this is an <c>ignorable</c> (text between segments that is not translated) and not a <c>segment</c>.</summary>
    internal bool IsIgnorable { get; }

    /// <summary>Gets the <c>state</c> attribute (<c>initial</c>, <c>translated</c>, <c>reviewed</c>, <c>final</c>), or <see langword="null"/>.</summary>
    internal string? State { get; }

    /// <summary>Gets the <c>subState</c> attribute, or <see langword="null"/>.</summary>
    internal string? SubState { get; }

    /// <summary>Gets the <c>source</c>.</summary>
    internal XliffReadContent Source { get; }

    /// <summary>Gets the <c>target</c>, or <see langword="null"/> when the segment has none. An empty target is a target with no nodes.</summary>
    internal XliffReadContent? Target { get; }
}

/// <summary>The content of a <c>source</c> or a <c>target</c>: text and inline codes.</summary>
internal sealed class XliffReadContent
{
    internal XliffReadContent(string? language, XliffReadNode[] nodes)
    {
        Language = language;
        Nodes = new ReadOnlyCollection<XliffReadNode>(nodes);
    }

    /// <summary>Gets the <c>xml:lang</c> of the element, or <see langword="null"/> when it has none.</summary>
    internal string? Language { get; }

    /// <summary>
    /// Gets <c>order</c> of a target: the one-based place of the target among the targets of the unit when a translator moved whole
    /// segments, or <see langword="null"/> for the place of its segment.
    /// </summary>
    internal int? Order { get; init; }

    /// <summary>Gets the top-level nodes in order. Adjacent text is one <see cref="XliffReadText"/>.</summary>
    internal IReadOnlyList<XliffReadNode> Nodes { get; }

    /// <summary>Returns the text without the codes: the text nodes joined, the codes dropped, the content of paired codes kept.</summary>
    /// <returns>The text.</returns>
    internal string ToPlainText()
    {
        var builder = new StringBuilder();
        AppendPlainText(builder, Nodes);
        return builder.ToString();
    }

    private static void AppendPlainText(StringBuilder builder, IReadOnlyList<XliffReadNode> nodes)
    {
        foreach (XliffReadNode node in nodes)
        {
            if (node is XliffReadText text)
            {
                _ = builder.Append(text.Text);
            }
            else if (node is XliffReadCode code)
            {
                AppendPlainText(builder, code.Children);
            }
        }
    }
}

/// <summary>One node of the inline content of a source or target: an <see cref="XliffReadText"/> or an <see cref="XliffReadCode"/>.</summary>
internal abstract class XliffReadNode
{
    private protected XliffReadNode()
    {
    }
}

/// <summary>A piece of plain text. A <c>cp</c> element is part of it as the character it stands for.</summary>
internal sealed class XliffReadText : XliffReadNode
{
    internal XliffReadText(string text)
    {
        Text = text;
    }

    /// <summary>Gets the text, never empty.</summary>
    internal string Text { get; }
}

/// <summary>The kind of an inline element of XLIFF 2.1 (section 4.3.4).</summary>
internal enum XliffReadCodeKind
{
    /// <summary>A placeholder, <c>ph</c>.</summary>
    Placeholder,

    /// <summary>A paired code, <c>pc</c>, that holds <see cref="XliffReadCode.Children"/>.</summary>
    Paired,

    /// <summary>The start of a code whose end is elsewhere, <c>sc</c>.</summary>
    Start,

    /// <summary>The end of a code whose start is elsewhere, <c>ec</c>.</summary>
    End,

    /// <summary>An annotation, <c>mrk</c>, that holds <see cref="XliffReadCode.Children"/>.</summary>
    Marker,

    /// <summary>The start of an annotation whose end is elsewhere, <c>sm</c>.</summary>
    MarkerStart,

    /// <summary>The end of an annotation whose start is elsewhere, <c>em</c>.</summary>
    MarkerEnd,
}

/// <summary>How a translator may move a code relative to the other codes (<c>canReorder</c>).</summary>
internal enum XliffReorder
{
    /// <summary>The code can be moved (<c>yes</c>, the default).</summary>
    Yes,

    /// <summary>The code can be moved except that it must stay the first code of its level (<c>firstNo</c>).</summary>
    FirstNo,

    /// <summary>The code stays where it is relative to the other codes (<c>no</c>).</summary>
    No,
}

/// <summary>
/// An inline element of a source or target: one class for all of them, with the members of its <see cref="Kind"/> set. A member that
/// the kind does not have, or that the document leaves out, is <see langword="null"/>; the flags have the defaults of the standard.
/// </summary>
internal sealed class XliffReadCode : XliffReadNode
{
    private static readonly XliffReadNode[] s_noChildren = [];

    internal XliffReadCode(XliffReadCodeKind kind, string? id, XliffReadNode[]? children)
    {
        Kind = kind;
        Id = id;
        Children = new ReadOnlyCollection<XliffReadNode>(children ?? s_noChildren);
    }

    /// <summary>Gets what kind of element this is.</summary>
    internal XliffReadCodeKind Kind { get; }

    /// <summary>
    /// Gets the <c>id</c>. It is <see langword="null"/> only for an <c>ec</c> that points at its start with <see cref="StartRef"/> and has no ID of its own.
    /// </summary>
    internal string? Id { get; }

    /// <summary>Gets the <c>type</c> (<c>fmt</c>, <c>ui</c>, <c>quote</c>, <c>link</c>, <c>image</c>, <c>other</c> for a code; free for an annotation), or <see langword="null"/>.</summary>
    internal string? Type { get; init; }

    /// <summary>Gets the <c>subType</c> (<c>xlf:b</c>, <c>ps:slide-number</c>), or <see langword="null"/>.</summary>
    internal string? SubType { get; init; }

    /// <summary>Gets <c>canCopy</c>: whether a translator may repeat the code. The default is <see langword="true"/>.</summary>
    internal bool CanCopy { get; init; } = true;

    /// <summary>Gets <c>canDelete</c>: whether a translator may remove the code. The default is <see langword="true"/>.</summary>
    internal bool CanDelete { get; init; } = true;

    /// <summary>Gets <c>canReorder</c>. The default is <see cref="XliffReorder.Yes"/>.</summary>
    internal XliffReorder CanReorder { get; init; } = XliffReorder.Yes;

    /// <summary>Gets <c>copyOf</c>: the ID of the code that this one is a copy of, or <see langword="null"/>.</summary>
    internal string? CopyOf { get; init; }

    /// <summary>Gets <c>dataRef</c> of a placeholder or a start code, <c>dataRefStart</c> of a paired code: the ID of the entry of the original data, or <see langword="null"/>.</summary>
    internal string? DataRef { get; init; }

    /// <summary>Gets <c>dataRefEnd</c> of a paired code, the entry of its end tag, or <see langword="null"/>.</summary>
    internal string? DataRefEnd { get; init; }

    /// <summary>Gets <c>equiv</c> (<c>equivStart</c> of a paired code): the text the code stands for in a rendering, or <see langword="null"/>.</summary>
    internal string? EquivalentText { get; init; }

    /// <summary>Gets <c>equivEnd</c> of a paired code, or <see langword="null"/>.</summary>
    internal string? EquivalentTextEnd { get; init; }

    /// <summary>Gets <c>disp</c> (<c>dispStart</c> of a paired code): a short name for display in a translation tool, or <see langword="null"/>.</summary>
    internal string? Display { get; init; }

    /// <summary>Gets <c>dispEnd</c> of a paired code, or <see langword="null"/>.</summary>
    internal string? DisplayEnd { get; init; }

    /// <summary>Gets <c>isolated</c> of a start or end code: whether the other end is not in this segment. The default is <see langword="false"/>.</summary>
    internal bool IsIsolated { get; init; }

    /// <summary>Gets <c>startRef</c> of an end code or an end marker: the ID of the start it closes, or <see langword="null"/>.</summary>
    internal string? StartRef { get; init; }

    /// <summary>Gets <c>ref</c> of an annotation: a URI or a reference to a note, or <see langword="null"/>.</summary>
    internal string? Reference { get; init; }

    /// <summary>Gets <c>value</c> of an annotation, or <see langword="null"/>.</summary>
    internal string? Value { get; init; }

    /// <summary>Gets <c>translate</c> of an annotation: <see langword="false"/> for <c>no</c>, <see langword="true"/> for <c>yes</c>, <see langword="null"/> when it is not given.</summary>
    internal bool? Translate { get; init; }

    /// <summary>Gets the content of a paired code or an annotation; empty for every other kind.</summary>
    internal IReadOnlyList<XliffReadNode> Children { get; }
}
