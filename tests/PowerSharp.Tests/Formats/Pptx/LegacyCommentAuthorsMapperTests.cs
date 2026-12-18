// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the legacy comment authors part (<see cref="LegacyCommentAuthorsMapper"/>, T07.16.01, SR-DOM-040, SR-DOM-041): the authors of <c>p:cmAuthorLst</c> with
/// their attributes and the <c>p15:presenceInfo</c> extension are read into the comment authors of a presentation and written back, and what the model does not know is
/// kept. The documents and the expected texts are written by hand from ECMA-376 Part 1 section 19.4.2 and [MS-PPTX] 2.2.10.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-040")]
[Requirement("SR-DOM-041")]
public sealed class LegacyCommentAuthorsMapperTests
{
    private const string PartName = "/ppt/commentAuthors.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    private const string X = "urn:test:x";
    private const string PresenceUri = "{19B8F6BF-5375-455C-9EA6-DF929625EA0E}";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    // p15 joins the understood namespaces of the reader at M4 (spec 06); here the reader of a deck of that milestone is used.
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default.With(P15) };

    private static readonly Guid s_seed = new("5d0c2c7e-81f0-4b1a-9f55-3f3f0a6c7d11");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // One read of one part into a new presentation: what was read, kept and reported.
    private sealed class Loaded : IDisposable
    {
        public Loaded(string xml)
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink = new RecordingDiagnosticsSink();
            PartNode = new TestNode("authors part");
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            Count = LegacyCommentAuthorsMapper.Read(context, reader, Presentation, recorder);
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
            Presentation.Dispose();
        }
    }

    private static string WritePart(Presentation presentation, ModelNode? partNode)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope);
            LegacyCommentAuthorsMapper.Write(writer, emitter, presentation, partNode);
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
        return Declaration + "<p:cmAuthorLst xmlns:p=\"" + P + "\"" + extraNamespaces + ">" + content + "</p:cmAuthorLst>";
    }

    private static string Presence(string userId, string providerId)
    {
        return "<p:extLst><p:ext uri=\"" + PresenceUri + "\"><p15:presenceInfo userId=\"" + userId + "\" providerId=\"" + providerId + "\" /></p:ext></p:extLst>";
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_AuthorsWithAndWithoutPresenceInfo_MapEveryAttribute()
    {
        string xml = List(
            "<p:cmAuthor id=\"0\" name=\"Ada Lovelace\" initials=\"AL\" lastIdx=\"3\" clrIdx=\"0\">"
            + Presence("S::ada@example.org::7", "AD")
            + "</p:cmAuthor>"
            + "<p:cmAuthor id=\"5\" name=\"Grace Hopper\" initials=\"GH\" lastIdx=\"0\" clrIdx=\"2\"/>",
            " xmlns:p15=\"" + P15 + "\"");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.AreEqual(2, loaded.Authors.Count);
        CommentAuthor ada = loaded.Authors[0];
        Assert.AreEqual("Ada Lovelace", ada.Name);
        Assert.AreEqual("AL", ada.Initials);
        Assert.AreEqual(0u, ada.LegacyId);
        Assert.IsNull(ada.ModernId);
        Assert.AreEqual(0, ada.ColorIndex);
        Assert.AreEqual(3u, ada.LegacyIndexes.LastIdx);
        Assert.AreEqual("S::ada@example.org::7", ada.UserId);
        Assert.AreEqual("AD", ada.ProviderId);

        CommentAuthor grace = loaded.Authors[1];
        Assert.AreEqual("Grace Hopper", grace.Name);
        Assert.AreEqual("GH", grace.Initials);
        Assert.AreEqual(5u, grace.LegacyId);
        Assert.AreEqual(2, grace.ColorIndex);
        Assert.AreEqual(0u, grace.LegacyIndexes.LastIdx);
        Assert.IsNull(grace.UserId);
        Assert.IsNull(grace.ProviderId);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ReservesTheIdsAndKeepsLastIdx_SoNewNumbersFollowThem()
    {
        string xml = List(
            "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"7\" clrIdx=\"0\"/>"
            + "<p:cmAuthor id=\"5\" name=\"B\" initials=\"B\" lastIdx=\"0\" clrIdx=\"1\"/>");

        using var loaded = new Loaded(xml);

        CommentAuthor added = loaded.Authors.Add("C", "C");
        Assert.AreEqual(6u, added.LegacyId);
        Assert.AreEqual(8u, loaded.Authors[0].LegacyIndexes.Allocate());
        Assert.AreEqual(1u, loaded.Authors[1].LegacyIndexes.Allocate());
    }

    [TestMethod]
    public void Read_UnbracedLowerCaseUri_IsTheSameExtension()
    {
        string xml = List(
            "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\">"
            + "<p:extLst><p:ext uri=\"19b8f6bf-5375-455c-9ea6-df929625ea0e\"><p15:presenceInfo userId=\"u\" providerId=\"p\"/></p:ext></p:extLst>"
            + "</p:cmAuthor>",
            " xmlns:p15=\"" + P15 + "\"");

        using var loaded = new Loaded(xml);

        Assert.AreEqual("u", loaded.Authors[0].UserId);
        Assert.AreEqual("p", loaded.Authors[0].ProviderId);
    }

    [TestMethod]
    public void Read_PresenceInfoWithOneAttribute_LeavesTheOtherNull()
    {
        string xml = List(
            "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\">"
            + "<p:extLst><p:ext uri=\"" + PresenceUri + "\"><p15:presenceInfo providerId=\"Windows Live\"/></p:ext></p:extLst>"
            + "</p:cmAuthor>",
            " xmlns:p15=\"" + P15 + "\"");

        using var loaded = new Loaded(xml);

        Assert.IsNull(loaded.Authors[0].UserId);
        Assert.AreEqual("Windows Live", loaded.Authors[0].ProviderId);
    }

    [TestMethod]
    public void Read_MissingAttributes_ReadAsEmptyOrZeroWithPs0410()
    {
        using var loaded = new Loaded(List("<p:cmAuthor/>"));

        Assert.AreEqual(1, loaded.Count);
        CommentAuthor author = loaded.Authors[0];
        Assert.AreEqual(string.Empty, author.Name);
        Assert.AreEqual(string.Empty, author.Initials);
        Assert.AreEqual(0, author.ColorIndex);
        Assert.AreEqual(0u, author.LegacyIndexes.LastIdx);

        // A missing id is not a value: the author gets the first free legacy ID.
        Assert.AreEqual(0u, author.LegacyId);
        Assert.AreEqual(5, loaded.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_RepeatedId_GivesTheLaterAuthorTheNextFreeIdAndReportsPs2109()
    {
        string xml = List(
            "<p:cmAuthor id=\"4\" name=\"First\" initials=\"F\" lastIdx=\"1\" clrIdx=\"0\"/>"
            + "<p:cmAuthor id=\"4\" name=\"Second\" initials=\"S\" lastIdx=\"2\" clrIdx=\"1\"/>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(4u, loaded.Authors[0].LegacyId);
        Assert.AreEqual(5u, loaded.Authors[1].LegacyId);
        Assert.AreEqual("Second", loaded.Authors[1].Name);
        loaded.Sink.AssertCodes("PS2109");
    }

    [TestMethod]
    public void Read_ARootThatIsNotTheAuthorList_ReportsPs2108AndReadsNothing()
    {
        string xml = Declaration + "<p:cmLst xmlns:p=\"" + P + "\"><p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\"/></p:cmLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Count);
        Assert.AreEqual(0, loaded.Authors.Count);
        loaded.Sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_AnEmptyList_ReadsNoAuthor()
    {
        using var loaded = new Loaded(Declaration + "<p:cmAuthorLst xmlns:p=\"" + P + "\"/>");

        Assert.AreEqual(0, loaded.Count);
        loaded.Sink.AssertNone();
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_AuthorsOfTheModel_AreTheExactPart()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor ada = presentation.CommentAuthors.Add("Ada Lovelace", "AL");
        ada.UserId = "S::ada@example.org::7";
        ada.ProviderId = "AD";
        ada.LegacyIndexes.DeclareLastIdx(3);
        CommentAuthor grace = presentation.CommentAuthors.Add("Grace <Hopper> & Co", "GH");
        grace.UserId = null;
        grace.ProviderId = null;
        grace.ColorIndex = 2;

        string text = WritePart(presentation, partNode: null);

        string expected = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cmAuthor id=\"0\" name=\"Ada Lovelace\" initials=\"AL\" lastIdx=\"3\" clrIdx=\"0\">"
            + Presence("S::ada@example.org::7", "AD")
            + "</p:cmAuthor>"
            + "<p:cmAuthor id=\"1\" name=\"Grace &lt;Hopper&gt; &amp; Co\" initials=\"GH\" lastIdx=\"0\" clrIdx=\"2\" />"
            + "</p:cmAuthorLst>";
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    public void Write_AnAuthorMadeByAdd_GetsTheNameAsUserIdAndProviderNone()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = presentation.CommentAuthors.Add("Reviewer", "R");

        string text = WritePart(presentation, partNode: null);

        Assert.IsTrue(text.Contains("<p15:presenceInfo userId=\"Reviewer\" providerId=\"None\" />", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void Write_OneOfUserIdAndProviderId_WritesOnlyThatAttribute()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor author = presentation.CommentAuthors.Add("A", "A");
        author.UserId = null;
        author.ProviderId = "AD";

        string text = WritePart(presentation, partNode: null);

        Assert.IsTrue(text.Contains("<p15:presenceInfo providerId=\"AD\" />", StringComparison.Ordinal), text);
        Assert.IsFalse(text.Contains("userId", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void Write_AuthorWithoutALegacyId_IsLeftOutAndTheListCanBeEmpty()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        _ = presentation.CommentAuthors.AddLoaded("Modern", "M", legacyId: null, Guid.NewGuid(), "u", "p", 0);

        Assert.IsFalse(LegacyCommentAuthorsMapper.HasAuthors(presentation));
        string text = WritePart(presentation, partNode: null);

        Assert.AreEqual(Declaration + "<p:cmAuthorLst xmlns:p=\"" + P + "\" />", text);
        _ = presentation.CommentAuthors.Add("Legacy", "L");
        Assert.IsTrue(LegacyCommentAuthorsMapper.HasAuthors(presentation));
    }

    [TestMethod]
    public void Write_ACharacterThatXmlForbids_IsEscapedAndReadsBack()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        CommentAuthor author = presentation.CommentAuthors.Add("Bell\u0007", "B");
        author.UserId = null;
        author.ProviderId = null;

        string text = WritePart(presentation, partNode: null);

        Assert.IsTrue(text.Contains("name=\"Bell_x0007_\"", StringComparison.Ordinal), text);
        using var loaded = new Loaded(text);
        Assert.AreEqual("Bell\u0007", loaded.Authors[0].Name);
    }

    // ---- round trips and preservation -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_AnAuthorsPartOfPowerPoint_IsWrittenBackByteForByte()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cmAuthor id=\"0\" name=\"Ada Lovelace\" initials=\"AL\" lastIdx=\"12\" clrIdx=\"0\">"
            + Presence("S::ada@example.org::7", "AD")
            + "</p:cmAuthor>"
            + "<p:cmAuthor id=\"1\" name=\"Charles Babbage\" initials=\"CB\" lastIdx=\"0\" clrIdx=\"1\" />"
            + "<p:cmAuthor id=\"7\" name=\"\" initials=\"\" lastIdx=\"4\" clrIdx=\"3\">"
            + Presence("anon", "None")
            + "</p:cmAuthor>"
            + "</p:cmAuthorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_ExtensionsOfAnAuthor_KeepTheirOrderAndTheUriAsWritten()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\" xmlns:x=\"" + X + "\">"
            + "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\">"
            + "<p:extLst>"
            + "<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:first a=\"1\" /></p:ext>"
            + "<p:ext uri=\"19b8f6bf-5375-455c-9ea6-df929625ea0e\"><p15:presenceInfo userId=\"u\" providerId=\"p\" /></p:ext>"
            + "<p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:last /></p:ext>"
            + "</p:extLst>"
            + "</p:cmAuthor>"
            + "</p:cmAuthorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual("u", loaded.Authors[0].UserId);
        Assert.IsTrue(loaded.Authors[0].HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_ASecondPresenceExtension_IsPreservedNotLost()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\">"
            + "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\">"
            + "<p:extLst>"
            + "<p:ext uri=\"" + PresenceUri + "\"><p15:presenceInfo userId=\"first\" providerId=\"p\" /></p:ext>"
            + "<p:ext uri=\"" + PresenceUri + "\"><p15:presenceInfo userId=\"second\" providerId=\"q\" /></p:ext>"
            + "</p:extLst>"
            + "</p:cmAuthor>"
            + "</p:cmAuthorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual("first", loaded.Authors[0].UserId);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownAttributesAndChildrenOfAnAuthor_AreKept()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\">"
            + "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\" x:color=\"red\">"
            + "<x:note>kept</x:note>"
            + "<x:other n=\"1\" />"
            + "</p:cmAuthor>"
            + "</p:cmAuthorLst>";

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.Authors[0].HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownContentOfTheListItself_StaysBetweenTheAuthors()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\" x:version=\"2\">"
            + "<x:before />"
            + "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\" />"
            + "<x:between />"
            + "<p:cmAuthor id=\"1\" name=\"B\" initials=\"B\" lastIdx=\"0\" clrIdx=\"1\" />"
            + "<x:after />"
            + "</p:cmAuthorLst>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Count);
        Assert.IsTrue(loaded.PartNode.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void Write_AfterTheModelChanged_WritesTheNewValuesAndKeepsWhatIsPreserved()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:p15=\"" + P15 + "\" xmlns:x=\"" + X + "\">"
            + "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\" x:keep=\"yes\">"
            + "<p:extLst>"
            + "<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:first /></p:ext>"
            + "<p:ext uri=\"" + PresenceUri + "\"><p15:presenceInfo userId=\"old\" providerId=\"p\" /></p:ext>"
            + "</p:extLst>"
            + "</p:cmAuthor>"
            + "</p:cmAuthorLst>";
        using var loaded = new Loaded(xml);
        CommentAuthor author = loaded.Authors[0];

        author.Name = "Renamed";
        author.UserId = "new";
        _ = author.LegacyIndexes.Allocate();

        string expected = xml
            .Replace("name=\"A\"", "name=\"Renamed\"", StringComparison.Ordinal)
            .Replace("lastIdx=\"0\"", "lastIdx=\"1\"", StringComparison.Ordinal)
            .Replace("userId=\"old\"", "userId=\"new\"", StringComparison.Ordinal);
        AssertSameXml(expected, loaded.Write());
    }

    [TestMethod]
    public void Write_APresenceInfoThatTheFileLacked_IsAppendedAfterTheExtensionsOfTheFile()
    {
        string xml = Declaration
            + "<p:cmAuthorLst xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\">"
            + "<p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"0\" clrIdx=\"0\">"
            + "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:first /></p:ext></p:extLst>"
            + "</p:cmAuthor>"
            + "</p:cmAuthorLst>";
        using var loaded = new Loaded(xml);

        loaded.Authors[0].UserId = "u";
        loaded.Authors[0].ProviderId = "p";

        string text = loaded.Write();
        int first = text.IndexOf("<x:first", StringComparison.Ordinal);
        int presence = text.IndexOf("<p:ext uri=\"" + PresenceUri + "\"", StringComparison.Ordinal);
        Assert.IsTrue(first > 0 && presence > first, text);
    }
}
