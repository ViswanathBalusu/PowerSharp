// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of the SVG loader (T14.06.01): the secure XML read with internal entities and no resolver, SVGZ, the recognition of elements by
/// local name in the SVG namespace, the dropped content, the <c>href</c> precedence, the identifier map and the limits (FR-IMG-500,
/// FR-IMG-501, FR-IMG-523, FR-IMG-525, FR-IMG-703, FR-IMG-705, TR-IMG-013).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-500")]
[Requirement("FR-IMG-501")]
[Requirement("FR-IMG-523")]
[Requirement("FR-IMG-525")]
[Requirement("TR-IMG-013")]
public sealed class SvgLoaderTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private const string Xlink = "http://www.w3.org/1999/xlink";

    private static SvgDocument Load(string xml, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null, CancellationToken ct = default)
    {
        return Load(Encoding.UTF8.GetBytes(xml), sink, limits, ct);
    }

    private static SvgDocument Load(byte[] data, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null, CancellationToken ct = default)
    {
        var options = new SvgLoadOptions { Diagnostics = sink, Limits = limits ?? ImageLimits.Default };
        return SvgDocument.Load(data, options, ct);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static string[] Names(SvgElement element)
    {
        return [.. element.ChildElements.Select(static child => child.Name)];
    }

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }

    private static string Doc(string body, string rootAttributes = "")
    {
        return $"<svg xmlns=\"{Ns}\" xmlns:xlink=\"{Xlink}\" {rootAttributes}>{body}</svg>";
    }

    // ---- The tree ----

    [TestMethod]
    public void Load_SimpleDocument_BuildsTheElementTreeInDocumentOrder()
    {
        SvgDocument document = Load(Doc("<g id=\"a\" fill=\"red\"><rect x=\"1\" y=\"2\"/><circle r=\"3\"/></g><path d=\"M0 0\"/>", "width=\"10\" viewBox=\"0 0 10 10\""));

        SvgElement root = document.Root;
        Assert.AreEqual("svg", root.Name);
        Assert.AreEqual(1, root.Depth);
        Assert.IsNull(root.Parent);
        Assert.AreEqual("g,path", string.Join(',', Names(root)));
        SvgElement group = root.ChildElements.First();
        Assert.AreEqual(2, group.Depth);
        Assert.AreSame(root, group.Parent);
        Assert.AreEqual("rect,circle", string.Join(',', Names(group)));
        Assert.AreEqual("red", group.GetAttribute("fill"));
        Assert.AreEqual("10", root.GetAttribute("width"));
        Assert.AreEqual("0 0 10 10", root.GetAttribute("viewBox"));
        Assert.IsNull(root.GetAttribute("height"));
        Assert.AreEqual(5, document.ElementCount);
        Assert.IsTrue(document.HadSvgNamespace);
        Assert.IsFalse(document.IsPartial);
        Assert.IsFalse(document.WasCompressed);
    }

    [TestMethod]
    public void Load_NamespaceDeclarationsAndForeignAttributes_AreNotKept()
    {
        string xml = $"<svg xmlns=\"{Ns}\" xmlns:inkscape=\"http://www.inkscape.org/namespaces/inkscape\" inkscape:version=\"1.3\" width=\"4\"><rect inkscape:label=\"x\" height=\"2\"/></svg>";

        SvgDocument document = Load(xml);

        Assert.AreEqual(1, document.Root.Attributes.Length);
        Assert.AreEqual("width", document.Root.Attributes[0].Name);
        SvgElement rect = document.Root.ChildElements.Single();
        Assert.AreEqual(1, rect.Attributes.Length);
        Assert.AreEqual("2", rect.GetAttribute("height"));
    }

    [TestMethod]
    public void Load_XmlAttributes_AreKeptWithTheirPrefix()
    {
        SvgDocument document = Load(Doc("<text xml:space=\"preserve\" xml:lang=\"de\" xml:base=\"http://x/\" xml:other=\"1\">t</text>"));

        SvgElement text = document.Root.ChildElements.Single();
        Assert.AreEqual("preserve", text.GetAttribute("xml:space"));
        Assert.AreEqual("de", text.GetAttribute("xml:lang"));
        Assert.AreEqual("http://x/", text.GetAttribute("xml:base"));
        Assert.AreEqual(3, text.Attributes.Length);
    }

    [TestMethod]
    public void Load_EventAttributes_AreDroppedAndLookalikesKept()
    {
        SvgDocument document = Load(Doc("<g onclick=\"a()\" onload=\"b()\" onbegin=\"c()\" opacity=\"0.5\" orient=\"auto\" offset=\"0\"/>"));

        SvgElement group = document.Root.ChildElements.Single();
        Assert.IsNull(group.GetAttribute("onclick"));
        Assert.IsNull(group.GetAttribute("onload"));
        Assert.IsNull(group.GetAttribute("onbegin"));
        Assert.AreEqual(3, group.Attributes.Length);
        Assert.AreEqual("0.5", group.GetAttribute("opacity"));
    }

    // ---- Namespaces (FR-IMG-501) ----

    [TestMethod]
    public void Load_RootWithoutNamespace_IsAcceptedWithPs1410()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load("<svg width=\"5\"><g><rect/></g></svg>", sink);

        Assert.IsFalse(document.HadSvgNamespace);
        Assert.AreEqual("g", document.Root.ChildElements.Single().Name);
        Assert.AreEqual(3, document.ElementCount);
        Assert.AreEqual("PS1410", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_RootWithoutNamespace_StillAcceptsChildrenThatDeclareTheSvgNamespace()
    {
        SvgDocument document = Load($"<svg><g xmlns=\"{Ns}\"/><rect/></svg>");

        Assert.AreEqual("g,rect", string.Join(',', Names(document.Root)));
    }

    [TestMethod]
    public void Load_ForeignNamespaceElements_AreSkippedWithTheirSubtrees()
    {
        string body = "<rect id=\"before\"/><sodipodi:namedview xmlns:sodipodi=\"http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd\"><rect id=\"inner\"/><g/></sodipodi:namedview>"
            + "<html xmlns=\"http://www.w3.org/1999/xhtml\"><rect id=\"xhtml\"/></html><rect id=\"after\"/>";
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Doc(body), sink);

        Assert.AreEqual("rect,rect", string.Join(',', Names(document.Root)));
        Assert.IsNotNull(document.GetElementById("before"));
        Assert.IsNotNull(document.GetElementById("after"));
        Assert.IsNull(document.GetElementById("inner"));
        Assert.IsNull(document.GetElementById("xhtml"));
        Assert.AreEqual(3, document.ElementCount);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Load_ElementWithoutNamespaceUnderANamespacedRoot_IsForeign()
    {
        SvgDocument document = Load(Doc("<g xmlns=\"\"><rect/></g><rect/>"));

        Assert.AreEqual("rect", string.Join(',', Names(document.Root)));
    }

    [TestMethod]
    public void Load_RootThatIsNotSvg_FailsWithPs1402()
    {
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Load("<html><body/></html>", sink));

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(ImageFormat.Svg, exception.Format);
        CollectionAssert.Contains(Codes(sink), "PS1402");
    }

    [TestMethod]
    public void Load_RootSvgInAnotherNamespace_Fails()
    {
        Assert.ThrowsExactly<ImageDecodeException>(() => Load("<svg xmlns=\"urn:other\"/>"));
    }

    // ---- Dropped content (FR-IMG-523) ----

    [TestMethod]
    public void Load_ScriptsAnimationCursorViewAndFonts_AreDropped()
    {
        string body = "<script>alert(1)</script><rect id=\"kept1\"><animate attributeName=\"x\" to=\"1\"/><set attributeName=\"y\" to=\"2\"/><animateTransform/><animateMotion><mpath href=\"#p\"/></animateMotion><animateColor/></rect>"
            + "<cursor id=\"c\" href=\"x.png\"/><view id=\"v\" viewBox=\"0 0 1 1\"/>"
            + "<defs><font id=\"f\"><font-face font-family=\"F\"/><missing-glyph/><glyph unicode=\"a\" d=\"M0 0\"/><hkern u1=\"a\" u2=\"b\" k=\"1\"/><vkern u1=\"a\" u2=\"b\" k=\"1\"/></font><font-face id=\"ff\"><font-face-src><font-face-uri href=\"x\"><font-face-format string=\"woff\"/></font-face-uri><font-face-name name=\"n\"/></font-face-src></font-face></defs>"
            + "<circle id=\"kept2\"/>";
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Doc(body), sink);

        Assert.AreEqual("rect,defs,circle", string.Join(',', Names(document.Root)));
        Assert.AreEqual(0, document.Root.ChildElements.First().ChildElements.Count());
        Assert.AreEqual(0, document.Root.ChildElements.Skip(1).First().ChildElements.Count());
        Assert.IsNull(document.GetElementById("c"));
        Assert.IsNull(document.GetElementById("v"));
        Assert.IsNull(document.GetElementById("f"));
        Assert.IsNull(document.GetElementById("ff"));
        Assert.AreEqual(4, document.ElementCount);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Load_ForeignObject_IsDroppedWithPs1410Once()
    {
        string body = "<foreignObject width=\"1\" height=\"1\"><div xmlns=\"http://www.w3.org/1999/xhtml\">x</div></foreignObject><rect/><foreignObject/><g><foreignObject/></g>";
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Doc(body), sink);

        Assert.AreEqual("rect,g", string.Join(',', Names(document.Root)));
        Assert.AreEqual(0, document.Root.ChildElements.Last().ChildElements.Count());
        Assert.AreEqual("PS1410", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_MissingNamespaceAndForeignObject_ReportTwoSeparateDiagnostics()
    {
        var sink = new CollectingDiagnosticsSink();

        _ = Load("<svg><foreignObject/></svg>", sink);

        Assert.AreEqual("PS1410,PS1410", string.Join(',', Codes(sink)));
    }

    // ---- href (FR-IMG-525) ----

    [TestMethod]
    public void Load_HrefWithoutNamespace_TakesPrecedenceOverXlinkHref()
    {
        SvgDocument document = Load(Doc("<use xlink:href=\"#a\" href=\"#b\"/><use href=\"#c\" xlink:href=\"#d\"/>"));

        SvgElement[] uses = [.. document.Root.ChildElements];
        Assert.AreEqual("#b", uses[0].GetAttribute("href"));
        Assert.AreEqual("#c", uses[1].GetAttribute("href"));
        Assert.AreEqual(1, uses[0].Attributes.Length);
        Assert.AreEqual(1, uses[1].Attributes.Length);
    }

    [TestMethod]
    public void Load_OnlyXlinkHref_IsStoredAsHref()
    {
        SvgDocument document = Load(Doc("<use xlink:href=\"#a\" x=\"1\"/><image xlink:title=\"t\" xlink:show=\"new\"/>"));

        SvgElement[] elements = [.. document.Root.ChildElements];
        Assert.AreEqual("#a", elements[0].GetAttribute("href"));
        Assert.AreEqual("1", elements[0].GetAttribute("x"));
        Assert.AreEqual(0, elements[1].Attributes.Length);
    }

    [TestMethod]
    public void Load_XlinkHrefOnAnElementWhoseXlinkPrefixIsBoundElsewhere_IsRecognizedByNamespace()
    {
        string xml = $"<svg xmlns=\"{Ns}\" xmlns:l=\"{Xlink}\"><use l:href=\"#a\"/></svg>";

        SvgDocument document = Load(xml);

        Assert.AreEqual("#a", document.Root.ChildElements.Single().GetAttribute("href"));
    }

    // ---- Identifiers ----

    [TestMethod]
    public void Load_DuplicateIds_FirstOccurrenceWins()
    {
        SvgDocument document = Load(Doc("<g id=\"x\" data-n=\"1\"/><g><rect id=\"x\" data-n=\"2\"/></g><rect id=\"y\"/><rect id=\"\"/>"));

        Assert.AreEqual("1", document.GetElementById("x")?.GetAttribute("data-n"));
        Assert.AreEqual("rect", document.GetElementById("y")?.Name);
        Assert.IsNull(document.GetElementById("z"));
        Assert.IsNull(document.GetElementById(string.Empty));
    }

    // ---- Text ----

    [TestMethod]
    public void Load_TextContent_KeepsRunsInOrderAndWhitespaceInsideText()
    {
        SvgDocument document = Load(Doc("<text>a <tspan> b </tspan> c</text>"));

        SvgElement text = document.Root.ChildElements.Single();
        Assert.AreEqual(3, text.Nodes.Count);
        Assert.AreEqual("a ", ((SvgText)text.Nodes[0]).Data);
        Assert.AreEqual("tspan", ((SvgElement)text.Nodes[1]).Name);
        Assert.AreEqual(" b ", ((SvgElement)text.Nodes[1]).TextContent);
        Assert.AreEqual(" c", ((SvgText)text.Nodes[2]).Data);
        Assert.AreSame(text, text.Nodes[0].Parent);
        Assert.IsTrue(((SvgElement)text.Nodes[1]).IsInTextContent);
    }

    [TestMethod]
    public void Load_WhitespaceBetweenElementsOutsideText_IsDropped()
    {
        SvgDocument document = Load(Doc("\n  <g>\n    <rect/>\n  </g>\n  <text> </text>\n"));

        SvgElement group = document.Root.ChildElements.First();
        Assert.AreEqual(1, group.Nodes.Count);
        Assert.AreEqual(2, document.Root.Nodes.Count);
        Assert.AreEqual(" ", document.Root.ChildElements.Last().TextContent);
    }

    [TestMethod]
    public void Load_StyleContentWithCdataAndEntities_IsOneRunOfText()
    {
        SvgDocument document = Load(Doc("<style type=\"text/css\">.a { fill: red } <![CDATA[ .b > .c { fill: blue } ]]> &amp;</style><desc>d &lt; e</desc>"));

        SvgElement[] elements = [.. document.Root.ChildElements];
        Assert.AreEqual(".a { fill: red }  .b > .c { fill: blue }  &", elements[0].TextContent);
        Assert.AreEqual(1, elements[0].Nodes.Count);
        Assert.AreEqual("d < e", elements[1].TextContent);
    }

    // ---- Encodings ----

    [TestMethod]
    public void Load_Utf16WithByteOrderMark_IsRead()
    {
        byte[] data = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Doc("<text>ä€</text>"))];

        SvgDocument document = Load(data);

        Assert.AreEqual("ä€", document.Root.ChildElements.Single().TextContent);
    }

    [TestMethod]
    public void Load_DeclaredLatin1_IsRead()
    {
        byte[] data = [.. Encoding.ASCII.GetBytes($"<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><svg xmlns=\"{Ns}\"><text>"), 0xE4, .. Encoding.ASCII.GetBytes("</text></svg>")];

        SvgDocument document = Load(data);

        Assert.AreEqual("ä", document.Root.ChildElements.Single().TextContent);
    }

    [TestMethod]
    public void Load_Utf8ByteOrderMark_IsRead()
    {
        byte[] data = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Doc("<rect/>"))];

        SvgDocument document = Load(data);

        Assert.AreEqual("rect", document.Root.ChildElements.Single().Name);
    }

    // ---- Entities (FR-IMG-500) ----

    [TestMethod]
    public void Load_IllustratorStyleInternalEntities_AreExpanded()
    {
        string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <!-- Generator: Adobe Illustrator 27.0.0, SVG Export Plug-In . SVG Version: 6.00 Build 0)  -->
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [
                <!ENTITY ns_extend "http://ns.adobe.com/Extensibility/1.0/">
                <!ENTITY ns_ai "http://ns.adobe.com/AdobeIllustrator/10.0/">
                <!ENTITY ns_graphs "http://ns.adobe.com/Graphs/1.0/">
                <!ENTITY ns_vars "http://ns.adobe.com/Variables/1.0/">
                <!ENTITY ns_imrep "http://ns.adobe.com/ImageReplacement/1.0/">
                <!ENTITY ns_sfw "http://ns.adobe.com/SaveForWeb/1.0/">
                <!ENTITY ns_custom "http://ns.adobe.com/GenericCustomNamespace/1.0/">
                <!ENTITY ns_adobe_xpath "http://ns.adobe.com/XPath/1.0/">
                <!ENTITY ns_svg "http://www.w3.org/2000/svg">
                <!ENTITY ns_xlink "http://www.w3.org/1999/xlink">
                <!ENTITY label "Layer &amp; more">
            ]>
            <svg version="1.1" id="Layer_1" xmlns:x="&ns_extend;" xmlns:i="&ns_ai;" xmlns:graph="&ns_graphs;"
                 xmlns="&ns_svg;" xmlns:xlink="&ns_xlink;" x="0px" y="0px" viewBox="0 0 100 100">
                <switch>
                    <foreignObject requiredExtensions="&ns_ai;" x="0" y="0" width="1" height="1"><i:pgfRef xlink:href="#adobe_illustrator_pgf"/></foreignObject>
                    <g i:extraneous="self"><rect id="r" width="10" height="10" data-label="&label;"/></g>
                </switch>
            </svg>
            """;
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(xml, sink);

        Assert.IsTrue(document.HadSvgNamespace);
        Assert.AreEqual("0 0 100 100", document.Root.GetAttribute("viewBox"));
        Assert.AreEqual("Layer & more", document.GetElementById("r")?.GetAttribute("data-label"));
        SvgElement switchElement = document.Root.ChildElements.Single();
        Assert.AreEqual("switch", switchElement.Name);
        Assert.AreEqual("g", string.Join(',', Names(switchElement)));
        Assert.AreEqual("PS1410", string.Join(',', Codes(sink)));
        Assert.IsFalse(document.IsPartial);
    }

    [TestMethod]
    public void Load_EntityInTextAndAttribute_ExpandsWithinTheLimit()
    {
        string xml = $"<!DOCTYPE svg [<!ENTITY a \"abc\"><!ENTITY b \"&a;&a;\">]><svg xmlns=\"{Ns}\" data-x=\"&b;\"><text>&b;!</text></svg>";

        SvgDocument document = Load(xml);

        Assert.AreEqual("abcabc", document.Root.GetAttribute("data-x"));
        Assert.AreEqual("abcabc!", document.Root.ChildElements.Single().TextContent);
    }

    private static string BillionLaughs(string root)
    {
        var builder = new StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY e0 \"lollollollollollollollollollol\">");
        for (int level = 1; level <= 9; level++)
        {
            builder.Append("<!ENTITY e").Append(level).Append(" \"");
            for (int i = 0; i < 10; i++)
            {
                builder.Append("&e").Append(level - 1).Append(';');
            }

            builder.Append("\">");
        }

        builder.Append("]>").Append(root);
        return builder.ToString();
    }

    [TestMethod]
    public void Load_EntityBombInContent_StopsAtTheLimitKeepingTheTreeSoFarWithPs1416()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = BillionLaughs($"<svg xmlns=\"{Ns}\"><rect id=\"first\"/><text>&e9;</text><rect id=\"never\"/></svg>");

        SvgDocument document = Load(xml, sink);

        Assert.IsTrue(document.IsPartial);
        Assert.IsNotNull(document.GetElementById("first"));
        Assert.IsNull(document.GetElementById("never"));
        CollectionAssert.Contains(Codes(sink), "PS1416");
        Assert.DoesNotContain("PS1402", Codes(sink));
    }

    [TestMethod]
    public void Load_EntityBombInContent_WithStrictLimitsFailsNamingTheLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = BillionLaughs($"<svg xmlns=\"{Ns}\"><text>&e9;</text></svg>");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Load(xml, sink, new ImageLimits { Action = LimitAction.Fail }));

        Assert.AreEqual("MaxSvgEntityCharacters", exception.LimitId.Name);
        Assert.AreEqual(1_000_000L, exception.ConfiguredValue);
        string[] codes = Codes(sink);
        Assert.IsLessThan(Array.IndexOf(codes, "PS0511"), Array.IndexOf(codes, "PS1416"));
    }

    [TestMethod]
    public void Load_EntityBombInTheRootStartTag_FailsWhateverTheAction()
    {
        string xml = BillionLaughs($"<svg xmlns=\"{Ns}\" data-x=\"&e9;\"/>");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Load(xml));

        Assert.AreEqual("MaxSvgEntityCharacters", exception.LimitId.Name);
    }

    [TestMethod]
    public void Load_EntityLimitLowered_IsHonoured()
    {
        string xml = $"<!DOCTYPE svg [<!ENTITY a \"0123456789\">]><svg xmlns=\"{Ns}\"><text>&a;&a;</text></svg>";
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(xml, sink, new ImageLimits { MaxEntityCharacters = 15 });

        Assert.IsTrue(document.IsPartial);
        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    [TestMethod]
    public void Load_ExternalEntitiesAndDtd_AreNeverFetched()
    {
        using var directory = new TestTempDirectory();
        string marker = "SECRET-" + Guid.NewGuid().ToString("N");
        string secretFile = directory.WriteAllText("secret.txt", marker);
        var secretUri = new Uri(secretFile);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string xml = $"""
            <?xml version="1.0"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://127.0.0.1:{port}/svg11.dtd" [
                <!ENTITY local SYSTEM "{secretUri.AbsoluteUri}">
                <!ENTITY remote SYSTEM "http://127.0.0.1:{port}/entity.txt">
                <!ENTITY % param SYSTEM "http://127.0.0.1:{port}/param.dtd">
                %param;
            ]>
            <svg xmlns="{Ns}"><rect id="before"/><text>&local;</text><text>&remote;</text><rect id="after"/></svg>
            """;

        SvgDocument document = Load(xml);

        Assert.IsFalse(listener.Pending(), "The parser must not connect to a server.");
        Assert.IsNotNull(document.GetElementById("before"));
        string everything = string.Concat(AllText(document.Root));
        Assert.DoesNotContain(marker, everything);
    }

    private static IEnumerable<string> AllText(SvgElement element)
    {
        foreach (SvgNode node in element.Nodes)
        {
            if (node is SvgText text)
            {
                yield return text.Data;
            }
            else if (node is SvgElement child)
            {
                foreach (string value in AllText(child))
                {
                    yield return value;
                }
            }
        }
    }

    [TestMethod]
    public void Load_ExternalDtdSubsetAlone_LoadsWithoutFetchingIt()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        string xml = $"<!DOCTYPE svg SYSTEM \"http://127.0.0.1:{port}/x.dtd\"><svg xmlns=\"{Ns}\"><rect/></svg>";

        SvgDocument document = Load(xml);

        Assert.IsFalse(listener.Pending());
        Assert.AreEqual(2, document.ElementCount);
    }

    // ---- SVGZ ----

    [TestMethod]
    public void Load_Svgz_InflatesToTheSameTree()
    {
        string xml = Doc("<g id=\"a\"><rect/><text>hello</text></g>");

        SvgDocument plain = Load(xml);
        SvgDocument compressed = Load(Gzip(Encoding.UTF8.GetBytes(xml)));

        Assert.IsTrue(compressed.WasCompressed);
        Assert.IsFalse(plain.WasCompressed);
        Assert.AreEqual(plain.ElementCount, compressed.ElementCount);
        Assert.AreEqual("hello", compressed.GetElementById("a")?.ChildElements.Last().TextContent);
    }

    [TestMethod]
    public void Load_SvgzOfSeveralMembers_ReadsAllOfThem()
    {
        byte[] first = Gzip(Encoding.UTF8.GetBytes($"<svg xmlns=\"{Ns}\"><rect id=\"a\"/>"));
        byte[] second = Gzip(Encoding.UTF8.GetBytes("<rect id=\"b\"/></svg>"));

        SvgDocument document = Load([.. first, .. second]);

        Assert.IsNotNull(document.GetElementById("b"));
    }

    [TestMethod]
    public void Load_TruncatedSvgz_KeepsWhatWasInflatedWithPs1402()
    {
        var builder = new StringBuilder($"<svg xmlns=\"{Ns}\">");
        var random = new Random(7);
        for (int i = 0; i < 4000; i++)
        {
            builder.Append("<rect id=\"r").Append(i).Append("\" x=\"").Append(random.Next()).Append("\"/>");
        }

        builder.Append("</svg>");
        byte[] compressed = Gzip(Encoding.UTF8.GetBytes(builder.ToString()));
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(compressed[..(compressed.Length / 2)], sink);

        Assert.IsTrue(document.IsPartial);
        Assert.IsGreaterThan(10, document.ElementCount);
        Assert.IsLessThan(4001, document.ElementCount);
        CollectionAssert.Contains(Codes(sink), "PS1402");
    }

    [TestMethod]
    public void Load_SvgzWithoutAnyData_FailsWithPs1402()
    {
        byte[] header = [0x1F, 0x8B, 0x08, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0xFF, 0xFF, 0xFF];

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Load(header));

        Assert.AreEqual("PS1402", exception.Code.Value);
    }

    [TestMethod]
    public void Load_SvgzBomb_StopsAtTheCompressionRatio()
    {
        byte[] bomb = Gzip(new byte[64 * 1024 * 1024]);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Load(bomb));

        Assert.AreEqual(LimitIds.MaxCompressionRatio, exception.LimitId);
    }

    [TestMethod]
    public void Load_SvgzBeyondTheDocumentSizeLimit_StopsAtThatLimit()
    {
        string xml = Doc(string.Concat(Enumerable.Repeat("<rect id=\"a\" x=\"1\"/>", 200)));
        byte[] compressed = Gzip(Encoding.UTF8.GetBytes(xml));
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = 1000 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SvgLoader.Load(compressed, new SvgLoadOptions { Diagnostics = sink }, limits, CancellationToken.None));

        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        Assert.AreEqual(1000L, exception.ConfiguredValue);
    }

    // ---- Limits (FR-IMG-703, TR-IMG-013) ----

    [TestMethod]
    public void Load_PlainDocumentBeyondTheDocumentSizeLimit_IsRefusedWithPs1416ThenPs0511()
    {
        string xml = Doc(string.Concat(Enumerable.Repeat("<rect/>", 400)));
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = 1000 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SvgLoader.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions { Diagnostics = sink }, limits, CancellationToken.None));

        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        string[] codes = Codes(sink);
        Assert.IsLessThan(Array.IndexOf(codes, "PS0511"), Array.IndexOf(codes, "PS1416"));
    }

    [TestMethod]
    public void Load_InputBeyondTheInputLimit_IsRefused()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxInputBytes = 10 };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => SvgLoader.Load(Encoding.UTF8.GetBytes(Doc("<rect/>")), new SvgLoadOptions(), limits, CancellationToken.None));

        Assert.AreEqual(LimitIds.MaxInputBytes, exception.LimitId);
    }

    private static string Nest(int levels)
    {
        var builder = new StringBuilder($"<svg xmlns=\"{Ns}\">");
        for (int i = 1; i < levels; i++)
        {
            builder.Append("<g>");
        }

        builder.Append("<rect/>");
        for (int i = 1; i < levels; i++)
        {
            builder.Append("</g>");
        }

        builder.Append("</svg>");
        return builder.ToString();
    }

    [TestMethod]
    public void Load_NestingAtTheDepthLimit_IsKept()
    {
        SvgDocument document = Load(Nest(100), limits: new ImageLimits { MaxSvgDepth = 101 });

        int depth = 1;
        for (SvgElement element = document.Root; element.ChildElements.FirstOrDefault() is { } child; element = child)
        {
            depth = child.Depth;
        }

        Assert.AreEqual(101, depth);
        Assert.IsFalse(document.IsPartial);
    }

    [TestMethod]
    public void Load_NestingBeyondTheDepthLimit_DropsTheDeepSubtreeWithPs1416()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Nest(300), sink);

        int depth = 1;
        for (SvgElement element = document.Root; element.ChildElements.FirstOrDefault() is { } child; element = child)
        {
            depth = child.Depth;
        }

        Assert.AreEqual(256, depth);
        Assert.IsTrue(document.IsPartial);
        Assert.AreEqual("PS1416", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_NestingBeyondTheDepthLimit_WithStrictLimitsFailsNamingTheLimit()
    {
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Load(Nest(300), limits: new ImageLimits { Action = LimitAction.Fail }));

        Assert.AreEqual("MaxSvgDepth", exception.LimitId.Name);
        Assert.AreEqual(256L, exception.ConfiguredValue);
        Assert.AreEqual(257L, exception.ObservedValue);
    }

    [TestMethod]
    public void Load_HundredThousandNestedElements_DoNotExhaustTheStack()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Nest(100_000), sink);

        Assert.AreEqual(256, document.ElementCount);
        Assert.AreEqual("PS1416", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_MoreElementsThanTheLimit_KeepsTheFirstOnesWithPs1416()
    {
        var sink = new CollectingDiagnosticsSink();
        string xml = Doc(string.Concat(Enumerable.Range(0, 50).Select(static i => $"<rect id=\"r{i}\"/>")));

        SvgDocument document = Load(xml, sink, new ImageLimits { MaxSvgElements = 10 });

        Assert.AreEqual(10, document.ElementCount);
        Assert.IsTrue(document.IsPartial);
        Assert.IsNotNull(document.GetElementById("r8"));
        Assert.IsNull(document.GetElementById("r9"));
        Assert.AreEqual("PS1416", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_MoreElementsThanTheLimit_WithStrictLimitsFailsNamingTheLimit()
    {
        string xml = Doc(string.Concat(Enumerable.Repeat("<rect/>", 50)));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Load(xml, limits: new ImageLimits { MaxSvgElements = 10, Action = LimitAction.Fail }));

        Assert.AreEqual(LimitIds.MaxSvgElements, exception.LimitId);
        Assert.AreEqual(10L, exception.ConfiguredValue);
        Assert.AreEqual(11L, exception.ObservedValue);
    }

    [TestMethod]
    public void Load_ElementsOfSkippedSubtrees_DoNotCountAgainstTheLimit()
    {
        string xml = Doc("<metadata xmlns:x=\"urn:x\">" + string.Concat(Enumerable.Repeat("<x:a/>", 100)) + "</metadata><script>" + string.Concat(Enumerable.Repeat("<a/>", 100)) + "</script>");

        SvgDocument document = Load(xml, limits: new ImageLimits { MaxSvgElements = 3 });

        Assert.AreEqual(2, document.ElementCount);
        Assert.IsFalse(document.IsPartial);
    }

    // ---- Damaged and empty data ----

    [TestMethod]
    public void Load_EmptyData_FailsWithPs1402()
    {
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Load(Array.Empty<byte>()));

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(ImageFormat.Svg, exception.Format);
    }

    [TestMethod]
    public void Load_MalformedBeforeTheRootEnds_FailsWithPs1402AndTheLine()
    {
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Load("<?xml version=\"1.0\"?>\n<svg xmlns=\"" + Ns + "\" width=>", sink));

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.Contains("line 2", exception.Message);
        Diagnostic diagnostic = sink.Diagnostics.Single(static d => d.Code.Value == "PS1402");
        Assert.AreEqual(2, diagnostic.Location?.Line);
    }

    [TestMethod]
    public void Load_NoRootElement_Fails()
    {
        Assert.ThrowsExactly<ImageDecodeException>(() => Load("<?xml version=\"1.0\"?><!-- nothing -->"));
        Assert.ThrowsExactly<ImageDecodeException>(() => Load("not xml at all"));
        Assert.ThrowsExactly<ImageDecodeException>(() => Load([0x00, 0x01, 0x02, 0x03]));
    }

    [TestMethod]
    public void Load_TruncatedAfterTheRootStarted_KeepsTheElementsReadWithPs1402()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load($"<svg xmlns=\"{Ns}\"><g id=\"g\"><rect id=\"r\"/><circle", sink);

        Assert.IsTrue(document.IsPartial);
        Assert.IsNotNull(document.GetElementById("r"));
        Assert.AreEqual("PS1402", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_MismatchedEndTag_KeepsTheElementsReadWithPs1402()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Doc("<g id=\"a\"><rect/></h><circle/>"), sink);

        Assert.IsTrue(document.IsPartial);
        Assert.IsNotNull(document.GetElementById("a"));
        Assert.AreEqual("PS1402", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_UndeclaredEntity_KeepsTheElementsReadWithPs1402()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgDocument document = Load(Doc("<rect id=\"a\"/><text>&nbsp;</text><rect id=\"b\"/>"), sink);

        Assert.IsTrue(document.IsPartial);
        Assert.IsNotNull(document.GetElementById("a"));
        Assert.IsNull(document.GetElementById("b"));
        Assert.AreEqual("PS1402", string.Join(',', Codes(sink)));
    }

    [TestMethod]
    public void Load_ContentAfterTheRoot_IsIgnored()
    {
        SvgDocument document = Load(Doc("<rect/>") + "<!-- c --><?pi x?>\n");

        Assert.IsFalse(document.IsPartial);
        Assert.AreEqual(2, document.ElementCount);
    }

    [TestMethod]
    public void Load_SelfClosingRoot_IsADocumentWithoutChildren()
    {
        SvgDocument document = Load($"<svg xmlns=\"{Ns}\" width=\"1\"/>");

        Assert.AreEqual(1, document.ElementCount);
        Assert.AreEqual(0, document.Root.ChildElements.Count());
    }

    [TestMethod]
    public void Load_CommentsAndProcessingInstructions_AreNotInTheTree()
    {
        SvgDocument document = Load("<?xml-stylesheet href=\"http://127.0.0.1:1/x.css\"?>" + Doc("<!-- c --><?pi x?><rect/>"));

        Assert.AreEqual(1, document.Root.Nodes.Count);
    }

    // ---- Cancellation and arguments ----

    [TestMethod]
    public void Load_CancelledToken_Throws()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => Load(Doc("<rect/>"), ct: source.Token));
    }

    private sealed class CancellingSink(CancellationTokenSource source) : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            source.Cancel();
            return DiagnosticAction.Continue;
        }
    }

    [TestMethod]
    public void Load_CancelledWhileReading_StopsWithinTheNextNodes()
    {
        using var source = new CancellationTokenSource();
        var options = new SvgLoadOptions { Diagnostics = new CancellingSink(source) };

        // The root without a namespace raises PS1410, which cancels the token; the checkpoint then ends the read.
        string xml = "<svg>" + string.Concat(Enumerable.Repeat("<rect/>", 100_000)) + "</svg>";
        byte[] data = Encoding.UTF8.GetBytes(xml);

        Assert.ThrowsExactly<OperationCanceledException>(() => SvgDocument.Load(data, options, source.Token));
    }

    [TestMethod]
    public void Load_NullOptions_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SvgDocument.Load(Encoding.UTF8.GetBytes(Doc(string.Empty)), null!));
    }

    [TestMethod]
    public void Options_NullLimits_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new SvgLoadOptions { Limits = null! });
        Assert.AreSame(ImageLimits.Default, new SvgLoadOptions().Limits);
    }

    [TestMethod]
    public void Load_OneDocumentFromSeveralThreads_GivesEqualTrees()
    {
        byte[] data = Encoding.UTF8.GetBytes(Doc(string.Concat(Enumerable.Range(0, 200).Select(static i => $"<g id=\"g{i}\"><rect/></g>"))));

        int[] counts = new int[8];
        Parallel.For(0, counts.Length, i => counts[i] = SvgDocument.Load(data, new SvgLoadOptions()).ElementCount);

        Assert.IsTrue(counts.All(static count => count == 401));
    }
}
