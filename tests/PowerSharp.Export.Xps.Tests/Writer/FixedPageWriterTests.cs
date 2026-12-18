// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the FixedPage part writer and the name allocator (T28.03.01, FR-XPS-020, FR-XPS-030, FR-XPS-031, spec 28 section 6.8): the
/// golden empty page, the order of the attributes, the omitted defaults, the size text that <c>FixedPage</c> and <c>PageContent</c> share and
/// the uniqueness of the names.
/// </summary>
/// <remarks>
/// The expected markup is written by hand from the attribute tables of ECMA-388 (<c>FixedPage</c>: <c>Width</c>, <c>Height</c>, <c>xml:lang</c>;
/// <c>Canvas</c>: <c>RenderTransform</c>, <c>Clip</c>, <c>Opacity</c>, <c>Name</c>); the sizes are computed on paper (points × 4 / 3).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FixedPageWriterTests
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";

    private const string OpenXpsNamespace = "http://schemas.openxps.org/oxps/v1.0";

    private const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    private static readonly string[] s_namedCanvases = ["Slide256", "E1"];

    private const string RootTransform = "RenderTransform=\"1.33333,0,0,1.33333,0,0\"";

    private static string Page(XpsVariant variant, double width, double height, string? language, string? rootName, Action<FixedPageWriter>? content = null)
    {
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(variant, width, height, language, rootName, stream))
        {
            content?.Invoke(page);
            page.Complete();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void EmptyPage_OpenXps_GoldenXml()
    {
        // 960 pt = 1280 and 540 pt = 720 XPS units.
        const string Expected = Declaration
            + "<FixedPage xmlns=\"http://schemas.openxps.org/oxps/v1.0\" Width=\"1280\" Height=\"720\" xml:lang=\"en-US\">"
            + "<Canvas " + RootTransform + " />"
            + "</FixedPage>";

        Assert.AreEqual(Expected, Page(XpsVariant.OpenXps, 960, 540, "en-US", null));
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    [Requirement("FR-XPS-012")]
    public void EmptyPage_MsXps_UsesTheMicrosoftNamespace_UndeterminedLanguageAndANamedRootCanvas()
    {
        const string Expected = Declaration
            + "<FixedPage xmlns=\"http://schemas.microsoft.com/xps/2005/06\" Width=\"793.7067\" Height=\"1122.52\" xml:lang=\"und\">"
            + "<Canvas " + RootTransform + " Name=\"Slide256\" />"
            + "</FixedPage>";

        string text = Page(XpsVariant.MsXps, 595.28, 841.89, null, "Slide256");

        Assert.AreEqual(Expected, text);
        XNamespace ns = MsXpsNamespace;
        Assert.IsTrue(XDocument.Parse(text).Descendants().All(e => e.Name.Namespace == ns));
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Page_IsUtf8WithoutBom_AndTheOnlyLineBreakIsTheOneAfterTheDeclaration()
    {
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, "de", null, stream))
        {
            page.Complete();
        }

        byte[] bytes = stream.ToArray();
        Assert.AreEqual((byte)'<', bytes[0], "no byte order mark");
        Assert.AreEqual(1, bytes.Count(b => b == (byte)'\n'), "one LF, after the declaration");
        Assert.AreEqual(0, bytes.Count(b => b == (byte)'\r'), "no CR (spec 28 section 6.8: LF newlines)");
        Assert.AreEqual((byte)'\n', bytes[Declaration.Length - 1]);
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    [Requirement("FR-XPS-015")]
    public void PageSize_IsTheSameTextAsThePageContentSize()
    {
        // The FixedPage and the PageContent entry of the FixedDocument come from one conversion, so they agree to the last digit.
        double[][] sizes = [[960, 540], [595.28, 841.89], [720, 405], [612.0001, 792.00005], [1, 1e9]];
        foreach (double[] size in sizes)
        {
            string pageText = Page(XpsVariant.OpenXps, size[0], size[1], null, null);
            XElement pageElement = XDocument.Parse(pageText).Root!;

            using var documentStream = new MemoryStream();
            FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, [new XpsPageInfo(size[0], size[1])], documentStream);
            XElement content = XDocument.Parse(new UTF8Encoding(false).GetString(documentStream.ToArray())).Root!.Elements().Single();

            Assert.AreEqual((string)content.Attribute("Width")!, (string)pageElement.Attribute("Width")!, "width of " + size[0]);
            Assert.AreEqual((string)content.Attribute("Height")!, (string)pageElement.Attribute("Height")!, "height of " + size[1]);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void PageAttributes_AreInSchemaOrder()
    {
        string text = Page(XpsVariant.OpenXps, 960, 540, "fr-CA", "Slide7");

        int width = text.IndexOf(" Width=", StringComparison.Ordinal);
        int height = text.IndexOf(" Height=", StringComparison.Ordinal);
        int lang = text.IndexOf(" xml:lang=", StringComparison.Ordinal);
        Assert.IsTrue(0 < width && width < height && height < lang, text);
        Assert.AreEqual(1, text.Split("<FixedPage").Length - 1);
        StringAssert.Contains(text, "<FixedPage xmlns=\"" + OpenXpsNamespace + "\" Width=");
    }

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void Canvas_WithEveryAttribute_GoldenXml()
    {
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, "en-US", null, stream))
        {
            page.StartCanvas(transform: "1,0,0,1,10,20.5", clip: "F1 M 0,0 L 100,0 100,50 0,50 Z", opacity: 0.5, name: "E1");
            page.EndCanvas();
            page.Complete();
        }

        const string Expected = Declaration
            + "<FixedPage xmlns=\"http://schemas.openxps.org/oxps/v1.0\" Width=\"1280\" Height=\"720\" xml:lang=\"en-US\">"
            + "<Canvas " + RootTransform + ">"
            + "<Canvas RenderTransform=\"1,0,0,1,10,20.5\" Clip=\"F1 M 0,0 L 100,0 100,50 0,50 Z\" Opacity=\"0.5\" Name=\"E1\" />"
            + "</Canvas>"
            + "</FixedPage>";
        Assert.AreEqual(Expected, new UTF8Encoding(false).GetString(stream.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void Canvas_AttributesThatEqualTheirDefaults_AreOmitted()
    {
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, null, null, stream))
        {
            page.StartCanvas();
            page.EndCanvas();
            page.StartCanvas(transform: "1,0,0,1,0,0", opacity: 1);
            page.EndCanvas();
            page.StartCanvas(opacity: 0.99999);
            page.EndCanvas();
            page.StartCanvas(opacity: 0);
            page.EndCanvas();
            page.Complete();
        }

        const string Expected = Declaration
            + "<FixedPage xmlns=\"http://schemas.openxps.org/oxps/v1.0\" Width=\"1280\" Height=\"720\" xml:lang=\"und\">"
            + "<Canvas " + RootTransform + ">"
            + "<Canvas />"
            + "<Canvas />"
            + "<Canvas />"
            + "<Canvas Opacity=\"0\" />"
            + "</Canvas>"
            + "</FixedPage>";
        Assert.AreEqual(Expected, new UTF8Encoding(false).GetString(stream.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Language_NullEmptyAndWhiteSpace_AreUnd_AndAWellFormedTagIsKeptAsGiven()
    {
        Assert.AreEqual("und", FixedPageWriter.NormalizeLanguage(null));
        Assert.AreEqual("und", FixedPageWriter.NormalizeLanguage(string.Empty));
        Assert.AreEqual("und", FixedPageWriter.NormalizeLanguage("  "));
        Assert.AreEqual("en", FixedPageWriter.NormalizeLanguage("en"));
        Assert.AreEqual("en-US", FixedPageWriter.NormalizeLanguage("en-US"));
        Assert.AreEqual("zh-Hans-CN", FixedPageWriter.NormalizeLanguage("zh-Hans-CN"));
        Assert.AreEqual("x-private", FixedPageWriter.NormalizeLanguage("x-private"));
        Assert.AreEqual("de-DE-1996", FixedPageWriter.NormalizeLanguage("de-DE-1996"));
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Language_ThatIsNotWellFormed_Fails_BeforeWriting()
    {
        foreach (string bad in new[] { "en_US", "e", "en-", "-en", "en--US", "123", "toolongsubtag", "en-US-toolongsubtag", "en US", "en\"", "de-<x>", "é" })
        {
            using var stream = new MemoryStream();

            Assert.ThrowsExactly<ArgumentException>(() => FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, bad, null, stream), "language '" + bad + "'");

            Assert.AreEqual(0, stream.Length, "nothing is written for '" + bad + "'");
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void BadSizeOrVariantOrName_Fails_BeforeWriting()
    {
        foreach (double bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, 1.0000001e9 })
        {
            using var stream = new MemoryStream();

            Assert.ThrowsExactly<ArgumentException>(() => FixedPageWriter.Begin(XpsVariant.OpenXps, bad, 540, null, null, stream), "width " + bad);
            Assert.ThrowsExactly<ArgumentException>(() => FixedPageWriter.Begin(XpsVariant.OpenXps, 960, bad, null, null, stream), "height " + bad);
            Assert.AreEqual(0, stream.Length);
        }

        using var other = new MemoryStream();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FixedPageWriter.Begin((XpsVariant)99, 960, 540, null, null, other));
        foreach (string badName in new[] { string.Empty, "1Slide", "a b", "a:b", "x/y", "<a>" })
        {
            Assert.ThrowsExactly<ArgumentException>(() => FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, null, badName, other), "name '" + badName + "'");
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, null, null, null!));
        Assert.AreEqual(0, other.Length);
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Begin_OnAStreamThatCannotBeWritten_Fails()
    {
        using var stream = new MemoryStream(new byte[8], writable: false);

        Assert.ThrowsExactly<ArgumentException>(() => FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, null, null, stream));
    }

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void Canvas_WithABadOpacityOrName_Fails_AndWritesNothing()
    {
        using var stream = new MemoryStream();
        using var page = FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, null, null, stream);

        foreach (double bad in new[] { -0.1, 1.1, double.NaN, double.PositiveInfinity })
        {
            Assert.ThrowsExactly<ArgumentException>(() => page.StartCanvas(opacity: bad), "opacity " + bad);
        }

        Assert.ThrowsExactly<ArgumentException>(() => page.StartCanvas(name: "1x"));
        Assert.AreEqual(1, page.OpenCanvases, "only the root canvas is open");
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void CanvasNesting_IsChecked()
    {
        using var stream = new MemoryStream();
        using var page = FixedPageWriter.Begin(XpsVariant.OpenXps, 960, 540, null, null, stream);

        Assert.AreEqual(1, page.OpenCanvases);
        Assert.ThrowsExactly<InvalidOperationException>(page.EndCanvas, "the root canvas is ended by Complete");

        page.StartCanvas();
        Assert.AreEqual(2, page.OpenCanvases);
        Assert.ThrowsExactly<InvalidOperationException>(page.Complete, "a canvas is still open");

        page.EndCanvas();
        page.Complete();
        Assert.AreEqual(0, page.OpenCanvases);
        Assert.ThrowsExactly<InvalidOperationException>(page.Complete);
        Assert.ThrowsExactly<InvalidOperationException>(() => page.StartCanvas());
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Content_WrittenThroughTheXmlWriter_LandsInsideTheRootCanvas()
    {
        string text = Page(XpsVariant.OpenXps, 960, 540, "en", "Slide1", page =>
        {
            page.Xml.WriteStartElement("Path", page.Namespace);
            page.Xml.WriteAttributeString("Data", "F1 M 0,0 L 1,0 1,1 Z");
            page.Xml.WriteEndElement();
        });

        const string Expected = Declaration
            + "<FixedPage xmlns=\"http://schemas.openxps.org/oxps/v1.0\" Width=\"1280\" Height=\"720\" xml:lang=\"en\">"
            + "<Canvas " + RootTransform + " Name=\"Slide1\">"
            + "<Path Data=\"F1 M 0,0 L 1,0 1,1 Z\" />"
            + "</Canvas>"
            + "</FixedPage>";
        Assert.AreEqual(Expected, text);
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    [Requirement("FR-XPS-031")]
    public void Output_IgnoresTheCurrentCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NumberDecimalSeparator = ",";
            odd.NumberFormat.NegativeSign = "~";
            string before = Page(XpsVariant.OpenXps, 595.28, 841.89, "en", "Slide9", p => { p.StartCanvas(opacity: 0.25); p.EndCanvas(); });
            CultureInfo.CurrentCulture = odd;
            string after = Page(XpsVariant.OpenXps, 595.28, 841.89, "en", "Slide9", p => { p.StartCanvas(opacity: 0.25); p.EndCanvas(); });

            Assert.AreEqual(before, after);
            StringAssert.Contains(after, "Width=\"793.7067\"");
            StringAssert.Contains(after, "Opacity=\"0.25\"");
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-020")]
    public void Output_IsTheSameForTheSameInput()
    {
        string first = Page(XpsVariant.OpenXps, 960, 540, "en-US", "Slide256");
        string second = Page(XpsVariant.OpenXps, 960, 540, "en-US", "Slide256");

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void Names_SlideAndElementNames_AreDerivedFromTheRequestOrder()
    {
        var names = new XpsNameAllocator();

        Assert.AreEqual("E1", names.Next());
        Assert.AreEqual("Slide256", names.Slide(256));
        Assert.AreEqual("E2", names.Next());
        Assert.AreEqual("Slide257", names.Slide(257));
        Assert.AreEqual("E3", names.Next());
        Assert.AreEqual(5, names.Count);
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void Names_AreUniqueAcrossAThousandRequests()
    {
        var names = new XpsNameAllocator();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < 1000; i++)
        {
            Assert.IsTrue(seen.Add(names.Next()));
            Assert.IsTrue(seen.Add(names.Slide((uint)(256 + (i % 50)))), "slide " + (256 + (i % 50)));
        }

        Assert.AreEqual(2000, names.Count);
        Assert.IsTrue(seen.All(XpsNameAllocator.IsName), "every name is an XML name without a colon");
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void Names_ASlideAskedForAgain_GetsASuffix_AndTheFirstKeepsThePlainName()
    {
        var names = new XpsNameAllocator();

        Assert.AreEqual("Slide300", names.Slide(300));
        Assert.AreEqual("Slide300_2", names.Slide(300));
        Assert.AreEqual("Slide300_3", names.Slide(300));
        Assert.AreEqual("Slide3000", names.Slide(3000));
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void Names_ReservedNames_AreNotHandedOutAgain()
    {
        var names = new XpsNameAllocator();

        Assert.IsTrue(names.Reserve("E1"));
        Assert.IsTrue(names.Reserve("E3"));
        Assert.IsFalse(names.Reserve("E3"));

        Assert.AreEqual("E2", names.Next());
        Assert.AreEqual("E4", names.Next());
        Assert.ThrowsExactly<ArgumentException>(() => names.Reserve("a:b"));
        Assert.ThrowsExactly<ArgumentException>(() => names.Reserve(string.Empty));
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void Names_IsName_AcceptsNCNamesOnly()
    {
        foreach (string good in new[] { "Slide256", "E1", "_x", "a-b", "a.b", "a_1" })
        {
            Assert.IsTrue(XpsNameAllocator.IsName(good), good);
        }

        foreach (string? bad in new[] { null, string.Empty, "1a", "-a", ".a", "a b", "a:b", "a/b", "a<", "a\"", "a\n" })
        {
            Assert.IsFalse(XpsNameAllocator.IsName(bad), bad ?? "null");
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void Names_FromTheAllocator_AreAcceptedByTheFixedDocumentAndTheNamedCanvas()
    {
        var names = new XpsNameAllocator();
        string slide = names.Slide(256);
        string other = names.Next();
        string pageText = Page(XpsVariant.OpenXps, 960, 540, "en", slide, p => { p.StartCanvas(name: other); p.EndCanvas(); });

        using var documentStream = new MemoryStream();
        FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, [new XpsPageInfo(960, 540, [slide, other])], documentStream);

        XNamespace ns = OpenXpsNamespace;
        XElement[] canvases = XDocument.Parse(pageText).Descendants(ns + "Canvas").ToArray();
        CollectionAssert.AreEqual(s_namedCanvases, canvases.Select(c => (string)c.Attribute("Name")!).ToArray());
        StringAssert.Contains(new UTF8Encoding(false).GetString(documentStream.ToArray()), "<LinkTarget Name=\"Slide256\" /><LinkTarget Name=\"E1\" />");
    }
}
