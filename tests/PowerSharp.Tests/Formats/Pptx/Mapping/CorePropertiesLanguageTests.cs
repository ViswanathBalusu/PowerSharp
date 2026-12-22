// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Mapping;

/// <summary>
/// Tests of the language of the text elements of the core properties part (T07.17.07, FR-PKG-202, FR-PKG-205): <c>xml:lang</c> survives load and save,
/// also when another property changes, and it is not written for a text that the model changed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-202")]
[Requirement("FR-PKG-205")]
public sealed class CorePropertiesLanguageTests
{
    private const string Cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private const string Dc = "http://purl.org/dc/elements/1.1/";
    private const string DcTerms = "http://purl.org/dc/terms/";
    private const string Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    private static readonly XNamespace s_cp = Cp;
    private static readonly XNamespace s_dc = Dc;
    private static readonly XName s_lang = XNamespace.Xml + "lang";

    private static string Part(string children)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
            + "<cp:coreProperties xmlns:cp=\"" + Cp + "\" xmlns:dc=\"" + Dc + "\" xmlns:dcterms=\"" + DcTerms
            + "\" xmlns:xsi=\"" + Xsi + "\">" + children + "</cp:coreProperties>";
    }

    private static CoreProperties Read(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        CoreProperties target = new DocumentProperties().Core;
        CorePropertiesMapper.Read(stream, scope, null, target);
        return target;
    }

    private static XElement Root(CoreProperties source)
    {
        using var stream = new MemoryStream();
        CorePropertiesMapper.Write(source, stream);
        return XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!;
    }

    private const string Every =
        "<dc:title xml:lang=\"de-DE\">Quartalsbericht</dc:title><dc:subject xml:lang=\"fr\">Finances</dc:subject><dc:creator xml:lang=\"en-GB\">Ada</dc:creator>"
        + "<cp:keywords xml:lang=\"ja-JP\">k</cp:keywords><dc:description xml:lang=\"es\">Borrador</dc:description>"
        + "<cp:lastModifiedBy xml:lang=\"it\">Grace</cp:lastModifiedBy><cp:revision xml:lang=\"en\">7</cp:revision>"
        + "<cp:category xml:lang=\"pt-BR\">Relatorios</cp:category><cp:contentStatus xml:lang=\"nl\">Final</cp:contentStatus>"
        + "<dc:identifier xml:lang=\"sv\">id-42</dc:identifier><dc:language xml:lang=\"en-US\">en-US</dc:language><cp:version xml:lang=\"da\">1.2</cp:version>";

    [TestMethod]
    public void RoundTrip_EveryTextElement_KeepsItsLanguage()
    {
        XElement root = Root(Read(Part(Every)));

        (XName Name, string Lang)[] expected =
        [
            (s_dc + "title", "de-DE"),
            (s_dc + "subject", "fr"),
            (s_dc + "creator", "en-GB"),
            (s_cp + "keywords", "ja-JP"),
            (s_dc + "description", "es"),
            (s_cp + "lastModifiedBy", "it"),
            (s_cp + "revision", "en"),
            (s_cp + "category", "pt-BR"),
            (s_cp + "contentStatus", "nl"),
            (s_dc + "identifier", "sv"),
            (s_dc + "language", "en-US"),
            (s_cp + "version", "da"),
        ];
        foreach ((XName name, string lang) in expected)
        {
            Assert.AreEqual(lang, (string?)root.Element(name)?.Attribute(s_lang), name.LocalName);
        }
    }

    [TestMethod]
    public void RoundTrip_ElementWithoutLanguage_StaysWithoutLanguage()
    {
        XElement root = Root(Read(Part("<dc:title xml:lang=\"de\">Titel</dc:title><dc:creator>Ada</dc:creator>")));

        Assert.AreEqual("de", (string?)root.Element(s_dc + "title")?.Attribute(s_lang));
        Assert.IsNull(root.Element(s_dc + "creator")!.Attribute(s_lang));
    }

    [TestMethod]
    public void Save_AfterAnotherPropertyChanged_KeepsTheLanguageOfTheUntouchedTexts()
    {
        CoreProperties core = Read(Part(Every));
        core.Creator = "Someone else";
        core.Created = new DateTimeOffset(2020, 1, 2, 3, 4, 5, TimeSpan.Zero);

        XElement root = Root(core);

        Assert.AreEqual("de-DE", (string?)root.Element(s_dc + "title")?.Attribute(s_lang));
        Assert.AreEqual("es", (string?)root.Element(s_dc + "description")?.Attribute(s_lang));
        Assert.AreEqual("en-US", (string?)root.Element(s_dc + "language")?.Attribute(s_lang));
    }

    [TestMethod]
    public void Save_AfterTheTextChanged_DropsTheLanguageOfThatElementOnly()
    {
        CoreProperties core = Read(Part(Every));
        core.Title = "Annual report";

        XElement root = Root(core);

        Assert.AreEqual("Annual report", (string)root.Element(s_dc + "title")!);
        Assert.IsNull(root.Element(s_dc + "title")!.Attribute(s_lang), "The tag declared the language of the old text.");
        Assert.AreEqual("fr", (string?)root.Element(s_dc + "subject")?.Attribute(s_lang));
    }

    [TestMethod]
    public void Save_TextSetToTheLoadedValueAgain_KeepsTheLanguage()
    {
        CoreProperties core = Read(Part(Every));
        core.Title = "Annual report";
        core.Title = "Quartalsbericht";

        Assert.AreEqual("de-DE", (string?)Root(core).Element(s_dc + "title")?.Attribute(s_lang));
    }

    [TestMethod]
    public void Save_ElementRemovedByTheModel_WritesNoElementAndNoTag()
    {
        CoreProperties core = Read(Part(Every));
        core.Subject = null;

        XElement root = Root(core);

        Assert.IsNull(root.Element(s_dc + "subject"));
        Assert.AreEqual("it", (string?)root.Element(s_cp + "lastModifiedBy")?.Attribute(s_lang));
    }

    [TestMethod]
    public void Save_NewTextOnAnElementTheFileDidNotHave_HasNoLanguage()
    {
        CoreProperties core = Read(Part("<dc:title xml:lang=\"de\">Titel</dc:title>"));
        core.Subject = "Neu";

        Assert.IsNull(Root(core).Element(s_dc + "subject")!.Attribute(s_lang));
    }

    [TestMethod]
    public void RoundTrip_EscapedText_KeepsTheLanguage()
    {
        // The model holds the decoded text, so the comparison must not be made against the escaped form.
        XElement root = Root(Read(Part("<dc:title xml:lang=\"de\">A_x0001_B</dc:title>")));

        Assert.AreEqual("de", (string?)root.Element(s_dc + "title")?.Attribute(s_lang));
        Assert.AreEqual("A_x0001_B", (string)root.Element(s_dc + "title")!);
    }

    [TestMethod]
    public void Clone_KeepsTheLanguages()
    {
        CoreProperties core = Read(Part(Every));

        XElement root = Root(core.Clone());

        Assert.AreEqual("de-DE", (string?)root.Element(s_dc + "title")?.Attribute(s_lang));
        Assert.AreEqual("da", (string?)root.Element(s_cp + "version")?.Attribute(s_lang));
    }

    [TestMethod]
    public void Read_ASecondTimeWithoutTheTag_RemovesTheEarlierLanguage()
    {
        CoreProperties core = Read(Part("<dc:title xml:lang=\"de\">Titel</dc:title>"));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Part("<dc:title>Titel</dc:title>")));
        CorePropertiesMapper.Read(stream, scope, null, core);

        Assert.IsNull(Root(core).Element(s_dc + "title")!.Attribute(s_lang));
    }
}
