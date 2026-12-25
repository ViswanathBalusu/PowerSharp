// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Equations;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Markdown.Mapping;

/// <summary>Maps the formulas of a document to equations with the LaTeX reader of chapter 19 (spec 40 FR-ENH-063, T40.11.04).</summary>
/// <remarks>
/// The outline has no equations. A formula that can be read stands in the text as code between two invisible separators, and <see cref="Apply"/> replaces it in the deck that the builder made. One that cannot be
/// read is code, with a note.
/// </remarks>
internal sealed class MathMapper(Action<MarkdownNode, string> note, int lineOffset)
{
    /// <summary>The info string of fenced code that holds a formula, as GitHub and GitLab write it.</summary>
    public const string Language = "math";

    private const string Mark = "\u2063";

    private readonly List<OutlineFormula> _formulas = [];

    /// <summary>Gets the formulas, in order.</summary>
    public IReadOnlyList<OutlineFormula> Formulas => _formulas;

    /// <summary>Reads a formula.</summary>
    /// <param name="slide">The JSON Pointer of the slide.</param>
    /// <param name="node">The node of the document.</param>
    /// <param name="latex">The LaTeX.</param>
    /// <param name="isDisplay">Whether it stands alone.</param>
    /// <returns>The Markdown that stands for it.</returns>
    public string Map(string slide, MarkdownNode node, string latex, bool isDisplay)
    {
        string source = string.Join(' ', latex.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        if (source.Length == 0)
        {
            note(node, "An empty formula is left out.");
            return string.Empty;
        }

        try
        {
            var math = MathItem.FromLatex(latex, isDisplay);
            string shown = Mark + source + Mark;
            _formulas.Add(new OutlineFormula(slide, shown, source, math, node.Span.StartLine + lineOffset));
            return InlineMapper.Code(shown);
        }
        catch (MathParseException exception)
        {
            note(node, "The formula stays text. " + MessageText.Sanitize(exception.Message));
            return InlineMapper.Code(source);
        }
    }

    /// <summary>Puts the formulas into a deck.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="report">What the builder made.</param>
    /// <param name="formulas">The formulas of the outline.</param>
    /// <param name="notes">Gets a note for each formula that the builder divided; it stays text.</param>
    /// <returns><see langword="true"/> when the deck was changed.</returns>
    public static bool Apply(Presentation presentation, BuildReport report, IReadOnlyList<OutlineFormula> formulas, List<MarkdownNote> notes)
    {
        foreach (IGrouping<string, OutlineFormula> slide in formulas.GroupBy(static formula => formula.Item, StringComparer.Ordinal))
        {
            List<OutlineFormula> open = [.. slide];
            foreach (Paragraph paragraph in ParagraphsOf(presentation, report, slide.Key))
            {
                for (int i = 0; i < paragraph.Items.Count; i++)
                {
                    if (paragraph.Items[i] is not Run { Properties.Latin: not null } run || !run.Text.Contains(Mark, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    int found = open.FindIndex(formula => formula.Shown == run.Text);
                    if (found >= 0)
                    {
                        paragraph.RemoveItemAt(i);
                        paragraph.InsertItem(i, open[found].Math);
                        open.RemoveAt(found);
                    }
                    else
                    {
                        run.Text = run.Text.Replace(Mark, string.Empty, StringComparison.Ordinal);
                    }
                }
            }

            notes.AddRange(open.Select(static formula => new MarkdownNote(formula.Line, "The formula is too long for one slide and stays text.")));
        }

        return formulas.Count > 0;
    }

    private static IEnumerable<Paragraph> ParagraphsOf(Presentation presentation, BuildReport report, string slide)
    {
        return (report.Slides.FirstOrDefault(item => item.Item == slide)?.Slides ?? [])
            .SelectMany(static page => page.Elements)
            .Select(element => element.Ref.Resolve(presentation).Node)
            .Distinct()
            .OfType<AutoShape>()
            .SelectMany(static shape => shape.TextBody?.Paragraphs.ToArray() ?? []);
    }
}
