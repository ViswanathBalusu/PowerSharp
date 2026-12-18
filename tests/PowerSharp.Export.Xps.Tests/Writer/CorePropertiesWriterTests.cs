// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the core properties part of an XPS package (T28.01.05, FR-XPS-017, SR-XPS-003): the mapping of each property, the W3CDTF dates, the
/// omission of missing values and the absence of any clock.
/// </summary>
/// <remarks>
/// The expected elements are written by hand from SR-XPS-003 and read back with <see cref="XDocument"/>, not with the codec that wrote them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CorePropertiesWriterTests
{
    private const string CoreNamespace = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";

    private const string DublinCore = "http://purl.org/dc/elements/1.1/";

    private const string Terms = "http://purl.org/dc/terms/";

    private static readonly XNamespace s_core = CoreNamespace;

    private static readonly XNamespace s_dc = DublinCore;

    private static readonly XNamespace s_terms = Terms;

    private static XDocument Written(XpsDocumentProperties? properties)
    {
        using var stream = new MemoryStream();
        CorePropertiesWriter.Write(properties, stream);
        return XDocument.Parse(new UTF8Encoding(false).GetString(stream.ToArray()));
    }

    private static byte[] WrittenBytes(XpsDocumentProperties? properties)
    {
        using var stream = new MemoryStream();
        CorePropertiesWriter.Write(properties, stream);
        return stream.ToArray();
    }

    private static XpsDocumentProperties Full()
    {
        return new XpsDocumentProperties
        {
            Title = "Quarterly review",
            Author = "A. Writer",
            Subject = "Results",
            Keywords = "sales; plan",
            Comments = "Draft for the board",
            Category = "Finance",
            Language = "en-US",
            Created = new DateTimeOffset(2024, 3, 5, 10, 0, 0, TimeSpan.Zero),
            Modified = new DateTimeOffset(2024, 3, 6, 18, 30, 15, TimeSpan.FromHours(2)),
        };
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    [Requirement("SR-XPS-003")]
    public void Write_FullProperties_MapsEachPropertyToItsElement()
    {
        XDocument document = Written(Full());

        Assert.AreEqual(s_core + "coreProperties", document.Root!.Name);
        Assert.AreEqual("Quarterly review", (string?)document.Root.Element(s_dc + "title"));
        Assert.AreEqual("A. Writer", (string?)document.Root.Element(s_dc + "creator"));
        Assert.AreEqual("Results", (string?)document.Root.Element(s_dc + "subject"));
        Assert.AreEqual("sales; plan", (string?)document.Root.Element(s_core + "keywords"));
        Assert.AreEqual("Draft for the board", (string?)document.Root.Element(s_dc + "description"));
        Assert.AreEqual("Finance", (string?)document.Root.Element(s_core + "category"));
        Assert.AreEqual("en-US", (string?)document.Root.Element(s_dc + "language"));
        Assert.AreEqual(9, document.Root.Elements().Count(), "nothing but the nine mapped elements");
    }

    [TestMethod]
    [Requirement("SR-XPS-003")]
    public void Write_Dates_AreUtcW3cdtfToTheSecond()
    {
        XDocument document = Written(Full());
        XElement created = document.Root!.Element(s_terms + "created")!;
        XElement modified = document.Root.Element(s_terms + "modified")!;

        Assert.AreEqual("2024-03-05T10:00:00Z", created.Value);
        Assert.AreEqual("2024-03-06T16:30:15Z", modified.Value, "18:30:15+02:00 is 16:30:15 UTC");
        Assert.AreEqual("dcterms:W3CDTF", (string)created.Attribute(XNamespace.Get("http://www.w3.org/2001/XMLSchema-instance") + "type")!);
    }

    [TestMethod]
    [Requirement("SR-XPS-003")]
    public void Write_DateWithFraction_DropsTheFraction()
    {
        var properties = new XpsDocumentProperties { Created = new DateTimeOffset(2024, 12, 31, 23, 59, 59, 987, TimeSpan.Zero) };

        Assert.AreEqual("2024-12-31T23:59:59Z", Written(properties).Root!.Element(s_terms + "created")!.Value);
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_MissingValues_AreOmitted()
    {
        var properties = new XpsDocumentProperties { Title = "Only a title", Subject = string.Empty, Author = null };

        XDocument document = Written(properties);

        XElement only = document.Root!.Elements().Single();
        Assert.AreEqual(s_dc + "title", only.Name);
        Assert.AreEqual("Only a title", only.Value);
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_NoProperties_WritesARootWithoutElements()
    {
        foreach (XpsDocumentProperties? properties in new XpsDocumentProperties?[] { null, new XpsDocumentProperties() })
        {
            XDocument document = Written(properties);

            Assert.AreEqual(s_core + "coreProperties", document.Root!.Name);
            Assert.IsFalse(document.Root.HasElements);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_NoClock_NoDatesAreInvented()
    {
        // The writer has no clock to read: a document without dates has none in the part, and the bytes do not depend on when it is written.
        var properties = new XpsDocumentProperties { Title = "No dates" };

        byte[] first = WrittenBytes(properties);
        Thread.Sleep(1100);
        byte[] second = WrittenBytes(properties);

        CollectionAssert.AreEqual(first, second);
        var document = XDocument.Parse(new UTF8Encoding(false).GetString(first));
        Assert.IsNull(document.Root!.Element(s_terms + "created"));
        Assert.IsNull(document.Root.Element(s_terms + "modified"));
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_CharactersThatXmlForbids_AreRemoved()
    {
        var properties = new XpsDocumentProperties
        {
            Title = "A\u0000B\u000bC\tD\uFFFE\uD800E\uD83D\uDE00F",
            Subject = "\u0001\u0002",
        };

        XDocument document = Written(properties);

        Assert.AreEqual("ABC\tDE\uD83D\uDE00F", (string?)document.Root!.Element(s_dc + "title"));
        Assert.IsNull(document.Root.Element(s_dc + "subject"), "a value with nothing left is missing");
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_MarkupCharacters_AreEscaped()
    {
        var properties = new XpsDocumentProperties { Title = "R&D <plan> \"2025\"" };

        Assert.AreEqual("R&D <plan> \"2025\"", (string?)Written(properties).Root!.Element(s_dc + "title"));
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_IsDeterministic_AndUnaffectedByTheCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            byte[] invariant = WrittenBytes(Full());
            // The test host runs in globalization-invariant mode, so the culture is the invariant one with other separators and digits.
            var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            other.NumberFormat.NumberDecimalSeparator = ",";
            other.NumberFormat.NegativeSign = "~";
            other.DateTimeFormat.DateSeparator = ".";
            CultureInfo.CurrentCulture = other;
            byte[] arabic = WrittenBytes(Full());

            CollectionAssert.AreEqual(invariant, arabic);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void HasValues_TellsWhetherAnElementWouldBeWritten()
    {
        Assert.IsFalse(CorePropertiesWriter.HasValues(null));
        Assert.IsFalse(CorePropertiesWriter.HasValues(new XpsDocumentProperties()));
        Assert.IsFalse(CorePropertiesWriter.HasValues(new XpsDocumentProperties { Title = string.Empty, Keywords = "\u0001" }));
        Assert.IsTrue(CorePropertiesWriter.HasValues(new XpsDocumentProperties { Language = "de" }));
        Assert.IsTrue(CorePropertiesWriter.HasValues(new XpsDocumentProperties { Modified = DateTimeOffset.UnixEpoch }));
    }

    [TestMethod]
    [Requirement("FR-XPS-017")]
    public void Write_NullOutput_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CorePropertiesWriter.Write(Full(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CorePropertiesWriter.Map(null!));
    }
}
