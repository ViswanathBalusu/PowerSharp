// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Export.Web.Semantic;

/// <summary>Writes paragraphs, lists and formatted text (T30.03.01, SR-WEB-002, SR-WEB-005, SR-WEB-008).</summary>
internal sealed class SemanticTextWriter
{
    private readonly HtmlExportSession _session;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public SemanticTextWriter(HtmlExportSession session)
    {
        _session = session;
    }

    /// <summary>Finds the language of a deck: that of its properties, else that of the first text on its slides.</summary>
    public static string? FindLanguage(string? property, IEnumerable<SlideEntry> slides)
    {
        return !string.IsNullOrEmpty(property) && LanguageTag.IsWellFormed(property)
            ? property
            : slides.SelectMany(static entry => entry.Slide.Shapes.Shapes)
                .SelectMany(GetTexts)
                .SelectMany(static text => text.Paragraphs)
                .Where(HasContent)
                .Select(GetLanguage)
                .FirstOrDefault(static language => !string.IsNullOrEmpty(language) && LanguageTag.IsWellFormed(language));
    }

    /// <summary>Gets the texts of a shape: its own, or those of the cells of a table.</summary>
    public static IEnumerable<TextBody> GetTexts(Shape shape)
    {
        return shape switch
        {
            AutoShape { TextBody: { } text } => [text],
            Table table => table.Rows.SelectMany(static row => row.Cells).Select(static cell => cell.TextBody).OfType<TextBody>(),
            _ => [],
        };
    }

    /// <summary>Tells whether a paragraph has something to read.</summary>
    public static bool HasContent(Paragraph paragraph)
    {
        return paragraph.Items.Any(static item => item is MathItem) || !string.IsNullOrWhiteSpace(paragraph.Text);
    }

    /// <summary>Writes paragraphs of one text as <c>p</c> elements and nested lists.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="paragraphs">The paragraphs; those without content are left out.</param>
    /// <param name="pageIndex">The place of the slide.</param>
    /// <param name="action">The click action of the shape, which its paragraphs without links of their own take, or <see langword="null"/>.</param>
    public void WriteParagraphs(HtmlWriter writer, IEnumerable<Paragraph> paragraphs, int pageIndex, Hyperlink? action = null)
    {
        var lists = new ListNester(writer);
        foreach (Paragraph paragraph in paragraphs)
        {
            if (!HasContent(paragraph))
            {
                continue;
            }

            EffectiveParagraphProperties values = paragraph.GetEffective();
            bool isItem = values.Bullet.IsVisible;
            if (isItem)
            {
                lists.BeginItem(values.Level, values.Bullet.Kind == BulletKind.AutoNumber ? values.Bullet.Scheme : null, values.Bullet.Number ?? values.Bullet.StartAt);
            }
            else
            {
                lists.Close();
                _ = writer.StartElement("p");
            }

            WriteAttributes(writer, paragraph);
            WriteContent(writer, paragraph, pageIndex, action);
            if (!isItem)
            {
                _ = writer.EndElement().NewLine();
            }
        }

        lists.Close();
    }

    /// <summary>Writes the ref, the language and the direction of a paragraph on the element that was just started.</summary>
    public void WriteAttributes(HtmlWriter writer, Paragraph paragraph, bool withReference = true)
    {
        if (withReference && ElementRef.TryOf(paragraph, out ElementRef? reference))
        {
            _ = writer.Attribute("data-ref", reference.ToString());
        }

        if (HtmlDocumentHeader.ElementLanguage(GetLanguage(paragraph), _session.Language) is { } language)
        {
            _ = writer.Attribute("lang", language);
        }

        if (paragraph.GetEffective().RightToLeft)
        {
            _ = writer.Attribute("dir", "rtl");
        }
    }

    /// <summary>Writes the text of a paragraph with its formatting, links and equations.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="pageIndex">The place of the slide.</param>
    /// <param name="action">A link for a paragraph that has none, or <see langword="null"/>.</param>
    /// <param name="isTitle">Whether the text is a heading, whose weight and slant mean nothing.</param>
    public void WriteContent(HtmlWriter writer, Paragraph paragraph, int pageIndex, Hyperlink? action = null, bool isTitle = false)
    {
        string? reference = ElementRef.TryOf(paragraph, out ElementRef? found) ? found.ToString() : null;
        string language = HtmlDocumentHeader.ElementLanguage(GetLanguage(paragraph), _session.Language) ?? _session.Language;
        List<Piece> pieces = GetPieces(paragraph, language, _session.Slides[pageIndex].Slide.Number, isTitle);
        if (action is not null && pieces.All(static piece => piece.Format.Link is null))
        {
            pieces = [.. pieces.Select(piece => piece with { Format = piece.Format with { Link = action } })];
        }

        for (int i = 0; i < pieces.Count;)
        {
            Hyperlink? link = pieces[i].Format.Link;
            int end = i + 1;
            while (end < pieces.Count && Equals(pieces[end].Format.Link, link))
            {
                end++;
            }

            bool isLink = link is not null && BeginLink(writer, link, pageIndex, reference);
            while (i < end)
            {
                Format format = pieces[i].Format;
                int elements = BeginFormat(writer, format, isLink);
                for (; i < end && pieces[i].Format == format; i++)
                {
                    WritePiece(writer, pieces[i]);
                }

                End(writer, elements);
            }

            if (isLink)
            {
                _ = writer.EndElement();
            }
        }
    }

    /// <summary>Opens the <c>a</c> element of a hyperlink, unless it goes nowhere on a page.</summary>
    public bool BeginLink(HtmlWriter writer, Hyperlink link, int pageIndex, string? reference)
    {
        if (_session.Links.GetHref(link, pageIndex, reference) is not { } href)
        {
            return false;
        }

        _ = writer.StartElement("a");
        _ = UrlPolicy.WriteLink(writer, href, _session.Options.OpenExternalLinksInNewTab, reporter: null);
        if (!string.IsNullOrWhiteSpace(link.Tooltip))
        {
            _ = writer.Attribute("title", HtmlExportSession.OneLine(link.Tooltip));
        }

        return true;
    }

    private static List<Piece> GetPieces(Paragraph paragraph, string language, int slideNumber, bool isTitle)
    {
        var pieces = new List<Piece>();
        foreach (InlineItem item in paragraph.Items)
        {
            Piece? piece = item switch
            {
                Run run => new Piece(run.Text, null, GetFormat(run.GetEffective(), language, isTitle)),
                TextField field => new Piece(GetFieldText(field, slideNumber), null, GetFormat(field.GetEffective(), language, isTitle)),
                LineBreak => new Piece("\v", null, new Format()),
                MathItem math => new Piece(string.Empty, math, new Format()),
                _ => null,
            };
            if (piece is not null && (piece.Text.Length != 0 || piece.Math is not null))
            {
                pieces.Add(piece);
            }
        }

        while (pieces.Count > 0 && pieces[^1].Text == "\v")
        {
            pieces.RemoveAt(pieces.Count - 1);
        }

        // A break is part of the formatting or the link that goes on behind it.
        for (int i = 1; i < pieces.Count - 1; i++)
        {
            if (pieces[i].Text == "\v" && pieces[i - 1].Format == pieces[i + 1].Format)
            {
                pieces[i] = pieces[i] with { Format = pieces[i - 1].Format };
            }
        }

        return pieces;
    }

    // The stored text of a slide number is that of the last save.
    private static string GetFieldText(TextField field, int slideNumber)
    {
        return field.Type.Equals(FieldType.SlideNumber) ? slideNumber.ToString(CultureInfo.InvariantCulture) : field.CachedText;
    }

    private static Format GetFormat(EffectiveRunProperties values, string language, bool isTitle)
    {
        return new Format
        {
            IsStrong = values.Bold && !isTitle,
            IsEmphasized = values.Italic && !isTitle,
            IsUnderlined = values.Underline != TextUnderline.None && !isTitle,
            IsStruck = values.Strike != TextStrike.None,
            Script = Math.Sign(values.Baseline.CompareTo(default)),
            IsCode = !isTitle && SvgTextWriter.GenericFamily(values.Latin.Typeface) == "monospace",
            Language = HtmlDocumentHeader.ElementLanguage(values.Language, language),
            Link = values.ClickHyperlink,
        };
    }

    private static string? GetLanguage(Paragraph paragraph)
    {
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run when !string.IsNullOrWhiteSpace(run.Text):
                    return run.GetEffective().Language;
                case TextField field:
                    return field.GetEffective().Language;
                default:
                    break;
            }
        }

        return null;
    }

    private static int BeginFormat(HtmlWriter writer, Format format, bool isLink)
    {
        int count = 0;
        if (format.Language is not null)
        {
            _ = writer.StartElement("span").Attribute("lang", format.Language);
            count++;
        }

        // Links are underlined anyway.
        (bool Applies, string Name)[] elements =
        [
            (format.IsStrong, "strong"),
            (format.IsEmphasized, "em"),
            (format.IsUnderlined && !isLink, "u"),
            (format.IsStruck, "s"),
            (format.Script > 0, "sup"),
            (format.Script < 0, "sub"),
            (format.IsCode, "code"),
        ];
        foreach ((bool applies, string name) in elements)
        {
            if (applies)
            {
                _ = writer.StartElement(name);
                count++;
            }
        }

        return count;
    }

    private void WritePiece(HtmlWriter writer, Piece piece)
    {
        if (piece.Math is not null)
        {
            // The converter writes MathML Core itself and escapes the text of the equation.
            string math = piece.Math.ToMathML(new MathMLWriteOptions(MathMLProfile.Core, IncludeLatexAnnotation: false, Display: false));
            _session.AllowStyles(math);
            _ = writer.Raw(math);
            return;
        }

        string[] lines = piece.Text.Split('\v', '\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i != 0)
            {
                _ = writer.StartElement("br").EndElement();
            }

            if (lines[i].Length != 0)
            {
                _ = writer.Text(lines[i]);
            }
        }
    }

    private static void End(HtmlWriter writer, int elements)
    {
        for (int i = 0; i < elements; i++)
        {
            _ = writer.EndElement();
        }
    }

    private sealed record Piece(string Text, MathItem? Math, Format Format);

    private sealed record Format
    {
        public bool IsStrong { get; init; }

        public bool IsEmphasized { get; init; }

        public bool IsUnderlined { get; init; }

        public bool IsStruck { get; init; }

        public int Script { get; init; }

        public bool IsCode { get; init; }

        public string? Language { get; init; }

        public Hyperlink? Link { get; init; }
    }
}
