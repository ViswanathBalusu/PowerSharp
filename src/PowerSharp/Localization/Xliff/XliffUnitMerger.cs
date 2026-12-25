// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Localization;

/// <summary>What became of one translation unit: an edit to make, a problem to report, or neither when the target asks for no change.</summary>
/// <param name="Edit">The edit, or <see langword="null"/>.</param>
/// <param name="Kind">The kind of the problem; meaningful only with <paramref name="Reason"/>.</param>
/// <param name="Reason">The problem, as the end of a sentence, or <see langword="null"/>.</param>
internal readonly record struct XliffMerge(XliffEdit? Edit, XliffImportIssueKind Kind, string? Reason)
{
    /// <summary>Gets the outcome of a target that asks for no change.</summary>
    internal static XliffMerge Unchanged => default;

    /// <summary>Returns the outcome of a unit that is not applied.</summary>
    /// <param name="kind">The kind of the problem.</param>
    /// <param name="reason">The problem, as the end of a sentence.</param>
    /// <returns>The outcome.</returns>
    internal static XliffMerge Problem(XliffImportIssueKind kind, string reason)
    {
        return new XliffMerge(null, kind, reason);
    }
}

/// <summary>A planned change of the deck. Planning has checked everything that depends on the document, so applying it only writes.</summary>
internal abstract class XliffEdit
{
    /// <summary>Makes the change.</summary>
    /// <param name="language">The target language, a well-formed BCP 47 tag.</param>
    /// <param name="rightToLeft">Whether the changed paragraphs get right-to-left direction.</param>
    internal abstract void Apply(string language, bool rightToLeft);
}

/// <summary>
/// Turns the target of one translation unit into new content for its paragraphs, comment or alternative text (spec 40 FR-ENH-141).
/// </summary>
/// <remarks>
/// <para>
/// <b>Formatting comes from the deck.</b> The source of the unit must equal what the export of the deck gives now: the text, the codes with
/// their IDs and the <c>originalData</c> they point at. Then each code of the target, found by its ID, stands for a known item of the deck,
/// and the new runs copy the properties of that item. Nothing is lost that <c>originalData</c> cannot hold exactly (a highlight color), and
/// a document cannot bring formatting, a link or a macro into the deck that was not there. A source that differs is
/// <see cref="XliffImportIssueKind.SourceChanged"/>: the translation was made for another text. The cached text of a field does not count,
/// because it changes with the date or the place of the slide.
/// </para>
/// <para>
/// <b>What a translator may do</b> follows the flags that the export wrote, taken from the deck and not from the document: formatting spans
/// and links may be moved, dropped and copied (<c>copyOf</c>), line breaks moved and copied, fields, equations and preserved content moved;
/// the break between two paragraphs stays in order. Everything else is <see cref="XliffImportIssueKind.MalformedUnit"/>. A tool may split
/// the unit into segments, put the targets in another <c>order</c>, write a span as <c>sc</c> and <c>ec</c>, and add annotations, which are
/// dropped.
/// </para>
/// <para>
/// <b>Result.</b> Plain text takes the properties of the first run with text of the paragraph, a span those of its run, a link its hyperlink.
/// The new runs get the target language and lose the proofing state of the old text. Fields, breaks, equations and preserved items are the
/// same nodes as before. A paragraph whose target equals its source is not touched, also not its language.
/// </para>
/// </remarks>
internal static class XliffUnitMerger
{
    private const string FieldEntry = "fld;";
    private const string CachedTextKey = ";text=";

    private enum TokenKind
    {
        Text,
        Open,
        Close,
        Placeholder,
    }

    // One step of the content of a source or target as a flat list. Value is the text, or the ID of the code; Code is the code of the
    // document, null for the content of the deck.
    private readonly record struct Token(TokenKind Kind, string Value, XliffReadCode? Code = null);

    // One item of a rebuilt paragraph: a text with the run whose formatting it takes (null for the baseline of the paragraph), or an item
    // of the deck that is put back or copied. Link is the hyperlink that the piece follows.
    private readonly record struct Piece(string? Text, InlineItem? Item, bool IsCopy, Run? Format, Hyperlink? Link);

    /// <summary>Plans one unit. Nothing is changed.</summary>
    /// <param name="unit">The unit of the deck.</param>
    /// <param name="coded">The content of the unit as the export maps it now.</param>
    /// <param name="read">The unit of the document with the same ID.</param>
    /// <param name="targetLanguage">The target language of the document, or <see langword="null"/> when it has none.</param>
    /// <returns>The edit, the problem, or neither.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="targetLanguage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The target has a text that is longer than a run can be.</exception>
    internal static XliffMerge Merge(XliffUnit unit, InlineCodedText coded, XliffReadUnit read, string? targetLanguage)
    {
        ArgumentNullException.ThrowIfNull(unit);
        ArgumentNullException.ThrowIfNull(coded);
        ArgumentNullException.ThrowIfNull(read);
        if (CheckTargets(read, targetLanguage) is { } answer)
        {
            return answer;
        }

        var deck = new DeckContent(unit, coded);
        var documentData = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XliffReadData data in read.Data)
        {
            documentData[data.Id] = data.Value;
        }

        if (!SourceMatches(deck, SourceTokens(read), documentData))
        {
            return XliffMerge.Problem(XliffImportIssueKind.SourceChanged, "its source is not the present content of the deck");
        }

        if (TargetTokens(read) is not { } target)
        {
            return Malformed("the order of its targets is not a sequence");
        }

        return unit.Body is { } body
            ? MergeParagraphs(unit, body, deck, target, documentData)
            : MergeText(unit, deck, target);
    }

    private static XliffMerge Malformed(string reason)
    {
        return XliffMerge.Problem(XliffImportIssueKind.MalformedUnit, reason);
    }

    private static XliffMerge MissingTarget(string reason)
    {
        return XliffMerge.Problem(XliffImportIssueKind.MissingTarget, reason);
    }

    // The outcome of a unit without a complete target to apply, or null when there is one.
    private static XliffMerge? CheckTargets(XliffReadUnit read, string? targetLanguage)
    {
        int segments = 0;
        int translated = 0;
        bool any = false;
        foreach (XliffReadSegment segment in read.Segments)
        {
            segments += segment.IsIgnorable ? 0 : 1;
            if (segment.Target is { } target)
            {
                any = true;
                translated += segment.IsIgnorable ? 0 : 1;
                if (target.Language is { } language && !string.Equals(language, targetLanguage, StringComparison.OrdinalIgnoreCase))
                {
                    return Malformed("the language of a target is not the target language of the document");
                }
            }
        }

        if (!read.Translatable)
        {
            return any
                ? XliffMerge.Problem(XliffImportIssueKind.NotTranslatable, "it has a target although the document says that it is not to be translated")
                : XliffMerge.Unchanged;
        }

        if (translated == 0)
        {
            return MissingTarget("it has no target");
        }

        return translated < segments ? MissingTarget("some of its segments have no target") : null;
    }

    // ------------------------------------------------------------------ tokens

    private static List<Token> SourceTokens(XliffReadUnit read)
    {
        var tokens = new List<Token>();
        foreach (XliffReadSegment segment in read.Segments)
        {
            Flatten(tokens, segment.Source.Nodes);
        }

        return JoinText(tokens);
    }

    // The targets in the order that the document gives them; null when two claim the same place or one a place that does not exist. An
    // ignorable without a target keeps its source.
    private static List<Token>? TargetTokens(XliffReadUnit read)
    {
        var ordered = new XliffReadContent?[read.Segments.Count];
        for (int i = 0; i < read.Segments.Count; i++)
        {
            XliffReadSegment segment = read.Segments[i];
            XliffReadContent content = segment.Target ?? segment.Source;
            int place = (content.Order ?? (i + 1)) - 1;
            if (place >= ordered.Length || ordered[place] is not null)
            {
                return null;
            }

            ordered[place] = content;
        }

        var tokens = new List<Token>();
        foreach (XliffReadContent? content in ordered)
        {
            Flatten(tokens, content!.Nodes);
        }

        return JoinText(tokens);
    }

    // The depth of the recursion is the nesting of paired elements, which the reader has bounded. An annotation leaves only its content.
    private static void Flatten(List<Token> tokens, IReadOnlyList<XliffReadNode> nodes)
    {
        foreach (XliffReadNode node in nodes)
        {
            if (node is not XliffReadCode code)
            {
                tokens.Add(new Token(TokenKind.Text, ((XliffReadText)node).Text));
                continue;
            }

            switch (code.Kind)
            {
                case XliffReadCodeKind.Placeholder:
                    tokens.Add(new Token(TokenKind.Placeholder, code.Id!, code));
                    break;
                case XliffReadCodeKind.Paired:
                    tokens.Add(new Token(TokenKind.Open, code.Id!, code));
                    Flatten(tokens, code.Children);
                    tokens.Add(new Token(TokenKind.Close, code.Id!, code));
                    break;
                case XliffReadCodeKind.Start:
                    tokens.Add(new Token(TokenKind.Open, code.Id!, code));
                    break;
                case XliffReadCodeKind.End:
                    tokens.Add(new Token(TokenKind.Close, code.StartRef ?? code.Id!, code));
                    break;
                case XliffReadCodeKind.Marker:
                    Flatten(tokens, code.Children);
                    break;
                default:
                    break;
            }
        }
    }

    // Joins adjacent texts, which annotations and segment borders divide, so that equal content gives equal lists.
    private static List<Token> JoinText(List<Token> tokens)
    {
        var joined = new List<Token>(tokens.Count);
        int i = 0;
        while (i < tokens.Count)
        {
            int end = i;
            while (end < tokens.Count && tokens[end].Kind == TokenKind.Text)
            {
                end++;
            }

            if (end - i < 2)
            {
                joined.Add(tokens[i]);
                i++;
                continue;
            }

            var text = new StringBuilder();
            for (; i < end; i++)
            {
                _ = text.Append(tokens[i].Value);
            }

            joined.Add(new Token(TokenKind.Text, text.ToString()));
        }

        return joined;
    }

    private static bool SameTokens(List<Token> left, List<Token> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            if (left[i].Kind != right[i].Kind || !string.Equals(left[i].Value, right[i].Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------ the source

    private static bool SourceMatches(DeckContent deck, List<Token> source, Dictionary<string, string> documentData)
    {
        if (!SameTokens(deck.Tokens, source))
        {
            return false;
        }

        foreach (Token token in source)
        {
            if (token.Kind is TokenKind.Open or TokenKind.Placeholder)
            {
                InlineCode code = deck.Codes[token.Value];
                if (!string.Equals(code.SubType, token.Code!.SubType, StringComparison.Ordinal)
                    || !string.Equals(deck.DataOf(code), DocumentDataOf(token.Code, documentData), StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // What a code of the document stands for; a reference to an entry that the unit does not have gives a text that no entry has.
    private static string? DocumentDataOf(XliffReadCode code, Dictionary<string, string> documentData)
    {
        if (code.DataRef is not { } reference)
        {
            return null;
        }

        return documentData.TryGetValue(reference, out string? value) ? WithoutCachedText(value) : string.Empty;
    }

    // The entry of a field without its cached text. Values are escaped, so a separator inside a value cannot be mistaken for one.
    private static string WithoutCachedText(string value)
    {
        int start = value.StartsWith(FieldEntry, StringComparison.Ordinal) ? value.IndexOf(CachedTextKey, StringComparison.Ordinal) : -1;
        if (start < 0)
        {
            return value;
        }

        int end = value.IndexOf(';', start + 1);
        return end < 0 ? value[..start] : string.Concat(value.AsSpan(0, start), value.AsSpan(end));
    }

    // ------------------------------------------------------------------ a comment or an alternative text

    private static XliffMerge MergeText(XliffUnit unit, DeckContent deck, List<Token> target)
    {
        if (target.Exists(static token => token.Kind != TokenKind.Text))
        {
            return Malformed("its target has an inline code, which its source does not have");
        }

        if (target.Count == 0 || string.IsNullOrWhiteSpace(target[0].Value))
        {
            return MissingTarget("its target has no text");
        }

        string text = target[0].Value;
        if (HasForbiddenCharacter(text, inRun: false))
        {
            return Malformed("its target has a character that a presentation cannot hold");
        }

        return SameTokens(deck.Tokens, target) ? XliffMerge.Unchanged : new XliffMerge(new TextEdit(unit, text), default, null);
    }

    // The reader gives no unpaired surrogate, so surrogates need no look. A run holds no line or paragraph separator (FR-TXT-003).
    private static bool HasForbiddenCharacter(string text, bool inRun)
    {
        foreach (char c in text)
        {
            if ((XliffWriter.IsForbidden(c) && !char.IsSurrogate(c)) || (inRun && c is '\n' or '\r' or '\u2028' or '\u2029'))
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ paragraphs

    private static XliffMerge MergeParagraphs(XliffUnit unit, TextBody body, DeckContent deck, List<Token> target, Dictionary<string, string> documentData)
    {
        if (CheckCodes(deck, target, documentData) is { } codeProblem)
        {
            return codeProblem;
        }

        // The checks above keep every break between paragraphs, so both lists have one entry per paragraph of the unit.
        List<List<Token>> before = SplitParagraphs(deck.Tokens, deck.Codes);
        List<List<Token>> after = SplitParagraphs(target, deck.Codes);
        var edits = new List<ParagraphEdit>();
        for (int i = 0; i < after.Count; i++)
        {
            if (Build(unit, deck, after[i], out List<Piece> pieces) is { } problem)
            {
                return problem;
            }

            if (!SameTokens(before[i], after[i]))
            {
                edits.Add(new ParagraphEdit(body.Paragraphs[unit.ParagraphIndexes[i]], pieces));
            }
        }

        return edits.Count == 0 ? XliffMerge.Unchanged : new XliffMerge(new BodyEdit(edits), default, null);
    }

    // Checks every code of the target against the codes of the deck: known, of the same kind and data, used once or copied where that is
    // allowed, not deleted or moved where that is not.
    private static XliffMerge? CheckCodes(DeckContent deck, List<Token> target, Dictionary<string, string> documentData)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var fixedCodes = new List<string>();
        foreach (Token token in target)
        {
            if (token.Kind is TokenKind.Text or TokenKind.Close)
            {
                continue;
            }

            XliffReadCode read = token.Code!;
            string shown = MessageText.Sanitize(token.Value);
            if (!deck.Codes.TryGetValue(read.CopyOf ?? token.Value, out InlineCode? code))
            {
                return Malformed("inline code " + shown + " of its target is not in its source");
            }

            if (code.IsPlaceholder != (token.Kind == TokenKind.Placeholder))
            {
                return Malformed("inline code " + shown + " of its target is of another kind than in its source");
            }

            if (read.DataRef is not null && !string.Equals(deck.DataOf(code), DocumentDataOf(read, documentData), StringComparison.Ordinal))
            {
                return Malformed("inline code " + shown + " of its target points at other original data than in its source");
            }

            if (read.CopyOf is not null && (!code.CanCopy || deck.Codes.ContainsKey(token.Value)))
            {
                return Malformed("inline code " + shown + " of its target is a copy that is not allowed");
            }

            if (!used.Add(token.Value))
            {
                return Malformed("inline code " + shown + " occurs twice in its target");
            }

            if (!code.CanReorder)
            {
                fixedCodes.Add(code.Id);
            }
        }

        int position = 0;
        foreach (InlineCode code in deck.OrderedCodes)
        {
            if (!used.Contains(code.Id))
            {
                if (!code.CanDelete)
                {
                    return Malformed("inline code " + code.Id + ", which must not be deleted, is not in its target");
                }
            }
            else if (!code.CanReorder && !string.Equals(fixedCodes[position++], code.Id, StringComparison.Ordinal))
            {
                return Malformed("inline code " + code.Id + ", which must not be reordered, has moved in its target");
            }
        }

        return null;
    }

    private static List<List<Token>> SplitParagraphs(List<Token> tokens, Dictionary<string, InlineCode> codes)
    {
        List<Token> current = [];
        List<List<Token>> paragraphs = [current];
        foreach (Token token in tokens)
        {
            if (token.Kind == TokenKind.Placeholder && codes.TryGetValue(token.Value, out InlineCode? code) && code.Kind == InlineCodeKind.ParagraphBreak)
            {
                current = [];
                paragraphs.Add(current);
            }
            else
            {
                current.Add(token);
            }
        }

        return paragraphs;
    }

    // Turns the tokens of one paragraph of a target into the pieces that the paragraph will hold.
    private static XliffMerge? Build(XliffUnit unit, DeckContent deck, List<Token> tokens, out List<Piece> pieces)
    {
        pieces = [];
        bool hasText = false;
        OpenCode? format = null;
        OpenCode? link = null;
        foreach (Token token in tokens)
        {
            switch (token.Kind)
            {
                case TokenKind.Text:
                    if (HasForbiddenCharacter(token.Value, inRun: true))
                    {
                        return Malformed("its target has a line separator or a character that a run cannot hold");
                    }

                    TextLimits.RequireRunLength(unit.Node, token.Value.Length);
                    hasText |= !string.IsNullOrWhiteSpace(token.Value);
                    pieces.Add(new Piece(token.Value, null, false, format?.Item as Run, ClickHyperlinkOf(link?.Item)));
                    break;
                case TokenKind.Placeholder:
                    pieces.Add(new Piece(null, CodeOf(deck, token).Item, token.Code!.CopyOf is not null, null, ClickHyperlinkOf(link?.Item)));
                    break;
                case TokenKind.Open:
                    InlineCode code = CodeOf(deck, token);
                    bool isLink = code.Kind == InlineCodeKind.Link;
                    if ((isLink ? link : format) is not null)
                    {
                        return Malformed("inline code " + MessageText.Sanitize(token.Value) + " of its target lies inside another code of the same kind");
                    }

                    var open = new OpenCode(token.Value, code.Item!);
                    link = isLink ? open : link;
                    format = isLink ? format : open;
                    break;
                default:
                    if (string.Equals(format?.Id, token.Value, StringComparison.Ordinal))
                    {
                        format = null;
                    }
                    else if (string.Equals(link?.Id, token.Value, StringComparison.Ordinal))
                    {
                        link = null;
                    }
                    else
                    {
                        return Malformed("its target ends inline code " + MessageText.Sanitize(token.Value) + ", which is not open there");
                    }

                    break;
            }
        }

        if (format is not null || link is not null)
        {
            return Malformed("an inline code of its target is not closed in the paragraph that opens it");
        }

        return hasText ? null : MissingTarget("its target leaves a paragraph without text");
    }

    private static InlineCode CodeOf(DeckContent deck, Token token)
    {
        return deck.Codes[token.Code!.CopyOf ?? token.Value];
    }

    private static RunProperties? PropertiesOf(InlineItem? item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            _ => null,
        };
    }

    private static Hyperlink? ClickHyperlinkOf(InlineItem? item)
    {
        return PropertiesOf(item)?.ClickHyperlink;
    }

    // A paired code of a target that is open: its ID and the item of the deck it stands for.
    private sealed record OpenCode(string Id, InlineItem Item);

    // The content of a unit of the deck as tokens, with its codes and what they stand for.
    private sealed class DeckContent
    {
        private readonly Dictionary<string, string> _data = new(StringComparer.Ordinal);

        internal DeckContent(XliffUnit unit, InlineCodedText coded)
        {
            var tokens = new List<Token>();
            Add(tokens, coded.Nodes);
            if (unit.Body is null && tokens.Count == 1)
            {
                // The export writes an unpaired surrogate, which only these texts can hold, as U+FFFD, and so does this conversion.
                tokens[0] = new Token(TokenKind.Text, Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(tokens[0].Value)));
            }

            Tokens = JoinText(tokens);
            foreach (InlineData data in coded.Data)
            {
                _data.Add(data.Id, WithoutCachedText(data.Value));
            }
        }

        internal List<Token> Tokens { get; }

        internal Dictionary<string, InlineCode> Codes { get; } = new(StringComparer.Ordinal);

        internal List<InlineCode> OrderedCodes { get; } = [];

        internal string? DataOf(InlineCode code)
        {
            return code.DataRef is { } reference ? _data[reference] : null;
        }

        private void Add(List<Token> tokens, IReadOnlyList<InlineNode> nodes)
        {
            foreach (InlineNode node in nodes)
            {
                if (node is not InlineCode code)
                {
                    tokens.Add(new Token(TokenKind.Text, ((InlineText)node).Text));
                    continue;
                }

                Codes.Add(code.Id, code);
                OrderedCodes.Add(code);
                if (code.IsPlaceholder)
                {
                    tokens.Add(new Token(TokenKind.Placeholder, code.Id));
                    continue;
                }

                tokens.Add(new Token(TokenKind.Open, code.Id));
                Add(tokens, code.Children);
                tokens.Add(new Token(TokenKind.Close, code.Id));
            }
        }
    }

    private sealed class ParagraphEdit
    {
        private readonly Paragraph _paragraph;
        private readonly Run _baseline;
        private readonly List<Piece> _pieces;

        internal ParagraphEdit(Paragraph paragraph, List<Piece> pieces)
        {
            _paragraph = paragraph;
            _pieces = pieces;
            _baseline = BaselineOf(paragraph);
        }

        internal void Clear()
        {
            for (int i = _paragraph.Items.Count - 1; i >= 0; i--)
            {
                _paragraph.RemoveItemAt(i);
            }
        }

        internal void Fill(string language, bool rightToLeft)
        {
            foreach (Piece piece in _pieces)
            {
                _paragraph.InsertItem(_paragraph.Items.Count, piece.Text is { } text ? NewRun(piece, text, language) : ItemOf(piece));
            }

            if (rightToLeft)
            {
                _paragraph.Properties.RightToLeft = true;
            }
        }

        // The run whose formatting plain text has: the first with text, as in InlineCodeMapper. A paragraph that has a unit has one.
        private static Run BaselineOf(Paragraph paragraph)
        {
            foreach (Run run in paragraph.Runs)
            {
                if (run.Text.Length > 0)
                {
                    return run;
                }
            }

            throw new InvalidOperationException("The paragraph of a translation unit has no text.");
        }

        private Run NewRun(Piece piece, string text, string language)
        {
            var run = new Run(text, (piece.Format ?? _baseline).Properties);
            RunProperties properties = run.Properties;
            properties.Language = language;
            properties.ClickHyperlink = piece.Link;

            // The proofing state belongs to the old text.
            properties.Dirty = null;
            properties.SpellingError = null;
            properties.SmartTagClean = null;
            properties.SmartTagId = null;
            return run;
        }

        private static InlineItem ItemOf(Piece piece)
        {
            // A line break is the only placeholder that can be copied (InlineCode.CanCopy).
            InlineItem item = piece is { IsCopy: true, Item: LineBreak original } ? new LineBreak(original.Properties) : piece.Item!;
            if (PropertiesOf(item) is { } properties)
            {
                properties.ClickHyperlink = piece.Link;
            }

            return item;
        }
    }

    private sealed class BodyEdit : XliffEdit
    {
        private readonly List<ParagraphEdit> _paragraphs;

        internal BodyEdit(List<ParagraphEdit> paragraphs)
        {
            _paragraphs = paragraphs;
        }

        internal override void Apply(string language, bool rightToLeft)
        {
            // Every paragraph is emptied first: an item can move from one paragraph of the unit to another.
            foreach (ParagraphEdit paragraph in _paragraphs)
            {
                paragraph.Clear();
            }

            foreach (ParagraphEdit paragraph in _paragraphs)
            {
                paragraph.Fill(language, rightToLeft);
            }
        }
    }

    private sealed class TextEdit : XliffEdit
    {
        private readonly XliffUnit _unit;
        private readonly string _text;

        internal TextEdit(XliffUnit unit, string text)
        {
            _unit = unit;
            _text = text;
        }

        // A comment and an alternative text have no language and no direction.
        internal override void Apply(string language, bool rightToLeft)
        {
            if (_unit.Write is { } write)
            {
                write(_text);
                return;
            }

            switch (_unit.Node)
            {
                case Comment comment:
                    comment.Text = _text;
                    break;
                case Shape shape when _unit.Kind == XliffUnitKind.AltTextTitle:
                    shape.AltTextTitle = _text;
                    break;
                case Shape shape:
                    shape.AltText = _text;
                    break;
                default:
                    throw new InvalidOperationException("A translation unit without a text body belongs to a comment or a shape.");
            }
        }
    }
}
