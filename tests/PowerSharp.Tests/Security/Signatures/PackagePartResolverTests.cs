// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="PackagePartResolver"/> (T32.05.01, FR-SEC-111, FR-SEC-112, FR-SEC-234, TR-SEC-005): the references of a signature are served from the
/// parts and the relationships of one package and from nothing else. The part names, the content types and the relationship vocabulary are literals of
/// ECMA-376 Part 2; the expected bytes are the ones the fixture was built from.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-111")]
[Requirement("FR-SEC-112")]
[Requirement("FR-SEC-234")]
public sealed class PackagePartResolverTests
{
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string SlideRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
    private const string HyperlinkRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string RelationshipsType = "application/vnd.openxmlformats-package.relationships+xml";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string Slide1WithType = Slide1 + "?ContentType=" + SlideType;

    private const string SlideXml = "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">slide one</p:sld>";
    private static readonly byte[] s_imageBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01, 0xFF];

    private sealed class Run : IDisposable
    {
        private readonly MemoryStream _source;

        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var builder = new OpcBuilder();
            builder.AddPackageRelationship(OfficeDocument, "ppt/presentation.xml", id: "rId1");
            var presentation = new BuilderPart("/ppt/presentation.xml", PresentationType, "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
            presentation.AddRelationship(SlideRelationship, "slides/slide1.xml", id: "rId7");
            presentation.AddRelationship(HyperlinkRelationship, "http://example.com/a?b=c", OpcTargetMode.External, id: "rId9");
            builder.AddPart(presentation);
            builder.AddPart(Slide1, SlideType, SlideXml);
            builder.AddPart("/ppt/media/caf%C3%A9.png", "image/png", s_imageBytes);
            _source = new MemoryStream(builder.Build(), writable: false);
            Package = OpcPackage.Open(_source, new PackageReadOptions(), Scope);
            Resolver = new PackagePartResolver(Package);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PackagePartResolver Resolver { get; }

        public byte[] Read(string reference)
        {
            PackageReferenceError error = Resolver.TryResolve(reference, out PackageReference resolved);
            Assert.AreEqual(PackageReferenceError.None, error, reference);
            using Stream stream = Resolver.Open(resolved);
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        public void Dispose()
        {
            Package.Dispose();
            _source.Dispose();
            Scope.Dispose();
        }
    }

    // ---- parts ----

    [TestMethod]
    public void Open_PartReference_ServesTheBytesOfThePart()
    {
        using var run = new Run();

        Assert.AreEqual(SlideXml, Encoding.UTF8.GetString(run.Read(Slide1WithType)));
        Assert.AreEqual(SlideXml, Encoding.UTF8.GetString(run.Read(Slide1)), "The content type of a reference is optional.");
        CollectionAssert.AreEqual(s_imageBytes, run.Read("/ppt/media/caf%C3%A9.png"));
    }

    [TestMethod]
    public void TryResolve_NameInAnotherCaseOrWithUnencodedNonAsciiCharacters_NamesTheSamePart()
    {
        using var run = new Run();

        // Part names are the same part up to the case of ASCII letters (FR-PKG-103), and a non-ASCII character is the same as its percent-encoding (FR-PKG-102).
        Assert.AreEqual(PackageReferenceError.None, run.Resolver.TryResolve("/PPT/Slides/SLIDE1.xml", out PackageReference resolved));
        Assert.AreEqual(PartName.Parse(Slide1), resolved.Part);
        CollectionAssert.AreEqual(s_imageBytes, run.Read("/ppt/media/caf\u00E9.png"));
    }

    [TestMethod]
    public void TryResolve_ValidReference_KeepsThePartAndTheDeclaredContentType()
    {
        using var run = new Run();

        Assert.AreEqual(PackageReferenceError.None, run.Resolver.TryResolve(Slide1WithType, out PackageReference resolved));

        Assert.AreEqual("/ppt/slides/slide1.xml", resolved.Part.Value);
        Assert.AreEqual(SlideType, resolved.ContentType);
        Assert.AreEqual(PackageReferenceError.None, run.Resolver.TryResolve(Slide1, out resolved));
        Assert.IsNull(resolved.ContentType);
    }

    [TestMethod]
    [DataRow(null, nameof(PackageReferenceError.NotAPartName))]
    [DataRow("", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("ppt/slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("#idPackageObject", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("http://example.com/ppt/slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("file:///C:/ppt/slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("//server/share/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("\\\\server\\share\\slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/../ppt/slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/./slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt//slides/slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/slides/slide1.xml/", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt\\slides\\slide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/slides/%73lide1.xml", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/slides/slide1.xml#fragment", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/slides/slide1.xml?ContentType=a/b#fragment", nameof(PackageReferenceError.NotAPartName))]
    [DataRow("/ppt/slides/slide1.xml?", nameof(PackageReferenceError.UnsupportedQuery))]
    [DataRow("/ppt/slides/slide1.xml?ContentType=", nameof(PackageReferenceError.UnsupportedQuery))]
    [DataRow("/ppt/slides/slide1.xml?contenttype=application/xml", nameof(PackageReferenceError.UnsupportedQuery))]
    [DataRow("/ppt/slides/slide1.xml?Other=1", nameof(PackageReferenceError.UnsupportedQuery))]
    [DataRow("/ppt/slides/slide1.xml?ContentType=a/b\r\nX", nameof(PackageReferenceError.UnsupportedQuery))]
    public void TryParse_ReferenceThatIsNotAPartName_IsRejectedWithTheReason(string? reference, string expected)
    {
        Assert.AreEqual(Enum.Parse<PackageReferenceError>(expected), PackagePartResolver.TryParse(reference, out PackageReference parsed));
        Assert.AreEqual(default, parsed);
    }

    [TestMethod]
    public void TryResolve_PartThatDoesNotExist_IsMissing()
    {
        using var run = new Run();

        Assert.AreEqual(PackageReferenceError.PartMissing, run.Resolver.TryResolve("/ppt/slides/slide2.xml", out PackageReference resolved));
        Assert.AreEqual(default, resolved);
        Assert.AreEqual(PackageReferenceError.PartMissing, run.Resolver.TryResolve("/ppt/slides/_rels/slide1.xml.rels", out _), "A part without relationships has no relationships part.");
        Assert.AreEqual(PackageReferenceError.PartMissing, run.Resolver.TryResolve("/ppt/nothing/_rels/x.xml.rels", out _), "Nor does a part that does not exist.");
        Assert.IsEmpty(run.Resolver.Served);
    }

    // ---- the content type of a reference (FR-SEC-112) ----

    [TestMethod]
    [DataRow(SlideType, true)]
    [DataRow("APPLICATION/VND.OPENXMLFORMATS-OFFICEDOCUMENT.PRESENTATIONML.SLIDE+XML", true)]
    [DataRow("application/vnd.openxmlformats-officedocument.presentationml.slide%2Bxml", true)]
    [DataRow("application/xml", false)]
    [DataRow(SlideType + "; x=1", false)]
    [DataRow("not a media type", false)]
    public void TryResolve_ContentTypeQuery_MustBeTheContentTypeOfThePart(string declared, bool matches)
    {
        using var run = new Run();

        PackageReferenceError error = run.Resolver.TryResolve(Slide1 + "?ContentType=" + declared, out PackageReference resolved);

        Assert.AreEqual(matches ? PackageReferenceError.None : PackageReferenceError.ContentTypeMismatch, error);
        Assert.AreEqual(matches, resolved != default);
    }

    // ---- relationships parts ----

    [TestMethod]
    public void Open_PackageRelationshipsPart_ServesTheRelationshipsAsXml()
    {
        using var run = new Run();

        byte[] bytes = run.Read("/_rels/.rels?ContentType=" + RelationshipsType);

        Relationship[] relationships = ReadRelationships(bytes);
        Assert.HasCount(1, relationships);
        Assert.AreEqual(new Relationship("rId1", OfficeDocument, "ppt/presentation.xml", TargetMode.Internal), relationships[0]);
    }

    [TestMethod]
    public void Open_RelationshipsPartOfAPart_ServesIdTypeTargetAndModeInOrder()
    {
        using var run = new Run();

        byte[] bytes = run.Read("/ppt/_rels/presentation.xml.rels?ContentType=" + RelationshipsType);

        Relationship[] relationships = ReadRelationships(bytes);
        Assert.HasCount(2, relationships);
        Assert.AreEqual(new Relationship("rId7", SlideRelationship, "slides/slide1.xml", TargetMode.Internal), relationships[0]);
        Assert.AreEqual(new Relationship("rId9", HyperlinkRelationship, "http://example.com/a?b=c", TargetMode.External), relationships[1]);
    }

    [TestMethod]
    public void TryResolve_RelationshipsPartWithAnotherContentType_IsAMismatch()
    {
        using var run = new Run();

        Assert.AreEqual(PackageReferenceError.ContentTypeMismatch, run.Resolver.TryResolve("/_rels/.rels?ContentType=application/xml", out _));
    }

    // ---- what was served (FR-SEC-234) ----

    [TestMethod]
    public void Served_ListsEveryOpenedReferenceInOrderIncludingRepeats()
    {
        using var run = new Run();

        _ = run.Read(Slide1WithType);
        _ = run.Read("/_rels/.rels");
        _ = run.Read(Slide1WithType);

        Assert.HasCount(3, run.Resolver.Served);
        Assert.AreEqual("/ppt/slides/slide1.xml", run.Resolver.Served[0].Part.Value);
        Assert.AreEqual("/_rels/.rels", run.Resolver.Served[1].Part.Value);
        Assert.AreEqual(run.Resolver.Served[0], run.Resolver.Served[2]);
    }

    [TestMethod]
    public void Open_ReferenceThatWasNotResolved_ThrowsAndServesNothing()
    {
        using var run = new Run();
        PackageReference missing = new(PartName.Parse("/ppt/slides/slide9.xml"), null);

        PackageReferenceException exception = Assert.Throws<PackageReferenceException>(() => run.Resolver.Open(missing));

        Assert.AreEqual(PackageReferenceError.PartMissing, exception.Error);
        Assert.IsEmpty(run.Resolver.Served);
    }

    // ---- the XmlResolver that a signature library is given (FR-SEC-111) ----

    [TestMethod]
    public void ResolveUri_PartReference_MapsToTheUriSpaceOfTheResolver()
    {
        using var run = new Run();

        Uri uri = run.Resolver.ResolveUri(null, Slide1WithType);

        Assert.AreEqual("psp-package://package" + Slide1WithType, uri.OriginalString);

        // A URI under the prefix maps to itself, and the base URI is ignored.
        Uri again = run.Resolver.ResolveUri(new Uri("http://example.com/base/"), uri.OriginalString);
        Assert.AreEqual(uri.OriginalString, again.OriginalString);
    }

    [TestMethod]
    [DataRow("http://example.com/x.dtd")]
    [DataRow("https://example.com/x.dtd")]
    [DataRow("file:///C:/Windows/win.ini")]
    [DataRow("ftp://example.com/x")]
    [DataRow("\\\\server\\share\\x")]
    [DataRow("x.dtd")]
    [DataRow("../x.dtd")]
    [DataRow("")]
    public void ResolveUri_AnythingButAPartName_Throws(string reference)
    {
        using var run = new Run();

        PackageReferenceException exception = Assert.Throws<PackageReferenceException>(() => run.Resolver.ResolveUri(new Uri("psp-package://package/ppt/slides/slide1.xml"), reference));

        Assert.AreEqual(PackageReferenceError.NotAPartName, exception.Error);
        Assert.DoesNotContain(reference.Length == 0 ? "\0" : reference, exception.Message, "The text of the reference is not part of the message.");
    }

    [TestMethod]
    public void GetEntity_UriOfAnotherScheme_Throws()
    {
        using var run = new Run();

        Assert.Throws<PackageReferenceException>(() => run.Resolver.GetEntity(new Uri("http://example.com/x"), null, typeof(Stream)));
        Assert.Throws<PackageReferenceException>(() => run.Resolver.GetEntity(new Uri("file:///C:/Windows/win.ini"), null, typeof(Stream)));
        Assert.IsEmpty(run.Resolver.Served);
    }

    [TestMethod]
    public void GetEntity_MappedUri_ServesTheStreamAndOnlyAsAStream()
    {
        using var run = new Run();
        Uri uri = run.Resolver.ResolveUri(null, Slide1WithType);

        using (var stream = (Stream)run.Resolver.GetEntity(uri, null, typeof(Stream))!)
        using (var reader = new StreamReader(stream, Encoding.UTF8))
        {
            Assert.AreEqual(SlideXml, reader.ReadToEnd());
        }

        PackageReferenceException exception = Assert.Throws<PackageReferenceException>(() => run.Resolver.GetEntity(uri, null, typeof(string)));
        Assert.AreEqual(PackageReferenceError.UnsupportedObjectType, exception.Error);
        Assert.HasCount(1, run.Resolver.Served);
    }

    [TestMethod]
    [DataRow("<!DOCTYPE a [<!ENTITY e SYSTEM \"http://127.0.0.1:9/never.txt\">]><a>&e;</a>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e SYSTEM \"file:///C:/Windows/win.ini\">]><a>&e;</a>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e SYSTEM \"\\\\\\\\127.0.0.1\\\\share\\\\x\">]><a>&e;</a>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e SYSTEM \"never.txt\">]><a>&e;</a>")]
    [DataRow("<!DOCTYPE a SYSTEM \"http://127.0.0.1:9/never.dtd\"><a/>")]
    [DataRow("<!DOCTYPE a [<!ENTITY % p SYSTEM \"http://127.0.0.1:9/never.ent\"> %p;]><a/>")]
    public void XmlReaderWithTheResolver_DtdThatNamesAnExternalResource_FailsWithoutFetching(string xml)
    {
        using var run = new Run();

        // What the signature library does with the input of a transform: DTD processing on, and the resolver that it was given.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = run.Resolver, MaxCharactersFromEntities = 1_000 };

        Exception exception = Assert.Throws<Exception>(() =>
        {
            using var reader = XmlReader.Create(new StringReader(xml), settings);
            while (reader.Read())
            {
            }
        });

        Assert.IsTrue(exception is PackageReferenceException || exception.InnerException is PackageReferenceException, exception.ToString());
        Assert.IsEmpty(run.Resolver.Served);
    }

    [TestMethod]
    public void Constructor_NullPackage_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new PackagePartResolver(null!));
    }

    // ---- helpers ----

    private static Relationship[] ReadRelationships(byte[] bytes)
    {
        var document = new XmlDocument { XmlResolver = null };
        using var stream = new MemoryStream(bytes);
        document.Load(XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }));
        Assert.AreEqual("Relationships", document.DocumentElement!.LocalName);
        Assert.AreEqual(RelationshipsNamespace, document.DocumentElement.NamespaceURI);
        return
        [
            .. document.DocumentElement.ChildNodes.Cast<XmlElement>().Select(static e => new Relationship(
                e.GetAttribute("Id"),
                e.GetAttribute("Type"),
                e.GetAttribute("Target"),
                e.GetAttribute("TargetMode") == "External" ? TargetMode.External : TargetMode.Internal)),
        ];
    }
}
