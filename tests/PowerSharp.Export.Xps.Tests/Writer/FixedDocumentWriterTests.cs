// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the FixedDocumentSequence and FixedDocument parts (T28.01.04, FR-XPS-014, FR-XPS-015, FR-XPS-030, FR-XPS-095): the golden markup
/// of both variants, the size conversion to XPS units, the link targets and the checks that run before a byte is written.
/// </summary>
/// <remarks>
/// The expected markup is written by hand from the part tables of ECMA-388 (<c>DocumentReference</c>, <c>PageContent</c> and
/// <c>PageContent.LinkTargets</c>); the sizes are computed on paper (points × 4 / 3). The source test resolves each <c>Source</c> against the
/// name of its own part with <see cref="Uri"/> and looks for the result in an archive written by the package writer.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FixedDocumentWriterTests
{
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private const string OpenXpsNamespace = "http://schemas.openxps.org/oxps/v1.0";

    private const string MsXpsNamespace = "http://schemas.microsoft.com/xps/2005/06";

    private static readonly string[] s_firstPageTargets = ["Slide256", "E1"];

    private static readonly string[] s_thirdPageTargets = ["Slide258"];

    private static readonly string[] s_duplicateAcrossPages = ["Slide256"];

    private static readonly string[] s_badNames = ["1Slide", "a b", "a:b", "", "x/y", "<a>"];

    private static string Text(Action<Stream> write)
    {
        using var stream = new MemoryStream();
        write(stream);
        return new UTF8Encoding(false).GetString(stream.ToArray());
    }

    private static XpsPageInfo[] ThreePages()
    {
        return
        [
            new XpsPageInfo(960, 540, s_firstPageTargets),
            new XpsPageInfo(595.28, 841.89),
            new XpsPageInfo(720, 540, s_thirdPageTargets),
        ];
    }

    [TestMethod]
    [Requirement("FR-XPS-014")]
    public void WriteSequence_OpenXps_GoldenXml()
    {
        const string Expected = Declaration
            + "<FixedDocumentSequence xmlns=\"http://schemas.openxps.org/oxps/v1.0\">"
            + "<DocumentReference Source=\"/Documents/1/FixedDocument.fdoc\" />"
            + "</FixedDocumentSequence>";

        Assert.AreEqual(Expected, Text(s => FixedDocumentWriter.WriteSequence(XpsVariant.OpenXps, s)));
    }

    [TestMethod]
    [Requirement("FR-XPS-014")]
    [Requirement("FR-XPS-012")]
    public void WriteSequence_MsXps_UsesTheMicrosoftNamespace()
    {
        const string Expected = Declaration
            + "<FixedDocumentSequence xmlns=\"http://schemas.microsoft.com/xps/2005/06\">"
            + "<DocumentReference Source=\"/Documents/1/FixedDocument.fdoc\" />"
            + "</FixedDocumentSequence>";

        Assert.AreEqual(Expected, Text(s => FixedDocumentWriter.WriteSequence(XpsVariant.MsXps, s)));
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    [Requirement("FR-XPS-095")]
    public void WriteDocument_ThreePagesWithLinkTargets_GoldenXml()
    {
        // 960 pt = 1280, 540 pt = 720, 595.28 pt = 793.70666… (4 digits: 793.7067), 841.89 pt = 1122.52, 720 pt = 960.
        const string Expected = Declaration
            + "<FixedDocument xmlns=\"http://schemas.openxps.org/oxps/v1.0\">"
            + "<PageContent Source=\"Pages/1.fpage\" Width=\"1280\" Height=\"720\">"
            + "<PageContent.LinkTargets><LinkTarget Name=\"Slide256\" /><LinkTarget Name=\"E1\" /></PageContent.LinkTargets>"
            + "</PageContent>"
            + "<PageContent Source=\"Pages/2.fpage\" Width=\"793.7067\" Height=\"1122.52\" />"
            + "<PageContent Source=\"Pages/3.fpage\" Width=\"960\" Height=\"720\">"
            + "<PageContent.LinkTargets><LinkTarget Name=\"Slide258\" /></PageContent.LinkTargets>"
            + "</PageContent>"
            + "</FixedDocument>";

        Assert.AreEqual(Expected, Text(s => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, ThreePages(), s)));
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    [Requirement("FR-XPS-012")]
    public void WriteDocument_MsXps_UsesTheMicrosoftNamespaceOnEveryElement()
    {
        string text = Text(s => FixedDocumentWriter.WriteDocument(XpsVariant.MsXps, ThreePages(), s));
        var document = XDocument.Parse(text);
        XNamespace ns = MsXpsNamespace;

        Assert.AreEqual(ns + "FixedDocument", document.Root!.Name);
        Assert.IsTrue(document.Descendants().All(e => e.Name.Namespace == ns), "an element is outside the namespace of the variant");
        Assert.AreEqual(3, document.Root.Elements(ns + "PageContent").Count());
        Assert.IsFalse(text.Contains(OpenXpsNamespace, StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void WriteDocument_LinkTargetOrder_IsTheOrderGiven()
    {
        string[] names = ["E10", "Slide9", "E2", "Slide100"];
        XpsPageInfo[] pages = new[] { new XpsPageInfo(720, 405, names) };

        var document = XDocument.Parse(Text(s => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, pages, s)));
        XNamespace ns = OpenXpsNamespace;

        CollectionAssert.AreEqual(names, document.Descendants(ns + "LinkTarget").Select(e => (string)e.Attribute("Name")!).ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void WriteDocument_EmptyLinkTargetList_WritesNoLinkTargetsElement()
    {
        XpsPageInfo[] pages = new[] { new XpsPageInfo(720, 405, []) };

        string text = Text(s => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, pages, s));

        Assert.IsFalse(text.Contains("LinkTargets", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void FormatXpsUnits_ConvertsPointsToNinetySixthsOfAnInch()
    {
        Assert.AreEqual("1280", FixedDocumentWriter.FormatXpsUnits(960));
        Assert.AreEqual("720", FixedDocumentWriter.FormatXpsUnits(540));
        Assert.AreEqual("96", FixedDocumentWriter.FormatXpsUnits(72));
        Assert.AreEqual("1.3333", FixedDocumentWriter.FormatXpsUnits(1));
        Assert.AreEqual("0.0001", FixedDocumentWriter.FormatXpsUnits(0.000075));
        Assert.AreEqual("1122.52", FixedDocumentWriter.FormatXpsUnits(841.89));
        Assert.AreEqual("793.7067", FixedDocumentWriter.FormatXpsUnits(595.28));
        Assert.AreEqual("1333333333.3333", FixedDocumentWriter.FormatXpsUnits(1e9));
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void FormatXpsUnits_IgnoresTheCurrentCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            // The test host runs in globalization-invariant mode, so the culture is the invariant one with German separators.
            var german = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            german.NumberFormat.NumberDecimalSeparator = ",";
            german.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = german;
            Assert.AreEqual("793.7067", FixedDocumentWriter.FormatXpsUnits(595.28));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void FormatXpsUnits_RefusesSizesThatAreNotPositiveFiniteAndBounded()
    {
        foreach (double bad in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1.0000001e9 })
        {
            Assert.ThrowsExactly<ArgumentException>(() => FixedDocumentWriter.FormatXpsUnits(bad), "size " + bad);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    [Requirement("FR-XPS-095")]
    public void WriteDocument_NameThatOccursTwiceInTheDocument_Fails_BeforeWriting()
    {
        XpsPageInfo[] pages = new[]
        {
            new XpsPageInfo(960, 540, s_duplicateAcrossPages),
            new XpsPageInfo(960, 540, s_duplicateAcrossPages),
        };
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, pages, stream));

        Assert.AreEqual(0, stream.Length, "nothing is written when the names are refused");
    }

    [TestMethod]
    [Requirement("FR-XPS-030")]
    public void WriteDocument_NameThatIsNotAnXmlName_Fails_BeforeWriting()
    {
        foreach (string bad in s_badNames)
        {
            XpsPageInfo[] pages = new[] { new XpsPageInfo(960, 540, [bad]) };
            using var stream = new MemoryStream();

            Assert.ThrowsExactly<ArgumentException>(() => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, pages, stream), "name '" + bad + "'");

            Assert.AreEqual(0, stream.Length);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void WriteDocument_BadSizeOnALaterPage_Fails_BeforeWriting()
    {
        XpsPageInfo[] pages = new[] { new XpsPageInfo(960, 540), new XpsPageInfo(960, 0) };
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, pages, stream));

        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void Write_InvalidArguments_AreRefused()
    {
        using var stream = new MemoryStream();
        XpsPageInfo[] none = [];

        Assert.ThrowsExactly<ArgumentException>(() => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, none, stream));
        Assert.ThrowsExactly<ArgumentNullException>(() => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, null!, stream));
        Assert.ThrowsExactly<ArgumentNullException>(() => FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, ThreePages(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => FixedDocumentWriter.WriteSequence(XpsVariant.OpenXps, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FixedDocumentWriter.WriteSequence((XpsVariant)9, stream));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FixedDocumentWriter.WriteDocument((XpsVariant)9, ThreePages(), stream));
        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    [Requirement("FR-XPS-015")]
    public void WriteDocument_IsDeterministic()
    {
        string first = Text(s => FixedDocumentWriter.WriteDocument(XpsVariant.MsXps, ThreePages(), s));
        string second = Text(s => FixedDocumentWriter.WriteDocument(XpsVariant.MsXps, ThreePages(), s));

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-XPS-014")]
    [Requirement("FR-XPS-015")]
    public void Sources_ResolveToThePartsOfAPackage()
    {
        byte[] package;
        using (var memory = new MemoryStream())
        {
            using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
            using (var writer = new XpsPackageWriter(memory, XpsVariant.OpenXps, scope))
            {
                for (int number = 1; number <= 3; number++)
                {
                    using Stream page = writer.BeginPage(number);
                    page.Write("<FixedPage/>"u8);
                    _ = writer.WritePageRelationships(number, []);
                }

                using (Stream document = writer.BeginFixedDocument())
                {
                    FixedDocumentWriter.WriteDocument(XpsVariant.OpenXps, ThreePages(), document);
                }

                _ = writer.WriteFixedDocumentRelationships(false, []);
                using (Stream sequence = writer.BeginFixedDocumentSequence())
                {
                    FixedDocumentWriter.WriteSequence(XpsVariant.OpenXps, sequence);
                }

                writer.WritePackageRelationships();
                writer.WriteContentTypes();
                writer.Finish();
            }

            package = memory.ToArray();
        }

        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var names = archive.Entries.Select(e => "/" + e.FullName).ToHashSet(StringComparer.Ordinal);
        XNamespace ns = OpenXpsNamespace;

        XDocument sequenceDocument = Read(archive, "FixedDocumentSequence.fdseq");
        string reference = (string)sequenceDocument.Descendants(ns + "DocumentReference").Single().Attribute("Source")!;
        Assert.IsTrue(names.Contains(reference), "the DocumentReference Source is a part of the package");

        XDocument fixedDocument = Read(archive, "Documents/1/FixedDocument.fdoc");
        var documentPart = new Uri("http://package" + reference);
        string[] sources = fixedDocument.Descendants(ns + "PageContent").Select(e => (string)e.Attribute("Source")!).ToArray();
        Assert.AreEqual(3, sources.Length);
        foreach (string source in sources)
        {
            string resolved = new Uri(documentPart, source).AbsolutePath;
            Assert.IsTrue(names.Contains(resolved), "page source " + source + " resolves to " + resolved);
        }
    }

    private static XDocument Read(ZipArchive archive, string name)
    {
        using Stream stream = archive.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }
}
