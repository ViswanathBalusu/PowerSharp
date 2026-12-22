// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Accessibility;
using PowerSharp.Export.Svg.Navigation;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Security;

/// <summary>
/// The security suite of the SVG exporter (T29.11.03, TR-SVG-005, FR-SVG-081, FR-SVG-088, FR-SVG-089, SR-SVG-005, spec 29 section 8): every document that the exporter pieces produce
/// (root, title, definitions, shape groups, links and accessibility attributes, assembled as the page exporter will assemble them) is read back by an independent
/// scanner, <see cref="SvgActiveContentScanner"/>, that finds no <c>&lt;script&gt;</c>, <c>&lt;foreignObject&gt;</c>, entity declaration or reference, <c>javascript:</c> URL or <c>on*</c>
/// attribute, except the 19 event attributes of the opt-in fixtures. Hostile alternate text, slide titles, languages, callback values, handler text, link targets and file names go in
/// through every route that the exporter has and must come out as escaped text that reads back as what was put in (without the characters that XML 1.0 forbids).
/// </summary>
/// <remarks>
/// <para>
/// There is no whole-deck exporter yet and no SVG corpus, so the documents are built from the pieces that exist, in the order of the page exporter (spec 29 FR-SVG-013), and the corpus is a fixed
/// set of fixtures plus seeded random pages (the fuzz oracle of TR-SVG-009 without the harness, which has no SVG target yet). The scanner reads <c>.svg</c> text and can be pointed at the corpus
/// output when it exists. Source SVG pictures with scripts need the image writer (T29.07.01); the exporter re-serializes them from their interpreted display list, so the case is added with it.
/// </para>
/// <para>
/// The expected values are written out from the specs (XML 1.0 section 2.2 for the characters that may remain, RFC 3986 and RFC 3987 for the encoded targets) and share no code with the exporter.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgSecurityTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private static readonly SizeF s_page = new(960f, 540f);

    // FR-SVG-088, in the order of SvgEvent.
    private static readonly string[] s_eventAttributes =
    [
        "onfocusin",
        "onfocusout",
        "onactivate",
        "onclick",
        "onmousedown",
        "onmouseup",
        "onmouseover",
        "onmousemove",
        "onmouseout",
        "onload",
        "onunload",
        "onabort",
        "onerror",
        "onresize",
        "onscroll",
        "onzoom",
        "onbegin",
        "onend",
        "onrepeat",
    ];

    // Text that tries to leave the place where it is written: an attribute value, a text node, an element, the document.
    private static readonly string[] s_hostile =
    [
        "<script>alert(1)</script>",
        "</script><script>alert(1)</script>",
        "\"><script>alert(1)</script>",
        "'><script>alert(1)</script>",
        "]]><script>alert(1)</script>",
        "]]>",
        "<![CDATA[x]]>",
        "<!DOCTYPE svg [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]>&xxe;",
        "<!ENTITY lol \"lol\">",
        "&xxe;",
        "&lt;script&gt;",
        "&#60;script&#62;",
        "&#x3C;script&#x3E;",
        "&amp;amp;",
        "\" onload=\"alert(1)",
        "' onmouseover='alert(1)",
        "\" xlink:href=\"javascript:alert(1)",
        "javascript:alert(1)",
        "JaVaScRiPt:alert(1)",
        "<foreignObject><body xmlns=\"http://www.w3.org/1999/xhtml\"><script>alert(1)</script></body></foreignObject>",
        "<svg onload=alert(1)>",
        "</title><script>alert(1)</script>",
        "</g><script>alert(1)</script><g>",
        "<a href=\"javascript:alert(1)\">x</a>",
        "<?xml-stylesheet href=\"x.css\"?>",
        "<!-- c -->",
        "--><script>alert(1)</script><!--",
        "url(javascript:alert(1))",
        "a\tb\nc",
        "x\r\ny\rz",
        "a\0b",
        "\u0001\u001F\u007F\u0085",
        "\uD800",
        "x\uDC00y",
        "\uD800\uD800",
        "\uFFFE\uFFFF",
        "\u2028\u2029",
        "\u200E\u202Etext\u202C",
        "caf\u00E9 \u65E5\u672C\u8A9E \U0001F600",
        "%3Cscript%3E",
        "\\\"; alert(1); //",
    ];

    // Link targets that a browser reads as a script or a document, however they are spelled (FR-SVG-081).
    private static readonly string[] s_forbiddenTargets =
    [
        "javascript:alert(1)",
        "JAVASCRIPT:alert(1)",
        "  javascript:alert(1)",
        "\u0001javascript:alert(1)",
        "java\tscript:alert(1)",
        "java\nscript:alert(1)",
        "java\u200Bscript:alert(1)",
        "&#106;avascript:alert(1)",
        "&#x6A;avascript:alert(1)",
        "javascript&colon;alert(1)",
        "&amp;#106;avascript:alert(1)",
        "vbscript:msgbox(1)",
        "data:text/html,<script>alert(1)</script>",
        "DATA:image/svg+xml,<svg onload=alert(1)/>",
        "da\tta:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==",
        "javascript:alert(1).svg",
        "data:x.svg",
    ];

    // Targets and file names that may be written, and what they become: percent-encoded as RFC 3986 and RFC 3987 say, then escaped by the writer.
    private static readonly (string Target, string Href)[] s_encodedTargets =
    [
        ("https://example.com/\"><script>alert(1)</script>", "https://example.com/%22%3E%3Cscript%3Ealert(1)%3C/script%3E"),
        ("https://example.com/?a=<b>&c=\"d\"", "https://example.com/?a=%3Cb%3E&c=%22d%22"),
        ("https://example.com/' onclick='alert(1)", "https://example.com/'%20onclick='alert(1)"),
        ("slide\"><script>.svg", "slide%22%3E%3Cscript%3E.svg"),
        ("slide 2 & more.svg", "slide%202%20&%20more.svg"),
        ("..\\..\\evil.svg", "..%5C..%5Cevil.svg"),
        ("slide\n2.svg", "slide%0A2.svg"),
        ("sl\u00EFde<1>.svg", "sl%C3%AFde%3C1%3E.svg"),
        ("\u202Egnp.svg", "%E2%80%AEgnp.svg"),
        ("a\uD800b.svg", "a%EF%BF%BDb.svg"),
        ("#slide-2", "#slide-2"),
        ("javascript.html", "javascript.html"),
        ("x-javascript:foo", "x-javascript:foo"),
    ];

    // Fragments of the seeded random texts: markup, references, line ends, controls, lone surrogates and ordinary characters.
    private static readonly string[] s_fragments =
    [
        "<", ">", "&", "\"", "'", "]]>", "<script>", "</script>", "<foreignObject>", "onload=", "onclick=", "javascript:", "&#106;", "&amp;", "&xxe;", "\t", "\r", "\n", "\0", "\u0001", "\uD800", "\uDC00",
        "\uFFFE", "\u2028", "\u200B", "\u00E9", "\U0001F600", " ", "a", "b", "z", "-", "_", "/", ":", "%", "\\", "<!--", "-->", "<![CDATA[", "<!DOCTYPE", "<!ENTITY", "=", "data:", "vbscript:",
    ];

    private static readonly string[] s_idAndRefAndLabel = ["id", "data-ref", "role", "aria-label"];

    private static readonly string[] s_idAndRef = ["id", "data-ref"];

    private static readonly string[] s_idRefClass = ["id", "data-ref", "class"];

    private static readonly string[] s_roleAndLabel = ["role", "aria-label"];

    private static readonly string[] s_callbackOrder = ["id", "data-ref", "aria-label", "data-note", "class"];

    private static readonly string[] s_hrefOnly = ["href"];

    private static readonly string[] s_rootAttributes = ["xmlns", "xlink", "version", "width", "height", "viewBox", "lang", "role", "aria-roledescription", "aria-labelledby"];

    private static readonly string[] s_badPrefixes = ["\"><script>", "a b", "a:b", "1a", "a\"onload=\"x", "a<b", "a&b", "a/b", "a\n", "a.b", new string('a', 33), "\u00E9a"];

    private static readonly string[] s_badIds = ["a\" onload=\"x", "a><script>", "javascript:alert(1)", "a b", "a:b", "1a", "-a", "a<b", "a&b", "a'b", "a\nb", "a\0b", string.Empty];

    private static readonly string[] s_badClasses = ["a\" onload=\"x", "a b", "a><b", "a:b", "a'b", "a;b", "a\nb", "1a", "-a", "a&b", "a/b", string.Empty];

    private static readonly string[] s_badDataNames = ["onclick\" x=\"y", "a b", "A", "1a", "a_b", "a:b", "a<b", "a'b", "a\nb", "ref", string.Empty, "-a"];

    // Names that a callback must never be able to set as an attribute of a group (FR-SVG-089): the events, links, styles, namespaces and the exporter's own.
    private static readonly string[] s_forbiddenAttributeNames =
    [
        "ONCLICK",
        "OnClick",
        "onclick ",
        " onclick",
        "on",
        "onfoo",
        "href",
        "xlink:href",
        "src",
        "style",
        "xmlns",
        "xmlns:xlink",
        "xml:base",
        "xml:lang",
        "id",
        "data-ref",
        "data-",
        "data-A",
        "data-a b",
        "data-a:b",
        "data-a\"b",
        "formaction",
        "action",
        "target",
        "filter",
        "mask",
        "clip-path",
        "tabindex",
        string.Empty,
    ];

    private sealed class Deck
    {
        internal Deck(params Shape[] shapes)
        {
            Presentation = Construct<Presentation>();
            Slide = Construct<Slide>(Presentation);
            object ids = typeof(Presentation).GetProperty("PageIds", Any)!.GetValue(Presentation)!;
            _ = ids.GetType().GetMethod("AssignNewId", Any)!.Invoke(ids, [Slide]);
            _ = Presentation.Slides.GetType().GetMethod("AttachLast", Any)!.Invoke(Presentation.Slides, [Slide]);
            foreach (Shape shape in shapes)
            {
                Slide.Shapes.Shapes.Add(shape);
            }

            Shapes = shapes;
            Refs = [.. shapes.Select(static shape => ElementRef.Of(shape))];
        }

        internal Presentation Presentation { get; }

        internal Slide Slide { get; }

        internal Shape[] Shapes { get; }

        internal IReadOnlyList<ElementRef> Refs { get; }

        internal SvgModelLookup Lookup => reference => reference.Resolve(Presentation).Node;

        internal DisplayListBuilder Page()
        {
            var builder = new DisplayListBuilder(s_page);
            foreach (ElementRef reference in Refs)
            {
                builder.BeginElement(reference.ToString());
                builder.EndElement();
            }

            return builder;
        }
    }

    // What an export produced: the document, the diagnostics and the event attributes of the export.
    private sealed record Exported(string Svg, CollectingDiagnosticsSink Sink, SvgEventAttributes Events);

    private static T Construct<T>(params object[] arguments)
        where T : class
    {
        return (T)Activator.CreateInstance(typeof(T), Any, binder: null, arguments, culture: null)!;
    }

    private static AutoShape Alt(string? altText = null, string? altTitle = null, bool decorative = false)
    {
        AutoShape shape = Construct<AutoShape>();
        shape.AltText = NoNul(altText);
        shape.AltTextTitle = NoNul(altTitle);
        shape.IsDecorative = decorative;
        return shape;
    }

    // The model refuses U+0000 in alternate text (it cannot be written to a PPTX), so it never reaches the exporter that way.
    private static string? NoNul(string? text)
    {
        return text?.Replace("\0", string.Empty, StringComparison.Ordinal);
    }

    private static Deck DeckOf(int shapes)
    {
        var all = new Shape[shapes];
        for (int i = 0; i < shapes; i++)
        {
            all[i] = Alt();
        }

        return new Deck(all);
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    // The page exporter in miniature (spec 29 FR-SVG-013): root, accessibility attributes and title, definitions, then the body that the page emitter wrote, with the links after it.
    private static Exported Export(
        Deck deck,
        Action<SvgShapeContext>? onShape = null,
        bool allowEvents = false,
        bool accessibility = true,
        SvgProfile profile = SvgProfile.Svg11,
        string prefix = "",
        string? language = "en",
        string? slideTitle = "Quarterly results",
        Action<DisplayListBuilder>? page = null,
        Action<SvgLinkWriter>? links = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        var invoker = SvgCallbackInvoker.For(onShape is null ? null : new SvgCallbacks(OnShape: onShape), deck.Presentation, diagnostics);
        Action<SvgShapeGroup>? callback = invoker.HasShapeCallback ? invoker.InvokeShape : null;
        Action<SvgShapeGroup>? action = SvgAccessibilityWriter.CreateShapeAction(deck.Lookup, accessibility, callback, static _ => false);
        var body = new SvgPageBuffer();
        var definitions = new SvgDefinitions(prefix);
        var events = new SvgEventAttributes(allowEvents, diagnostics);
        DisplayListBuilder builder = deck.Page();
        page?.Invoke(builder);
        new SvgPageEmitter(body, definitions, accessibility, action, diagnostics, hairlineWidth: null, events).EmitPage(builder.Build());
        if (links is not null)
        {
            links(new SvgLinkWriter(body, new SvgGroupWriter(body, definitions), profile, diagnostics));
        }

        using var text = new StringWriter(CultureInfo.InvariantCulture);
        using (var writer = new SvgXmlWriter(text, writeDeclaration: true, diagnostics: diagnostics))
        {
            _ = SvgRootWriter.Start(writer, profile, new SvgSizing(), 960d, 540d, responsive: false, language);
            if (accessibility)
            {
                _ = SvgAccessibilityWriter.WriteRootAttributes(writer, prefix);
                _ = SvgAccessibilityWriter.WriteTitle(writer, prefix, SvgAccessibilityWriter.ResolveTitle(slideTitle, 1));
            }

            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return new Exported(text.ToString(), sink, events);
    }

    private static XDocument Load(string svg)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(svg), settings);
        return XDocument.Load(reader);
    }

    private static XElement[] Groups(string svg)
    {
        return [.. Load(svg).Root!.Elements().Where(static e => e.Name.LocalName == "g" && e.Attribute("data-ref") is not null)];
    }

    private static string[] AttributeNames(XElement element)
    {
        return [.. element.Attributes().Select(static a => a.Name.LocalName)];
    }

    private static void AssertClean(string svg, bool allowEvents = false, string? context = null)
    {
        IReadOnlyList<string> findings = SvgActiveContentScanner.Scan(svg, allowEvents);
        Assert.IsEmpty(findings, (context is null ? string.Empty : context + ": ") + string.Join("; ", findings) + "\n" + Excerpt(svg));
    }

    private static string Excerpt(string svg)
    {
        return svg.Length <= 600 ? svg : svg[..600] + "...";
    }

    // What XML 1.0 can hold (section 2.2, production Char): the characters that remain when the writer removes the others; a surrogate pair is kept, a lone surrogate is not.
    private static string XmlText(string text)
    {
        var kept = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '\t' or '\n' or '\r' || (c >= 0x20 && c < 0xD800) || (c >= 0xE000 && c <= 0xFFFD))
            {
                _ = kept.Append(c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = kept.Append(c).Append(text[i + 1]);
                i++;
            }
        }

        return kept.ToString();
    }

    // The title of a page (FR-SVG-083): runs of white space folded to one space, trimmed; "Slide 1" when nothing is left; then what XML can hold.
    private static string ExpectedTitle(string text)
    {
        var folded = new StringBuilder();
        bool pending = false;
        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                pending = folded.Length > 0;
                continue;
            }

            if (pending)
            {
                _ = folded.Append(' ');
                pending = false;
            }

            _ = folded.Append(c);
        }

        // The title never ends in half a surrogate pair (FR-PDF-250 shares the rule), so a trailing high surrogate is cut.
        if (folded.Length > 0 && char.IsHighSurrogate(folded[^1]))
        {
            folded.Length--;
        }

        return folded.Length == 0 ? "Slide 1" : XmlText(folded.ToString());
    }

    private static string RandomText(Random random)
    {
        var text = new StringBuilder();
        int count = random.Next(0, 10);
        for (int i = 0; i < count; i++)
        {
            _ = text.Append(s_fragments[random.Next(s_fragments.Length)]);
        }

        return text.ToString();
    }

    // Runs one call of a callback the way a careless author does: a refusal of the context is the documented answer, anything else is a bug.
    private static void Careless(Action call)
    {
        try
        {
            call();
        }
        catch (ArgumentException)
        {
        }
    }

    // ------------------------------------------------------------------ the scanner itself: it must find what it is there to find

    [TestMethod]
    [Requirement("TR-SVG-005")]
    public void Scanner_FindsEveryForbiddenConstruct()
    {
        string[] bad =
        [
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><SCRIPT>alert(1)</SCRIPT></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject><div /></foreignObject></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><iframe /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g onclick=\"alert(1)\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g ONCLICK=\"alert(1)\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g onfoo=\"x\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\" />",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"javascript:alert(1)\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"><a xlink:href=\"  JaVa&#9;ScRiPt:alert(1)\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"&#106;avascript:alert(1)\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"&amp;#106;avascript:alert(1)\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"vbscript:x\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"data:text/html,x\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"data:image/svg+xml,x\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"data:text/html,x\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g style=\"fill:url(javascript:alert(1))\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g class=\"javascript:alert(1)\" /></svg>",
            "<!DOCTYPE svg [<!ENTITY x \"y\">]><svg xmlns=\"http://www.w3.org/2000/svg\">&x;</svg>",
            "<!DOCTYPE svg><svg xmlns=\"http://www.w3.org/2000/svg\" />",
            "<svg xmlns=\"http://www.w3.org/2000/svg\">&unknown;</svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><html:div xmlns:html=\"http://www.w3.org/1999/xhtml\" /></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:ev=\"http://www.w3.org/2001/xml-events\"><g ev:event=\"click\" /></svg>",
            "<?xml-stylesheet href=\"x.css\"?><svg xmlns=\"http://www.w3.org/2000/svg\" />",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><g></svg>",
            "not xml at all",
        ];
        foreach (string svg in bad)
        {
            Assert.IsNotEmpty(SvgActiveContentScanner.Scan(svg, allowEvents: false), "The scanner missed: " + svg);
        }

        // Even with the opt-in, only the 19 events and only in lower case are accepted, and the rest stays forbidden.
        foreach (string svg in bad.Where(static s => !s.Contains(" onload=", StringComparison.Ordinal) && !s.Contains(" onclick=", StringComparison.Ordinal)))
        {
            Assert.IsNotEmpty(SvgActiveContentScanner.Scan(svg, allowEvents: true), "The scanner missed with the opt-in: " + svg);
        }

        Assert.IsNotEmpty(SvgActiveContentScanner.Scan("<svg xmlns=\"http://www.w3.org/2000/svg\"><g ONCLICK=\"x\" /></svg>", allowEvents: true));
        Assert.IsNotEmpty(SvgActiveContentScanner.Scan("<svg xmlns=\"http://www.w3.org/2000/svg\"><g onfoo=\"x\" /></svg>", allowEvents: true));
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    public void Scanner_AcceptsInertText_AndTheOptInEvents()
    {
        const string Inert = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" role=\"graphics-document\">"
            + "<title>javascript:alert(1) &lt;script&gt;</title>"
            + "<g id=\"s1-2\" data-ref=\"slide:1/shape:2\" aria-label=\"javascript:alert(1) onclick=x\" data-x=\"&lt;script&gt;javascript:\" />"
            + "<a xlink:href=\"https://example.com/%22%3E\"><path d=\"M0 0\" /></a>"
            + "<image href=\"data:image/png;base64,AAAA\" />"
            + "<g data-onclick=\"x\" class=\"onclick\" />"
            + "</svg>";
        AssertClean(Inert);

        const string OptIn = "<svg xmlns=\"http://www.w3.org/2000/svg\"><g onclick=\"alert(1)\" onrepeat=\"x\" /></svg>";
        AssertClean(OptIn, allowEvents: true);
        Assert.HasCount(2, SvgActiveContentScanner.Scan(OptIn, allowEvents: false));
    }

    // ------------------------------------------------------------------ hostile alternate text (TR-SVG-005)

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-019")]
    [Requirement("FR-SVG-084")]
    public void HostileAlternateText_IsEscapedInTheLabel_AndReadsBackAsText()
    {
        var random = new Random(5);
        string[] texts = [.. s_hostile, .. Enumerable.Range(0, 200).Select(_ => RandomText(random))];
        foreach (string hostile in texts)
        {
            foreach (bool asTitle in new[] { false, true })
            {
                string stored = NoNul(hostile)!;
                var deck = new Deck(asTitle ? Alt(altTitle: hostile) : Alt(altText: hostile));
                Exported export = Export(deck);

                AssertClean(export.Svg, context: hostile);
                XElement group = Groups(export.Svg).Single();
                if (string.IsNullOrWhiteSpace(stored))
                {
                    CollectionAssert.AreEqual(s_idAndRef, AttributeNames(group), "White space alone is no alternate text.");
                    continue;
                }

                CollectionAssert.AreEqual(s_idAndRefAndLabel, AttributeNames(group), hostile);
                Assert.AreEqual("img", (string?)group.Attribute("role"));
                Assert.AreEqual(XmlText(stored), (string?)group.Attribute("aria-label"), "The label reads back as what was put in.");
                Assert.IsEmpty(group.Elements(), "Text never becomes an element.");
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("SR-SVG-006")]
    public void HostileAlternateTextOfATag_IsEscapedInTheLabel()
    {
        foreach (string hostile in s_hostile.Where(static t => !string.IsNullOrWhiteSpace(t)))
        {
            var tag = new StructureTag(StructureRole.Figure, alternateText: hostile);
            var body = new SvgPageBuffer();
            _ = body.StartElement("g");
            _ = SvgAccessibilityWriter.Write(body, SvgAccessibilityWriter.ForTag(tag));
            _ = body.EndElement();
            using var text = new StringWriter(CultureInfo.InvariantCulture);
            using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
            {
                _ = writer.StartElement("svg", SvgNamespace);
                body.ReplayTo(writer);
                _ = writer.EndElement();
                writer.Finish();
            }

            AssertClean(text.ToString(), context: hostile);
            XElement group = Load(text.ToString()).Root!.Elements().Single();
            CollectionAssert.AreEqual(s_roleAndLabel, AttributeNames(group));
            Assert.AreEqual(XmlText(hostile), (string?)group.Attribute("aria-label"));
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-083")]
    public void HostileSlideTitle_IsEscapedInTheTitleElement_AndReadsBackAsText()
    {
        foreach (string hostile in s_hostile)
        {
            Exported export = Export(DeckOf(1), slideTitle: hostile);

            AssertClean(export.Svg, context: hostile);
            XElement title = Load(export.Svg).Root!.Elements().First();
            Assert.AreEqual("title", title.Name.LocalName);
            Assert.IsEmpty(title.Elements(), "A title holds text only.");
            Assert.AreEqual(ExpectedTitle(hostile), title.Value, hostile);
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-010")]
    public void HostileLanguage_IsEscapedInTheRootAttribute_AndAddsNoAttribute()
    {
        foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
        {
            foreach (string hostile in s_hostile.Where(static t => t.Length > 0))
            {
                Exported export = Export(DeckOf(1), profile: profile, language: hostile);

                AssertClean(export.Svg, context: hostile);
                XElement root = Load(export.Svg).Root!;
                string[] expected = profile == SvgProfile.Svg11 ? s_rootAttributes : [.. s_rootAttributes.Where(static n => n is not ("xlink" or "version"))];
                CollectionAssert.AreEqual(expected, AttributeNames(root), hostile);
                Assert.AreEqual(XmlText(hostile), root.Attributes().Single(static a => a.Name.LocalName == "lang").Value);
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-014")]
    public void HostileIdPrefix_IsRefused_BeforeAnythingIsWritten()
    {
        foreach (string prefix in s_badPrefixes)
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => new SvgDefinitions(prefix), prefix);
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-015")]
    public void HostileElementRefs_WriteNoGroup_AndNoText()
    {
        string[] refs =
        [
            "slide:1/shape:2\"><script>alert(1)</script>",
            "slide:1/shape:2 onload=alert(1)",
            "\"><script>alert(1)</script>",
            "slide:<script>/shape:2",
            "slide:1/shape:2]]>",
            "slide:99999999999999999999/shape:2",
            "slide:1/shape:2/shape:3",
            "<g onclick=x>",
            "&xxe;",
        ];
        Deck deck = DeckOf(1);
        Exported export = Export(deck, page: builder =>
        {
            foreach (string reference in refs)
            {
                builder.BeginElement(reference);
                builder.EndElement();
            }
        });

        AssertClean(export.Svg);
        Assert.DoesNotContain("alert", export.Svg, StringComparison.Ordinal);
        Assert.DoesNotContain("onload", export.Svg, StringComparison.OrdinalIgnoreCase);
        Assert.HasCount(1, Groups(export.Svg), "Only the real shape has a group.");
    }

    // ------------------------------------------------------------------ callbacks (FR-SVG-086, FR-SVG-087)

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-087")]
    public void HostileCallbackValues_AreEscaped_AndReadBackAsText()
    {
        foreach (string hostile in s_hostile)
        {
            Exported export = Export(
                DeckOf(2),
                context =>
                {
                    context.SetAriaLabel(hostile);
                    context.SetData("note", hostile);
                    context.AddClass("card");
                });

            AssertClean(export.Svg, context: hostile);
            foreach (XElement group in Groups(export.Svg))
            {
                CollectionAssert.AreEqual(s_callbackOrder, AttributeNames(group), hostile);
                Assert.AreEqual(XmlText(hostile), (string?)group.Attribute("aria-label"));
                Assert.AreEqual(XmlText(hostile), (string?)group.Attribute("data-note"));
                Assert.IsEmpty(group.Elements());
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-016")]
    [Requirement("FR-SVG-087")]
    public void HostileIdClassAndDataName_AreRefusedByTheContext_AndNothingIsWritten()
    {
        var context = new SvgShapeContext(new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2"), Alt());
        foreach (string id in s_badIds)
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => context.Id = id, id);
        }

        foreach (string className in s_badClasses)
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => context.AddClass(className), className);
        }

        foreach (string name in s_badDataNames)
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => context.SetData(name, "x"), name);
        }

        Assert.AreEqual("s1-2", context.Id, "A refused ID leaves the ID as it was.");

        // The refusal reaches the export as PS2909 and the export writes nothing that the callback had set; neither the message nor the diagnostic repeats the hostile value.
        foreach (string id in s_badIds.Where(static i => i.Length > 0))
        {
            var sink = new CollectingDiagnosticsSink();
            Deck deck = DeckOf(1);
            var invoker = SvgCallbackInvoker.For(new SvgCallbacks(OnShape: shape => shape.Id = id), deck.Presentation, new DiagnosticsReporter(sink));
            var body = new SvgPageBuffer();
            var emitter = new SvgPageEmitter(body, new SvgDefinitions(), accessibility: true, invoker.InvokeShape, new DiagnosticsReporter(sink));

            SvgExportException exception = Assert.ThrowsExactly<SvgExportException>(() => emitter.EmitPage(deck.Page().Build()));

            Assert.AreEqual("PS2909", exception.Code.Value);
            Assert.AreEqual(0, body.OperationCount, "The group is not started when the callback fails.");
            Assert.DoesNotContain("<", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("onload", exception.Message, StringComparison.OrdinalIgnoreCase);
            foreach (Diagnostic diagnostic in sink.Diagnostics)
            {
                Assert.DoesNotContain("<", diagnostic.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("onload", diagnostic.Message, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-087")]
    public void ADataNameThatLooksLikeAnEvent_IsADataAttribute_NeverAnEventAttribute()
    {
        Exported export = Export(DeckOf(1), static context =>
        {
            foreach (string name in s_eventAttributes)
            {
                context.SetData(name, "alert(1)");
            }
        });

        AssertClean(export.Svg);
        XElement group = Groups(export.Svg).Single();
        string[] expected = [.. s_idAndRef, .. s_eventAttributes.Select(static n => "data-" + n)];
        CollectionAssert.AreEqual(expected, AttributeNames(group));
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-089")]
    public void TheGroup_RefusesEveryAttributeButTheFiveKinds_AndEveryEvent()
    {
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");
        foreach (string name in s_forbiddenAttributeNames.Concat(s_eventAttributes))
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => group.SetAttribute(name, "x"), "'" + name + "' must be refused.");
        }

        Assert.IsEmpty(group.Attributes);
        foreach (string name in new[] { "class", "role", "aria-label", "aria-hidden", "data-a", "data-a-1" })
        {
            group.SetAttribute(name, "x");
        }

        Assert.HasCount(6, group.Attributes);
    }

    // ------------------------------------------------------------------ event attributes (FR-SVG-088, FR-SVG-089)

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-089")]
    public void WithoutAllowEventAttributes_NoDocumentHasAnEventAttribute_AndNoHandlerText()
    {
        const string Marker = "HANDLER_MARKER";
        foreach (bool accessibility in new[] { true, false })
        {
            foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
            {
                Exported export = Export(
                    DeckOf(3),
                    context =>
                    {
                        foreach (SvgEvent svgEvent in Enum.GetValues<SvgEvent>())
                        {
                            context.SetEventHandler(svgEvent, Marker + "();</script><script>alert(1)");
                        }

                        context.AddClass("card");
                    },
                    allowEvents: false,
                    accessibility: accessibility,
                    profile: profile);

                AssertClean(export.Svg);
                Assert.DoesNotContain(Marker, export.Svg, StringComparison.Ordinal);
                Assert.DoesNotContain("alert", export.Svg, StringComparison.Ordinal);
                Assert.AreEqual(0, export.Events.HandlersWritten);
                Assert.AreEqual(3 * 19, export.Events.HandlersDropped);
                Diagnostic dropped = export.Sink.Diagnostics.Single(static d => d.Code.Value == "PS2910");
                Assert.AreEqual(DiagnosticSeverity.Warning, dropped.Severity);
                foreach (XElement group in Groups(export.Svg))
                {
                    CollectionAssert.AreEqual(s_idRefClass, AttributeNames(group).Where(static n => n is not ("role" or "aria-label")).ToArray());
                }
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-088")]
    [Requirement("FR-SVG-089")]
    public void WithAllowEventAttributes_OnlyTheNineteenEventsAppear_EscapedAndOnShapeGroupsOnly()
    {
        string[] handlers =
        [
            "alert(1)",
            "alert(\"x\")",
            "alert('x')",
            "if (a < b && c > d) go()",
            "]]><script>alert(1)</script>",
            "\"/><script>alert(1)</script>",
            "&quot; &amp; &#60;",
            "a\nb\r\nc\td",
            "x\0y\uD800z",
            "\u2028\u2029",
        ];
        foreach (string handler in handlers)
        {
            Exported export = Export(
                DeckOf(2),
                context =>
                {
                    foreach (SvgEvent svgEvent in Enum.GetValues<SvgEvent>())
                    {
                        context.SetEventHandler(svgEvent, handler);
                    }
                },
                allowEvents: true);

            AssertClean(export.Svg, allowEvents: true, context: handler);
            Assert.AreEqual(2 * 19, export.Events.HandlersWritten);
            Assert.AreEqual(0, export.Events.HandlersDropped);
            Assert.IsFalse(export.Sink.Diagnostics.Any(static d => d.Code.Value == "PS2910"));
            XDocument document = Load(export.Svg);
            foreach (XElement element in document.Root!.DescendantsAndSelf())
            {
                string[] events = [.. element.Attributes().Select(static a => a.Name.LocalName).Where(static n => n.StartsWith("on", StringComparison.Ordinal))];
                if (element.Attribute("data-ref") is null)
                {
                    Assert.IsEmpty(events, "Only shape groups carry handlers: " + element.Name.LocalName);
                    continue;
                }

                CollectionAssert.AreEqual(s_eventAttributes, events, "The 19 attributes, in the order of the enum.");
                foreach (string name in s_eventAttributes)
                {
                    Assert.AreEqual(XmlText(handler), (string?)element.Attribute(name), name + " reads back as what was put in.");
                }
            }

            // Strict by default: with the opt-in off, the same document is a finding for each handler.
            Assert.HasCount(2 * 19, SvgActiveContentScanner.Scan(export.Svg, allowEvents: false));
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-089")]
    public void ALongestHandler_IsEscapedWholeAndStaysInItsAttribute()
    {
        string script = new('<', SvgEventAttributes.MaxHandlerBytes);

        Exported export = Export(DeckOf(1), context => context.SetEventHandler(SvgEvent.OnClick, script), allowEvents: true);

        AssertClean(export.Svg, allowEvents: true);
        Assert.AreEqual(script, (string?)Groups(export.Svg).Single().Attribute("onclick"));
        Assert.DoesNotContain("<<", export.Svg, StringComparison.Ordinal);
        var group = new SvgShapeGroup(ElementRef.Parse("slide:1/shape:2"), "s1-2");
        _ = Assert.ThrowsExactly<ArgumentException>(() => group.SetEventHandler(SvgEvent.OnClick, script + "<"));
        Assert.IsEmpty(group.EventHandlers);
    }

    // ------------------------------------------------------------------ links and file names (FR-SVG-081, SR-SVG-005)

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-081")]
    public void ForbiddenLinkTargets_WriteNoLink_AndTheTargetIsNotInTheDocumentOrTheDiagnostics()
    {
        foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
        {
            foreach (string target in s_forbiddenTargets)
            {
                Exported export = Export(DeckOf(1), profile: profile, links: writer => Assert.IsFalse(writer.WriteUri(Rectangle(0f, 0f, 10f, 10f), target, "slide:1/shape:1")));

                AssertClean(export.Svg, context: target);
                Assert.IsEmpty(Load(export.Svg).Descendants().Where(static e => e.Name.LocalName == "a"), target);
                Diagnostic dropped = export.Sink.Diagnostics.Single(static d => d.Code.Value == "PS2907");
                Assert.AreEqual("slide:1/shape:1", dropped.ElementRef);
                Assert.DoesNotContain("<", dropped.Message, StringComparison.Ordinal);
                Assert.DoesNotContain("alert", dropped.Message, StringComparison.Ordinal);
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-081")]
    public void HostileTargetsAndFileNames_AreEncodedThenEscaped_AndReadBackAsTheEncodedTarget()
    {
        foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
        {
            foreach ((string target, string href) in s_encodedTargets)
            {
                Exported export = Export(DeckOf(1), profile: profile, links: writer => Assert.IsTrue(writer.WriteUri(Rectangle(0f, 0f, 10f, 10f), target)));

                AssertClean(export.Svg, context: target);
                XElement link = Load(export.Svg).Root!.Descendants().Single(static e => e.Name.LocalName == "a");
                string[] names = AttributeNames(link);
                CollectionAssert.AreEqual(s_hrefOnly, names, "A link has its target and nothing else.");
                Assert.AreEqual(href, link.Attributes().Single().Value, target);
                foreach (char c in href)
                {
                    Assert.IsTrue(c > ' ' && c < '\u007F' && c is not ('"' or '<' or '>' or '\\' or '^' or '`' or '{' or '|' or '}'), "The encoded target is plain URI characters: " + href);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-081")]
    public void HostileMailTargets_CannotAddRecipientsOrHeaders()
    {
        (string Address, string? Subject, string Expected)[] cases =
        [
            ("bob@example.com?bcc=evil@example.com", null, "mailto:bob@example.com%3Fbcc%3Devil@example.com"),
            ("bob@example.com&cc=evil@example.com", null, "mailto:bob@example.com%26cc%3Devil@example.com"),
            ("<script>alert(1)</script>@x.y", null, "mailto:%3Cscript%3Ealert%281%29%3C%2Fscript%3E@x.y"),
            ("\"bob\"@example.com", null, "mailto:%22bob%22@example.com"),
            ("bob@example.com", "Hi\r\nBcc: evil@example.com", "mailto:bob@example.com?subject=Hi%20%20Bcc%3A%20evil%40example.com"),
            ("bob@example.com", "\"><script>alert(1)</script>", "mailto:bob@example.com?subject=%22%3E%3Cscript%3Ealert%281%29%3C%2Fscript%3E"),
            ("bob@example.com", "a&body=b", "mailto:bob@example.com?subject=a%26body%3Db"),
        ];
        foreach ((string address, string? subject, string expected) in cases)
        {
            Exported export = Export(DeckOf(1), links: writer => Assert.IsTrue(writer.WriteEmail(Rectangle(0f, 0f, 10f, 10f), address, subject)));

            AssertClean(export.Svg, context: address);
            XElement link = Load(export.Svg).Root!.Descendants().Single(static e => e.Name.LocalName == "a");
            Assert.AreEqual(expected, link.Attributes().Single().Value);
        }
    }

    // ------------------------------------------------------------------ the corpus: fixed fixtures, with and without the opt-in

    [TestMethod]
    [Requirement("TR-SVG-005")]
    public void Fixtures_ThatCarryNothingHostile_ProduceNoActiveContent()
    {
        foreach (bool accessibility in new[] { true, false })
        {
            foreach (SvgProfile profile in new[] { SvgProfile.Svg11, SvgProfile.Svg2 })
            {
                Deck deck = new(Alt(altText: "Company logo"), Alt(altTitle: "Chart", altText: "Sales by region"), Alt(decorative: true, altText: "ignored"), Alt());
                Exported export = Export(
                    deck,
                    static context =>
                    {
                        context.Id = "hero";
                        context.AddClass("card");
                        context.SetData("kind", "title");
                    },
                    accessibility: accessibility,
                    profile: profile,
                    prefix: "deck1-",
                    page: static builder =>
                    {
                        builder.PushTransform(Matrix3x2.CreateScale(2f));
                        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 50f, 50f)));
                        builder.FillPath(builder.AddPath(Rectangle(1f, 1f, 20f, 20f)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
                        builder.PopClip();
                        builder.PopTransform();
                        builder.BeginArtifact(ArtifactKind.Pagination);
                        builder.EndArtifact();
                    },
                    links: static writer =>
                    {
                        _ = writer.WriteUri(Rectangle(0f, 0f, 10f, 10f), "https://example.com/a?b=1&c=2");
                        _ = writer.WriteUri(Rectangle(0f, 0f, 10f, 10f), "slide-2.svg");
                        _ = writer.WriteEmail(Rectangle(0f, 0f, 10f, 10f), "ann@example.com", "Hello");
                    });

                AssertClean(export.Svg);
                Assert.IsEmpty(export.Sink.Diagnostics.Where(static d => d.Code.Value is "PS2907" or "PS2910"));
            }
        }
    }

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("FR-SVG-088")]
    public void TheOptInFixture_HasEventAttributes_OnlyWhenOptedIn()
    {
        static void Callback(SvgShapeContext context)
        {
            context.SetEventHandler(SvgEvent.OnClick, "select(this)");
            context.SetEventHandler(SvgEvent.OnMouseOver, "hover(this)");
        }

        Exported off = Export(DeckOf(2), Callback, allowEvents: false);
        Exported on = Export(DeckOf(2), Callback, allowEvents: true);

        AssertClean(off.Svg);
        AssertClean(on.Svg, allowEvents: true);
        Assert.DoesNotContain("onclick", off.Svg, StringComparison.Ordinal);
        Assert.DoesNotContain("onmouseover", off.Svg, StringComparison.Ordinal);
        Assert.AreEqual(4, SvgActiveContentScanner.Scan(on.Svg, allowEvents: false).Count);
        Assert.HasCount(2, Groups(on.Svg).Where(static g => g.Attribute("onclick") is not null));
    }

    // ------------------------------------------------------------------ fuzzed pages (TR-SVG-009 without the harness)

    [TestMethod]
    [Requirement("TR-SVG-005")]
    [Requirement("TR-SVG-009")]
    public void FuzzedPages_NeverHoldActiveContent_AndEventAttributesFollowTheOptIn()
    {
        for (int seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            int count = random.Next(1, 6);
            var shapes = new Shape[count];
            for (int i = 0; i < count; i++)
            {
                shapes[i] = random.Next(4) switch
                {
                    0 => Alt(),
                    1 => Alt(altText: RandomText(random)),
                    2 => Alt(altTitle: RandomText(random), altText: RandomText(random)),
                    _ => Alt(altText: RandomText(random), decorative: random.Next(3) == 0),
                };
            }

            bool allowEvents = random.Next(2) == 0;
            bool accessibility = random.Next(4) != 0;
            SvgProfile profile = random.Next(2) == 0 ? SvgProfile.Svg11 : SvgProfile.Svg2;
            string? language = random.Next(3) == 0 ? null : RandomText(random);
            string title = RandomText(random);
            int linkCount = random.Next(0, 5);
            var targets = new List<string>();
            for (int i = 0; i < linkCount; i++)
            {
                targets.Add(random.Next(3) == 0 ? s_forbiddenTargets[random.Next(s_forbiddenTargets.Length)] : RandomText(random));
            }

            string[] markers = [.. Enumerable.Range(0, random.Next(0, 3)).Select(_ => RandomText(random))];
            int callbackSeed = random.Next();
            Exported export = Export(
                new Deck(shapes),
                context =>
                {
                    // The callback's own random stream, so that its calls do not depend on how many shapes the emitter asks for.
                    var local = new Random(callbackSeed ^ context.Ref.Steps[^1].Id.GetHashCode());
                    Careless(() => context.Id = RandomText(local));
                    Careless(() => context.AddClass(RandomText(local)));
                    Careless(() => context.SetData(RandomText(local), RandomText(local)));
                    Careless(() => context.SetData("x" + RandomText(local), RandomText(local)));
                    Careless(() => context.SetAriaLabel(RandomText(local)));
                    Careless(() => context.SetEventHandler((SvgEvent)local.Next(19), RandomText(local)));
                    Careless(() => context.SetEventHandler((SvgEvent)local.Next(19), RandomText(local)));
                },
                allowEvents,
                accessibility,
                profile,
                language: language,
                slideTitle: title,
                page: builder =>
                {
                    foreach (string marker in markers)
                    {
                        if (marker.Length > 0)
                        {
                            builder.BeginElement(marker);
                            builder.EndElement();
                        }
                    }
                },
                links: writer =>
                {
                    foreach (string target in targets)
                    {
                        _ = writer.WriteUri(Rectangle(0f, 0f, 10f, 10f), target, "slide:1/shape:1");
                    }

                    _ = writer.WriteEmail(Rectangle(0f, 0f, 10f, 10f), RandomText(random), RandomText(random));
                });

            string label = "seed " + seed.ToString(CultureInfo.InvariantCulture);
            AssertClean(export.Svg, allowEvents, label);
            int written = Load(export.Svg).Root!.DescendantsAndSelf().Sum(static e => e.Attributes().Count(static a => a.Name.LocalName.StartsWith("on", StringComparison.Ordinal)));
            Assert.AreEqual(allowEvents ? export.Events.HandlersWritten : 0, written, label + ": event attributes appear only with the opt-in, and as many as were written.");
            if (!allowEvents)
            {
                Assert.AreEqual(0, export.Events.HandlersWritten, label);
            }
        }
    }
}

/// <summary>
/// Reads a finished SVG document the way a browser would and reports what must never be in an exported document (spec 29 section 8, TR-SVG-005): script, foreign content, entities,
/// <c>javascript:</c> and other script URLs, event attributes, and anything that makes the text not well-formed XML. It parses with the DTD prohibited, so a document type declaration is a
/// finding in itself. It shares no code with the exporter and can be pointed at the output of any export.
/// </summary>
/// <remarks>
/// Free text (the values of <c>aria-label</c> and <c>data-*</c> attributes, and the text of <c>title</c> and <c>desc</c>) may hold anything, because it is inert once it is escaped; what
/// stays checked there is that it is escaped, which the parse proves: markup in it would have become an element or an attribute, which the other checks find.
/// </remarks>
internal static partial class SvgActiveContentScanner
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    // The 19 event attributes of FR-SVG-088: the only on* names that an opted-in export may hold.
    private static readonly HashSet<string> s_events = new(StringComparer.Ordinal)
    {
        "onfocusin", "onfocusout", "onactivate", "onclick", "onmousedown", "onmouseup", "onmouseover", "onmousemove", "onmouseout", "onload",
        "onunload", "onabort", "onerror", "onresize", "onscroll", "onzoom", "onbegin", "onend", "onrepeat",
    };

    private static readonly HashSet<string> s_forbiddenElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "foreignObject", "iframe", "embed", "object", "handler", "listener",
    };

    private static readonly string[] s_rawMarkers = ["<script", "<foreignobject", "<!doctype", "<!entity", "<!element", "<!attlist", "<![cdata["];

    // The references that XML defines without a declaration: anything else is a use of an entity.
    [GeneratedRegex(@"&(?!(?:amp|lt|gt|quot|apos);|#[0-9]+;|#x[0-9A-Fa-f]+;)")]
    private static partial Regex EntityReference();

    [GeneratedRegex(@"&#(?:x([0-9A-Fa-f]+)|([0-9]+));?")]
    private static partial Regex NumericReference();

    /// <summary>Scans a document.</summary>
    /// <param name="svg">The text of the document.</param>
    /// <param name="allowEvents"><see langword="true"/> for an opt-in fixture, which may hold the 19 event attributes.</param>
    /// <returns>One line per finding; empty for a document without active content.</returns>
    public static IReadOnlyList<string> Scan(string svg, bool allowEvents)
    {
        var findings = new List<string>();
        foreach (string marker in s_rawMarkers)
        {
            if (svg.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                findings.Add("raw markup " + marker);
            }
        }

        if (EntityReference().IsMatch(svg))
        {
            findings.Add("a reference to an entity that XML does not predefine");
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = false };
        try
        {
            using var reader = XmlReader.Create(new StringReader(svg), settings);
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        CheckElement(reader, allowEvents, findings);
                        break;
                    case XmlNodeType.ProcessingInstruction:
                        findings.Add("processing instruction " + reader.Name);
                        break;
                    case XmlNodeType.CDATA:
                        findings.Add("CDATA section");
                        break;
                    case XmlNodeType.EntityReference:
                        findings.Add("entity reference " + reader.Name);
                        break;
                    default:
                        break;
                }
            }
        }
        catch (XmlException exception)
        {
            findings.Add("not well-formed or not allowed: " + exception.Message);
        }

        return findings;
    }

    private static void CheckElement(XmlReader reader, bool allowEvents, List<string> findings)
    {
        string name = reader.LocalName;
        if (reader.NamespaceURI != SvgNamespace)
        {
            findings.Add("element " + name + " outside the SVG namespace (" + reader.NamespaceURI + ")");
        }

        if (s_forbiddenElements.Contains(name))
        {
            findings.Add("element " + name);
        }

        bool link = name == "a";
        while (reader.MoveToNextAttribute())
        {
            string local = reader.LocalName;
            string value = reader.Value;
            if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/")
            {
                continue;
            }

            if (reader.NamespaceURI is not ("" or XlinkNamespace or XmlNamespace))
            {
                findings.Add("attribute " + reader.Name + " of a foreign namespace");
            }

            if (local.StartsWith("on", StringComparison.OrdinalIgnoreCase) && !(allowEvents && s_events.Contains(local)))
            {
                findings.Add("event attribute " + reader.Name + " on " + name);
            }

            // Free text and the code of an opt-in handler are inert or the author's own; every other value is read as a browser reads it.
            if (local is "aria-label" or "lang" || local.StartsWith("data-", StringComparison.Ordinal) || local.StartsWith("on", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string plain = Normalize(value);
            string decoded = Normalize(DecodeNumericReferences(value));
            bool isUrl = local is "href" or "src" or "action" or "formaction" or "to" or "from" or "by" or "values";
            foreach (string candidate in new[] { plain, decoded })
            {
                // A URL has a scheme; any other value must not hold a script URL at all (url(javascript:...) in a style or a presentation attribute).
                bool script = isUrl
                    ? candidate.StartsWith("javascript:", StringComparison.Ordinal) || candidate.StartsWith("vbscript:", StringComparison.Ordinal)
                    : candidate.Contains("javascript:", StringComparison.Ordinal) || candidate.Contains("vbscript:", StringComparison.Ordinal) || candidate.Contains("expression(", StringComparison.Ordinal);
                if (script)
                {
                    findings.Add("script URL in " + reader.Name + " of " + name);
                    break;
                }

                if (isUrl && candidate.StartsWith("data:", StringComparison.Ordinal) && (link || !IsRasterDataUri(candidate)))
                {
                    findings.Add("data URL in " + reader.Name + " of " + name);
                    break;
                }
            }
        }

        _ = reader.MoveToElement();
    }

    // The URL as a browser reads it before it looks for the scheme: ignorable characters out, letters lower case.
    private static string Normalize(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            if (c <= ' ' || (c >= '\u007F' && c <= '\u009F') || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            {
                continue;
            }

            _ = text.Append(char.ToLowerInvariant(c));
        }

        return text.ToString();
    }

    // A second level of decoding, for a consumer that decodes an attribute value once more.
    private static string DecodeNumericReferences(string value)
    {
        return NumericReference().Replace(value, static match =>
        {
            int number = match.Groups[1].Success
                ? int.Parse(match.Groups[1].Value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
                : int.Parse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            return number is > 0 and <= 0x10FFFF && number is not (>= 0xD800 and <= 0xDFFF) ? char.ConvertFromUtf32(number) : string.Empty;
        });
    }

    // An image that cannot hold script: the raster types, which SVG pictures are rendered to; svg+xml is a document and html is a page.
    private static bool IsRasterDataUri(string normalized)
    {
        return normalized.StartsWith("data:image/png", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/jpeg", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/gif", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/webp", StringComparison.Ordinal)
            || normalized.StartsWith("data:image/avif", StringComparison.Ordinal);
    }
}
