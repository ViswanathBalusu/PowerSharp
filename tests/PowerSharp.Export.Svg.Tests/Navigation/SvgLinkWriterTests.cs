// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Navigation;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Navigation;

/// <summary>
/// Tests of the link elements (T29.10.01, FR-SVG-080, FR-SVG-081, SR-SVG-005): the <c>&lt;a&gt;</c> around an invisible copy of the region, the profile's spelling of the
/// reference, the drop of <c>javascript:</c>, <c>vbscript:</c> and <c>data:</c> targets however they are spelled, <c>mailto:</c> URIs for e-mail targets, and the percent-encoding of
/// every other URI. The expected markup and the expected encoded URIs are written out from the spec and from RFC 3986 and RFC 3987 (each non-ASCII character as the
/// percent-encoded bytes of its UTF-8 form), not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgLinkWriterTests
{
    private const string Xlink = "http://www.w3.org/1999/xlink";
    private const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"" + Xlink + "\">";
    private const string Close = "</svg>";
    private const string Region = "fill=\"#000\" fill-opacity=\"0\" pointer-events=\"all\" />";
    private const string Ref = "slide:1/shape:2";

    private static readonly string[] s_forbidden =
    [
        "javascript:alert(1)",
        "JAVASCRIPT:alert(1)",
        "JaVaScRiPt:alert(1)",
        "  javascript:alert(1)",
        "\tjavascript:alert(1)",
        "\n\r javascript:alert(1)",
        "\u0001\u0002javascript:alert(1)",
        "java\tscript:alert(1)",
        "java\nscript:alert(1)",
        "java\rscript:alert(1)",
        "java\0script:alert(1)",
        "java script:alert(1)",
        "j a v a s c r i p t:alert(1)",
        "java\u200Bscript:alert(1)",
        "java\u00ADscript:alert(1)",
        "java\u0085script:alert(1)",
        "javascript :alert(1)",
        "javascript\t:alert(1)",
        "javascript:",
        "vbscript:msgbox(1)",
        "VBScript:msgbox(1)",
        "vb\tscript:msgbox(1)",
        "data:text/html,<script>alert(1)</script>",
        "DATA:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==",
        "data:image/png;base64,AAAA",
        "da\tta:text/plain,x",
        "&#106;avascript:alert(1)",
        "&#x6A;avascript:alert(1)",
        "&#X6a;avascript:alert(1)",
        "&#0000106avascript:alert(1)",
        "java&Tab;script:alert(1)",
        "java&NewLine;script:alert(1)",
        "javascript&colon;alert(1)",
        "&amp;#106;avascript:alert(1)",
        "&#x26;#x6A;avascript:alert(1)",
        "&#118;bscript:msgbox(1)",
        "&#100;ata:text/html,x",
    ];

    private static readonly string?[] s_noAddress = [null, string.Empty, "  ", "mailto:", "MAILTO:  "];

    private static readonly string?[] s_noUri = [null, string.Empty, "   ", "\t\r\n", "\u0001\u0002"];

    private static readonly string[] s_twoTargets = ["a.svg", "b.svg"];

    private static readonly SvgProfile[] s_profiles = [SvgProfile.Svg11, SvgProfile.Svg2];

    private static readonly (string Uri, string Href)[] s_allowed =
    [
        ("https://example.com/a", "https://example.com/a"),
        ("  https://example.com/a  \t", "https://example.com/a"),
        ("HTTP://Example.com/A", "HTTP://Example.com/A"),
        ("http://example.com/a b", "http://example.com/a%20b"),
        ("http://example.com/\u00FC", "http://example.com/%C3%BC"),
        ("http://example.com/\u20AC", "http://example.com/%E2%82%AC"),
        ("http://example.com/\U0001F600", "http://example.com/%F0%9F%98%80"),
        ("x\uD800y", "x%EF%BF%BDy"),
        ("x\uDC00y", "x%EF%BF%BDy"),
        ("x\uD800", "x%EF%BF%BD"),
        ("http://example.com/%41%7e", "http://example.com/%41%7e"),
        ("http://example.com/100%", "http://example.com/100%25"),
        ("http://example.com/%zz", "http://example.com/%25zz"),
        ("http://example.com/%4", "http://example.com/%254"),
        ("http://e.com/\"<>\\^`{|}", "http://e.com/%22%3C%3E%5C%5E%60%7B%7C%7D"),
        ("http://e.com/a\tb\nc\rd\u0001e\u007Ff", "http://e.com/a%09b%0Ac%0Dd%01e%7Ff"),
        ("http://e.com/?a=1&b=2#frag", "http://e.com/?a=1&b=2#frag"),
        ("http://[::1]:8080/(x)*+,;='!$", "http://[::1]:8080/(x)*+,;='!$"),
        ("http://e.com/-._~", "http://e.com/-._~"),
        ("mailto:ann@example.com?subject=Hi%20there", "mailto:ann@example.com?subject=Hi%20there"),
        ("tel:+15551234", "tel:+15551234"),
        ("file:///c:/decks/a.pptx", "file:///c:/decks/a.pptx"),
        ("ftp://example.com/f", "ftp://example.com/f"),
        ("#slide-2", "#slide-2"),
        ("slide-2.svg", "slide-2.svg"),
        ("../deck/slide-2.svg", "../deck/slide-2.svg"),
        ("//cdn.example.com/x", "//cdn.example.com/x"),
        ("javascript.html", "javascript.html"),
        ("javascripts:alert(1)", "javascripts:alert(1)"),
        ("x-javascript:foo", "x-javascript:foo"),
        ("1javascript:x", "1javascript:x"),
        ("/javascript:alert(1)", "/javascript:alert(1)"),
        ("?javascript:alert(1)", "?javascript:alert(1)"),
        ("#javascript:alert(1)", "#javascript:alert(1)"),
        ("http://e.com/javascript:alert(1)", "http://e.com/javascript:alert(1)"),
        ("foo:javascript:alert(1)", "foo:javascript:alert(1)"),
        ("a\tb.svg", "a%09b.svg"),
        ("&nbsp;javascript:x", "&nbsp;javascript:x"),
        ("a&b", "a&b"),
    ];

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

    private static Path Triangle()
    {
        return new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).LineTo(new Vector2(5f, 8f)).Close().ToPath();
    }

    private static (SvgPageBuffer Body, SvgGroupWriter Groups, SvgLinkWriter Links) Create(SvgProfile profile = SvgProfile.Svg11, DiagnosticsReporter? diagnostics = null)
    {
        var body = new SvgPageBuffer();
        var groups = new SvgGroupWriter(body, new SvgDefinitions());
        return (body, groups, new SvgLinkWriter(body, groups, profile, diagnostics));
    }

    // The body between <svg> and </svg>; the root declares the XLink namespace as the root writer does for Svg11.
    private static string Inner(SvgPageBuffer body)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg").Attribute("xmlns:xlink", Xlink);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        string svg = text.ToString();
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        Assert.EndsWith(Close, svg);
        return svg[Open.Length..^Close.Length];
    }

    // ------------------------------------------------------------------ the element (FR-SVG-080)

    // The region has no text, so without a name a screen reader has nothing to say about the link (TR-SVG-006).
    [TestMethod]
    [Requirement("TR-SVG-006")]
    [DataRow("Opens the \"report\"", "Opens the &quot;report&quot;")]
    [DataRow(null, "https://example.com/a")]
    [DataRow("  ", "https://example.com/a")]
    public void AnAccessibleLink_IsNamedAfterItsTipOrItsTarget(string? tip, string expected)
    {
        var body = new SvgPageBuffer();
        var links = new SvgLinkWriter(body, new SvgGroupWriter(body, new SvgDefinitions()), SvgProfile.Svg2, writesNames: true);

        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "https://example.com/a", null, tip));
        Assert.IsTrue(links.WriteEmail(Rectangle(0f, 0f, 4f, 2f), "a@example.com", "Hello", tip));

        string markup = Inner(body);
        StringAssert.Contains(markup, "<a href=\"https://example.com/a\" aria-label=\"" + expected + "\">", StringComparison.Ordinal);
        StringAssert.Contains(markup, "<a href=\"mailto:a@example.com?subject=Hello\" aria-label=\"" + (string.IsNullOrWhiteSpace(tip) ? "a@example.com" : expected) + "\">", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("TR-SVG-006")]
    public void AnAccessibleLink_Svg11_SaysThatItIsALink()
    {
        var body = new SvgPageBuffer();
        var links = new SvgLinkWriter(body, new SvgGroupWriter(body, new SvgDefinitions()), SvgProfile.Svg11, writesNames: true);

        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "slide-2.svg", null, "Next"));

        StringAssert.StartsWith(Inner(body), "<a xlink:href=\"slide-2.svg\" role=\"link\" aria-label=\"Next\">", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    [Requirement("SR-SVG-005")]
    public void ALink_Svg11_IsAnAnchorWithXlinkHref_AroundAnInvisiblePointerActiveRect()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create();

        bool written = links.WriteUri(Rectangle(10f, 20f, 110f, 70f), "https://example.com/a");

        Assert.IsTrue(written);
        Assert.AreEqual(
            "<a xlink:href=\"https://example.com/a\"><rect x=\"10\" y=\"20\" width=\"100\" height=\"50\" " + Region + "</a>",
            Inner(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    public void ALink_Svg2_IsWrittenWithHref_NotXlinkHref()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create(SvgProfile.Svg2);

        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "slide-2.svg"));

        Assert.AreEqual("<a href=\"slide-2.svg\"><rect x=\"0\" y=\"0\" width=\"4\" height=\"2\" " + Region + "</a>", Inner(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    public void ALink_WithANonRectangularRegion_CopiesThePathData()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create();

        Assert.IsTrue(links.WriteUri(Triangle(), "https://example.com/"));

        Assert.AreEqual("<a xlink:href=\"https://example.com/\"><path d=\"M0 0L10 0L5 8Z\" " + Region + "</a>", Inner(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    [Requirement("FR-SVG-022")]
    public void ALink_IsWrittenInsideThePendingTransformGroup()
    {
        (SvgPageBuffer body, SvgGroupWriter groups, SvgLinkWriter links) = Create();

        groups.PushTransform(Matrix3x2.CreateTranslation(5f, 6f));
        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "#top"));
        groups.PopTransform();

        Assert.AreEqual(
            "<g transform=\"matrix(1 0 0 1 5 6)\"><a xlink:href=\"#top\"><rect x=\"0\" y=\"0\" width=\"4\" height=\"2\" " + Region + "</a></g>",
            Inner(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    public void ALink_WithoutAnyGeometry_WritesNothing()
    {
        (SvgPageBuffer body, SvgGroupWriter groups, SvgLinkWriter links) = Create();

        groups.PushTransform(Matrix3x2.CreateTranslation(5f, 6f));
        bool written = links.WriteUri(new PathBuilder().ToPath(), "https://example.com/");
        groups.PopTransform();

        Assert.IsFalse(written);
        Assert.AreEqual(string.Empty, Inner(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    public void Links_FollowEachOtherInTheOrderTheyAreWritten()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create(SvgProfile.Svg2);

        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 1f, 1f), "a.svg"));
        Assert.IsTrue(links.WriteUri(Rectangle(2f, 2f, 3f, 3f), "b.svg"));

        string[] targets = [.. XDocument.Parse("<r>" + Inner(body) + "</r>").Root!.Elements().Select(static a => (string)a.Attribute("href")!)];
        CollectionAssert.AreEqual(s_twoTargets, targets);
    }

    [TestMethod]
    [Requirement("FR-SVG-080")]
    public void TheWrittenLink_IsWellFormed_AndTheHrefIsInTheXlinkNamespace()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create();
        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "http://e.com/?a=1&b=2"));

        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg").Attribute("xmlns:xlink", Xlink);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        XElement anchor = XDocument.Parse(text.ToString()).Root!.Elements().Single();
        Assert.AreEqual("a", anchor.Name.LocalName);
        Assert.AreEqual("http://e.com/?a=1&b=2", (string?)anchor.Attribute(XNamespace.Get(Xlink) + "href"));
        Assert.Contains("xlink:href=\"http://e.com/?a=1&amp;b=2\"", text.ToString());
    }

    // ------------------------------------------------------------------ forbidden schemes (FR-SVG-081)

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void CheckUri_DropsJavascriptVbscriptAndDataInEverySpelling()
    {
        foreach (string uri in s_forbidden)
        {
            SvgLinkVerdict verdict = SvgLinkWriter.CheckUri(uri, out string? href);

            Assert.AreEqual(SvgLinkVerdict.ForbiddenScheme, verdict, "forbidden: " + uri.Replace("\0", "\\0", StringComparison.Ordinal));
            Assert.IsNull(href);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AForbiddenLink_WritesNothing_AndReportsPS2907OnceWithTheRefAndNotTheUri()
    {
        var sink = new CollectingDiagnosticsSink();
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create(diagnostics: new DiagnosticsReporter(sink));

        bool written = links.WriteUri(Rectangle(0f, 0f, 4f, 2f), " JavaScript:alert(document.cookie)", Ref);

        Assert.IsFalse(written);
        Assert.AreEqual(string.Empty, Inner(body));
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS2907", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual(Ref, sink.Diagnostics[0].ElementRef);
        Assert.DoesNotContain("cookie", sink.Diagnostics[0].Message);
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AForbiddenLink_IsDroppedInEveryProfile_AndWithoutAReporter()
    {
        foreach (SvgProfile profile in s_profiles)
        {
            (SvgPageBuffer body, _, SvgLinkWriter links) = Create(profile);

            Assert.IsFalse(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "vbscript:msgbox(1)"));
            Assert.AreEqual(string.Empty, Inner(body));
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AForbiddenLink_WithAnEmptyRegion_IsStillReported()
    {
        var sink = new CollectingDiagnosticsSink();
        (_, _, SvgLinkWriter links) = Create(diagnostics: new DiagnosticsReporter(sink));

        Assert.IsFalse(links.WriteUri(new PathBuilder().ToPath(), "javascript:void(0)", Ref));

        Assert.HasCount(1, sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AbsentTargets_AreNotLinks_AndAreNotReported()
    {
        var sink = new CollectingDiagnosticsSink();
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create(diagnostics: new DiagnosticsReporter(sink));

        foreach (string? uri in s_noUri)
        {
            Assert.IsFalse(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), uri, Ref));
            Assert.AreEqual(SvgLinkVerdict.Empty, SvgLinkWriter.CheckUri(uri, out string? href));
            Assert.IsNull(href);
        }

        Assert.AreEqual(string.Empty, Inner(body));
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ------------------------------------------------------------------ other URIs are encoded (FR-SVG-081)

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void CheckUri_AllowsEveryOtherUri_PercentEncodedAsRfc3986And3987Say()
    {
        foreach ((string uri, string expected) in s_allowed)
        {
            SvgLinkVerdict verdict = SvgLinkWriter.CheckUri(uri, out string? href);

            Assert.AreEqual(SvgLinkVerdict.Allowed, verdict, "allowed: " + uri);
            Assert.AreEqual(expected, href, "encoded: " + uri);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AnEncodedUri_IsNotEncodedAgain()
    {
        foreach ((string uri, _) in s_allowed)
        {
            _ = SvgLinkWriter.CheckUri(uri, out string? once);
            SvgLinkVerdict verdict = SvgLinkWriter.CheckUri(once, out string? twice);

            Assert.AreEqual(SvgLinkVerdict.Allowed, verdict);
            Assert.AreEqual(once, twice, "twice: " + uri);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    [Requirement("FR-SVG-019")]
    public void ATargetThatTriesToLeaveTheAttribute_StaysInsideIt()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create();

        Assert.IsTrue(links.WriteUri(Rectangle(0f, 0f, 4f, 2f), "http://e.com/\" onload=\"alert(1)\"><script>"));

        string svg = Inner(body);
        Assert.Contains("xlink:href=\"http://e.com/%22%20onload=%22alert(1)%22%3E%3Cscript%3E\"", svg);
        Assert.DoesNotContain("<script", svg);
        Assert.DoesNotContain("onload=\"", svg);
    }

    // ------------------------------------------------------------------ e-mail targets (FR-SVG-081)

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AnEmailTarget_BecomesAMailtoUri()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create(SvgProfile.Svg2);

        Assert.IsTrue(links.WriteEmail(Rectangle(0f, 0f, 4f, 2f), "bob@example.com", null));

        Assert.AreEqual("<a href=\"mailto:bob@example.com\"><rect x=\"0\" y=\"0\" width=\"4\" height=\"2\" " + Region + "</a>", Inner(body));
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void CreateMailto_EncodesTheSubjectAndTheCharactersThatMeanSomethingInTheAddress()
    {
        Assert.AreEqual("mailto:bob@example.com", SvgLinkWriter.CreateMailto("bob@example.com", string.Empty));
        Assert.AreEqual("mailto:bob@example.com", SvgLinkWriter.CreateMailto("  bob@example.com \t", null));
        Assert.AreEqual("mailto:bob@example.com", SvgLinkWriter.CreateMailto("MAILTO:bob@example.com", null));
        Assert.AreEqual("mailto:bob@example.com", SvgLinkWriter.CreateMailto("mailto: bob@example.com", null));
        Assert.AreEqual("mailto:o'brien+tag@example.com", SvgLinkWriter.CreateMailto("o'brien+tag@example.com", null));
        Assert.AreEqual("mailto:a@example.com,b@example.com", SvgLinkWriter.CreateMailto("a@example.com,b@example.com", null));
        Assert.AreEqual("mailto:bob@example.com?subject=Q3%20review%20%26%20plan%3F", SvgLinkWriter.CreateMailto("bob@example.com", "Q3 review & plan?"));
        Assert.AreEqual("mailto:bob@example.com?subject=Gr%C3%BC%C3%9Fe-_.~", SvgLinkWriter.CreateMailto("bob@example.com", "Gr\u00FC\u00DFe-_.~"));
        Assert.AreEqual("mailto:bob@example.com?subject=100%25%23%3D%2F", SvgLinkWriter.CreateMailto("bob@example.com", "100%#=/"));
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void CreateMailto_DoesNotLetTheAddressOrTheSubjectAddHeaders()
    {
        // ? & # = and white space in an address are encoded, so nothing after the address can become a header field.
        Assert.AreEqual(
            "mailto:bob@example.com%3Fbcc%3Devil@example.com",
            SvgLinkWriter.CreateMailto("bob@example.com?bcc=evil@example.com", null));
        Assert.AreEqual("mailto:a%26b%23c%20d@example.com", SvgLinkWriter.CreateMailto("a&b#c d@example.com", null));

        // Line ends and other controls in a subject become spaces before the encoding, so a subject cannot end its header.
        Assert.AreEqual(
            "mailto:bob@example.com?subject=a%20%20Bcc%3A%20evil%40example.com",
            SvgLinkWriter.CreateMailto("bob@example.com", "a\r\nBcc: evil@example.com"));
        Assert.AreEqual("mailto:bob@example.com?subject=a%20b%20c", SvgLinkWriter.CreateMailto("bob@example.com", "a\u0000b\u007Fc"));
    }

    [TestMethod]
    [Requirement("FR-SVG-081")]
    public void AnEmailTarget_WithoutAnAddress_IsNoLink()
    {
        (SvgPageBuffer body, _, SvgLinkWriter links) = Create();

        foreach (string? address in s_noAddress)
        {
            Assert.IsFalse(links.WriteEmail(Rectangle(0f, 0f, 4f, 2f), address, "subject"));
            Assert.IsNull(SvgLinkWriter.CreateMailto(address, "subject"));
        }

        Assert.AreEqual(string.Empty, Inner(body));
    }

    // ------------------------------------------------------------------ construction

    [TestMethod]
    public void TheConstructor_RefusesNullArguments_AndAnUndefinedProfile()
    {
        var body = new SvgPageBuffer();
        var groups = new SvgGroupWriter(body, new SvgDefinitions());

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgLinkWriter(null!, groups, SvgProfile.Svg11));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgLinkWriter(body, null!, SvgProfile.Svg11));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgLinkWriter(body, groups, (SvgProfile)7));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgLinkWriter(body, groups, SvgProfile.Svg11).WriteUri(null!, "a"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgLinkWriter(body, groups, SvgProfile.Svg11).WriteEmail(null!, "a@b.c", null));
    }
}
