// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The rules for one kind of module, with the texts that a statement needs to have before a rule can match it. The scanner looks for all texts of a module at once and applies the rules only to
/// the statements that have one, so a module without anything to report is read at the speed of a text search (NFR-VBA-004).
/// </summary>
/// <remarks>The texts are words and paths, which have no blank in them, so one is never split over two joined lines. A hit in a comment or a string only costs time.</remarks>
internal sealed class MacroCandidates
{
    /// <summary>Initializes the texts of a list of rules.</summary>
    /// <param name="rules">The rules that apply to the kind of module.</param>
    internal MacroCandidates(IReadOnlyList<MacroRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        Rules = rules;
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (MacroRule rule in rules)
        {
            foreach (MacroPattern pattern in rule.Patterns)
            {
                if (pattern.Kind is MacroPatternKind.Identifier or MacroPatternKind.Count)
                {
                    words.UnionWith(pattern.Texts);
                }
                else if (pattern.Kind == MacroPatternKind.Sequence)
                {
                    words.UnionWith(pattern.Elements[0].Alternatives);
                }
            }
        }

        Words = SearchValues.Create([.. words], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gets the rules.</summary>
    internal IReadOnlyList<MacroRule> Rules { get; }

    /// <summary>Gets the texts of which a statement has one when an identifier, a sequence or a count matches.</summary>
    internal SearchValues<string> Words { get; }

    /// <summary>Gets the words of which every procedure and every <c>Declare</c> statement has one.</summary>
    internal static SearchValues<string> Procedures { get; } = SearchValues.Create(["Sub", "Function"], StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets the word that starts a comment.</summary>
    internal static SearchValues<string> Remark { get; } = SearchValues.Create(["Rem"], StringComparison.OrdinalIgnoreCase);
}

/// <summary>Tells for the parts of a text, asked in their order, whether one of a list of texts starts in them. The text is searched once in all.</summary>
/// <param name="source">The text.</param>
/// <param name="values">What is searched.</param>
internal struct MacroTextCursor(string source, SearchValues<string> values)
{
    private int _next = -1;

    /// <summary>Tells whether one of the texts starts in a part.</summary>
    /// <param name="start">The start of the part, not before that of the last call.</param>
    /// <param name="end">The end of the part.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    internal bool IsIn(int start, int end)
    {
        if (_next < start)
        {
            int index = source.AsSpan(start).IndexOfAny(values);
            _next = index < 0 ? int.MaxValue : start + index;
        }

        return _next < end;
    }
}
