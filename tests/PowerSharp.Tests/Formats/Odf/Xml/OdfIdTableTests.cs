// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Xml;

/// <summary>
/// Tests of <see cref="OdfIdTable{TElement}"/> and <see cref="OdfGenerator"/> (T23.02.03, FR-ODP-035, FR-ODP-036): identifiers of both spaces
/// resolving to their elements, references that come before their element, duplicates keeping the first and reporting PS2306, and the
/// <c>meta:generator</c> strings of the producers split into producer, version, platform and build. The generator strings are literals of the
/// shapes the producers write; the expected parts are written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-035")]
[Requirement("FR-ODP-036")]
public sealed class OdfIdTableTests
{
    private const string DrawUri = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Table = new OdfIdTable<string>(Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfIdTable<string> Table { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    [TestMethod]
    public void Register_NewIds_ResolveToTheirElementsInTheirOwnSpace()
    {
        using var run = new Run();

        Assert.IsTrue(run.Table.Register(OdfIdKind.XmlId, "id1", "shape-a"));
        Assert.IsTrue(run.Table.Register(OdfIdKind.DrawId, "id2", "shape-b"));

        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.XmlId, "id1", out string? a));
        Assert.AreEqual("shape-a", a);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.DrawId, "id2", out string? b));
        Assert.AreEqual("shape-b", b);
        Assert.IsFalse(run.Table.TryResolve(OdfIdKind.DrawId, "id1", out _));
        Assert.IsFalse(run.Table.TryResolve(OdfIdKind.XmlId, "id2", out _));
        Assert.AreEqual(2, run.Table.Count);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Register_SameValueInBothSpaces_IsNotADuplicate()
    {
        using var run = new Run();

        Assert.IsTrue(run.Table.Register(OdfIdKind.XmlId, "id7", "same"));
        Assert.IsTrue(run.Table.Register(OdfIdKind.DrawId, "id7", "same"));

        Assert.IsEmpty(run.Codes);
        Assert.IsTrue(run.Table.TryResolve("id7", out string? element));
        Assert.AreEqual("same", element);
    }

    [TestMethod]
    public void Register_Duplicate_KeepsTheFirstElementAndReportsPS2306()
    {
        using var run = new Run();
        var location = new DiagnosticLocation(PartName: "content.xml", Line: 12, Column: 5);

        Assert.IsTrue(run.Table.Register(OdfIdKind.DrawId, "id3", "first"));
        Assert.IsFalse(run.Table.Register(OdfIdKind.DrawId, "id3", "second", location));

        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.DrawId, "id3", out string? kept));
        Assert.AreEqual("first", kept);
        Assert.AreEqual(1, run.Table.Count);
        Assert.HasCount(1, run.Codes);
        Assert.AreEqual("PS2306", run.Codes[0]);
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual(12, run.Sink.Diagnostics[0].Location?.Line);
    }

    [TestMethod]
    public void Register_TwoDifferentDuplicates_ReportEachOnce()
    {
        using var run = new Run();
        run.Table.Register(OdfIdKind.XmlId, "a", "1");
        run.Table.Register(OdfIdKind.XmlId, "b", "2");

        run.Table.Register(OdfIdKind.XmlId, "a", "3");
        run.Table.Register(OdfIdKind.XmlId, "b", "4");
        run.Table.Register(OdfIdKind.XmlId, "a", "5");

        Assert.AreEqual(2, run.Codes.Count(static c => c == "PS2306"));
        Assert.HasCount(2, run.Codes);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.XmlId, "a", out string? a));
        Assert.AreEqual("1", a);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.XmlId, "b", out string? b));
        Assert.AreEqual("2", b);
    }

    [TestMethod]
    public void Register_EmptyOrWhiteSpaceId_RegistersNothing()
    {
        using var run = new Run();

        Assert.IsFalse(run.Table.Register(OdfIdKind.XmlId, null, "x"));
        Assert.IsFalse(run.Table.Register(OdfIdKind.XmlId, string.Empty, "x"));
        Assert.IsFalse(run.Table.Register(OdfIdKind.XmlId, "  \t", "x"));

        Assert.AreEqual(0, run.Table.Count);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Register_IdWithSurroundingWhiteSpace_IsComparedWithoutIt()
    {
        using var run = new Run();

        Assert.IsTrue(run.Table.Register(OdfIdKind.XmlId, " id9 ", "x"));

        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.XmlId, "id9", out string? found));
        Assert.AreEqual("x", found);
        Assert.IsFalse(run.Table.Register(OdfIdKind.XmlId, "id9", "y"));
        Assert.HasCount(1, run.Codes);
    }

    [TestMethod]
    public void Register_IdsDifferingInCase_AreDifferentIds()
    {
        using var run = new Run();

        Assert.IsTrue(run.Table.Register(OdfIdKind.XmlId, "Id1", "upper"));
        Assert.IsTrue(run.Table.Register(OdfIdKind.XmlId, "id1", "lower"));

        Assert.IsEmpty(run.Codes);
        Assert.AreEqual(2, run.Table.Count);
    }

    [TestMethod]
    public void Register_NullElement_Throws()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => run.Table.Register(OdfIdKind.XmlId, "a", null!));
    }

    [TestMethod]
    public void Register_UnknownKind_Throws()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => run.Table.Register((OdfIdKind)9, "a", "x"));
    }

    [TestMethod]
    public void AddReference_BeforeTheElement_IsPendingThenResolved()
    {
        using var run = new Run();

        bool knownBefore = run.Table.AddReference(OdfIdKind.DrawId, "target");
        run.Table.Register(OdfIdKind.DrawId, "target", "shape");
        IReadOnlyList<OdfIdReference> unresolved = run.Table.ReportUnresolved();

        Assert.IsFalse(knownBefore);
        Assert.IsEmpty(unresolved);
        Assert.IsEmpty(run.Codes);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.DrawId, "target", out string? element));
        Assert.AreEqual("shape", element);
    }

    [TestMethod]
    public void AddReference_AfterTheElement_IsKnownAtOnce()
    {
        using var run = new Run();
        run.Table.Register(OdfIdKind.XmlId, "id1", "shape");

        Assert.IsTrue(run.Table.AddReference(OdfIdKind.XmlId, "id1"));
        Assert.IsTrue(run.Table.AddReference(null, "id1"));
        Assert.IsFalse(run.Table.AddReference(OdfIdKind.DrawId, "id1"));
    }

    [TestMethod]
    public void ReportUnresolved_ReferenceToNothing_ReportsPS2306WithItsLocation()
    {
        using var run = new Run();
        var location = new DiagnosticLocation(PartName: "content.xml", Line: 40, Column: 9);
        run.Table.Register(OdfIdKind.DrawId, "present", "shape");
        run.Table.AddReference(OdfIdKind.DrawId, "present");
        run.Table.AddReference(OdfIdKind.DrawId, "missing", location);

        IReadOnlyList<OdfIdReference> unresolved = run.Table.ReportUnresolved();

        Assert.HasCount(1, unresolved);
        Assert.AreEqual("missing", unresolved[0].Id);
        Assert.AreEqual(OdfIdKind.DrawId, unresolved[0].Kind);
        Assert.HasCount(1, run.Codes);
        Assert.AreEqual("PS2306", run.Codes[0]);
        Assert.AreEqual(40, run.Sink.Diagnostics[0].Location?.Line);
    }

    [TestMethod]
    public void ReportUnresolved_ReferenceInTheWrongSpace_IsUnresolved()
    {
        using var run = new Run();
        run.Table.Register(OdfIdKind.XmlId, "id1", "shape");
        run.Table.AddReference(OdfIdKind.DrawId, "id1");

        Assert.HasCount(1, run.Table.ReportUnresolved());
        Assert.AreEqual("PS2306", run.Codes[0]);
    }

    [TestMethod]
    public void ReportUnresolved_ReferenceNamingEitherSpace_ResolvesInEither()
    {
        using var run = new Run();
        run.Table.AddReference(null, "viaXml");
        run.Table.AddReference(null, "viaDraw");
        run.Table.Register(OdfIdKind.XmlId, "viaXml", "a");
        run.Table.Register(OdfIdKind.DrawId, "viaDraw", "b");

        Assert.IsEmpty(run.Table.ReportUnresolved());
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void ReportUnresolved_CalledTwice_ReportsOnlyTheFirstTime()
    {
        using var run = new Run();
        run.Table.AddReference(OdfIdKind.XmlId, "gone");

        Assert.HasCount(1, run.Table.ReportUnresolved());
        Assert.IsEmpty(run.Table.ReportUnresolved());
        Assert.HasCount(1, run.Codes);
    }

    [TestMethod]
    public void RegisterAttributes_BothAttributesWhateverThePrefix_RegistersBoth()
    {
        using var run = new Run();
        string xml = "<root xmlns:d=\"" + DrawUri + "\"><d:custom-shape xml:id=\"id1\" d:id=\"id1\"/><d:line d:id=\"id2\"/><d:g xml:id=\"id3\"/></root>";
        using var reader = XmlReader.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)));
        reader.MoveToContent();

        var elements = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                Assert.IsTrue(run.Table.RegisterAttributes(reader, reader.LocalName, "content.xml"));
                elements.Add(reader.LocalName);
            }
        }

        Assert.AreEqual(3, elements.Count);
        Assert.AreEqual(4, run.Table.Count);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.XmlId, "id1", out string? a));
        Assert.AreEqual("custom-shape", a);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.DrawId, "id1", out string? b));
        Assert.AreEqual("custom-shape", b);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.DrawId, "id2", out string? c));
        Assert.AreEqual("line", c);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.XmlId, "id3", out string? d));
        Assert.AreEqual("g", d);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void RegisterAttributes_DuplicateInAnotherElement_ReportsPS2306AtItsPosition()
    {
        using var run = new Run();
        string xml = "<root xmlns:draw=\"" + DrawUri + "\">\n  <draw:frame draw:id=\"id1\"/>\n  <draw:frame draw:id=\"id1\"/>\n</root>";
        using var reader = XmlReader.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)));
        reader.MoveToContent();

        int index = 0;
        var results = new List<bool>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                results.Add(run.Table.RegisterAttributes(reader, "frame" + index++, "content.xml"));
            }
        }

        Assert.HasCount(2, results);
        Assert.IsTrue(results[0]);
        Assert.IsFalse(results[1]);
        Assert.IsTrue(run.Table.TryResolve(OdfIdKind.DrawId, "id1", out string? kept));
        Assert.AreEqual("frame0", kept);
        Assert.HasCount(1, run.Codes);
        Assert.AreEqual("PS2306", run.Codes[0]);
        Assert.AreEqual("content.xml", run.Sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual(3, run.Sink.Diagnostics[0].Location?.Line);
    }

    [TestMethod]
    public void RegisterAttributes_ElementWithoutIds_DoesNothing()
    {
        using var run = new Run();
        using var reader = XmlReader.Create(new StringReader("<root a=\"1\"/>"));
        reader.MoveToContent();

        Assert.IsTrue(run.Table.RegisterAttributes(reader, "root"));

        Assert.AreEqual(0, run.Table.Count);
    }

    [TestMethod]
    public void RegisterAttributes_UnprefixedIdAttribute_IsNotAnId()
    {
        using var run = new Run();
        using var reader = XmlReader.Create(new StringReader("<root id=\"id1\"/>"));
        reader.MoveToContent();

        run.Table.RegisterAttributes(reader, "root");

        Assert.AreEqual(0, run.Table.Count);
    }

    [TestMethod]
    public void Constructor_NullScope_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfIdTable<string>(null!));
    }

    [TestMethod]
    [DataRow("LibreOffice/7.6.4.1$Windows_X86_64 LibreOffice_project/e19e193f88cd6c0525a17fb7a176ed8e6a3e2aa1", "LibreOffice", "LibreOffice", "7.6.4.1", "Windows_X86_64", "e19e193f88cd6c0525a17fb7a176ed8e6a3e2aa1")]
    [DataRow("LibreOffice/6.4.7.2$Linux_X86_64 LibreOffice_project/40$Build-2", "LibreOffice", "LibreOffice", "6.4.7.2", "Linux_X86_64", "40$Build-2")]
    [DataRow("OpenOffice.org/3.2$Win32 OpenOffice.org_project/320m12$Build-9483", "OpenOffice", "OpenOffice.org", "3.2", "Win32", "320m12$Build-9483")]
    [DataRow("OpenOffice/4.1.6$Win32 OpenOffice.org_project/416m1$Build-9790", "OpenOffice", "OpenOffice", "4.1.6", "Win32", "416m1$Build-9790")]
    [DataRow("StarOffice/8$Solaris_Sparc OpenOffice.org_project/680m17$Build-9", "OpenOffice", "StarOffice", "8.0", "Solaris_Sparc", "680m17$Build-9")]
    [DataRow("Calligra/3.2.1", "Calligra", "Calligra", "3.2.1", "", "")]
    [DataRow("KOffice/2.3.3", "Calligra", "KOffice", "2.3.3", "", "")]
    [DataRow("PowerPoint/16.0", "MicrosoftOffice", "PowerPoint", "16.0", "", "")]
    [DataRow("Microsoft Office/16.0", "MicrosoftOffice", "Microsoft Office", "16.0", "", "")]
    [DataRow("PowerSharp/0.1.0", "PowerSharp", "PowerSharp", "0.1.0", "", "")]
    public void Parse_ProducerStrings_SplitIntoProducerVersionPlatformAndBuild(
        string text,
        string producer,
        string productName,
        string version,
        string platform,
        string build)
    {
        var generator = OdfGenerator.Parse(text);

        Assert.AreEqual(text, generator.Raw);
        Assert.AreEqual(Enum.Parse<OdfProducer>(producer), generator.Producer);
        Assert.AreEqual(productName, generator.ProductName);
        Assert.AreEqual(Version.Parse(version), generator.Version);
        Assert.AreEqual(platform, generator.Platform);
        Assert.AreEqual(build, generator.Build);
    }

    [TestMethod]
    [DataRow("LibreOffice/7.6.4.1$Windows_X86_64 LibreOffice_project/abc", true)]
    [DataRow("OpenOffice.org/3.2$Win32", true)]
    [DataRow("Calligra/3.2.1", false)]
    [DataRow("PowerPoint/16.0", false)]
    [DataRow("PowerSharp/0.1.0", false)]
    [DataRow("SomethingElse/1.0", false)]
    [DataRow("", false)]
    public void IsOpenOfficeLineage_FollowsTheProducer(string text, bool expected)
    {
        Assert.AreEqual(expected, OdfGenerator.Parse(text).IsOpenOfficeLineage);
    }

    [TestMethod]
    [DataRow("libreoffice/7.5")]
    [DataRow("LIBREOFFICE/7.5")]
    [DataRow("  LibreOffice/7.5  ")]
    public void Parse_NameCaseAndSurroundingSpace_AreIgnoredForTheProducer(string text)
    {
        var generator = OdfGenerator.Parse(text);

        Assert.AreEqual(OdfProducer.LibreOffice, generator.Producer);
        Assert.AreEqual(new Version(7, 5), generator.Version);
        Assert.AreEqual(text.Trim(), generator.Raw);
    }

    [TestMethod]
    public void Parse_NameWithoutSlash_IsAProductWithoutVersion()
    {
        var generator = OdfGenerator.Parse("LibreOffice");

        Assert.AreEqual(OdfProducer.LibreOffice, generator.Producer);
        Assert.AreEqual("LibreOffice", generator.ProductName);
        Assert.IsNull(generator.Version);
        Assert.AreEqual(string.Empty, generator.Platform);
        Assert.AreEqual(string.Empty, generator.Build);
    }

    [TestMethod]
    public void Parse_VersionWithSuffix_KeepsTheLeadingNumbers()
    {
        var generator = OdfGenerator.Parse("LibreOffice/7.6m2$Linux");

        Assert.AreEqual(new Version(7, 6), generator.Version);
        Assert.AreEqual("Linux", generator.Platform);
    }

    [TestMethod]
    public void Parse_VersionWithoutNumbers_HasNoVersion()
    {
        var generator = OdfGenerator.Parse("LibreOffice/dev$Linux");

        Assert.IsNull(generator.Version);
        Assert.AreEqual("Linux", generator.Platform);
        Assert.AreEqual(OdfProducer.LibreOffice, generator.Producer);
    }

    [TestMethod]
    public void Parse_HugeVersionNumber_HasNoVersionAndDoesNotOverflow()
    {
        var generator = OdfGenerator.Parse("LibreOffice/99999999999999999999.1");

        Assert.IsNull(generator.Version);
    }

    [TestMethod]
    public void Parse_UnknownProduct_IsUnknownWithTheTextKept()
    {
        var generator = OdfGenerator.Parse("Some Exporter/2.1 build 7");

        Assert.AreEqual(OdfProducer.Unknown, generator.Producer);
        Assert.AreEqual("Some Exporter", generator.ProductName);
        Assert.AreEqual(new Version(2, 1), generator.Version);
        Assert.AreEqual("build 7", generator.Build);
        Assert.AreEqual("Some Exporter/2.1 build 7", generator.Raw);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void Parse_MissingGenerator_IsUnknownAndEmpty(string? text)
    {
        var generator = OdfGenerator.Parse(text);

        Assert.AreEqual(OdfProducer.Unknown, generator.Producer);
        Assert.AreEqual(string.Empty, generator.Raw);
        Assert.IsNull(generator.Version);
    }

    [TestMethod]
    public void Parse_VeryLongText_IsCapped()
    {
        var generator = OdfGenerator.Parse("LibreOffice/7.0 " + new string('x', 100_000));

        Assert.AreEqual(OdfProducer.LibreOffice, generator.Producer);
        Assert.AreEqual(512, generator.Raw.Length);
    }

    [TestMethod]
    public void Parse_UnderGermanCulture_ReadsTheVersionInvariantly()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("de-DE");

            var generator = OdfGenerator.Parse("LibreOffice/7.6.4.1$Linux");

            Assert.AreEqual(new Version(7, 6, 4, 1), generator.Version);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public void RecordGenerator_FirstNonEmptyValueWins()
    {
        using var run = new Run();

        Assert.AreEqual(OdfProducer.Unknown, run.Table.Generator.Producer);
        run.Table.RecordGenerator(null);
        run.Table.RecordGenerator("  ");
        OdfGenerator recorded = run.Table.RecordGenerator("LibreOffice/7.6.4.1$Windows_X86_64 LibreOffice_project/abc");
        OdfGenerator later = run.Table.RecordGenerator("Calligra/3.2");

        Assert.AreEqual(OdfProducer.LibreOffice, recorded.Producer);
        Assert.AreEqual(recorded, later);
        Assert.AreEqual(recorded, run.Table.Generator);
        Assert.AreEqual("abc", run.Table.Generator.Build);
    }
}
