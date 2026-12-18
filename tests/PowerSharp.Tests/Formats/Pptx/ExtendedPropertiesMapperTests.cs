// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the mapper of the extended properties part (<see cref="ExtendedPropertiesMapper"/>, T07.17.02, SR-DOM-062, SR-DOM-063, SR-DOM-066): vectors of the
/// heading pairs and the titles of parts, the scalar elements, the statistics that follow the save policy, <c>TotalTime</c> in minutes and the unknown elements that
/// are kept. The expected texts are written out from the schema of the part, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-062")]
[Requirement("SR-DOM-063")]
[Requirement("SR-DOM-066")]
public sealed class ExtendedPropertiesMapperTests
{
    private const string Ep = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
    private const string Vt = "http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes";
    private const string PartName = "/docProps/app.xml";

    private static readonly XNamespace s_ep = Ep;
    private static readonly XNamespace s_vt = Vt;
    private static readonly Guid s_seed = new("5b1f7e0c-2d94-4a63-9c18-e47a30d5b2f1");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Part(string children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Properties xmlns=\"" + Ep + "\" xmlns:vt=\"" + Vt + "\">" + children + "</Properties>";
    }

    private static ExtendedProperties Read(string xml, RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        ExtendedProperties target = new DocumentProperties().Extended;
        ExtendedPropertiesMapper.Read(context, reader, target);
        return target;
    }

    private static string Write(ExtendedProperties source)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        ExtendedPropertiesMapper.Write(source, scope, stream);
        sink.AssertNone();
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static XElement Root(ExtendedProperties source)
    {
        return XDocument.Parse(Write(source)).Root!;
    }

    private static string Vector(string baseType, params string[] items)
    {
        return "<vt:vector size=\"" + items.Length + "\" baseType=\"" + baseType + "\">" + string.Concat(items) + "</vt:vector>";
    }

    private static string Variant(string inner)
    {
        return "<vt:variant>" + inner + "</vt:variant>";
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ScalarElements_FillTheirProperties()
    {
        ExtendedProperties extended = Read(Part(
            "<Template>Office Theme</Template><Manager>Boss</Manager><Company>Contoso</Company><PresentationFormat>Widescreen</PresentationFormat>"
            + "<HyperlinkBase>https://example.test/base/</HyperlinkBase><Application>Microsoft Office PowerPoint</Application><AppVersion>16.0000</AppVersion>"
            + "<DocSecurity>4</DocSecurity><ScaleCrop>false</ScaleCrop><LinksUpToDate>true</LinksUpToDate><SharedDoc>0</SharedDoc><HyperlinksChanged>1</HyperlinksChanged>"
            + "<TotalTime>125</TotalTime><Pages>3</Pages><Words>40</Words><Characters>200</Characters><CharactersWithSpaces>240</CharactersWithSpaces><Lines>12</Lines>"
            + "<Paragraphs>9</Paragraphs><Slides>5</Slides><Notes>2</Notes><HiddenSlides>1</HiddenSlides><MMClips>4</MMClips>"));

        Assert.AreEqual("Office Theme", extended.Template);
        Assert.AreEqual("Boss", extended.Manager);
        Assert.AreEqual("Contoso", extended.Company);
        Assert.AreEqual("Widescreen", extended.PresentationFormat);
        Assert.AreEqual("https://example.test/base/", extended.HyperlinkBase);
        Assert.AreEqual("Microsoft Office PowerPoint", extended.Application);
        Assert.AreEqual("16.0000", extended.AppVersion);
        Assert.AreEqual(4, extended.DocSecurity);
        Assert.AreEqual(false, extended.ScaleCrop);
        Assert.AreEqual(true, extended.LinksUpToDate);
        Assert.AreEqual(false, extended.SharedDoc);
        Assert.AreEqual(true, extended.HyperlinksChanged);
        Assert.AreEqual(TimeSpan.FromMinutes(125), extended.TotalEditingTime);
        Assert.AreEqual(3, extended.Pages);
        Assert.AreEqual(40, extended.Words);
        Assert.AreEqual(200, extended.Characters);
        Assert.AreEqual(240, extended.CharactersWithSpaces);
        Assert.AreEqual(12, extended.Lines);
        Assert.AreEqual(9, extended.Paragraphs);
        Assert.AreEqual(5, extended.Slides);
        Assert.AreEqual(2, extended.Notes);
        Assert.AreEqual(1, extended.HiddenSlides);
        Assert.AreEqual(4, extended.MultimediaClips);
        Assert.AreEqual(0, extended.Preserved.Count);
    }

    [TestMethod]
    public void Read_AbsentElements_LeaveThePropertiesNull()
    {
        ExtendedProperties extended = Read(Part("<Application>Tool</Application>"));

        Assert.AreEqual("Tool", extended.Application);
        Assert.IsNull(extended.Company);
        Assert.IsNull(extended.TotalEditingTime);
        Assert.IsNull(extended.ScaleCrop);
        Assert.IsNull(extended.Slides);
        Assert.IsNull(extended.HasDigitalSignature);
        Assert.IsEmpty(extended.HeadingPairs);
        Assert.IsEmpty(extended.TitlesOfParts);
    }

    [TestMethod]
    public void Read_EmptyStringElement_IsTheEmptyString()
    {
        ExtendedProperties extended = Read(Part("<Company/><Manager></Manager>"));

        Assert.AreEqual(string.Empty, extended.Company);
        Assert.AreEqual(string.Empty, extended.Manager);
    }

    [TestMethod]
    public void Read_HeadingPairsAndTitlesOfParts_AsPowerPointWritesThem()
    {
        ExtendedProperties extended = Read(Part(
            "<HeadingPairs>"
            + Vector("variant", Variant("<vt:lpstr>Theme</vt:lpstr>"), Variant("<vt:i4>1</vt:i4>"), Variant("<vt:lpstr>Slide Titles</vt:lpstr>"), Variant("<vt:i4>2</vt:i4>"))
            + "</HeadingPairs><TitlesOfParts>"
            + Vector("lpstr", "<vt:lpstr>Office Theme</vt:lpstr>", "<vt:lpstr>Welcome</vt:lpstr>", "<vt:lpstr>Agenda</vt:lpstr>")
            + "</TitlesOfParts>"));

        AssertSequence(extended.HeadingPairs, new HeadingPair("Theme", 1), new HeadingPair("Slide Titles", 2));
        AssertSequence(extended.TitlesOfParts, "Office Theme", "Welcome", "Agenda");
    }

    [TestMethod]
    public void Read_HeadingPairsWithGapsAndForeignVariants_KeepsTheWellFormedPairs()
    {
        // A name without a count, a count without a name, and a variant of another type: only (name, count) in a row make a pair.
        ExtendedProperties extended = Read(Part(
            "<HeadingPairs>"
            + Vector(
                "variant",
                Variant("<vt:i4>9</vt:i4>"),
                Variant("<vt:lpstr>Lonely</vt:lpstr>"),
                Variant("<vt:lpstr>Fonts Used</vt:lpstr>"),
                Variant("<vt:i4>3</vt:i4>"),
                Variant("<vt:bool>true</vt:bool>"),
                Variant("<vt:lpstr>Slides</vt:lpstr>"),
                Variant("<vt:i4>4</vt:i4>"))
            + "</HeadingPairs>"));

        AssertSequence(extended.HeadingPairs, new HeadingPair("Fonts Used", 3), new HeadingPair("Slides", 4));
    }

    [TestMethod]
    public void Read_EmptyVectors_GiveEmptyLists()
    {
        ExtendedProperties extended = Read(Part("<HeadingPairs><vt:vector size=\"0\" baseType=\"variant\"/></HeadingPairs><TitlesOfParts/>"));

        Assert.IsEmpty(extended.HeadingPairs);
        Assert.IsEmpty(extended.TitlesOfParts);
    }

    [TestMethod]
    public void Read_InvalidInteger_IsReportedAndLeftNull()
    {
        var sink = new RecordingDiagnosticsSink();

        ExtendedProperties extended = Read(Part("<Slides>many</Slides><Words>7</Words>"), sink);

        Assert.IsNull(extended.Slides);
        Assert.AreEqual(7, extended.Words);
        sink.AssertCount("PS0410", 1);
    }

    [TestMethod]
    public void Read_NegativeStatistic_IsClampedAndReported()
    {
        var sink = new RecordingDiagnosticsSink();

        ExtendedProperties extended = Read(Part("<Slides>-3</Slides>"), sink);

        Assert.AreEqual(0, extended.Slides);
        sink.AssertCount("PS0411", 1);
    }

    [TestMethod]
    public void Read_RepeatedElement_TheFirstOneWins()
    {
        ExtendedProperties extended = Read(Part("<Company>First</Company><Company>Second</Company><Slides>2</Slides><Slides>9</Slides>"));

        Assert.AreEqual("First", extended.Company);
        Assert.AreEqual(2, extended.Slides);
    }

    [TestMethod]
    public void Read_UnknownElements_AreKept()
    {
        ExtendedProperties extended = Read(Part(
            "<Company>C</Company>"
            + "<HLinks>" + Vector("variant", Variant("<vt:lpstr>Link</vt:lpstr>"), Variant("<vt:i4>5</vt:i4>")) + "</HLinks>"
            + "<x:future xmlns:x=\"urn:example:x\" a=\"b\">1</x:future>"));

        Assert.AreEqual("C", extended.Company);
        PreservedPayload[] kept = [.. extended.Preserved];
        Assert.HasCount(2, kept);
        Assert.AreEqual(Ep, kept[0].NamespaceUri);
        Assert.AreEqual("HLinks", kept[0].LocalName);
        Assert.AreEqual(PreservedAnchorKind.PartLevel, kept[0].Anchor.Kind);
        Assert.AreEqual("urn:example:x", kept[1].NamespaceUri);
        Assert.AreEqual("future", kept[1].LocalName);
    }

    [TestMethod]
    public void Read_DigSig_SetsTheFlagAndKeepsTheElement()
    {
        ExtendedProperties extended = Read(Part("<DigSig><vt:blob>AAECAw==</vt:blob></DigSig>"));

        Assert.AreEqual(true, extended.HasDigitalSignature);
        PreservedPayload signature = extended.Preserved.Single();
        Assert.AreEqual("DigSig", signature.LocalName);
    }

    [TestMethod]
    public void Read_RootThatIsNotProperties_ReadsNothing()
    {
        ExtendedProperties extended = Read("<?xml version=\"1.0\"?><Other xmlns=\"" + Ep + "\"><Company>X</Company></Other>");

        Assert.IsNull(extended.Company);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_ScalarProperties_GiveTheElementsWithInvariantText()
    {
        ExtendedProperties extended = new DocumentProperties().Extended;
        extended.Application = "PowerSharp";
        extended.AppVersion = "1.0000";
        extended.Company = "Contoso & Sons";
        extended.Manager = string.Empty;
        extended.ScaleCrop = false;
        extended.LinksUpToDate = true;
        extended.DocSecurity = 0;
        extended.TotalEditingTime = TimeSpan.FromMinutes(90);
        extended.Slides = 12;
        extended.Words = 1234567;

        XElement root = Root(extended);

        Assert.AreEqual(s_ep + "Properties", root.Name);
        Assert.AreEqual("PowerSharp", (string?)root.Element(s_ep + "Application"));
        Assert.AreEqual("1.0000", (string?)root.Element(s_ep + "AppVersion"));
        Assert.AreEqual("Contoso & Sons", (string?)root.Element(s_ep + "Company"));
        Assert.AreEqual(string.Empty, (string?)root.Element(s_ep + "Manager"));
        Assert.AreEqual("false", (string?)root.Element(s_ep + "ScaleCrop"));
        Assert.AreEqual("true", (string?)root.Element(s_ep + "LinksUpToDate"));
        Assert.AreEqual("0", (string?)root.Element(s_ep + "DocSecurity"));
        Assert.AreEqual("90", (string?)root.Element(s_ep + "TotalTime"));
        Assert.AreEqual("12", (string?)root.Element(s_ep + "Slides"));
        Assert.AreEqual("1234567", (string?)root.Element(s_ep + "Words"));
        Assert.IsNull(root.Element(s_ep + "Template"), "A property that is null is not written.");
        Assert.IsNull(root.Element(s_ep + "Pages"));
    }

    [TestMethod]
    public void Write_NothingSet_GivesAnEmptyRootWithoutTheVariantNamespace()
    {
        string text = Write(new DocumentProperties().Extended);

        XElement root = XDocument.Parse(text).Root!;
        Assert.AreEqual(s_ep + "Properties", root.Name);
        Assert.IsFalse(root.HasElements);
        Assert.DoesNotContain("docPropsVTypes", text);
    }

    // SR-DOM-066: the file holds whole minutes, the model a TimeSpan; the writer truncates.
    [TestMethod]
    [DataRow(0L, "0")]
    [DataRow(59_999L, "0")]
    [DataRow(60_000L, "1")]
    [DataRow(7_499_999L, "124")]
    [DataRow(7_500_000L, "125")]
    [DataRow(86_400_000L, "1440")]
    public void Write_TotalTime_TruncatesToWholeMinutes(long milliseconds, string expected)
    {
        ExtendedProperties extended = new DocumentProperties().Extended;
        extended.TotalEditingTime = TimeSpan.FromMilliseconds(milliseconds);

        Assert.AreEqual(expected, (string?)Root(extended).Element(s_ep + "TotalTime"));
    }

    [TestMethod]
    public void Write_NegativeTotalTime_IsZero()
    {
        ExtendedProperties extended = new DocumentProperties().Extended;
        extended.TotalEditingTime = TimeSpan.FromMinutes(-5);

        Assert.AreEqual("0", (string?)Root(extended).Element(s_ep + "TotalTime"));
    }

    [TestMethod]
    public void Write_HeadingPairsAndTitles_AsVectors()
    {
        ExtendedProperties extended = Read(Part(
            "<HeadingPairs>"
            + Vector("variant", Variant("<vt:lpstr>Theme</vt:lpstr>"), Variant("<vt:i4>1</vt:i4>"), Variant("<vt:lpstr>Slide Titles</vt:lpstr>"), Variant("<vt:i4>2</vt:i4>"))
            + "</HeadingPairs><TitlesOfParts>"
            + Vector("lpstr", "<vt:lpstr>Office Theme</vt:lpstr>", "<vt:lpstr>One</vt:lpstr>", "<vt:lpstr>Two</vt:lpstr>")
            + "</TitlesOfParts>"));

        XElement root = Root(extended);

        XElement pairs = root.Element(s_ep + "HeadingPairs")!.Element(s_vt + "vector")!;
        Assert.AreEqual("4", (string?)pairs.Attribute("size"));
        Assert.AreEqual("variant", (string?)pairs.Attribute("baseType"));
        string[] flat = [.. pairs.Elements(s_vt + "variant").Select(static variant => variant.Elements().Single().Name.LocalName + ":" + variant.Value)];
        AssertSequence(flat, "lpstr:Theme", "i4:1", "lpstr:Slide Titles", "i4:2");
        XElement titles = root.Element(s_ep + "TitlesOfParts")!.Element(s_vt + "vector")!;
        Assert.AreEqual("3", (string?)titles.Attribute("size"));
        Assert.AreEqual("lpstr", (string?)titles.Attribute("baseType"));
        AssertSequence(titles.Elements(s_vt + "lpstr").Select(static item => item.Value), "Office Theme", "One", "Two");
    }

    [TestMethod]
    public void Write_VariantTypesNamespace_IsDeclaredOnTheRootWhenUsed()
    {
        ExtendedProperties extended = Read(Part("<TitlesOfParts>" + Vector("lpstr", "<vt:lpstr>A</vt:lpstr>") + "</TitlesOfParts>"));

        string text = Write(extended);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<Properties xmlns=\"" + Ep + "\" xmlns:vt=\"" + Vt + "\">", text);
    }

    // ---- statistics policy ------------------------------------------------------------------------------------------------------------

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed, TimeProvider = new TestClock() });
    }

    private static void AddSlideWithTitle(Presentation presentation, string title)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var shape = new TextShape(ShapeKind.TextBox);
        slide.Shapes.Shapes.Add(shape);
        TextBody body = shape.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun(title);
        shape.Placeholder = new Placeholder(PlaceholderType.Title);
    }

    [TestMethod]
    public void Write_StatisticsFollowTheSavePolicy()
    {
        Presentation presentation = NewPresentation();
        AddSlideWithTitle(presentation, "Hello world");

        // Always: recomputed into the copy, and the mapper writes what the copy holds.
        ExtendedProperties always = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { Statistics = StatisticsPolicy.Always }).Extended;
        XElement computed = Root(always);
        Assert.AreEqual("1", (string?)computed.Element(s_ep + "Slides"));
        Assert.AreEqual("2", (string?)computed.Element(s_ep + "Words"));
        Assert.IsNotNull(computed.Element(s_ep + "TitlesOfParts"));
        Assert.IsNotNull(computed.Element(s_ep + "HeadingPairs"));

        // Preserve: the statistics the presentation holds are written, and a presentation without them has none.
        ExtendedProperties preserved = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { Statistics = StatisticsPolicy.Preserve }).Extended;
        XElement kept = Root(preserved);
        Assert.IsNull(kept.Element(s_ep + "Slides"));
        Assert.IsNull(kept.Element(s_ep + "Words"));
    }

    [TestMethod]
    public void Write_LoadedStatisticsStayWhenThePolicyPreserves()
    {
        Presentation presentation = NewPresentation();
        AddSlideWithTitle(presentation, "Hello world");
        presentation.Properties.Extended.Slides = 900;
        presentation.Properties.Extended.Words = 77;
        presentation.Properties.Extended.Characters = 1234;

        ExtendedProperties copy = PropertyUpdatePolicy.Prepare(presentation, new SaveOptions { Statistics = StatisticsPolicy.Preserve }).Extended;
        XElement root = Root(copy);

        Assert.AreEqual("900", (string?)root.Element(s_ep + "Slides"));
        Assert.AreEqual("77", (string?)root.Element(s_ep + "Words"));
        Assert.AreEqual("1234", (string?)root.Element(s_ep + "Characters"));
    }

    // ---- digital signature ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_DigSigRead_IsWrittenBack()
    {
        ExtendedProperties extended = Read(Part("<DigSig><vt:blob>AAECAw==</vt:blob></DigSig>"));

        XElement signature = Root(extended).Element(s_ep + "DigSig")!;

        Assert.AreEqual("AAECAw==", (string?)signature.Element(s_vt + "blob"));
    }

    [TestMethod]
    public void Write_HasDigitalSignatureWithoutElement_WritesAnEmptyBlob()
    {
        ExtendedProperties extended = new DocumentProperties().Extended;
        extended.HasDigitalSignature = true;

        XElement signature = Root(extended).Element(s_ep + "DigSig")!;

        Assert.IsNotNull(signature.Element(s_vt + "blob"));
        Assert.AreEqual(string.Empty, signature.Value);
    }

    [TestMethod]
    public void Write_DigSigNotDeclared_IsNotWritten()
    {
        ExtendedProperties extended = Read(Part("<DigSig><vt:blob>AAECAw==</vt:blob></DigSig>"));
        extended.HasDigitalSignature = false;

        Assert.IsNull(Root(extended).Element(s_ep + "DigSig"));
    }

    // ---- round trips ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_ReadThenWriteThenRead_KeepsEverything()
    {
        ExtendedProperties first = Read(Part(
            "<TotalTime>12</TotalTime><Words>5</Words><Application>Microsoft Office PowerPoint</Application><PresentationFormat>On-screen Show (4:3)</PresentationFormat>"
            + "<Paragraphs>2</Paragraphs><Slides>3</Slides><Notes>1</Notes><HiddenSlides>0</HiddenSlides><MMClips>0</MMClips><ScaleCrop>false</ScaleCrop>"
            + "<HeadingPairs>" + Vector("variant", Variant("<vt:lpstr>Slide Titles</vt:lpstr>"), Variant("<vt:i4>3</vt:i4>")) + "</HeadingPairs>"
            + "<TitlesOfParts>" + Vector("lpstr", "<vt:lpstr>A</vt:lpstr>", "<vt:lpstr>B</vt:lpstr>", "<vt:lpstr>C</vt:lpstr>") + "</TitlesOfParts>"
            + "<Company>Contoso</Company><LinksUpToDate>false</LinksUpToDate><SharedDoc>false</SharedDoc><HyperlinksChanged>false</HyperlinksChanged><AppVersion>16.0000</AppVersion>"));

        ExtendedProperties second = Read(Write(first));

        Assert.AreEqual(first.TotalEditingTime, second.TotalEditingTime);
        Assert.AreEqual(first.Words, second.Words);
        Assert.AreEqual(first.Application, second.Application);
        Assert.AreEqual(first.PresentationFormat, second.PresentationFormat);
        Assert.AreEqual(first.Paragraphs, second.Paragraphs);
        Assert.AreEqual(first.Slides, second.Slides);
        Assert.AreEqual(first.Notes, second.Notes);
        Assert.AreEqual(first.HiddenSlides, second.HiddenSlides);
        Assert.AreEqual(first.MultimediaClips, second.MultimediaClips);
        Assert.AreEqual(first.ScaleCrop, second.ScaleCrop);
        Assert.AreEqual(first.Company, second.Company);
        Assert.AreEqual(first.LinksUpToDate, second.LinksUpToDate);
        Assert.AreEqual(first.SharedDoc, second.SharedDoc);
        Assert.AreEqual(first.HyperlinksChanged, second.HyperlinksChanged);
        Assert.AreEqual(first.AppVersion, second.AppVersion);
        CollectionAssert.AreEqual(first.HeadingPairs.ToArray(), second.HeadingPairs.ToArray());
        CollectionAssert.AreEqual(first.TitlesOfParts.ToArray(), second.TitlesOfParts.ToArray());
    }

    [TestMethod]
    public void RoundTrip_UnknownElementsAndRootAttributes_AreKept()
    {
        string xml = "<?xml version=\"1.0\"?><Properties xmlns=\"" + Ep + "\" xmlns:vt=\"" + Vt + "\" xmlns:x=\"urn:example:x\" x:flag=\"on\">"
            + "<Company>C</Company>"
            + "<HLinks>" + Vector("variant", Variant("<vt:lpstr>Link</vt:lpstr>"), Variant("<vt:i4>5</vt:i4>")) + "</HLinks>"
            + "<x:future a=\"b\"><x:deep>1</x:deep></x:future></Properties>";

        ExtendedProperties extended = Read(xml);
        XElement root = Root(extended);

        XNamespace x = "urn:example:x";
        Assert.AreEqual("on", (string?)root.Attribute(x + "flag"));
        Assert.AreEqual("C", (string?)root.Element(s_ep + "Company"));
        XElement links = root.Element(s_ep + "HLinks")!;
        string[] values = [.. links.Descendants().Where(static element => !element.HasElements).Select(static element => element.Value)];
        AssertSequence(values, "Link", "5");
        XElement future = root.Element(x + "future")!;
        Assert.AreEqual("b", (string?)future.Attribute("a"));
        Assert.AreEqual("1", (string?)future.Element(x + "deep"));
    }

    [TestMethod]
    public void RoundTrip_CharactersThatXmlForbidsAndLookLikeEscapes_AreKept()
    {
        ExtendedProperties extended = new DocumentProperties().Extended;
        extended.Company = "bell\u0007 and _x0041_";

        ExtendedProperties again = Read(Write(extended));

        Assert.AreEqual(extended.Company, again.Company);
    }

    [TestMethod]
    public void Write_TwiceFromTheSameModel_GivesTheSameBytes()
    {
        ExtendedProperties extended = Read(Part("<Company>X</Company><TitlesOfParts>" + Vector("lpstr", "<vt:lpstr>A</vt:lpstr>") + "</TitlesOfParts>"));

        Assert.AreEqual(Write(extended), Write(extended));
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private readonly ShapeKind _kind;
        private TextBody? _textBody;

        public TextShape(ShapeKind kind)
        {
            _kind = kind;
        }

        public override ShapeKind Kind => _kind;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
