// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// The first difference that <see cref="DisplayListComparer.FindFirstDifference"/> found between two display lists (spec 03 section 9,
/// FR-DLS-094): the command, the scopes it is in and the field that differs, with the two values as text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Scope path.</b> <see cref="ScopePath"/> names the scopes that were open around the command and ends with the command itself:
/// <c>layer[2]/clip[0]/#5</c>. Each scope segment is the kind of the scope (<c>transform</c>, <c>clip</c> for <c>PushClip</c> and
/// <c>PushClipGlyphs</c>, <c>layer</c>, <c>tag</c>, <c>artifact</c> or <c>element</c>) and, in brackets, how many scopes of that kind
/// preceded it directly inside the same parent, counting from 0 (<c>layer[2]</c> is the third layer of the page, <c>clip[0]</c> the first
/// clip directly inside it). The last segment, <c>#5</c>, is the zero-based index of the command in the command stream that holds it, so
/// <c>list.Commands[5]</c> is the command. A command directly on the page has the path <c>#5</c>.
/// </para>
/// <para>
/// <b>Field.</b> <see cref="Field"/> names the value that differs with the C# member names of the display-list types in camel case,
/// separated by dots, with <c>[i]</c> for the element of a sequence: <c>fillRule</c>, <c>paint.color</c>, <c>paint.stops[1].color</c>,
/// <c>path.points[3]</c>, <c>layer.effects[0].blurRadius</c>. A field that is a whole value (a color, a point, a rectangle, a matrix)
/// is named as one field and shown as text. A difference inside a sub-list that a command refers to is written with the scope path
/// inside the sub-list in parentheses after the name of the reference: <c>subList(layer[0]/#2).paint.color</c>. <c>opcode</c> is the
/// field of a command that is another command in the other list, or that has no counterpart because the other list ends sooner (its
/// value is then <c>(none)</c>); the fields of the page description and the page itself (<c>info.label</c>, <c>pageSize</c>,
/// <c>background</c>) come first, with an empty scope path and the command index -1.
/// </para>
/// <para>
/// <b>Values.</b> <see cref="LeftValue"/> and <see cref="RightValue"/> use the notation of the text format (docs/formats/psdl-text.md):
/// numbers rounded to 1/4096 (two lists are equal where their texts are equal, so a difference smaller than that is not reported),
/// <c>(x y)</c> for points and sizes, <c>(x y width height)</c> for rectangles, <c>[a b c d e f]</c> for matrices, <c>rgba(r g b a)</c>
/// for colors and the member names of enumerations. A reference to a resource that the two lists use differently is shown as the name of the
/// resource in the order of first use (<c>path2</c>) or as <c>a new path</c> when it has not been used before.
/// </para>
/// </remarks>
public sealed class DisplayListDifference
{
    internal DisplayListDifference(string scopePath, int commandIndex, string field, string leftValue, string rightValue)
    {
        ScopePath = scopePath;
        CommandIndex = commandIndex;
        Field = field;
        LeftValue = leftValue;
        RightValue = rightValue;
    }

    /// <summary>Gets the scopes around the differing command and the command itself, for example <c>layer[2]/clip[0]/#5</c>; empty when the difference is in the page description.</summary>
    public string ScopePath { get; }

    /// <summary>Gets the zero-based index of the differing command in the command stream of the page; -1 when the difference is in the page description.</summary>
    /// <remarks>For a difference inside a sub-list this is the index of the command of the page that leads to it; the index inside the sub-list is part of <see cref="Field"/>.</remarks>
    public int CommandIndex { get; }

    /// <summary>Gets the name of the field that differs, for example <c>paint.stops[1].color</c>.</summary>
    public string Field { get; }

    /// <summary>Gets the value of the field in the first display list, as text.</summary>
    public string LeftValue { get; }

    /// <summary>Gets the value of the field in the second display list, as text.</summary>
    public string RightValue { get; }

    /// <summary>Formats the difference on one line.</summary>
    /// <returns>For example <c>layer[2]/clip[0]/#5: paint.stops[1].color differs: rgba(1 0 0 1) and rgba(0 0 1 1)</c>.</returns>
    public override string ToString()
    {
        string where = ScopePath.Length == 0 ? "page" : ScopePath;
        return string.Create(CultureInfo.InvariantCulture, $"{where}: {Field} differs: {LeftValue} and {RightValue}");
    }
}
