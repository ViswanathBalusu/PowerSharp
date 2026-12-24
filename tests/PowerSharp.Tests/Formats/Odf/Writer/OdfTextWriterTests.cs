// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfTextWriter"/> and <see cref="OdfListStyleWriter"/> (T23.17.02, FR-ODP-380, FR-ODP-381, FR-ODP-443, spec 23 section 6.8 and
/// table 5.6): thirty-six text fixtures that are written and read back by a reader that is independent of the writer (it knows ODF only: it resolves
/// the automatic styles, the list level and the spans of each paragraph the way a consumer does), compared with the model that the fixture means, the
/// plain-text forms of spaces, tabs and breaks, the reuse of automatic styles, the margin-relative tab stops, the links and fields, and the click
/// actions of table 5.6 reversed. The expected lines are written by hand from the ODF 1.3 vocabulary: lengths are the points that the fixture sets.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-380")]
[Requirement("FR-ODP-381")]
[Requirement("FR-ODP-443")]
public sealed class OdfTextWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";

    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace s_xlink = "http://www.w3.org/1999/xlink";
    private static readonly XNamespace s_office = OfficeNs;
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    private static readonly XNamespace s_script = "urn:oasis:names:tc:opendocument:xmlns:script:1.0";

    private static readonly Dictionary<string, string> s_prefixes = new()
    {
        ["urn:oasis:names:tc:opendocument:xmlns:text:1.0"] = "text",
        ["urn:oasis:names:tc:opendocument:xmlns:style:1.0"] = "style",
        ["urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0"] = "fo",
        ["http://www.w3.org/1999/xlink"] = "xlink",
        ["urn:oasis:names:tc:opendocument:xmlns:office:1.0"] = "office",
        ["urn:oasis:names:tc:opendocument:xmlns:presentation:1.0"] = "presentation",
        ["urn:oasis:names:tc:opendocument:xmlns:script:1.0"] = "script",
        ["urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0"] = "svg",
        ["urn:oasis:names:tc:opendocument:xmlns:drawing:1.0"] = "draw",
    };

    private sealed class FakeTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }

    private sealed class Session : IDisposable
    {
        public Session()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Theme = new OdfThemeResolver(new FakeTheme(), _ => null, Scope.Diagnostics);
            Declarer = new OutlineStyleWriter(Theme, Scope);
            Styles = new AutomaticStyleTable();
            Writer = new OdfTextWriter(Declarer, Styles, Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfThemeResolver Theme { get; }

        public OutlineStyleWriter Declarer { get; }

        public AutomaticStyleTable Styles { get; }

        public OdfTextWriter Writer { get; }

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        public XElement Text(TextBody body, OdfTextContext? context = null)
        {
            return Build(xml => Writer.Write(xml, body, context));
        }

        public XElement Automatic()
        {
            var builder = new StringBuilder();
            using (XmlWriter xml = Create(builder))
            {
                xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                Styles.Write(xml);
                xml.WriteEndElement();
            }

            return XElement.Parse(builder.ToString());
        }

        public static XElement Build(Action<XmlWriter> write)
        {
            var builder = new StringBuilder();
            using (XmlWriter xml = Create(builder))
            {
                xml.WriteStartElement("office", "text", OfficeNs);
                write(xml);
                xml.WriteEndElement();
            }

            return XElement.Parse(builder.ToString());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }

        private static XmlWriter Create(StringBuilder builder)
        {
            return XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment });
        }
    }

    // ---- Model helpers ----

    private static TextBody Body(params Action<Paragraph>[] paragraphs)
    {
        var body = new TextBody();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            Paragraph paragraph = i == 0 ? body.Paragraphs[0] : body.AddParagraph(new Paragraph());
            paragraphs[i](paragraph);
        }

        return body;
    }

    private static Length Pt(double points)
    {
        return Length.FromPoints(points);
    }

    private static RunProperties Props(Action<RunProperties> set)
    {
        var properties = new RunProperties();
        set(properties);
        return properties;
    }

    private static Slide NewSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // ---- The reader: ODF to canonical lines ----

    private static string Normalize(string value)
    {
        return Regex.Replace(
            value,
            @"^(-?[0-9]*\.?[0-9]+)(cm|mm|in|pt)$",
            match =>
            {
                double number = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                double points = match.Groups[2].Value switch
                {
                    "cm" => number / 2.54 * 72.0,
                    "mm" => number / 25.4 * 72.0,
                    "in" => number * 72.0,
                    _ => number,
                };
                return Math.Round(points, 2).ToString("0.##", CultureInfo.InvariantCulture) + "pt";
            },
            RegexOptions.None,
            TimeSpan.FromSeconds(1));
    }

    private static string Key(XAttribute attribute)
    {
        string prefix = s_prefixes.TryGetValue(attribute.Name.NamespaceName, out string? known) ? known : attribute.Name.NamespaceName;
        return prefix + ":" + attribute.Name.LocalName;
    }

    private static void Overlay(SortedDictionary<string, string> target, XElement? properties, params string[] skip)
    {
        if (properties is null)
        {
            return;
        }

        foreach (XAttribute attribute in properties.Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            string key = Key(attribute);
            if (!skip.Contains(key, StringComparer.Ordinal))
            {
                target[key] = Normalize(attribute.Value);
            }
        }
    }

    private static string Format(SortedDictionary<string, string> values)
    {
        return "{" + string.Join(";", values.Select(pair => pair.Key + "=" + pair.Value)) + "}";
    }

    private static string Tabs(XElement? paragraphProperties)
    {
        IEnumerable<XElement> stops = paragraphProperties?.Element(s_style + "tab-stops")?.Elements(s_style + "tab-stop") ?? [];
        return string.Join(",", stops.Select(stop => ((string?)stop.Attribute(s_style + "type") ?? "left") + "@" + Normalize((string)stop.Attribute(s_style + "position")!)));
    }

    private sealed class Reader
    {
        private readonly XElement _automatic;
        private readonly IReadOnlyDictionary<string, string> _baseParagraph;
        private readonly IReadOnlyDictionary<string, string> _baseText;
        private readonly List<string> _lines = [];
        private int _lists;

        public Reader(XElement automatic, IReadOnlyDictionary<string, string>? baseParagraph, IReadOnlyDictionary<string, string>? baseText)
        {
            _automatic = automatic;
            _baseParagraph = baseParagraph ?? new Dictionary<string, string>();
            _baseText = baseText ?? new Dictionary<string, string>();
        }

        public List<string> Read(XElement content)
        {
            Walk(content, 0, null, 0);
            return _lines;
        }

        private void Walk(XElement parent, int depth, XElement? listStyle, int listNumber)
        {
            foreach (XElement element in parent.Elements())
            {
                if (element.Name == s_text + "list")
                {
                    bool outer = depth == 0;
                    string? name = (string?)element.Attribute(s_text + "style-name");
                    XElement? style = outer ? (name is null ? null : Find(s_text + "list-style", name)) : listStyle;
                    int number = outer ? ++_lists : listNumber;
                    foreach (XElement item in element.Elements(s_text + "list-item"))
                    {
                        Walk(item, depth + 1, style, number);
                    }
                }
                else if (element.Name == s_text + "p")
                {
                    _lines.Add(Paragraph(element, depth, listStyle, listNumber));
                }
            }
        }

        private XElement? Find(XName kind, string name)
        {
            return _automatic.Elements(kind).SingleOrDefault(e => (string?)e.Attribute(s_style + "name") == name);
        }

        private string Paragraph(XElement paragraph, int depth, XElement? listStyle, int listNumber)
        {
            var values = new SortedDictionary<string, string>(_baseParagraph.ToDictionary(p => p.Key, p => p.Value), StringComparer.Ordinal);
            var text = new SortedDictionary<string, string>(_baseText.ToDictionary(p => p.Key, p => p.Value), StringComparer.Ordinal);
            string tag = "P";
            if (depth > 0)
            {
                tag = "L" + listNumber.ToString(CultureInfo.InvariantCulture) + "." + depth.ToString(CultureInfo.InvariantCulture);
                XElement? level = listStyle?.Elements().SingleOrDefault(e => (string?)e.Attribute(s_text + "level") == depth.ToString(CultureInfo.InvariantCulture));
                if (listStyle is null)
                {
                    tag += "[outline]";
                }
                else if (level is null)
                {
                    tag += "[missing]";
                }
                else
                {
                    var label = new SortedDictionary<string, string>(StringComparer.Ordinal);
                    foreach (XAttribute attribute in level.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name != s_text + "level"))
                    {
                        label[Key(attribute)] = Normalize(attribute.Value);
                    }

                    Overlay(label, level.Element(s_style + "text-properties"));
                    XElement? place = level.Element(s_style + "list-level-properties");
                    Overlay(values, place?.Element(s_style + "list-level-label-alignment"), "text:label-followed-by", "text:list-tab-stop-position");
                    if ((string?)place?.Attribute(s_text + "min-label-width") is { } width)
                    {
                        // The other mode: the text starts after the label, and the label at its place.
                        decimal labelWidth = decimal.Parse(width[..^2], CultureInfo.InvariantCulture);
                        decimal before = decimal.Parse(((string?)place.Attribute(s_text + "space-before"))![..^2], CultureInfo.InvariantCulture);
                        values["fo:margin-left"] = Normalize((before + labelWidth).ToString(CultureInfo.InvariantCulture) + "cm");
                        values["fo:text-indent"] = Normalize((-labelWidth).ToString(CultureInfo.InvariantCulture) + "cm");
                    }

                    // The size of the text is what a label without a size has.
                    if (label.TryGetValue("text:bullet-relative-size", out string? size))
                    {
                        // LibreOffice reads the size from here.
                        Assert.AreEqual(size, label["fo:font-size"]);
                        _ = label.Remove("fo:font-size");
                        if (size == "100%")
                        {
                            _ = label.Remove("text:bullet-relative-size");
                        }
                    }
                    else if (label.TryGetValue("fo:font-size", out string? full) && full == "100%")
                    {
                        _ = label.Remove("fo:font-size");
                    }

                    string kind = level.Name.LocalName switch
                    {
                        "list-level-style-bullet" => "bullet",
                        "list-level-style-number" => "num",
                        _ => "none",
                    };
                    tag += "[" + kind + (label.Count == 0 ? string.Empty : " " + string.Join(";", label.Select(p => p.Key + "=" + p.Value))) + "]";
                }
            }

            string? styleName = (string?)paragraph.Attribute(s_text + "style-name");
            XElement? style = styleName is null ? null : Find(s_style + "style", styleName);
            XElement? paragraphProperties = style?.Element(s_style + "paragraph-properties");
            Overlay(values, paragraphProperties);
            Overlay(text, style?.Element(s_style + "text-properties"));
            string tabs = Tabs(paragraphProperties);
            if (tabs.Length > 0)
            {
                values["tabs"] = tabs;
            }

            var segments = new List<(string Attributes, string Text)>();
            Content(paragraph, text, segments);
            if (segments.Count == 0)
            {
                segments.Add((Format(text), string.Empty));
            }

            var runs = new List<string>();
            foreach ((string attributes, string value) in Merge(segments))
            {
                runs.Add(attributes + "'" + value + "'");
            }

            return tag + " " + Format(values) + " :: " + string.Join("|", runs);
        }

        private static List<(string Attributes, string Text)> Merge(List<(string Attributes, string Text)> segments)
        {
            var merged = new List<(string Attributes, string Text)>();
            foreach ((string attributes, string value) in segments)
            {
                if (merged.Count > 0 && merged[^1].Attributes == attributes)
                {
                    merged[^1] = (attributes, merged[^1].Text + value);
                }
                else
                {
                    merged.Add((attributes, value));
                }
            }

            return merged;
        }

        private void Content(XElement parent, SortedDictionary<string, string> text, List<(string Attributes, string Text)> segments)
        {
            foreach (XNode node in parent.Nodes())
            {
                if (node is XText literal)
                {
                    segments.Add((Format(text), literal.Value));
                }
                else if (node is XElement element)
                {
                    Inline(element, text, segments);
                }
            }
        }

        private void Inline(XElement element, SortedDictionary<string, string> text, List<(string Attributes, string Text)> segments)
        {
            string attributes = Format(text);
            if (element.Name == s_text + "s")
            {
                int count = (int?)element.Attribute(s_text + "c") ?? 1;
                segments.Add((attributes, new string(' ', count)));
            }
            else if (element.Name == s_text + "tab")
            {
                segments.Add((attributes, "<tab>"));
            }
            else if (element.Name == s_text + "line-break")
            {
                segments.Add((attributes, "<br>"));
            }
            else if (element.Name == s_text + "page-number")
            {
                segments.Add((attributes, "<#>"));
            }
            else if (element.Name == s_text + "date" || element.Name == s_text + "time")
            {
                string? data = (string?)element.Attribute(s_style + "data-style-name");
                segments.Add((attributes, "<" + element.Name.LocalName + (data is null ? string.Empty : ":" + data) + ">"));
            }
            else if (element.Name.Namespace == s_presentation)
            {
                segments.Add((attributes, "<pres:" + element.Name.LocalName + ">"));
            }
            else if (element.Name == s_text + "span")
            {
                var inner = new SortedDictionary<string, string>(text, StringComparer.Ordinal);
                string? name = (string?)element.Attribute(s_text + "style-name");
                Overlay(inner, name is null ? null : Find(s_style + "style", name)?.Element(s_style + "text-properties"));
                Content(element, inner, segments);
            }
            else if (element.Name == s_text + "a")
            {
                var inner = new SortedDictionary<string, string>(text, StringComparer.Ordinal)
                {
                    ["link"] = (string)element.Attribute(s_xlink + "href")!,
                };
                if ((string?)element.Attribute(s_office + "title") is { } title)
                {
                    inner["title"] = title;
                }

                if ((string?)element.Attribute(s_xlink + "show") is "new")
                {
                    inner["show"] = "new";
                }

                foreach (XElement child in element.Elements(s_text + "span"))
                {
                    _ = child;
                }

                Content(element, inner, segments);
            }
            else
            {
                throw new AssertFailedException("Unexpected inline element " + element.Name);
            }
        }
    }

    private static (IReadOnlyList<string> Lines, Session Session) Roundtrip(Fixture fixture)
    {
        var session = new Session();
        XElement content = session.Text(fixture.Build(), fixture.Context?.Invoke());
        IReadOnlyList<string> lines = new Reader(session.Automatic(), fixture.BaseParagraph, fixture.BaseText).Read(content);
        return (lines, session);
    }

    // ---- The fixtures ----

    private sealed record Fixture(
        string Name,
        Func<TextBody> Build,
        string[] Expected,
        Func<OdfTextContext>? Context = null,
        string[]? Codes = null,
        Dictionary<string, string>? BaseParagraph = null,
        Dictionary<string, string>? BaseText = null);

    private static readonly OdfTextContext s_noContext = OdfTextContext.Empty;

    private static IEnumerable<Fixture> Fixtures()
    {
        yield return new("plain text", () => Body(p => p.AppendRun("Hello world")), ["P {} :: {}'Hello world'"]);

        yield return new(
            "two paragraphs",
            () => Body(p => p.AppendRun("One"), p => p.AppendRun("Two")),
            ["P {} :: {}'One'", "P {} :: {}'Two'"]);

        yield return new(
            "bold italic size",
            () => Body(p => p.AppendRun("x", Props(r => { r.Bold = true; r.Italic = true; r.Size = Pt(18); }))),
            ["P {} :: {fo:font-size=18pt;fo:font-style=italic;fo:font-weight=bold}'x'"]);

        yield return new(
            "adjacent equal runs",
            () => Body(p =>
            {
                p.AppendRun("ab", Props(r => r.Bold = true));
                p.AppendRun("cd", Props(r => r.Bold = true));
            }),
            ["P {} :: {fo:font-weight=bold}'abcd'"]);

        yield return new(
            "different runs",
            () => Body(p =>
            {
                p.AppendRun("ab", Props(r => r.Bold = true));
                p.AppendRun("cd");
                p.AppendRun("ef", Props(r => r.Italic = true));
            }),
            ["P {} :: {fo:font-weight=bold}'ab'|{}'cd'|{fo:font-style=italic}'ef'"]);

        yield return new(
            "spaces",
            () => Body(p => p.AppendRun("  a  b c   ")),
            ["P {} :: {}'  a  b c   '"]);

        yield return new(
            "tab and break",
            () => Body(p =>
            {
                p.AppendRun("a\tb");
                p.AppendLineBreak();
                p.AppendRun("c");
            }),
            ["P {} :: {}'a<tab>b<br>c'"]);

        yield return new(
            "paragraph geometry",
            () => Body(p =>
            {
                p.Properties.Alignment = TextAlignment.Center;
                p.Properties.MarginLeft = Pt(36);
                p.Properties.MarginRight = Pt(18);
                p.Properties.Indent = Pt(12);
                p.AppendRun("x");
            }),
            ["P {fo:margin-left=36pt;fo:margin-right=18pt;fo:text-align=center;fo:text-indent=12pt} :: {}'x'"]);

        yield return new(
            "spacing",
            () => Body(p =>
            {
                p.Properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(150));
                p.Properties.SpaceBefore = TextSpacing.FromPoints(Pt(6));
                p.Properties.SpaceAfter = TextSpacing.FromPoints(Pt(12));
                p.AppendRun("x");
            }),
            ["P {fo:line-height=150%;fo:margin-bottom=12pt;fo:margin-top=6pt} :: {}'x'"]);

        yield return new(
            "underline and strike",
            () => Body(p => p.AppendRun("x", Props(r => { r.Underline = TextUnderline.Single; r.Strike = TextStrike.Double; }))),
            [
                "P {} :: {style:text-line-through-style=solid;style:text-line-through-type=double;style:text-underline-style=solid;"
                + "style:text-underline-type=single;style:text-underline-width=auto}'x'",
            ]);

        yield return new(
            "caps baseline spacing",
            () => Body(p =>
            {
                p.AppendRun("a", Props(r => r.Caps = TextCaps.Small));
                p.AppendRun("b", Props(r => r.Caps = TextCaps.All));
                p.AppendRun("c", Props(r => { r.Baseline = Ratio.FromPercent(30); r.Spacing = Pt(2); }));
            }),
            [
                "P {} :: {fo:font-variant=small-caps;fo:text-transform=none}'a'|{fo:font-variant=normal;fo:text-transform=uppercase}'b'"
                + "|{fo:letter-spacing=2pt;style:text-position=30% 58%}'c'",
            ]);

        yield return new(
            "language and fonts",
            () => Body(p => p.AppendRun(
                "x",
                Props(r =>
                {
                    r.Language = "de-DE";
                    r.Latin = new TextFont("Arial");
                    r.EastAsian = new TextFont("MS Gothic");
                    r.ComplexScript = new TextFont("Tahoma");
                }))),
            ["P {} :: {fo:country=DE;fo:language=de;style:font-name=Arial;style:font-name-asian=MS Gothic;style:font-name-complex=Tahoma}'x'"]);

        yield return new(
            "tab stops relative to the margin",
            () => Body(p =>
            {
                p.Properties.MarginLeft = Pt(20);
                p.Properties.AddTabStop(new TabStop(Pt(100), TabAlignment.Left));
                p.Properties.AddTabStop(new TabStop(Pt(150), TabAlignment.Center));
                p.Properties.AddTabStop(new TabStop(Pt(200), TabAlignment.Right));
                p.AppendRun("x");
            }),
            ["P {fo:margin-left=20pt;tabs=left@80pt,center@130pt,right@180pt} :: {}'x'"]);

        yield return new(
            "tab stop left of the margin",
            () => Body(p =>
            {
                p.Properties.MarginLeft = Pt(50);
                p.Properties.AddTabStop(new TabStop(Pt(30), TabAlignment.Left));
                p.AppendRun("x");
            }),
            ["P {fo:margin-left=50pt;tabs=left@-20pt} :: {}'x'"]);

        yield return new(
            "bulleted list",
            () => Body(p =>
            {
                p.Properties.Bullet = new Bullet.Character("\u2022");
                p.Properties.MarginLeft = Pt(20);
                p.Properties.Indent = Pt(-20);
                p.AppendRun("item");
            }),
            ["L1.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'item'"]);

        yield return new(
            "numbered list from three",
            () => Body(
                p =>
                {
                    p.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
                    p.Properties.MarginLeft = Pt(20);
                    p.Properties.Indent = Pt(-20);
                    p.AppendRun("a");
                },
                p =>
                {
                    p.Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
                    p.Properties.MarginLeft = Pt(20);
                    p.Properties.Indent = Pt(-20);
                    p.AppendRun("b");
                }),
            [
                "L1.1[num style:num-format=1;style:num-suffix=.;text:start-value=3] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'a'",
                "L1.1[num style:num-format=1;style:num-suffix=.;text:start-value=3] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'b'",
            ]);

        yield return new(
            "nested levels",
            () => Body(
                p => Bulleted(p, 0, "\u2022", "a"),
                p => Bulleted(p, 1, "\u2013", "b"),
                p => Bulleted(p, 2, "\u00BB", "c"),
                p => Bulleted(p, 0, "\u2022", "d")),
            [
                "L1.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'a'",
                "L1.2[bullet text:bullet-char=\u2013] {fo:margin-left=40pt;fo:text-indent=-20pt} :: {}'b'",
                "L1.3[bullet text:bullet-char=\u00BB] {fo:margin-left=60pt;fo:text-indent=-20pt} :: {}'c'",
                "L1.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'d'",
            ]);

        yield return new(
            "other bullet at the same level starts a new list",
            () => Body(p => Bulleted(p, 0, "\u2022", "a"), p => Bulleted(p, 0, "\u2013", "b")),
            [
                "L1.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'a'",
                "L2.1[bullet text:bullet-char=\u2013] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'b'",
            ]);

        yield return new(
            "a paragraph without bullet ends the list",
            () => Body(p => Bulleted(p, 0, "\u2022", "a"), p => p.AppendRun("plain"), p => Bulleted(p, 0, "\u2022", "b")),
            [
                "L1.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'a'",
                "P {} :: {}'plain'",
                "L2.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'b'",
            ]);

        yield return new(
            "bullet color size and font",
            () => Body(p =>
            {
                Bulleted(p, 0, "\u2022", "x");
                p.Properties.BulletColor = new BulletColor.Explicit(ColorSpec.FromHex("C00000"));
                p.Properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
                p.Properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));
            }),
            [
                "L1.1[bullet fo:color=#c00000;style:font-name=Wingdings;text:bullet-char=\u2022;text:bullet-relative-size=80%] "
                + "{fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'x'",
            ]);

        yield return new(
            "slide number field",
            () => Body(p =>
            {
                p.AppendRun("Slide ");
                p.AppendField(FieldType.SlideNumber);
            }),
            ["P {} :: {}'Slide <#>'"]);

        yield return new(
            "date and time fields",
            () => Body(p =>
            {
                p.AppendField(FieldType.DateTimeFormat(2));
                p.AppendRun(" ");
                p.AppendField(FieldType.DateTimeFormat(10));
                p.AppendRun(" ");
                p.AppendField(FieldType.DateTime);
            }),
            ["P {} :: {}'<date:N2> <time:N10> <date>'"],
            () => new OdfTextContext { DateTimeStyleName = number => "N" + number.ToString(CultureInfo.InvariantCulture) });

        yield return new(
            "header footer and date of a placeholder",
            () => Body(p =>
            {
                p.AppendField(FieldType.DateTime);
                p.AppendField(FieldType.Header);
                p.AppendField(FieldType.Footer);
            }),
            ["P {} :: {}'<pres:date-time><pres:header><pres:footer>'"],
            () => new OdfTextContext { IsPlaceholder = true });

        yield return new(
            "field of an unknown type keeps its text",
            () => Body(p =>
            {
                TextField field = p.AppendField(new FieldType("custom"));
                field.CachedText = "Cached";
            }),
            ["P {} :: {}'Cached'"],
            Codes: ["PS2325"]);

        yield return new(
            "url link with title",
            () => Body(p => p.AppendRun("item", Props(r => r.ClickHyperlink = Hyperlink.ToUrl("http://example.com/") with { Tooltip = "tip" }))),
            ["P {} :: {link=http://example.com/;title=tip}'item'"]);

        yield return new(
            "link to a slide by page name",
            () => Body(p => p.AppendRun("go", Props(r => r.ClickHyperlink = Hyperlink.ToSlide(s_target!)))),
            ["P {} :: {link=#Intro}'go'"],
            () => new OdfTextContext { SlideName = slide => slide == s_target ? "Intro" : null });

        yield return new(
            "url link in a new window",
            () => Body(p => p.AppendRun("doc", Props(r => r.ClickHyperlink = Hyperlink.ToUrl("http://example.com/a") with { TargetFrame = "_blank" }))),
            ["P {} :: {link=http://example.com/a;show=new}'doc'"]);

        yield return new(
            "hover link is dropped",
            () => Body(p => p.AppendRun("x", Props(r => r.HoverHyperlink = Hyperlink.ToUrl("http://example.com/")))),
            ["P {} :: {}'x'"],
            Codes: ["PS2361"]);

        yield return new(
            "empty paragraph takes the end properties",
            () => Body(p => p.EndProperties.Size = Pt(24)),
            ["P {} :: {fo:font-size=24pt}''"]);

        yield return new(
            "right to left paragraph",
            () => Body(p =>
            {
                p.Properties.RightToLeft = true;
                p.AppendRun("x");
            }),
            ["P {style:writing-mode=rl-tb} :: {}'x'"]);

        yield return new(
            "bullet from the list style of the text body",
            () =>
            {
                TextBody body = Body(p => p.AppendRun("x"));
                ParagraphProperties level = body.ListStyle.GetOrCreateLevel(0);
                level.Bullet = new Bullet.Character("\u2022");
                level.MarginLeft = Pt(20);
                level.Indent = Pt(-20);
                return body;
            },
            ["L1.1[bullet text:bullet-char=\u2022] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'x'"]);

        yield return new(
            "bullet from an inherited list style",
            () => Body(p => p.AppendRun("x")),
            ["L1.1[bullet text:bullet-char=\u25AA] {fo:margin-left=18pt;fo:text-indent=-18pt} :: {}'x'"],
            () =>
            {
                var layout = new ListStyle();
                ParagraphProperties level = layout.GetOrCreateLevel(0);
                level.Bullet = new Bullet.Character("\u25AA");
                level.MarginLeft = Pt(18);
                level.Indent = Pt(-18);
                return new OdfTextContext { Inherited = [layout] };
            });

        yield return new(
            "values that the target provides are not written again",
            () => Body(p => p.AppendRun("x"), p =>
            {
                p.Properties.Alignment = TextAlignment.Right;
                p.AppendRun("y", Props(r => r.Bold = false));
            }),
            [
                "P {fo:text-align=center} :: {fo:font-size=24pt;fo:font-weight=bold}'x'",
                "P {fo:text-align=right} :: {fo:font-size=24pt;fo:font-weight=normal}'y'",
            ],
            () =>
            {
                var provided = new ListStyle();
                ParagraphProperties level = provided.GetOrCreateDefaultLevel();
                level.Alignment = TextAlignment.Center;
                level.DefaultRunProperties.Bold = true;
                level.DefaultRunProperties.Size = Pt(24);
                return new OdfTextContext { Inherited = [provided], Provided = [provided] };
            },
            BaseParagraph: new Dictionary<string, string> { ["fo:text-align"] = "center" },
            BaseText: new Dictionary<string, string> { ["fo:font-size"] = "24pt", ["fo:font-weight"] = "bold" });

        yield return new(
            "link to a file",
            () => Body(p => p.AppendRun("doc", Props(r => r.ClickHyperlink = Hyperlink.OpenFile("report.pdf")))),
            ["P {} :: {link=report.pdf}'doc'"]);

        yield return new(
            "list that the target provides",
            () => Body(p => Bulleted(p, 0, "\u2022", "x")),
            ["L1.1[outline] {fo:margin-left=20pt;fo:text-indent=-20pt} :: {}'x'"],
            () =>
            {
                using var session = new Session();
                var level = new ParagraphProperties
                {
                    Bullet = new Bullet.Character("\u2022"),
                    MarginLeft = Pt(20),
                    Indent = Pt(-20),
                };
                OutlineListLevel? described = session.Declarer.DescribeListLevel(1, [level]);
                return new OdfTextContext { ProvidedListLevels = [described] };
            },
            BaseParagraph: new Dictionary<string, string> { ["fo:margin-left"] = "20pt", ["fo:text-indent"] = "-20pt" });

        yield return new(
            "a value that the target provides and the model leaves out is taken back",
            () => Body(p => p.AppendRun("x")),
            ["P {fo:text-align=left} :: {fo:font-weight=normal}'x'"],
            () =>
            {
                var provided = new ListStyle();
                ParagraphProperties level = provided.GetOrCreateDefaultLevel();
                level.Alignment = TextAlignment.Center;
                level.DefaultRunProperties.Bold = true;
                return new OdfTextContext { Provided = [provided] };
            },
            BaseParagraph: new Dictionary<string, string> { ["fo:text-align"] = "center" },
            BaseText: new Dictionary<string, string> { ["fo:font-weight"] = "bold" });
    }

    private static Slide? s_target;

    private static void Bulleted(Paragraph paragraph, int level, string bullet, string text)
    {
        paragraph.Level = level;
        paragraph.Properties.Bullet = new Bullet.Character(bullet);
        paragraph.Properties.MarginLeft = Pt(20 * (level + 1));
        paragraph.Properties.Indent = Pt(-20);
        paragraph.AppendRun(text);
    }

    [TestMethod]
    public void Write_RoundTripsTextFixturesToEqualModels()
    {
        s_target = NewSlide(Presentation.Create());
        var failures = new List<string>();
        int count = 0;
        foreach (Fixture fixture in Fixtures())
        {
            count++;
            (IReadOnlyList<string> lines, Session session) = Roundtrip(fixture);
            using (session)
            {
                if (!lines.SequenceEqual(fixture.Expected, StringComparer.Ordinal))
                {
                    failures.Add(fixture.Name + ":\n  expected " + string.Join("\n           ", fixture.Expected) + "\n  actual   " + string.Join("\n           ", lines));
                }

                string[] codes = session.Sink.Diagnostics.Select(d => d.Code.Value).Distinct().Order(StringComparer.Ordinal).ToArray();
                string[] expectedCodes = fixture.Codes ?? [];
                if (!codes.SequenceEqual(expectedCodes, StringComparer.Ordinal))
                {
                    failures.Add(fixture.Name + ": diagnostics [" + string.Join(",", codes) + "] instead of [" + string.Join(",", expectedCodes) + "]");
                }
            }
        }

        Assert.AreEqual(36, count);
        Assert.AreEqual(0, failures.Count, string.Join("\n", failures));
    }

    // ---- Structure of the output ----

    private static string Shape(XElement paragraph)
    {
        var shape = new StringBuilder();
        foreach (XNode node in paragraph.Nodes())
        {
            switch (node)
            {
                case XText text:
                    shape.Append('"').Append(text.Value).Append('"');
                    break;
                case XElement e when e.Name == s_text + "s":
                    shape.Append("_x").Append((string?)e.Attribute(s_text + "c") ?? "1");
                    break;
                case XElement e when e.Name == s_text + "span":
                    shape.Append("span(").Append(Shape(e)).Append(')');
                    break;
                case XElement e:
                    shape.Append('<').Append(e.Name.LocalName).Append('>');
                    break;
            }

            shape.Append(' ');
        }

        return shape.ToString().TrimEnd();
    }

    [TestMethod]
    public void Write_WritesEqualRunsAsOneSpanAndSpacesAsTextS()
    {
        using var session = new Session();
        XElement text = session.Text(Body(p =>
        {
            p.AppendRun("ab", Props(r => r.Bold = true));
            p.AppendRun(" cd", Props(r => r.Bold = true));
        }));

        XElement paragraph = text.Elements(s_text + "p").Single();
        Assert.AreEqual("span(\"ab cd\")", Shape(paragraph));
        Assert.AreEqual(1, paragraph.Elements(s_text + "span").Count());
        Assert.AreEqual("T1", (string?)paragraph.Element(s_text + "span")!.Attribute(s_text + "style-name"));
    }

    [TestMethod]
    public void Write_UsesPlainSpacesOnlyBetweenTwoCharactersOfText()
    {
        using var session = new Session();
        XElement text = session.Text(Body(
            p => p.AppendRun(" a b  c "),
            p => p.AppendRun("a\t b"),
            p =>
            {
                p.AppendRun("x");
                p.AppendRun(" ");
                p.AppendRun("y");
            },
            p =>
            {
                p.AppendRun("x ");
                p.AppendField(FieldType.SlideNumber);
            }));

        string[] shapes = text.Elements(s_text + "p").Select(Shape).ToArray();
        Assert.AreEqual("_x1 \"a b\" _x2 \"c\" _x1", shapes[0]);
        Assert.AreEqual("\"a\" <tab> _x1 \"b\"", shapes[1]);
        Assert.AreEqual("\"x y\"", shapes[2]);
        Assert.AreEqual("\"x\" _x1 <page-number>", shapes[3]);
    }

    [TestMethod]
    public void Write_WritesEqualParagraphsWithOneAutomaticStyle()
    {
        using var session = new Session();
        TextBody body = Body(
            p =>
            {
                p.Properties.Alignment = TextAlignment.Center;
                p.AppendRun("a", Props(r => r.Italic = true));
            },
            p =>
            {
                p.Properties.Alignment = TextAlignment.Center;
                p.AppendRun("b", Props(r => r.Italic = true));
            });
        XElement text = session.Text(body);
        XElement automatic = session.Automatic();

        string?[] paragraphStyles = text.Elements(s_text + "p").Select(p => (string?)p.Attribute(s_text + "style-name")).ToArray();
        Assert.AreEqual("P1", paragraphStyles[0]);
        Assert.AreEqual("P1", paragraphStyles[1]);
        Assert.AreEqual(1, automatic.Elements(s_style + "style").Count(s => (string?)s.Attribute(s_style + "family") == "paragraph"));
        Assert.AreEqual(1, automatic.Elements(s_style + "style").Count(s => (string?)s.Attribute(s_style + "family") == "text"));
    }

    [TestMethod]
    public void Write_WritesNoStyleForWhatTheTargetProvides()
    {
        using var session = new Session();
        var provided = new ListStyle();
        ParagraphProperties level = provided.GetOrCreateDefaultLevel();
        level.Alignment = TextAlignment.Center;
        level.DefaultRunProperties.Bold = true;
        XElement text = session.Text(Body(p => p.AppendRun("x")), new OdfTextContext { Inherited = [provided], Provided = [provided] });

        XElement paragraph = text.Elements(s_text + "p").Single();
        Assert.IsNull(paragraph.Attribute(s_text + "style-name"));
        Assert.AreEqual("\"x\"", Shape(paragraph));
        Assert.AreEqual(0, session.Automatic().Elements().Count());
    }

    [TestMethod]
    public void Write_AThemeValueThatANearerLayerOverrides_IsNotCounted()
    {
        using var session = new Session();
        var provided = new ListStyle();
        provided.GetOrCreateDefaultLevel().DefaultRunProperties.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Text1));

        _ = session.Text(Body(p => p.AppendRun("x", Props(r => r.Fill = new SolidFill(ColorSpec.FromSrgb(0x10, 0x20, 0x30))))), new OdfTextContext { Inherited = [provided] });
        Assert.AreEqual(0, session.Theme.ThemeValueCount);

        _ = session.Text(Body(p => p.AppendRun("y")), new OdfTextContext { Inherited = [provided] });
        Assert.AreNotEqual(0, session.Theme.ThemeValueCount);
    }

    [TestMethod]
    public void Write_AnOpaqueColorOverATranslucentOne_IsOpaque()
    {
        using var session = new Session();
        var provided = new ListStyle();
        provided.GetOrCreateDefaultLevel().DefaultRunProperties.Fill = new SolidFill(ColorSpec.FromSrgb(0xF0, 0, 0).WithAlpha(Ratio.FromPercent(50)));

        _ = session.Text(
            Body(p => p.AppendRun("x", Props(r => r.Fill = new SolidFill(ColorSpec.FromSrgb(0x10, 0x20, 0x30))))), new OdfTextContext { Inherited = [provided], Provided = [provided] });

        XElement properties = session.Automatic().Descendants(s_style + "text-properties").Single();
        Assert.AreEqual("#102030", (string?)properties.Attribute(s_fo + "color"));
        Assert.AreEqual("100%", properties.Attributes().Single(static attribute => attribute.Name.LocalName == "opacity").Value);
    }

    [TestMethod]
    public void Write_NestsEveryLevelAndWritesTheLevelBetweenAsNone()
    {
        using var session = new Session();
        XElement text = session.Text(Body(p => Bulleted(p, 0, "\u2022", "a"), p => Bulleted(p, 2, "\u00BB", "c")));
        XElement automatic = session.Automatic();

        XElement list = text.Elements(s_text + "list").Single();
        XElement second = list.Element(s_text + "list-item")!.Element(s_text + "list")!;
        XElement third = second.Element(s_text + "list-item")!.Element(s_text + "list")!;
        Assert.AreEqual("c", third.Element(s_text + "list-item")!.Element(s_text + "p")!.Value);
        Assert.IsNull(second.Element(s_text + "list-item")!.Element(s_text + "p"));

        XElement style = automatic.Elements(s_text + "list-style").Single();
        Assert.AreEqual("L1", (string?)list.Attribute(s_text + "style-name"));
        Assert.IsNull(second.Attribute(s_text + "style-name"));
        string[] levels = style.Elements().Select(e => e.Name.LocalName).ToArray();
        Assert.AreEqual("list-level-style-bullet,list-level-style-number,list-level-style-bullet", string.Join(",", levels));
    }

    [TestMethod]
    public void Write_WritesNineLevelsOfList()
    {
        using var session = new Session();
        Action<Paragraph>[] paragraphs = Enumerable.Range(0, 9).Select(level => (Action<Paragraph>)(p => Bulleted(p, level, "\u2022", "x"))).ToArray();
        XElement text = session.Text(Body(paragraphs));

        int depth = 0;
        XElement? list = text.Element(s_text + "list");
        while (list is not null)
        {
            depth++;
            list = list.Element(s_text + "list-item")?.Element(s_text + "list");
        }

        Assert.AreEqual(9, depth);
        Assert.AreEqual(9, session.Automatic().Element(s_text + "list-style")!.Elements().Count());
    }

    [TestMethod]
    public void Write_CollectsTheTypefacesOfTheRunsForTheFontFaceDeclarations()
    {
        using var session = new Session();
        _ = session.Text(Body(p =>
        {
            p.AppendRun("a", Props(r => r.Latin = new TextFont("Arial")));
            p.AppendRun("b", Props(r => r.EastAsian = new TextFont("MS Gothic")));
            p.AppendRun("c", Props(r => r.Latin = new TextFont("Arial")));
        }));

        Assert.AreEqual("Arial,MS Gothic", string.Join(",", session.Declarer.Typefaces));
    }

    [TestMethod]
    public void Write_ReportsWhatTheFormatCannotHold()
    {
        using var session = new Session();
        Slide slide = NewSlide(Presentation.Create());
        _ = session.Text(Body(p =>
        {
            p.AppendRun("a", Props(r => r.ClickHyperlink = Hyperlink.ToSlide(slide)));
            p.AppendRun("b", Props(r => r.ClickHyperlink = Hyperlink.NextSlide));
            p.AppendRun("c", Props(r => r.HoverHyperlink = Hyperlink.NextSlide));
            p.AppendField(FieldType.DateTimeFormat(5));
        }));

        Assert.AreEqual(3, session.Count("PS2361"));
        Assert.AreEqual(1, session.Count("PS2325"));
    }

    [TestMethod]
    public void Write_RejectsMissingArguments()
    {
        using var session = new Session();
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextWriter(null!, session.Styles, session.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextWriter(session.Declarer, null!, session.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextWriter(session.Declarer, session.Styles, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Writer.Write(null!, new TextBody()));
        Assert.ThrowsExactly<ArgumentNullException>(() => Session.Build(xml => session.Writer.Write(xml, null!)));
        Assert.ThrowsExactly<ArgumentNullException>(() => session.Writer.WriteClickAction(null!, Hyperlink.NextSlide));
    }

    // ---- Click actions (table 5.6 reversed) ----

    private static (bool Written, XElement? Listener, Session Session) Click(Hyperlink? link, OdfTextContext? context = null)
    {
        var session = new Session();
        bool written = false;
        XElement root = Session.Build(xml => written = session.Writer.WriteClickAction(xml, link, context));
        return (written, root.Element(s_office + "event-listeners")?.Element(s_presentation + "event-listener"), session);
    }

    [TestMethod]
    public void WriteClickAction_WritesTheActionsWithoutATarget()
    {
        (Hyperlink Link, string Action)[] actions =
        [
            (Hyperlink.NextSlide, "next-page"),
            (Hyperlink.PreviousSlide, "previous-page"),
            (Hyperlink.FirstSlide, "first-page"),
            (Hyperlink.LastSlide, "last-page"),
            (Hyperlink.LastViewedSlide, "last-visited-page"),
            (Hyperlink.EndShow, "stop"),
        ];
        foreach ((Hyperlink link, string action) in actions)
        {
            (bool written, XElement? listener, Session session) = Click(link);
            using (session)
            {
                Assert.IsTrue(written, action);
                Assert.AreEqual("dom:click", (string?)listener!.Attribute(s_script + "event-name"), action);
                Assert.AreEqual(action, (string?)listener.Attribute(s_presentation + "action"));
                Assert.IsNull(listener.Attribute(s_xlink + "href"), action);
                Assert.AreEqual(0, session.Sink.Diagnostics.Count, action);
            }
        }
    }

    [TestMethod]
    public void WriteClickAction_WritesTheActionsWithATarget()
    {
        Slide slide = NewSlide(Presentation.Create());
        var context = new OdfTextContext { SlideName = s => s == slide ? "Page 2" : null };
        (Hyperlink Link, string Action, string Href, string Show)[] actions =
        [
            (Hyperlink.ToSlide(slide), "show", "#Page 2", "embed"),
            (Hyperlink.ToUrl("http://example.com/x"), "show", "http://example.com/x", "embed"),
            (Hyperlink.ToUrl("http://example.com/x") with { TargetFrame = "_blank" }, "show", "http://example.com/x", "new"),
            (Hyperlink.OpenFile("a/b.odp"), "show", "a/b.odp", "embed"),
            (Hyperlink.RunProgram("tool.exe"), "execute", "tool.exe", "embed"),
        ];
        foreach ((Hyperlink link, string action, string href, string show) in actions)
        {
            (bool written, XElement? listener, Session session) = Click(link, context);
            using (session)
            {
                Assert.IsTrue(written, href);
                Assert.AreEqual(action, (string?)listener!.Attribute(s_presentation + "action"), href);
                Assert.AreEqual(href, (string?)listener.Attribute(s_xlink + "href"));
                Assert.AreEqual("simple", (string?)listener.Attribute(s_xlink + "type"));
                Assert.AreEqual(show, (string?)listener.Attribute(s_xlink + "show"), href);
                Assert.AreEqual("onRequest", (string?)listener.Attribute(s_xlink + "actuate"));
            }
        }
    }

    [TestMethod]
    public void WriteClickAction_WritesAnOleVerbAndASound()
    {
        (bool verbWritten, XElement? verb, Session verbSession) = Click(Hyperlink.InvokeOleVerb(2));
        using (verbSession)
        {
            Assert.IsTrue(verbWritten);
            Assert.AreEqual("verb", (string?)verb!.Attribute(s_presentation + "action"));
            Assert.AreEqual("2", (string?)verb.Attribute(s_presentation + "verb"));
        }

        var wav = HyperlinkSound.FromWav("ding", new byte[] { 1, 2, 3 });
        var context = new OdfTextContext { SoundPath = sound => sound == wav ? "Media/ding.wav" : null };
        (bool written, XElement? listener, Session session) = Click(Hyperlink.None with { Sound = wav }, context);
        using (session)
        {
            Assert.IsTrue(written);
            Assert.AreEqual("sound", (string?)listener!.Attribute(s_presentation + "action"));
            XElement child = listener.Element(s_presentation + "sound")!;
            Assert.AreEqual("Media/ding.wav", (string?)child.Attribute(s_xlink + "href"));
            Assert.AreEqual("new", (string?)child.Attribute(s_xlink + "show"));
        }

        (bool withNext, XElement? next, Session nextSession) = Click(Hyperlink.NextSlide with { Sound = wav }, context);
        using (nextSession)
        {
            Assert.IsTrue(withNext);
            Assert.AreEqual("next-page", (string?)next!.Attribute(s_presentation + "action"));
            Assert.IsNotNull(next.Element(s_presentation + "sound"));
        }
    }

    [TestMethod]
    public void WriteClickAction_DropsWhatTableFiveSixHasNoFormFor()
    {
        Slide slide = NewSlide(Presentation.Create());
        var wav = HyperlinkSound.FromWav("ding", new byte[] { 1 });
        (Hyperlink? Link, int Dropped)[] cases =
        [
            (null, 0),
            (Hyperlink.None, 0),
            (Hyperlink.RunMacro("Macro1"), 1),
            (Hyperlink.StartStopMedia, 1),
            (Hyperlink.ToSlide(slide), 1),
            (Hyperlink.None with { Sound = wav }, 1),
        ];
        foreach ((Hyperlink? link, int dropped) in cases)
        {
            (bool written, XElement? listener, Session session) = Click(link);
            using (session)
            {
                Assert.IsFalse(written, link?.ActionType.ToString());
                Assert.IsNull(listener);
                Assert.AreEqual(dropped, session.Count("PS2361"), link?.ActionType.ToString());
            }
        }
    }

    // ---- Automatic list styles ----

    private static OutlineListLevel Level(int level, string bullet)
    {
        return new OutlineListLevel(level, OutlineListKind.Bullet, bullet, null, null, null, 1, null, "0.705556cm", "-0.705556cm", null, null, null);
    }

    [TestMethod]
    public void OdfListStyleWriter_GivesEqualLevelsOneNameAndOtherLevelsAnotherName()
    {
        using var session = new Session();
        var writer = new OdfListStyleWriter(session.Styles);

        string? first = writer.GetName([Level(1, "a")]);
        string? same = writer.GetName([Level(1, "a")]);
        string? other = writer.GetName([Level(1, "b")]);
        string? deeper = writer.GetName([Level(1, "a"), null, Level(3, "c")]);

        Assert.AreEqual("L1", first);
        Assert.AreEqual("L1", same);
        Assert.AreEqual("L2", other);
        Assert.AreEqual("L3", deeper);
        Assert.IsNull(writer.GetName([]));
        Assert.IsNull(writer.GetName([null, null]));
        XElement third = session.Automatic().Elements(s_text + "list-style").Single(e => (string?)e.Attribute(s_style + "name") == "L3");
        Assert.AreEqual(3, third.Elements().Count());
        Assert.AreEqual("list-level-style-number", third.Elements().ElementAt(1).Name.LocalName);
        Assert.AreEqual(string.Empty, (string?)third.Elements().ElementAt(1).Attribute(s_style + "num-format"));
        Assert.AreEqual("2", (string?)third.Elements().ElementAt(1).Attribute(s_text + "level"));
    }

    [TestMethod]
    public void OdfListStyleWriter_RejectsALevelThatIsNotAtItsPosition()
    {
        using var session = new Session();
        var writer = new OdfListStyleWriter(session.Styles);

        Assert.ThrowsExactly<ArgumentException>(() => writer.GetName([Level(2, "a")]));
        Assert.ThrowsExactly<ArgumentException>(() => writer.GetName(Enumerable.Range(1, 10).Select(level => (OutlineListLevel?)Level(level, "a")).ToArray()));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.GetName(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfListStyleWriter(null!));
    }

    private static string Canonical(XElement element)
    {
        string attributes = string.Join(
            " ",
            element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(Key).Zip(element.Attributes().Where(a => !a.IsNamespaceDeclaration).Select(a => a.Value)).Order().Select(p => p.First + "=" + p.Second));
        return "<" + element.Name.LocalName + " " + attributes + ">" + string.Concat(element.Elements().Select(Canonical)) + "</>";
    }

    [TestMethod]
    public void OdfListStyleWriter_WritesALevelAsTheOutlineStyleOfAMasterDoes()
    {
        using var session = new Session();
        var styles = new MasterTextStyles();
        ParagraphProperties own = styles.Body.GetOrCreateLevel(0);
        own.Bullet = new Bullet.Character("\u2022");
        own.BulletColor = new BulletColor.Explicit(ColorSpec.FromHex("C00000"));
        own.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
        own.BulletFont = new BulletTypeface.Explicit(new TextFont("Arial"));
        own.MarginLeft = Pt(27);
        own.Indent = Pt(-27);
        styles.Body.GetOrCreateLevel(1).Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 2);
        OutlineStyleSet set = session.Declarer.Add(new MasterTextStyleSource("Master", styles));
        XElement master = Session.Build(xml => session.Declarer.Write(xml));

        var writer = new OdfListStyleWriter(session.Styles);
        OutlineListLevel first = set[OutlineStyleRole.Outline1].ListLevel!;
        OutlineListLevel second = set[OutlineStyleRole.Outline2].ListLevel!;
        _ = writer.GetName([first, second]);
        XElement mine = session.Automatic().Elements(s_text + "list-style").Single();
        XElement theirs = master.Elements(s_style + "style").Single(s => (string?)s.Attribute(s_style + "name") == "Master-outline1").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!;
        XElement theirsSecond = master.Elements(s_style + "style").Single(s => (string?)s.Attribute(s_style + "name") == "Master-outline2").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!;

        Assert.AreEqual(Canonical(theirs.Elements().Single()), Canonical(mine.Elements().ElementAt(0)));
        Assert.AreEqual(Canonical(theirsSecond.Elements().Single()), Canonical(mine.Elements().ElementAt(1)));
    }
}
