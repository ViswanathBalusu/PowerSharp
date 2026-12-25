// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Import.Markdown.Mapping;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Markdown.Highlighting;

/// <summary>Keeps the languages of fenced code in a tag of the shape, because the text of a deck has no place for them (FR-ENH-065, T30.20.05).</summary>
/// <remarks>
/// The value has an entry <c>language:lines</c> for each block, separated by semicolons, for all paragraphs of the shape that are code. An entry without a language stands for code that names none. The Markdown export
/// reads it in its profile <c>PowerSharpRoundTrip</c>.
/// </remarks>
internal static class CodeLanguageTags
{
    /// <summary>The name of the tag.</summary>
    public const string Name = "POWERSHARP.CODE";

    private const int MaxLanguageLength = 40;

    /// <summary>Writes the tags. It runs before the code is colored, while each line is one run.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="report">What the builder made.</param>
    /// <param name="blocks">The code blocks with a language, in order.</param>
    /// <returns><see langword="true"/> when a tag was written.</returns>
    public static bool Apply(Presentation presentation, BuildReport report, IReadOnlyList<OutlineCode> blocks)
    {
        bool changed = false;
        foreach ((AutoShape shape, IReadOnlyList<(Paragraph Paragraph, Run Run, CodeColorizer.Line Line)> lines) in CodeColorizer.Match(presentation, report, blocks))
        {
            var known = lines.ToDictionary(static line => line.Paragraph, static line => line.Line.Block);
            var entries = new List<(OutlineCode? Block, int Count)>();
            foreach (Paragraph paragraph in shape.TextBody!.Paragraphs.Where(IsCode))
            {
                OutlineCode? block = known.GetValueOrDefault(paragraph);
                if (entries.Count > 0 && ReferenceEquals(entries[^1].Block, block))
                {
                    entries[^1] = (block, entries[^1].Count + 1);
                }
                else
                {
                    entries.Add((block, 1));
                }
            }

            if (entries.Exists(static entry => LanguageOf(entry.Block).Length > 0))
            {
                shape.CustomData.Tags.Add(Name, string.Join(';', entries.Select(static entry => LanguageOf(entry.Block) + ":" + entry.Count.ToString(CultureInfo.InvariantCulture))));
                changed = true;
            }
        }

        return changed;
    }

    private static bool IsCode(Paragraph paragraph)
    {
        return paragraph.Items.Count > 0 && paragraph.Items.All(static item => item is Run { Properties.Latin: not null }) && !paragraph.GetEffective().Bullet.IsVisible;
    }

    // A name with other characters is none that a highlighter knows.
    private static string LanguageOf(OutlineCode? block)
    {
        return block is { Language: { Length: <= MaxLanguageLength } language } && language.All(static c => char.IsAsciiLetterOrDigit(c) || c is '+' or '#' or '-' or '_' or '.') ? language : string.Empty;
    }
}
