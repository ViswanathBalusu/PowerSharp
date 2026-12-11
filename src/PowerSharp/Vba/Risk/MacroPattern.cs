// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Vba.Risk;

/// <summary>The kinds of pattern a <see cref="MacroRule"/> is built from. <c>docs/vba/macro-rules.md</c> defines each one.</summary>
internal enum MacroPatternKind
{
    /// <summary>A word or dotted word path in code, compared without regard to case and bounded by non-identifier characters.</summary>
    Identifier = 0,

    /// <summary>A string literal that is the first argument of <c>CreateObject</c> or <c>GetObject</c> and names a given ProgID.</summary>
    ProgId = 1,

    /// <summary>Words in order on one logical line, optionally with gaps in between.</summary>
    Sequence = 2,

    /// <summary>At least a given number of calls of the named functions on one logical line.</summary>
    Count = 3,

    /// <summary>A string literal that looks like base64 text and is at least a given length.</summary>
    Base64Literal = 4,

    /// <summary>A <c>Sub</c> or <c>Function</c> definition whose name matches.</summary>
    Procedure = 5,

    /// <summary>A <c>Declare</c> statement, optionally for given libraries.</summary>
    Declare = 6,
}

/// <summary>One word of a <see cref="MacroPatternKind.Sequence"/> pattern: alternatives, and whether anything may stand in front of it.</summary>
/// <param name="Alternatives">The words that can match here.</param>
/// <param name="GapBefore"><see langword="true"/> when other text may stand between the previous word and this one.</param>
internal readonly record struct MacroSequenceElement(string[] Alternatives, bool GapBefore);

/// <summary>
/// One pattern of a rule (FR-VBA-169): data that the scanner interprets. Patterns are created through the factory methods, which validate
/// their arguments, so that a rule table never holds a pattern the scanner cannot apply.
/// </summary>
internal sealed class MacroPattern
{
    /// <summary>The token of a sequence pattern that allows any text between two words.</summary>
    internal const string GapToken = "...";

    private MacroPattern(
        MacroPatternKind kind,
        string[] texts,
        MacroSequenceElement[] elements,
        int threshold,
        bool argumentMustBeComputed)
    {
        Kind = kind;
        Texts = texts;
        Elements = elements;
        Threshold = threshold;
        ArgumentMustBeComputed = argumentMustBeComputed;
    }

    /// <summary>Gets the kind of the pattern.</summary>
    internal MacroPatternKind Kind { get; }

    /// <summary>Gets the words, ProgIDs, function names, procedure names or library names of the pattern.</summary>
    internal string[] Texts { get; }

    /// <summary>Gets the elements of a sequence pattern.</summary>
    internal MacroSequenceElement[] Elements { get; }

    /// <summary>Gets the number of calls (<see cref="MacroPatternKind.Count"/>) or the length of the literal (<see cref="MacroPatternKind.Base64Literal"/>) that is needed.</summary>
    internal int Threshold { get; }

    /// <summary>Gets a value indicating whether an identifier pattern matches only when its first argument is not a plain string literal.</summary>
    internal bool ArgumentMustBeComputed { get; }

    /// <summary>
    /// Creates a pattern for a word or dotted path such as <c>Shell</c> or <c>Application.Run</c>. A text that starts with a dot, such as
    /// <c>.Run</c>, matches a member access: anything may stand in front of the dot.
    /// </summary>
    /// <param name="text">The word.</param>
    /// <param name="argumentMustBeComputed">Whether the first argument must not be a plain string literal (for <c>Application.Run</c> with a computed name).</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern Identifier(string text, bool argumentMustBeComputed = false)
    {
        CheckPath(text, nameof(text));
        return new MacroPattern(MacroPatternKind.Identifier, [text], [], 0, argumentMustBeComputed);
    }

    /// <summary>Creates a pattern for ProgIDs passed to <c>CreateObject</c> or <c>GetObject</c>. A trailing <c>*</c> matches any ending.</summary>
    /// <param name="progIds">The ProgIDs.</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern ProgId(params string[] progIds)
    {
        ArgumentNullException.ThrowIfNull(progIds);
        CheckList(progIds, nameof(progIds), static (text, name) => CheckProgId(text, name));
        return new MacroPattern(MacroPatternKind.ProgId, [.. progIds], [], 0, false);
    }

    /// <summary>
    /// Creates a pattern for words in order, written as space-separated words, <c>a|b</c> for alternatives and <c>...</c> for any text,
    /// such as <c>Open ... For Output|Append</c>. Words without <c>...</c> between them must follow each other with only white space between.
    /// </summary>
    /// <param name="description">The sequence.</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern Sequence(string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        string[] tokens = description.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var elements = new List<MacroSequenceElement>();
        bool gap = false;
        foreach (string token in tokens)
        {
            if (string.Equals(token, GapToken, StringComparison.Ordinal))
            {
                if (gap || elements.Count == 0)
                {
                    throw new ArgumentException("A gap stands between two words.", nameof(description));
                }

                gap = true;
                continue;
            }

            string[] alternatives = token.Split('|');
            foreach (string alternative in alternatives)
            {
                CheckWord(alternative, nameof(description));
            }

            elements.Add(new MacroSequenceElement(alternatives, gap));
            gap = false;
        }

        if (gap || elements.Count < 2)
        {
            throw new ArgumentException("A sequence has at least two words and does not end with a gap.", nameof(description));
        }

        return new MacroPattern(MacroPatternKind.Sequence, [], [.. elements], 0, false);
    }

    /// <summary>Creates a pattern for at least <paramref name="threshold"/> calls of the named functions on one logical line.</summary>
    /// <param name="threshold">The number of calls.</param>
    /// <param name="functions">The function names, such as <c>Chr</c> and <c>ChrW</c>.</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern Count(int threshold, params string[] functions)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(threshold, 2);
        ArgumentNullException.ThrowIfNull(functions);
        CheckList(functions, nameof(functions), static (text, name) => CheckWord(text, name));
        return new MacroPattern(MacroPatternKind.Count, [.. functions], [], threshold, false);
    }

    /// <summary>Creates a pattern for a base64-looking string literal of at least <paramref name="minimumLength"/> characters.</summary>
    /// <param name="minimumLength">The length of the literal's text, without quotes.</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern Base64Literal(int minimumLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumLength, 16);
        return new MacroPattern(MacroPatternKind.Base64Literal, [], [], minimumLength, false);
    }

    /// <summary>
    /// Creates a pattern for <c>Sub</c> and <c>Function</c> definitions with the given names. A name may start or end with <c>*</c>
    /// (<c>*_Activate</c>, <c>App_*</c>).
    /// </summary>
    /// <param name="names">The names.</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern Procedure(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        CheckList(names, nameof(names), static (text, name) => CheckProcedureName(text, name));
        return new MacroPattern(MacroPatternKind.Procedure, [.. names], [], 0, false);
    }

    /// <summary>
    /// Creates a pattern for <c>Declare</c> statements. Without <paramref name="libraries"/> every declaration matches; with them only a
    /// declaration of a function in one of these libraries (written without directory and <c>.dll</c>, such as <c>urlmon</c>) does.
    /// </summary>
    /// <param name="libraries">The library names.</param>
    /// <returns>The pattern.</returns>
    internal static MacroPattern Declare(params string[] libraries)
    {
        ArgumentNullException.ThrowIfNull(libraries);
        CheckList(libraries, nameof(libraries), static (text, name) => CheckLibrary(text, name));
        return new MacroPattern(MacroPatternKind.Declare, [.. libraries], [], 0, false);
    }

    private static void CheckList(string[] texts, string parameterName, Action<string, string> check)
    {
        for (int i = 0; i < texts.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(texts[i], parameterName);
            check(texts[i], parameterName);
        }
    }

    private static void CheckPath(string text, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text, parameterName);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (!MacroText.IsIdentifierChar(c) && !(c == '.' && i < text.Length - 1))
            {
                throw new ArgumentException("A word is made of letters, digits, underscores and inner dots.", parameterName);
            }
        }
    }

    private static void CheckWord(string text, string parameterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(text, parameterName);
        foreach (char c in text)
        {
            if (!MacroText.IsIdentifierChar(c))
            {
                throw new ArgumentException("A word is made of letters, digits and underscores.", parameterName);
            }
        }
    }

    private static void CheckProgId(string text, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text, parameterName);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            bool allowed = MacroText.IsIdentifierChar(c) || c == '.' || (c == '*' && i == text.Length - 1);
            if (!allowed)
            {
                throw new ArgumentException("A ProgID is made of letters, digits, underscores and dots, and may end with *.", parameterName);
            }
        }
    }

    private static void CheckProcedureName(string text, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text, parameterName);
        bool leading = text[0] == '*';
        bool trailing = text[^1] == '*';
        if (text.Length < 2 || (leading && trailing))
        {
            throw new ArgumentException("A name has one wildcard at most, at its start or its end, and a fixed part.", parameterName);
        }

        string fixedPart = leading ? text[1..] : trailing ? text[..^1] : text;
        CheckWord(fixedPart, parameterName);
    }

    private static void CheckLibrary(string text, string parameterName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text, parameterName);
        foreach (char c in text)
        {
            if (!MacroText.IsIdentifierChar(c) && c != '-' && c != '.')
            {
                throw new ArgumentException("A library name has no directory and no .dll extension.", parameterName);
            }
        }

        if (text.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A library name has no directory and no .dll extension.", parameterName);
        }
    }
}
