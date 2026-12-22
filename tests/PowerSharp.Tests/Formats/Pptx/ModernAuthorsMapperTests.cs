// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the modern authors part (<see cref="ModernAuthorsMapper"/>, T07.16.03, SR-DOM-050, SR-DOM-057): the authors of <c>p188:authorLst</c> with their GUID, name,
/// initials, user ID and provider ID are read into the comment authors of a presentation and written back with braced upper-case GUIDs, and what the model does not know is
/// kept. The documents and the expected texts are written by hand from [MS-PPTX] 2.1.6 and 5.14.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-050")]
[Requirement("SR-DOM-057")]
public sealed class ModernAuthorsMapperTests
{
    private const string PartName = "/ppt/authors.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string X = "urn:test:x";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private const string IdAda = "{0A1B2C3D-4E5F-4A6B-8C7D-9E0F1A2B3C4D}";
    private const string IdGrace = "{F0E1D2C3-B4A5-4968-8776-655443322110}";

    private static readonly Guid s_seed = new("5d0c2c7e-81f0-4b1a-9f55-3f3f0a6c7d11");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // One read of one part into a presentation: what was read, kept and reported.
    private sealed class Loaded : IDisposable
    {
        private readonly bool _ownsPresentation;

        public Loaded(string xml, Presentation? presentation = null)
        {
            _ownsPresentation = presentation is null;
            Presentation = presentation ?? Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink = new RecordingDiagnosticsSink();
            PartNode = new TestNode("authors part");
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            Count = ModernAuthorsMapper.Read(context, reader, Presentation, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public TestNode PartNode { get; }

        public int Count { get; }

        public CommentAuthorCollection Authors => Presentation.CommentAuthors;

        public string Write()
        {
            return WritePart(Presentation, PartNode);
        }

        public void Dispose()
        {
            if (_ownsPresentation)
            {
                Presentation.Dispose();
            }
        }
    }

    private static string WritePart(Presentation presentation, ModelNode? partNode)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope);
            ModernAuthorsMapper.Write(writer, emitter, presentation, partNode);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The preserved fragments of unknown namespaces are written as self-contained XML, so they carry their own namespace declarations: the comparison is of
    // the infoset (names, attribute order, text) without the declarations.
    private static void AssertSameXml(string expected, string actual)
    {
        XElement expectedRoot = WithoutDeclarations(expected);
        XElement actualRoot = WithoutDeclarations(actual);
        Assert.IsTrue(XNode.DeepEquals(expectedRoot, actualRoot), actual);
    }

    private static XElement WithoutDeclarations(string xml)
    {
        XElement root = XDocument.Parse(xml).Root!;
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    private static string List(string content, string extraNamespaces = "")
    {
        return Declaration + "<p188:authorLst xmlns:p188=\"" + P188 + "\"" + extraNamespaces + ">" + content + "</p188:authorLst>";
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_Authors_MapEveryAttribute()
    {
        string xml = List(
            "<p188:author id=\"" + IdAda + "\" name=\"Ada Lovelace\" initials=\"AL\" userId=\"S::ada@example.org::7\" providerId=\"AD\"/>"
            + "<p188:author id=\"" + IdGrace + "\" name=\"Grace Hopper\" userId=\"grace\" providerId=\"None\"/>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        CommentAuthor ada = loaded.Authors[0];
        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), ada.ModernId);
        Assert.AreEqual("Ada Lovelace", ada.Name);
        Assert.AreEqual("AL", ada.Initials);
        Assert.AreEqual("S::ada@example.org::7", ada.UserId);
        Assert.AreEqual("AD", ada.ProviderId);
        Assert.IsNull(ada.LegacyId);

        CommentAuthor grace = loaded.Authors[1];
        Assert.AreEqual(new Guid("f0e1d2c3-b4a5-4968-8776-655443322110"), grace.ModernId);
        Assert.AreEqual(string.Empty, grace.Initials);
        Assert.AreEqual("grace", grace.UserId);
        Assert.AreEqual("None", grace.ProviderId);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_AuthorWithoutUserIdAndProviderId_ReadsThemAsNullWithoutDiagnostic()
    {
        using var loaded = new Loaded(List("<p188:author id=\"" + IdAda + "\" name=\"A\"/>"));

        Assert.IsNull(loaded.Authors[0].UserId);
        Assert.IsNull(loaded.Authors[0].ProviderId);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ReservesTheGuids_SoANewAuthorGetsAnotherOne()
    {
        using var loaded = new Loaded(List("<p188:author id=\"" + IdAda + "\" name=\"A\" userId=\"u\" providerId=\"p\"/>"));

        CommentAuthor added = loaded.Authors.Add("B", "B");

        Assert.IsNotNull(added.ModernId);
        Assert.AreNotEqual(loaded.Authors[0].ModernId, added.ModernId);
        Assert.IsTrue(loaded.Authors.IsModernIdUsed(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d")));
    }

    [TestMethod]
    public void Read_ColorIndexOfAnAuthor_IsItsPositionInTheList()
    {
        string xml = List(
            "<p188:author id=\"" + IdAda + "\" name=\"A\"/>"
            + "<p188:author id=\"" + IdGrace + "\" name=\"B\"/>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Authors[0].ColorIndex);
        Assert.AreEqual(1, loaded.Authors[1].ColorIndex);
    }

    [TestMethod]
    public void Read_GuidWithoutBracesInLowerCase_IsAcceptedAndWrittenBracedInUpperCase()
    {
        using var loaded = new Loaded(List("<p188:author id=\"0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d\" name=\"A\" userId=\"u\" providerId=\"p\"/>"));

        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), loaded.Authors[0].ModernId);
        Assert.IsTrue(loaded.Write().Contains("id=\"" + IdAda + "\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Read_MissingOrInvalidId_GivesTheAuthorADistinctGuid()
    {
        string xml = List("<p188:author name=\"A\"/><p188:author id=\"not-a-guid\" name=\"B\"/>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.IsNotNull(loaded.Authors[0].ModernId);
        Assert.IsNotNull(loaded.Authors[1].ModernId);
        Assert.AreNotEqual(loaded.Authors[0].ModernId, loaded.Authors[1].ModernId);
        Assert.IsTrue(loaded.Sink.Codes.Count > 0);
    }

    [TestMethod]
    public void Read_RepeatedGuid_GivesTheLaterAuthorANewGuidAndReportsPs2109()
    {
        string xml = List(
            "<p188:author id=\"" + IdAda + "\" name=\"First\"/>"
            + "<p188:author id=\"" + IdAda + "\" name=\"Second\"/>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), loaded.Authors[0].ModernId);
        Assert.IsNotNull(loaded.Authors[1].ModernId);
        Assert.AreNotEqual(loaded.Authors[0].ModernId, loaded.Authors[1].ModernId);
        Assert.AreEqual("Second", loaded.Authors[1].Name);
        loaded.Sink.AssertCodes("PS2109");
    }

    [TestMethod]
    public void Read_ARootThatIsNotTheAuthorList_ReportsPs2108AndReadsNothing()
    {
        string xml = Declaration + "<p188:cmLst xmlns:p188=\"" + P188 + "\"><p188:author id=\"" + IdAda + "\" name=\"A\"/></p188:cmLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Count);
        Assert.AreEqual(0, loaded.Authors.Count);
        loaded.Sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_AnAuthorListInTheLegacyNamespace_IsNotTheAuthorList()
    {
        string xml = Declaration + "<p:authorLst xmlns:p=\"" + P + "\"><p:author id=\"" + IdAda + "\" name=\"A\"/></p:authorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Count);
        loaded.Sink.AssertCodes("PS2108");
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_AuthorsOfTheModel_AreTheExactPart()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = presentation.CommentAuthors.AddLoaded("Ada <Lovelace>", "AL", legacyId: null, new Guid("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d"), "S::ada@example.org::7", "AD", 0);
        _ = presentation.CommentAuthors.AddLoaded("Grace", string.Empty, legacyId: null, new Guid("f0e1d2c3-b4a5-4968-8776-655443322110"), null, null, 1);

        string text = WritePart(presentation, partNode: null);

        string expected = Declaration
            + "<p188:authorLst xmlns:p188=\"" + P188 + "\">"
            + "<p188:author id=\"" + IdAda + "\" name=\"Ada &lt;Lovelace&gt;\" initials=\"AL\" userId=\"S::ada@example.org::7\" providerId=\"AD\" />"
            + "<p188:author id=\"" + IdGrace + "\" name=\"Grace\" userId=\"Grace\" providerId=\"None\" />"
            + "</p188:authorLst>";
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    public void Write_AnAuthorMadeByAdd_HasABracedUpperCaseGuidAndTheDefaultIdentity()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor author = presentation.CommentAuthors.Add("Reviewer", "R");

        string text = WritePart(presentation, partNode: null);

        string id = "{" + author.ModernId!.Value.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant() + "}";
        string expected = Declaration
            + "<p188:authorLst xmlns:p188=\"" + P188 + "\">"
            + "<p188:author id=\"" + id + "\" name=\"Reviewer\" initials=\"R\" userId=\"Reviewer\" providerId=\"None\" />"
            + "</p188:authorLst>";
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    public void Write_AuthorWithoutAModernId_IsLeftOut()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = presentation.CommentAuthors.AddLoaded("Legacy", "L", 3, modernId: null, "u", "p", 0);

        Assert.IsFalse(ModernAuthorsMapper.HasAuthors(presentation));
        Assert.AreEqual(Declaration + "<p188:authorLst xmlns:p188=\"" + P188 + "\" />", WritePart(presentation, partNode: null));
        _ = presentation.CommentAuthors.Add("Modern", "M");
        Assert.IsTrue(ModernAuthorsMapper.HasAuthors(presentation));
    }

    [TestMethod]
    public void Write_ACharacterThatXmlForbids_IsEscapedAndReadsBack()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = presentation.CommentAuthors.Add("Bell\u0007", "B");

        string text = WritePart(presentation, partNode: null);

        Assert.IsTrue(text.Contains("name=\"Bell_x0007_\"", StringComparison.Ordinal), text);
        using var loaded = new Loaded(text);
        Assert.AreEqual("Bell\u0007", loaded.Authors[0].Name);
    }

    // ---- round trips and preservation -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_AnAuthorsPartOfPowerPoint_IsWrittenBackByteForByte()
    {
        string xml = List(
            "<p188:author id=\"" + IdAda + "\" name=\"Ada Lovelace\" initials=\"AL\" userId=\"S::ada@example.org::7\" providerId=\"AD\" />"
            + "<p188:author id=\"" + IdGrace + "\" name=\"Grace Hopper\" initials=\"GH\" userId=\"grace@example.org\" providerId=\"Windows Live\" />");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_UnknownAttributesChildrenAndExtensionsOfAnAuthor_AreKept()
    {
        string xml = List(
            "<p188:author id=\"" + IdAda + "\" name=\"A\" userId=\"u\" providerId=\"p\" x:flag=\"1\">"
            + "<x:note>kept</x:note>"
            + "<p188:extLst>"
            + "<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:one /></p:ext>"
            + "<p188:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:two /></p188:ext>"
            + "</p188:extLst>"
            + "</p188:author>",
            " xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"");

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.Authors[0].HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownContentOfTheListItself_StaysBetweenTheAuthors()
    {
        string xml = List(
            "<x:before />"
            + "<p188:author id=\"" + IdAda + "\" name=\"A\" userId=\"A\" providerId=\"None\" />"
            + "<x:between />"
            + "<p188:author id=\"" + IdGrace + "\" name=\"B\" userId=\"B\" providerId=\"None\" />"
            + "<x:after />",
            " xmlns:x=\"" + X + "\" x:version=\"2\"");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.IsTrue(loaded.PartNode.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AnEmptyExtensionList_IsDroppedAndNotWritten()
    {
        string xml = List("<p188:author id=\"" + IdAda + "\" name=\"A\"><p188:extLst /></p188:author>");

        using var loaded = new Loaded(xml);

        Assert.IsFalse(loaded.Authors[0].HasPreserved);
        Assert.AreEqual(List("<p188:author id=\"" + IdAda + "\" name=\"A\" userId=\"A\" providerId=\"None\" />"), loaded.Write());
    }

    [TestMethod]
    public void Write_AfterTheModelChanged_WritesTheNewValuesAndKeepsWhatIsPreserved()
    {
        string xml = List(
            "<p188:author id=\"" + IdAda + "\" name=\"A\" initials=\"A\" userId=\"old\" providerId=\"p\" x:keep=\"yes\">"
            + "<p188:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:one /></p:ext></p188:extLst>"
            + "</p188:author>",
            " xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"");
        using var loaded = new Loaded(xml);

        loaded.Authors[0].Name = "Renamed";
        loaded.Authors[0].Initials = string.Empty;
        loaded.Authors[0].ProviderId = null;

        string expected = xml
            .Replace("name=\"A\"", "name=\"Renamed\"", StringComparison.Ordinal)
            .Replace(" initials=\"A\"", string.Empty, StringComparison.Ordinal)
            .Replace(" providerId=\"p\"", " providerId=\"None\"", StringComparison.Ordinal);
        AssertSameXml(expected, loaded.Write());
    }

    // ---- both parts -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void BothParts_ReadIntoOneCollectionAndEachWritesItsOwnAuthors()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor legacy = presentation.CommentAuthors.AddLoaded("Legacy", "L", 2, modernId: null, null, null, 0);
        using var loaded = new Loaded(List("<p188:author id=\"" + IdAda + "\" name=\"Modern\" initials=\"M\" userId=\"u\" providerId=\"p\"/>"), presentation);

        Assert.AreEqual(2, presentation.CommentAuthors.Count);
        Assert.AreSame(legacy, presentation.CommentAuthors[0]);
        Assert.AreEqual(1, presentation.CommentAuthors[1].ColorIndex);
        string text = loaded.Write();
        Assert.IsTrue(text.Contains("name=\"Modern\"", StringComparison.Ordinal), text);
        Assert.IsFalse(text.Contains("Legacy", StringComparison.Ordinal), text);
    }
}
