using System.Text.RegularExpressions;

namespace PowerSharp.SpecTool;

/// <summary>One numbered item of a chapter's <c>Open questions</c> section.</summary>
/// <param name="Line">1-based line of the first line of the item.</param>
/// <param name="Number">The number the chapter gives the item.</param>
/// <param name="Text">The item text; continuation lines are joined with single spaces.</param>
internal sealed record OpenQuestion(int Line, int Number, string Text);

/// <summary>
/// Checks that every open question of every chapter is tracked (<c>spec validate</c>, T00.02.02, FR-GEN-003).
/// An item passes when it cites a decision of <c>docs/decisions.md</c> (<c>Tracked as D-NNN</c>), is marked
/// decided or resolved, or names the epic or the API review that decides it. Questions that need the owner or
/// counsel must cite a decision, because the epic and review markers do not cover them. A cited decision that
/// <c>docs/decisions.md</c> does not define is an error.
/// </summary>
internal static partial class OpenQuestions
{
    /// <summary>Checks the open questions of every chapter.</summary>
    /// <param name="layout">Repository layout.</param>
    /// <param name="spec">The parsed spec, for its chapter list.</param>
    /// <param name="diagnostics">Receives <c>OQ001</c> warnings and <c>OQ002</c> errors.</param>
    public static void Check(RepositoryLayout layout, SpecDocument spec, DiagnosticBag diagnostics)
    {
        HashSet<string> known = ReadDecisionIds(layout.DecisionsPath);
        string decisionsFile = layout.Relative(layout.DecisionsPath);
        foreach (Chapter chapter in spec.Chapters)
        {
            foreach (OpenQuestion question in Extract(MarkdownText.ReadLines(chapter.FullPath)))
            {
                CheckQuestion(chapter, question, known, decisionsFile, diagnostics);
            }
        }
    }

    /// <summary>
    /// Extracts the numbered items of the <c>Open questions</c> section (a level-2 heading, with or without a
    /// section number). Fenced code blocks are skipped. An item runs to the next item, blank line or heading.
    /// </summary>
    /// <param name="lines">Document lines.</param>
    /// <returns>The items in document order.</returns>
    public static IReadOnlyList<OpenQuestion> Extract(IReadOnlyList<string> lines)
    {
        List<OpenQuestion> items = [];
        bool inFence = false;
        bool inSection = false;
        int startLine = 0;
        int number = 0;
        List<string> parts = [];

        void Flush()
        {
            if (parts.Count > 0)
            {
                items.Add(new OpenQuestion(startLine, number, string.Join(' ', parts)));
                parts.Clear();
            }
        }

        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (MarkdownText.IsFence(line))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            int level = MarkdownText.HeadingLevel(line);
            if (level is >= 1 and <= 2)
            {
                Flush();
                inSection = level == 2 && SectionHeading().IsMatch(line);
                continue;
            }

            if (!inSection)
            {
                continue;
            }

            Match start = ItemStart().Match(line);
            if (start.Success)
            {
                Flush();
                startLine = i + 1;
                number = int.Parse(start.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture);
                parts.Add(start.Groups["text"].Value.Trim());
            }
            else if (string.IsNullOrWhiteSpace(line))
            {
                Flush();
            }
            else if (parts.Count > 0)
            {
                parts.Add(line.Trim());
            }
        }

        Flush();
        return items;
    }

    /// <summary>Returns the decision IDs (<c>D-NNN</c>) that start a row of the decisions file; empty when it is missing.</summary>
    /// <param name="path">Path of <c>docs/decisions.md</c>.</param>
    /// <returns>The IDs.</returns>
    public static HashSet<string> ReadDecisionIds(string path)
    {
        HashSet<string> ids = new(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return ids;
        }

        foreach (string line in MarkdownText.ReadLines(path))
        {
            Match match = DecisionRow().Match(line);
            if (match.Success)
            {
                ids.Add(match.Groups["id"].Value);
            }
        }

        return ids;
    }

    private static void CheckQuestion(Chapter chapter, OpenQuestion question, HashSet<string> known, string decisionsFile, DiagnosticBag diagnostics)
    {
        string text = question.Text;
        MatchCollection references = DecisionReference().Matches(text);
        if (references.Count > 0)
        {
            foreach (string id in references.Select(m => m.Groups["id"].Value).Distinct(StringComparer.Ordinal))
            {
                if (!known.Contains(id))
                {
                    diagnostics.Error("OQ002", chapter.RelativePath, question.Line, FormattableString.Invariant(
                        $"open question {question.Number} cites {id}, which {decisionsFile} does not define; add the decision or correct the number"));
                }
            }

            return;
        }

        if (text.StartsWith("~~", StringComparison.Ordinal) || DecidedMarker().IsMatch(text))
        {
            return;
        }

        if (NeedsOwner().IsMatch(text))
        {
            diagnostics.Warning("OQ001", chapter.RelativePath, question.Line, FormattableString.Invariant(
                $"open question {question.Number} needs the owner or counsel but has no 'D-' link; add an entry to {decisionsFile} and end the question with 'Tracked as D-NNN'"));
            return;
        }

        if (!DecidingEpicOrReview().IsMatch(text))
        {
            diagnostics.Warning("OQ001", chapter.RelativePath, question.Line, FormattableString.Invariant(
                $"open question {question.Number} has no 'D-' link and is not marked decided or resolved; add an entry to {decisionsFile} and end the question with 'Tracked as D-NNN', or name the epic or API review that decides it"));
        }
    }

    [GeneratedRegex(@"^##\s+(?:\d+\.\s+)?Open questions\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SectionHeading();

    [GeneratedRegex(@"^ {0,3}(?<number>\d+)\.\s+(?<text>\S.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex ItemStart();

    [GeneratedRegex(@"^\|\s*(?<id>D-\d{3})\s*\|", RegexOptions.CultureInvariant)]
    private static partial Regex DecisionRow();

    [GeneratedRegex(@"(?<![A-Za-z0-9-])(?<id>D-\d{3})\b", RegexOptions.CultureInvariant)]
    private static partial Regex DecisionReference();

    [GeneratedRegex(@"\b(?:decided|resolved)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DecidedMarker();

    [GeneratedRegex(@"\b(?:owner|counsel)(?:\s+and\s+counsel)?\s+(?:decides?|approves?|confirms?|provides?|may)\b|\bdecides?:\s*(?:the\s+)?(?:owner|counsel)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NeedsOwner();

    [GeneratedRegex(@"\bE\d{2}\b|\bAPI review\b|\b(?:accessibility|security) review\b|\bepic\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DecidingEpicOrReview();
}
