// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Follows the location of a request reader inside a JSON document and writes it as a JSON Pointer (RFC 6901), such as
/// <c>/ops/3/bounds/width</c>, for the errors of spec 38 section 6.3 (FR-AIX-134).
/// </summary>
/// <remarks>
/// <para>
/// The reader pushes a member name or an array index when it enters a value and pops it when it leaves; <see cref="ToString"/> writes the
/// pointer of the current location, escaping <c>~</c> as <c>~0</c> and <c>/</c> as <c>~1</c>. The pointer of the whole document is the
/// empty string. Pointers are written only for errors, so following a location costs no allocation.
/// </para>
/// <para>
/// <see cref="TryAppendJsonPath"/> turns the <c>Path</c> of a <see cref="System.Text.Json.JsonException"/> (<c>$.bounds.width</c>,
/// <c>$.items[2]</c>, <c>$['a.b']</c>) into segments, for the rare conversion failure that the contract walk of the request reader does
/// not see first.
/// </para>
/// </remarks>
internal sealed class JsonPointerTracker
{
    private static readonly char[] s_pathDelimiters = ['.', '['];

    private readonly List<Segment> _segments = [];

    /// <summary>Gets the number of segments, the depth of the current location.</summary>
    public int Depth => _segments.Count;

    /// <summary>Enters the value of a member.</summary>
    /// <param name="name">The member name, unescaped.</param>
    public void Push(string name)
    {
        _segments.Add(new Segment(name, -1));
    }

    /// <summary>Enters an array item.</summary>
    /// <param name="index">The zero-based index.</param>
    public void Push(int index)
    {
        _segments.Add(new Segment(null, index));
    }

    /// <summary>Leaves the innermost value.</summary>
    public void Pop()
    {
        _segments.RemoveAt(_segments.Count - 1);
    }

    /// <summary>Returns the pointer of the current location.</summary>
    /// <returns>The JSON Pointer; empty for the whole document.</returns>
    public override string ToString()
    {
        if (_segments.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (Segment segment in _segments)
        {
            _ = builder.Append('/');
            if (segment.Name is null)
            {
                _ = builder.Append(segment.Index.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                AppendEscaped(builder, segment.Name);
            }
        }

        return builder.ToString();
    }

    /// <summary>Returns the pointer of the current location followed by one more member.</summary>
    /// <param name="name">The member name, unescaped.</param>
    /// <returns>The JSON Pointer.</returns>
    public string ToStringWith(string name)
    {
        Push(name);
        string pointer = ToString();
        Pop();
        return pointer;
    }

    /// <summary>
    /// Pushes the segments of a System.Text.Json path relative to the current location: <c>$</c> followed by <c>.name</c>,
    /// <c>['name']</c> and <c>[index]</c> parts. On failure nothing is pushed.
    /// </summary>
    /// <param name="path">The path, or <see langword="null"/>.</param>
    /// <returns>The number of segments pushed, or -1 when the path is missing or not in that form.</returns>
    public int TryAppendJsonPath(string? path)
    {
        if (path is null || path.Length == 0 || path[0] != '$')
        {
            return -1;
        }

        int start = _segments.Count;
        int i = 1;
        while (i < path.Length)
        {
            if (path[i] == '.')
            {
                int end = path.IndexOfAny(s_pathDelimiters, i + 1);
                end = end < 0 ? path.Length : end;
                if (end == i + 1)
                {
                    return Fail(start);
                }

                Push(path[(i + 1)..end]);
                i = end;
            }
            else if (path.AsSpan(i).StartsWith("['", StringComparison.Ordinal))
            {
                int end = path.IndexOf("']", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    return Fail(start);
                }

                Push(path[(i + 2)..end]);
                i = end + 2;
            }
            else if (path[i] == '[')
            {
                int end = path.IndexOf(']', i + 1);
                if (end < 0 || !int.TryParse(path.AsSpan(i + 1, end - i - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                {
                    return Fail(start);
                }

                Push(index);
                i = end + 1;
            }
            else
            {
                return Fail(start);
            }
        }

        return _segments.Count - start;
    }

    /// <summary>Removes the segments pushed by <see cref="TryAppendJsonPath"/>.</summary>
    /// <param name="count">The number it returned.</param>
    public void Pop(int count)
    {
        _segments.RemoveRange(_segments.Count - count, count);
    }

    /// <summary>Appends a reference token escaped as RFC 6901 section 3 requires: <c>~</c> as <c>~0</c> and <c>/</c> as <c>~1</c>.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="name">The unescaped token.</param>
    internal static void AppendEscaped(StringBuilder builder, string name)
    {
        foreach (char c in name)
        {
            _ = c switch
            {
                '~' => builder.Append("~0"),
                '/' => builder.Append("~1"),
                _ => builder.Append(c),
            };
        }
    }

    private int Fail(int start)
    {
        _segments.RemoveRange(start, _segments.Count - start);
        return -1;
    }

    // A member name, or an array index when Name is null.
    private readonly record struct Segment(string? Name, int Index);
}
