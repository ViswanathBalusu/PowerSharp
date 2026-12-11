// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics;

/// <summary>
/// One element annotation of a display list: the <see cref="Opcode.BeginElement"/>/<see cref="Opcode.EndElement"/> scope of a
/// canonical element ref with its page-space bounds and its place among the commands (FR-DLS-019).
/// </summary>
/// <param name="Ref">The canonical element ref of spec 38 section 4, as the builder recorded it.</param>
/// <param name="FirstCommand">The index of the <see cref="Opcode.BeginElement"/> command.</param>
/// <param name="EndCommand">The index of the matching <see cref="Opcode.EndElement"/> command; the last command when the stream ends inside the scope.</param>
/// <param name="Bounds">
/// The conservative page-space bounds of everything the scope draws or marks: the union of the bounds of its commands, those of
/// <c>DrawList</c> commands (the sub-list content under the draw matrix) and of nested elements included. The empty rectangle
/// <c>default(RectangleF)</c> when the scope draws nothing or the list stores no command bounds.
/// </param>
/// <param name="Depth">The number of element scopes around this one; 0 for an outermost element.</param>
/// <param name="ParentIndex">The index of the enclosing element in <see cref="ElementIndex"/>, or -1 for an outermost element.</param>
public readonly record struct ElementEntry(string Ref, int FirstCommand, int EndCommand, RectangleF Bounds, int Depth, int ParentIndex)
{
    /// <summary>Gets a value that tells whether <see cref="Bounds"/> holds an area: the scope draws or marks something and the list stores bounds.</summary>
    public bool HasBounds => Bounds != default;

    /// <summary>Gets the number of commands of the scope, the opening and closing commands included.</summary>
    public int CommandCount => EndCommand - FirstCommand + 1;

    /// <summary>Gets the commands of the scope, the opening and closing commands included, as a range of command indexes.</summary>
    public Range CommandRange => FirstCommand..(EndCommand + 1);

    /// <summary>Formats the entry with the invariant culture, in the line format of <see cref="ElementIndex.ToDebugText"/>.</summary>
    /// <returns>For example <c>element "slide:1/shape:2" depth 1 commands 3..7 bounds 10 20 30 40</c>.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        Append(text);
        return text.ToString();
    }

    internal void Append(StringBuilder text)
    {
        text.Append("element ");
        AppendQuoted(text, Ref);
        text.Append(CultureInfo.InvariantCulture, $" depth {Depth} commands {FirstCommand}..{EndCommand}");
        if (HasBounds)
        {
            text.Append(CultureInfo.InvariantCulture, $" bounds {Format(Bounds.X)} {Format(Bounds.Y)} {Format(Bounds.Width)} {Format(Bounds.Height)}");
        }
        else
        {
            text.Append(" bounds none");
        }
    }

    private static string Format(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // A quoted string in which the quote, the backslash and control characters are escaped, so that one entry is one line.
    private static void AppendQuoted(StringBuilder text, string value)
    {
        text.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    text.Append("\\\"");
                    break;
                case '\\':
                    text.Append("\\\\");
                    break;
                case < ' ' or '\u007f':
                    text.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}");
                    break;
                default:
                    text.Append(c);
                    break;
            }
        }

        text.Append('"');
    }
}
