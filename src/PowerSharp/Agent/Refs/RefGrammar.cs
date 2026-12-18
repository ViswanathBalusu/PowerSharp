// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;

namespace PowerSharp.AgentInterface;

/// <summary>The argument that a step of the element ref grammar takes after its name and a colon (spec 38 section 4.1).</summary>
internal enum RefArgumentForm : byte
{
    /// <summary>No argument: <c>text</c>, <c>chart</c>, <c>legend</c>.</summary>
    None,

    /// <summary>A file id, <c>1*DIGIT</c> as an unsigned 32-bit number: <c>shape:4</c>.</summary>
    Id,

    /// <summary>A zero-based index, <c>1*DIGIT</c> up to <see cref="int.MaxValue"/>: <c>para:1</c>.</summary>
    Index,

    /// <summary>A cell address <c>r</c> index <c>c</c> index: <c>cell:r0c2</c>.</summary>
    Cell,

    /// <summary>A node key, <c>1*( ALPHA | DIGIT | "-" | "{" | "}" )</c>: <c>node:4</c>.</summary>
    Key,

    /// <summary>An axis name: <c>axis:secondaryValue</c>.</summary>
    Axis,

    /// <summary>An error-bar direction, <c>x</c> or <c>y</c>: <c>errorBars:y</c>.</summary>
    Direction,
}

/// <summary>
/// The tables and character classes of the element ref grammar (spec 38 section 4.1) shared by <see cref="RefParser"/>,
/// <see cref="RefStep"/> and <see cref="RefScope"/>. Everything is ASCII, ordinal and culture-invariant.
/// </summary>
internal static class RefGrammar
{
    /// <summary>The largest id: <see cref="uint.MaxValue"/>.</summary>
    internal const string MaxIdText = "4294967295";

    /// <summary>The largest index: <see cref="int.MaxValue"/>.</summary>
    internal const string MaxIndexText = "2147483647";

    /// <summary>The fewest hexadecimal digits of an <c>image:</c> scope: the short form of a blob id.</summary>
    internal const int MinImageHashLength = 8;

    /// <summary>The most hexadecimal digits of an <c>image:</c> scope: the whole SHA-256 digest.</summary>
    internal const int MaxImageHashLength = 64;

    // Indexed by RefStepKind; the names are the step names of the grammar.
    private static readonly string[] s_stepNames =
    [
        "shape", "text", "para", "run", "math", "cell", "chart", "series", "point", "axis", "title", "legend", "legendEntry", "dataLabels",
        "trendline", "errorBars", "plotArea", "dataTable", "floor", "backWall", "sideWall", "upBars", "downBars", "workbook", "sheet", "node",
        "transition", "timing", "main", "interactive", "effect", "control", "caption", "bookmark", "trace", "zoomItem", "comment",
    ];

    // Indexed by RefStepKind.
    private static readonly RefArgumentForm[] s_stepForms =
    [
        RefArgumentForm.Id, // shape
        RefArgumentForm.None, // text
        RefArgumentForm.Index, // para
        RefArgumentForm.Index, // run
        RefArgumentForm.Index, // math
        RefArgumentForm.Cell, // cell
        RefArgumentForm.None, // chart
        RefArgumentForm.Index, // series
        RefArgumentForm.Index, // point
        RefArgumentForm.Axis, // axis
        RefArgumentForm.None, // title
        RefArgumentForm.None, // legend
        RefArgumentForm.Index, // legendEntry
        RefArgumentForm.None, // dataLabels
        RefArgumentForm.Index, // trendline
        RefArgumentForm.Direction, // errorBars
        RefArgumentForm.None, // plotArea
        RefArgumentForm.None, // dataTable
        RefArgumentForm.None, // floor
        RefArgumentForm.None, // backWall
        RefArgumentForm.None, // sideWall
        RefArgumentForm.None, // upBars
        RefArgumentForm.None, // downBars
        RefArgumentForm.None, // workbook
        RefArgumentForm.Index, // sheet
        RefArgumentForm.Key, // node
        RefArgumentForm.None, // transition
        RefArgumentForm.None, // timing
        RefArgumentForm.None, // main
        RefArgumentForm.Index, // interactive
        RefArgumentForm.Index, // effect
        RefArgumentForm.Id, // control
        RefArgumentForm.Index, // caption
        RefArgumentForm.Index, // bookmark
        RefArgumentForm.Index, // trace
        RefArgumentForm.Index, // zoomItem
        RefArgumentForm.Id, // comment
    ];

    // Indexed by RefScopeKind.
    private static readonly string[] s_scopeNames =
    [
        "deck", "slide", "layout", "master", "notes", "notesMaster", "handoutMaster", "section", "image", "theme",
    ];

    /// <summary>The axis names of <c>axis:</c>, in the order of the grammar.</summary>
    private static readonly string[] s_axisNames = ["category", "value", "secondaryValue", "secondaryCategory", "series"];

    /// <summary>The error-bar directions of <c>errorBars:</c>.</summary>
    private static readonly string[] s_directions = ["x", "y"];

    /// <summary>Gets the number of step kinds.</summary>
    internal static int StepKindCount => s_stepNames.Length;

    /// <summary>Gets the number of scope kinds.</summary>
    internal static int ScopeKindCount => s_scopeNames.Length;

    /// <summary>Gets the axis names that <c>axis:</c> accepts.</summary>
    internal static ReadOnlySpan<string> AxisNames => s_axisNames;

    /// <summary>Gets the directions that <c>errorBars:</c> accepts.</summary>
    internal static ReadOnlySpan<string> Directions => s_directions;

    /// <summary>Tells whether a value is a defined step kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for a defined kind.</returns>
    internal static bool IsDefined(RefStepKind kind)
    {
        return (uint)kind < (uint)s_stepNames.Length;
    }

    /// <summary>Tells whether a value is a defined scope kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for a defined kind.</returns>
    internal static bool IsDefined(RefScopeKind kind)
    {
        return (uint)kind < (uint)s_scopeNames.Length;
    }

    /// <summary>Gets the name of a step kind in the ref text.</summary>
    /// <param name="kind">A defined kind.</param>
    /// <returns>The name, for example <c>para</c>.</returns>
    internal static string NameOf(RefStepKind kind)
    {
        Debug.Assert(IsDefined(kind), "The kind is defined.");
        return s_stepNames[(int)kind];
    }

    /// <summary>Gets the name of a scope kind in the ref text.</summary>
    /// <param name="kind">A defined kind.</param>
    /// <returns>The name, for example <c>notesMaster</c>.</returns>
    internal static string NameOf(RefScopeKind kind)
    {
        Debug.Assert(IsDefined(kind), "The kind is defined.");
        return s_scopeNames[(int)kind];
    }

    /// <summary>Gets the argument form of a step kind.</summary>
    /// <param name="kind">A defined kind.</param>
    /// <returns>The form.</returns>
    internal static RefArgumentForm FormOf(RefStepKind kind)
    {
        Debug.Assert(IsDefined(kind), "The kind is defined.");
        return s_stepForms[(int)kind];
    }

    /// <summary>Tells whether a scope kind takes an id after its colon.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for slide, layout, master, notes and section.</returns>
    internal static bool HasId(RefScopeKind kind)
    {
        return kind is RefScopeKind.Slide or RefScopeKind.Layout or RefScopeKind.Master or RefScopeKind.Notes or RefScopeKind.Section;
    }

    /// <summary>Tells whether a scope kind takes a name after its colon.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns><see langword="true"/> for image and theme.</returns>
    internal static bool HasName(RefScopeKind kind)
    {
        return kind is RefScopeKind.Image or RefScopeKind.Theme;
    }

    /// <summary>Finds the step kind with a name, ordinal.</summary>
    /// <param name="name">The name.</param>
    /// <param name="kind">The kind, or <c>default</c> when no step has the name.</param>
    /// <returns><see langword="true"/> when a step has the name.</returns>
    internal static bool TryFindStep(ReadOnlySpan<char> name, out RefStepKind kind)
    {
        string[] names = s_stepNames;
        for (int i = 0; i < names.Length; i++)
        {
            if (name.SequenceEqual(names[i]))
            {
                kind = (RefStepKind)i;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>Finds the scope kind with a name, ordinal.</summary>
    /// <param name="name">The name.</param>
    /// <param name="kind">The kind, or <c>default</c> when no scope has the name.</param>
    /// <returns><see langword="true"/> when a scope has the name.</returns>
    internal static bool TryFindScope(ReadOnlySpan<char> name, out RefScopeKind kind)
    {
        string[] names = s_scopeNames;
        for (int i = 0; i < names.Length; i++)
        {
            if (name.SequenceEqual(names[i]))
            {
                kind = (RefScopeKind)i;
                return true;
            }
        }

        kind = default;
        return false;
    }

    /// <summary>Finds a name of a fixed vocabulary and returns the shared instance, so parsing does not allocate it.</summary>
    /// <param name="vocabulary">The names.</param>
    /// <param name="name">The name to find, ordinal.</param>
    /// <returns>The shared instance, or <see langword="null"/>.</returns>
    internal static string? Find(ReadOnlySpan<string> vocabulary, ReadOnlySpan<char> name)
    {
        foreach (string candidate in vocabulary)
        {
            if (name.SequenceEqual(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Tells whether a character is an ASCII letter.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for <c>A</c> to <c>Z</c> and <c>a</c> to <c>z</c>.</returns>
    internal static bool IsLetter(char c)
    {
        return char.IsAsciiLetter(c);
    }

    /// <summary>Tells whether a character is an ASCII digit.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for <c>0</c> to <c>9</c>.</returns>
    internal static bool IsDigit(char c)
    {
        return char.IsAsciiDigit(c);
    }

    /// <summary>Tells whether a character may appear in a node key: <c>ALPHA | DIGIT | "-" | "{" | "}"</c>.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> when the character is allowed.</returns>
    internal static bool IsKeyChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '{' or '}';
    }

    /// <summary>Tells whether a character may appear in a theme name: <c>ALPHA | DIGIT | "-" | "_" | "."</c>.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> when the character is allowed.</returns>
    internal static bool IsThemeNameChar(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.';
    }

    /// <summary>Tells whether a character is a lowercase hexadecimal digit.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for <c>0</c> to <c>9</c> and <c>a</c> to <c>f</c>.</returns>
    internal static bool IsLowerHex(char c)
    {
        return char.IsAsciiHexDigitLower(c);
    }

    /// <summary>Tells whether every character of a text is in a class, and the text is not empty.</summary>
    /// <param name="text">The text.</param>
    /// <param name="isAllowed">The class.</param>
    /// <returns><see langword="true"/> when the text is a non-empty run of allowed characters.</returns>
    internal static bool IsRun(ReadOnlySpan<char> text, Func<char, bool> isAllowed)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!isAllowed(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a text is a valid image hash: 8 to 64 lowercase hexadecimal digits.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the text is valid.</returns>
    internal static bool IsImageHash(ReadOnlySpan<char> text)
    {
        return text.Length is >= MinImageHashLength and <= MaxImageHashLength && IsRun(text, IsLowerHex);
    }

    /// <summary>Counts the decimal digits of a number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>1 to 10.</returns>
    internal static int DigitCount(uint value)
    {
        int count = 1;
        while (value >= 10)
        {
            value /= 10;
            count++;
        }

        return count;
    }

    /// <summary>Writes the decimal digits of a number, ASCII and culture-invariant.</summary>
    /// <param name="destination">The span, at least <see cref="DigitCount(uint)"/> long.</param>
    /// <param name="value">The number.</param>
    /// <returns>The number of characters written.</returns>
    internal static int WriteDigits(Span<char> destination, uint value)
    {
        int count = DigitCount(value);
        for (int i = count - 1; i >= 0; i--)
        {
            destination[i] = (char)('0' + (value % 10));
            value /= 10;
        }

        return count;
    }

    /// <summary>Writes a text and returns its length.</summary>
    /// <param name="destination">The span.</param>
    /// <param name="text">The text.</param>
    /// <returns>The number of characters written.</returns>
    internal static int Write(Span<char> destination, string text)
    {
        text.AsSpan().CopyTo(destination);
        return text.Length;
    }
}
