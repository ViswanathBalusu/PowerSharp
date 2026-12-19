// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Localization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The XLIFF import (T40.37.04, FR-ENH-141, FR-ENH-404, FR-ENH-407): the input is an XLIFF document, which the target imports into a small
/// deck with a formatted span, a link, a line break, a field, a comment and alternative texts. A document that is malformed or exceeds a
/// limit ends the run with the exception of the API; the target then checks that the deck is as it was. For a document that is read it judges
/// what the import promises: the counts add up, a unit that is reported is completely unchanged, no link appears that the deck did not have,
/// no field is lost or doubled, no run holds a line separator, everything is one change set whose undo gives the first deck and whose redo
/// gives the second, and the deck that results can be exported and read again. Anything else is a finding.
/// </summary>
internal sealed partial class XliffTarget : IFuzzTarget
{
    private const string Link = "https://example.com/a";

    private static readonly Guid s_seed = new("5b1c7c1e-64a0-4d5c-9b64-0f2f3c1a7e90");
    private static readonly SearchValues<char> s_illegal = SearchValues.Create("\0\n\r\u2028\u2029\uFFFE\uFFFF");

    public XliffTarget()
    {
        using Presentation deck = NewDeck();
        string export = Export(deck, new XliffOptions { TargetLanguage = "de-DE" });
        string shapes = Export(deck, new XliffOptions { TargetLanguage = "ar", Granularity = XliffGranularity.Shape });
        string title = FirstUnitId().Match(export).Groups[1].Value;
        string head = "<xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\" trgLang=\"fr\"><file id=\"f1\">";
        string unit = "<unit id=\"" + title + "\"><segment><source>Agenda</source>";
        Seeds = TextInput.Seeds(
            WithTargets(export),
            WithTargets(shapes),
            export,
            WithTargets(export).Replace("de-DE", "he-IL", StringComparison.Ordinal),
            WithTargets(export).Replace(" trgLang=\"de-DE\"", string.Empty, StringComparison.Ordinal),
            head + unit + "<target>Ordre du jour</target></segment></unit></file></xliff>",
            head + unit + "<target><mrk id=\"m1\" type=\"term\">Ordre</mrk> du<cp hex=\"0020\"/><sc id=\"1\"/>jour<ec startRef=\"1\"/></target></segment></unit></file></xliff>",
            head + unit + "</segment></unit><unit id=\"s1-sh1-p0\"><segment><source>x</source><target>y</target></segment></unit></file></xliff>",
            head + "<group id=\"g\"><unit id=\"" + title + "\"><segment><source>Age</source><target order=\"2\">du jour</target></segment>"
                + "<segment><source>nda</source><target order=\"1\">Ordre </target></segment></unit></group></file></xliff>",
            "<!DOCTYPE xliff [<!ENTITY a \"aaaa\"><!ENTITY b \"&a;&a;\">]>" + head + unit + "<target>&b;</target></segment></unit></file></xliff>",
            "<!DOCTYPE xliff SYSTEM \"http://127.0.0.1/xliff.dtd\">" + head + unit + "</segment></unit></file></xliff>",
            head + unit + "<target>" + string.Concat(Enumerable.Repeat("<pc id=\"1\">", 40)) + "x" + string.Concat(Enumerable.Repeat("</pc>", 40)) + "</target></segment></unit></file></xliff>");
        Dictionary =
        [
            "<xliff", "</xliff>", "<file id=\"f1\">", "</file>", "<group id=\"g\">", "</group>", "<unit id=\"" + title + "\">", "</unit>", "<segment>", "</segment>", "<ignorable>", "</ignorable>",
            "<source>", "</source>", "<target>", "</target>", "<target order=\"2\">", "<target/>", "<originalData>", "</originalData>", "<data id=\"d1\">", "</data>", "<pc id=\"1\">", "</pc>", "<pc id=\"9\" copyOf=\"1\">",
            "<ph id=\"1\"/>", "<ph id=\"2\"/>", "<ph id=\"9\" copyOf=\"2\"/>", "<sc id=\"1\"/>", "<ec startRef=\"1\"/>", "<ec id=\"1\" isolated=\"yes\"/>", "<mrk id=\"m\">", "</mrk>", "<sm id=\"m\"/>", "<em startRef=\"m\"/>",
            "<cp hex=\"0000\"/>", "<cp hex=\"2028\"/>", "<cp hex=\"D800\"/>", "dataRef=\"d1\"", "dataRefStart=\"d1\"", "dataRef=\"d2\"", "translate=\"no\"", "canDelete=\"yes\"", "canReorder=\"firstNo\"", "xml:lang=\"fr\"",
            "trgLang=\"ar\"", "trgLang=\"\"", "srcLang=\"en\"", "version=\"2.0\"", "version=\"1.2\"", "urn:oasis:names:tc:xliff:document:2.0", "rPr;b=1", "hlink;action=Url;url=javascript:x", "fld;type=slidenum",
            "-p0", "-p1", "-alt", "-alttitle", "-cm0", "&#10;", "&#x2028;", "&#xFFFE;", "&lt;", "&a;", "<!DOCTYPE xliff [<!ENTITY a \"b\">]>", "<![CDATA[", "]]>", "<!--", "-->", "<?x?>",
        ];
    }

    public string Name => "xliff";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    public IReadOnlyList<string> Dictionary { get; }

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using Presentation deck = NewDeck();
        string before = Dump(deck);
        Dictionary<string, string> unitsBefore = Units(deck);
        TextField[] fieldsBefore = Fields(deck);
        int changeSets = deck.History!.ChangeSets.Count;
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        XliffImportResult result;
        try
        {
            result = XliffImporter.Import(deck, stream, XliffImportOptions.Default, scope);
        }
        catch (PowerSharpException) when (deck.History.ChangeSets.Count == changeSets && Dump(deck) == before)
        {
            // An accepted failure, which left nothing half done.
            throw;
        }
        catch (PowerSharpException exception)
        {
            throw FailedImportChangedTheDeck(exception);
        }

        int reported = result.Issues.Count(static issue => issue.Kind != XliffImportIssueKind.UnitNotInDocument);
        if (result.UpdatedUnitCount + result.UnchangedUnitCount + reported != result.UnitCount)
        {
            throw CountsDoNotAddUp(result, reported);
        }

        if (deck.History.ChangeSets.Count - changeSets != (result.UpdatedUnitCount > 0 ? 1 : 0))
        {
            throw NotOneChangeSet(result.UpdatedUnitCount, deck.History.ChangeSets.Count - changeSets);
        }

        if (result.UpdatedUnitCount == 0 && Dump(deck) != before)
        {
            throw ChangedWithoutUpdate();
        }

        Dictionary<string, string> unitsAfter = Units(deck);
        int kinds = 0;
        foreach (XliffImportIssue issue in result.Issues)
        {
            kinds |= 1 << (int)issue.Kind;
            if (issue.Node is not null && unitsBefore[issue.UnitId] != unitsAfter[issue.UnitId])
            {
                throw ReportedUnitChanged(issue);
            }
        }

        JudgeText(deck);
        if (!new HashSet<TextField>(Fields(deck), ReferenceEqualityComparer.Instance).SetEquals(fieldsBefore) || Fields(deck).Length != fieldsBefore.Length)
        {
            throw FieldLostOrDoubled();
        }

        // What the import wrote is text that the export accepts, and the export of a deck can always be read.
        using (var written = new MemoryStream(Encoding.UTF8.GetBytes(Export(deck, XliffOptions.Default))))
        {
            _ = XliffReader.Read(written, XliffLimits.Default, scope);
        }

        string after = Dump(deck);
        if (result.UpdatedUnitCount > 0)
        {
            _ = deck.History.Undo();
            if (Dump(deck) != before)
            {
                throw UndoDiffers(before, Dump(deck));
            }

            _ = deck.History.Redo();
            if (Dump(deck) != after)
            {
                throw RedoDiffers(after, Dump(deck));
            }
        }

        string outcome = string.Create(CultureInfo.InvariantCulture, $"{TextInput.Ok}-{(result.UpdatedUnitCount > 0 ? "updated" : "same")}-{kinds:x2}");
        return new FuzzRunResult(result.UnitCount + result.UpdatedUnitCount, outcome, after + "\n" + string.Join("\n", result.Issues.Select(static issue => issue.Message)));
    }

    // Each way in which an invariant fails has a method of its own, so that the stack signature of a finding (FR-TST-214) tells them apart.
    private static InvalidOperationException FailedImportChangedTheDeck(PowerSharpException exception)
    {
        return new InvalidOperationException("A failed import left a part of its changes.", exception);
    }

    private static InvalidOperationException ChangedWithoutUpdate()
    {
        return new InvalidOperationException("The deck changed although the result says that no unit was applied.");
    }

    private static InvalidOperationException CountsDoNotAddUp(XliffImportResult result, int reported)
    {
        return new InvalidOperationException(ZipFuzz.Invariant($"{result.UpdatedUnitCount} updated, {result.UnchangedUnitCount} unchanged and {reported} reported units are not {result.UnitCount}."));
    }

    private static InvalidOperationException NotOneChangeSet(int updated, int changeSets)
    {
        return new InvalidOperationException(ZipFuzz.Invariant($"The import of {updated} units made {changeSets} change sets."));
    }

    private static InvalidOperationException ReportedUnitChanged(XliffImportIssue issue)
    {
        return new InvalidOperationException("A unit that was not applied has changed: " + issue.Message);
    }

    private static InvalidOperationException IllegalRun(string text)
    {
        return new InvalidOperationException("A run holds a line separator, a character that XML forbids or no text: " + text);
    }

    private static InvalidOperationException NewLink(string? url)
    {
        return new InvalidOperationException("The import made a link that the deck did not have: " + url);
    }

    private static InvalidOperationException FieldLostOrDoubled()
    {
        return new InvalidOperationException("The import lost or doubled a field.");
    }

    private static InvalidOperationException UndoDiffers(string before, string undone)
    {
        return new InvalidOperationException("Undo does not give the deck before the import.\nBefore:\n" + before + "\nAfter undo:\n" + undone);
    }

    private static InvalidOperationException RedoDiffers(string after, string redone)
    {
        return new InvalidOperationException("Redo does not give the deck after the import.\nAfter:\n" + after + "\nAfter redo:\n" + redone);
    }

    // ------------------------------------------------------------------ the deck

    private static Presentation NewDeck()
    {
        var deck = Presentation.Create(new CreateOptions { IdSeed = s_seed, EnableHistory = true });
        var slide = new Slide(deck) { PageId = 256 };
        _ = deck.PageIds.TryReserve(PageKind.Slide, 256);
        deck.Slides.AttachLast(slide);

        var shape = new TextShape();
        slide.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("Agenda", new RunProperties { Language = "en-US" });
        Paragraph second = body.AddParagraph();
        _ = second.AppendRun("Hello ");
        _ = second.AppendRun("bold", new RunProperties { Bold = true });
        _ = second.AppendLineBreak();
        _ = second.AppendRun("see ");
        _ = second.AppendRun("the ", new RunProperties { ClickHyperlink = Hyperlink.ToUrl(Link) });
        _ = second.AppendRun("docs", new RunProperties { ClickHyperlink = Hyperlink.ToUrl(Link), Italic = true });
        TextField field = second.AppendField(FieldType.SlideNumber);
        field.CachedText = "1";

        shape.AltTextTitle = "List";
        shape.AltText = "A list\nof topics";
        _ = slide.Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "Please check");

        // The history may hold back the end of the last change until the next one begins; an empty scope records it now.
        deck.History!.BeginChangeSet().Dispose();
        return deck;
    }

    private static string Export(Presentation deck, XliffOptions options)
    {
        using var stream = new MemoryStream();
        deck.ExportXliff(stream, options);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Every source once more as its target, with other text.
    private static string WithTargets(string xliff)
    {
        return SourceElement().Replace(xliff, static match => match.Value + "<target>X" + match.Groups[1].Value + "</target>");
    }

    [GeneratedRegex("<source>(.*?)</source>", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex SourceElement();

    [GeneratedRegex("<unit id=\"([^\"]*)\"", RegexOptions.CultureInvariant)]
    private static partial Regex FirstUnitId();

    private static IEnumerable<Paragraph> Paragraphs(Presentation deck)
    {
        return deck.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<TextShape>().SelectMany(static shape => shape.TextBody!.Paragraphs);
    }

    private static TextField[] Fields(Presentation deck)
    {
        return [.. Paragraphs(deck).SelectMany(static paragraph => paragraph.Items).OfType<TextField>()];
    }

    private static void JudgeText(Presentation deck)
    {
        foreach (InlineItem item in Paragraphs(deck).SelectMany(static paragraph => paragraph.Items))
        {
            if (item is Run run && (run.Text.Length == 0 || run.Text.AsSpan().ContainsAny(s_illegal)))
            {
                throw IllegalRun(run.Text);
            }

            if (PropertiesOf(item)?.ClickHyperlink is { } link && link.Url != Link)
            {
                throw NewLink(link.Url);
            }
        }
    }

    private static RunProperties? PropertiesOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            _ => null,
        };
    }

    // The units of the deck under both granularities, by ID, with all that an import could change.
    private static Dictionary<string, string> Units(Presentation deck)
    {
        var units = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XliffGranularity granularity in new[] { XliffGranularity.Paragraph, XliffGranularity.Shape })
        {
            foreach (XliffUnit unit in XliffSegmenter.Segment(deck, new XliffOptions { Granularity = granularity }).EnumerateUnits())
            {
                units[unit.Id] = unit.Body is { } body
                    ? string.Join('\n', unit.ParagraphIndexes.Select(index => Dump(body.Paragraphs[index])))
                    : unit.Text;
            }
        }

        return units;
    }

    private static string Dump(Presentation deck)
    {
        var text = new StringBuilder();
        foreach (Paragraph paragraph in Paragraphs(deck))
        {
            _ = text.Append(Dump(paragraph)).Append('\n');
        }

        foreach (Slide slide in deck.Slides)
        {
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                _ = text.Append(shape.AltTextTitle).Append('|').Append(shape.AltText).Append('\n');
            }

            foreach (Comment comment in slide.Comments)
            {
                _ = text.Append(comment.Text).Append('\n');
            }
        }

        return text.ToString();
    }

    private static string Dump(Paragraph paragraph)
    {
        var text = new StringBuilder();
        _ = text.Append(paragraph.Properties.RightToLeft).Append(':');
        foreach (InlineItem item in paragraph.Items)
        {
            RunProperties? properties = PropertiesOf(item);
            _ = text.Append(item.GetType().Name).Append('(').Append((item as Run)?.Text ?? (item as TextField)?.CachedText).Append('|')
                .Append(properties?.Bold).Append('|').Append(properties?.Italic).Append('|').Append(properties?.Language).Append('|').Append(properties?.ClickHyperlink?.Url).Append(')');
        }

        return text.ToString();
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
