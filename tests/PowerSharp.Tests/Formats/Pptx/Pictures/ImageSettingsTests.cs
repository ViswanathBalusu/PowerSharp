// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Pictures;

/// <summary>
/// Tests of <see cref="Presentation.ImageSettings"/> and its three places in a PPTX package (T14.01.07, SR-IMG-030 to SR-IMG-032): <c>p:presentation@autoCompressPictures</c> in the
/// presentation part, and <c>p14:defaultImageDpi</c> and <c>p14:discardImageEditData</c> in the presentation properties part. The documents and the expected elements are written
/// by hand from the requirement rows and the extension table of spec 21.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-IMG-030")]
[Requirement("SR-IMG-031")]
[Requirement("SR-IMG-032")]
public sealed class ImageSettingsTests
{
    private const string PresentationPart = "/ppt/presentation.xml";
    private const string PropertiesPart = "/ppt/presProps.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string MainContentType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string DpiUri = "{D31A062A-798A-4329-ABDD-BBA856620510}";
    private const string DiscardUri = "{E76CE94A-603C-4142-B9EB-6D1370010A27}";

    // p14 joins the understood namespaces of the reader at M4 (spec 06), as in the tests of the presentation properties part.
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default.With(P14) };

    // ---- the model ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NewPresentation_HasTheDefaults()
    {
        using var presentation = Presentation.Create();

        ImageSettings settings = presentation.ImageSettings;

        Assert.IsTrue(settings.AutoCompressPictures);
        Assert.IsNull(settings.DefaultTargetPpi);
        Assert.IsFalse(settings.DiscardEditingData);
        Assert.AreEqual(new ImageSettings(), settings);
    }

    [TestMethod]
    public void Assign_IsOneChange_AndEqualSettingsAreNone()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;

        presentation.ImageSettings = new ImageSettings();
        Assert.AreEqual(version, presentation.Version);

        presentation.ImageSettings = new ImageSettings { AutoCompressPictures = false, DefaultTargetPpi = 150, DiscardEditingData = true };
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(new ImageSettings { AutoCompressPictures = false, DefaultTargetPpi = 150, DiscardEditingData = true }, presentation.ImageSettings);
        Assert.IsFalse(presentation.Settings.AutoCompressPictures, "The attribute is one value with two views.");

        presentation.Settings.AutoCompressPictures = true;
        Assert.IsTrue(presentation.ImageSettings.AutoCompressPictures);
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.ImageSettings = null!);
    }

    [TestMethod]
    public void DefaultTargetPpi_Negative_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageSettings { DefaultTargetPpi = -1 });
        Assert.AreEqual(0, new ImageSettings { DefaultTargetPpi = 0 }.DefaultTargetPpi);
    }

    // ---- p:presentation@autoCompressPictures -------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("", true, null)]
    [DataRow(" autoCompressPictures=\"0\"", false, "0")]
    [DataRow(" autoCompressPictures=\"false\"", false, "0")]
    [DataRow(" autoCompressPictures=\"1\"", true, "1")]
    public void AutoCompressPictures_IsReadAndWrittenWhenDeclared(string attribute, bool expected, string? written)
    {
        using Presentation presentation = ReadPresentationPart("<p:presentation xmlns:p=\"" + P + "\"" + attribute + "/>");

        Assert.AreEqual(expected, presentation.ImageSettings.AutoCompressPictures);
        Assert.AreEqual(written, (string?)WritePresentationPart(presentation).Attribute("autoCompressPictures"));
    }

    [TestMethod]
    public void AutoCompressPictures_IsWrittenWhenFalse_AndNotWhenSetBackToTheDefault()
    {
        using var presentation = new Presentation();
        Assert.IsNull(WritePresentationPart(presentation).Attribute("autoCompressPictures"));

        presentation.ImageSettings = new ImageSettings { AutoCompressPictures = false };
        Assert.AreEqual("0", (string?)WritePresentationPart(presentation).Attribute("autoCompressPictures"));

        presentation.ImageSettings = new ImageSettings();
        Assert.IsNull(WritePresentationPart(presentation).Attribute("autoCompressPictures"));
    }

    // ---- the extensions of p:presentationPr -----------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("220", 220)]
    [DataRow("0", 0)]
    [DataRow("32767", 32767)]
    public void DefaultImageDpi_IsReadAndWrittenBack(string value, int expected)
    {
        using var loaded = new Properties(Ext(DpiUri, "<p14:defaultImageDpi val=\"" + value + "\"/>"));

        Assert.AreEqual(expected, loaded.Presentation.ImageSettings.DefaultTargetPpi);
        Assert.IsFalse(loaded.Presentation.ImageSettings.DiscardEditingData);
        loaded.Sink.AssertNone();
        AssertExtensions(loaded.Write(), (DpiUri, "defaultImageDpi", value));
    }

    [TestMethod]
    [DataRow("1", true, "1")]
    [DataRow("true", true, "1")]
    [DataRow("0", false, "0")]
    public void DiscardImageEditData_IsReadAndWrittenBack(string value, bool expected, string written)
    {
        using var loaded = new Properties(Ext(DiscardUri, "<p14:discardImageEditData val=\"" + value + "\"/>"));

        Assert.AreEqual(expected, loaded.Presentation.ImageSettings.DiscardEditingData);
        Assert.IsNull(loaded.Presentation.ImageSettings.DefaultTargetPpi);
        loaded.Sink.AssertNone();
        AssertExtensions(loaded.Write(), (DiscardUri, "discardImageEditData", written));
    }

    [TestMethod]
    public void Extensions_KeepTheirPlaceBesideUnknownOnes()
    {
        const string Unknown = "{11111111-2222-3333-4444-555555555555}";
        using var loaded = new Properties(
            Ext(DiscardUri, "<p14:discardImageEditData val=\"1\"/>")
            + "<p:ext uri=\"" + Unknown + "\"><x:k xmlns:x=\"urn:x\" val=\"7\"/></p:ext>"
            + Ext(DpiUri, "<p14:defaultImageDpi val=\"96\"/>"));

        AssertExtensions(loaded.Write(), (DiscardUri, "discardImageEditData", "1"), (Unknown, "k", "7"), (DpiUri, "defaultImageDpi", "96"));

        loaded.Presentation.ImageSettings = loaded.Presentation.ImageSettings with { DefaultTargetPpi = 150 };
        AssertExtensions(loaded.Write(), (DiscardUri, "discardImageEditData", "1"), (Unknown, "k", "7"), (DpiUri, "defaultImageDpi", "150"));
    }

    [TestMethod]
    public void Extensions_AreReadWithTheDefaultReaderOptions()
    {
        // The default set has no p14 before M4, but the extensions are read as raw XML, so a healthy deck gives no warning about the namespace (PS0653).
        using var loaded = new Properties(
            Ext(DiscardUri, "<p14:discardImageEditData val=\"1\"/>") + Ext(DpiUri, "<p14:defaultImageDpi val=\"96\"/>"),
            mce: null);

        Assert.AreEqual(new ImageSettings { DefaultTargetPpi = 96, DiscardEditingData = true }, loaded.Presentation.ImageSettings);
        loaded.Sink.AssertNone();
        AssertExtensions(loaded.Write(), (DiscardUri, "discardImageEditData", "1"), (DpiUri, "defaultImageDpi", "96"));
    }

    [TestMethod]
    public void Extensions_AsPowerPointWritesThem_GiveNoWarning_WithThePrefixDeclaredOnTheElement()
    {
        // PowerPoint declares p14 on the element itself and the root of the part does not know it; the default reader options have no p14 either.
        string dpi = "<p14:defaultImageDpi xmlns:p14=\"" + P14 + "\" val=\"220\"/>";
        string discard = "<p14:discardImageEditData xmlns:p14=\"" + P14 + "\" val=\"0\"/>";
        using var loaded = new Properties(Ext(DpiUri, dpi) + Ext(DiscardUri, discard), mce: null, declareOnRoot: false);

        Assert.AreEqual(new ImageSettings { DefaultTargetPpi = 220, DiscardEditingData = false }, loaded.Presentation.ImageSettings);
        Assert.AreEqual(220, loaded.Presentation.Settings.DefaultImageDpi);
        Assert.AreEqual(false, loaded.Presentation.Settings.DiscardImageEditData);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Extensions_WithAnotherNamespaceOrDepth_DeclareNothing()
    {
        // Only a child of p:ext in the p14 namespace counts; a nested element and an element of another namespace are not the setting.
        using var loaded = new Properties(
            Ext(DpiUri, "<x:defaultImageDpi xmlns:x=\"urn:x\" val=\"96\"/>")
            + Ext(DiscardUri, "<x:wrap xmlns:x=\"urn:x\"><p14:discardImageEditData val=\"1\"/></x:wrap>"),
            mce: null);

        Assert.AreEqual(new ImageSettings(), loaded.Presentation.ImageSettings);
        Assert.IsNull(loaded.Presentation.Settings.DefaultImageDpi);
        Assert.IsNull(loaded.Presentation.Settings.DiscardImageEditData);
    }

    [TestMethod]
    public void NewPresentation_WritesNoExtension_UntilAValueIsSet_AndNoneWhenItIsCleared()
    {
        using var presentation = Presentation.Create();
        AssertExtensions(WriteProperties(presentation, null));

        presentation.ImageSettings = new ImageSettings { DefaultTargetPpi = 330, DiscardEditingData = true };
        AssertExtensions(WriteProperties(presentation, null), (DiscardUri, "discardImageEditData", "1"), (DpiUri, "defaultImageDpi", "330"));

        presentation.ImageSettings = new ImageSettings();
        AssertExtensions(WriteProperties(presentation, null));
    }

    [TestMethod]
    public void DefaultImageDpi_AboveTheRangeOfTheModel_IsClamped_AndAValueThatIsNoNumberDeclaresNothing()
    {
        // xsd:unsignedInt goes to 4294967295; the model holds an int.
        using var large = new Properties(Ext(DpiUri, "<p14:defaultImageDpi val=\"4294967295\"/>"));
        Assert.AreEqual(int.MaxValue, large.Presentation.ImageSettings.DefaultTargetPpi);
        large.Sink.AssertCount(1);

        using var broken = new Properties(Ext(DpiUri, "<p14:defaultImageDpi val=\"many\"/>"));
        Assert.IsNull(broken.Presentation.ImageSettings.DefaultTargetPpi);
        broken.Sink.AssertCount(1);
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------

    private static string Ext(string uri, string content)
    {
        return "<p:ext uri=\"" + uri + "\">" + content + "</p:ext>";
    }

    private static void AssertExtensions(XElement root, params (string Uri, string Element, string Value)[] expected)
    {
        (string, string, string)[] actual =
        [
            .. root.Elements(XName.Get("extLst", P)).Elements()
                .Select(static ext => ((string)ext.Attribute("uri")!, ext.Elements().Single().Name.LocalName, (string)ext.Elements().Single().Attribute("val")!)),
        ];
        CollectionAssert.AreEqual(expected, actual, string.Join(" ", actual));
    }

    private static Presentation ReadPresentationPart(string xml)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPart(new BuilderPart(PresentationPart, MainContentType, xml));
        using var source = new MemoryStream(builder.Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        PartGraphNode node = PartGraph.Build(package, scope).GetNode(PartName.Parse(PresentationPart))!;
        var presentation = new Presentation();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenPart(node.Part);
        _ = new PresentationPartReader(context, presentation, node, null).Read(reader);
        return presentation;
    }

    private static XElement WritePresentationPart(Presentation presentation)
    {
        PresentationPartRelationships plan = PresentationPartWriter.PlanRelationships(presentation, PartName.Parse(PresentationPart), [], static _ => default);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var output = new MemoryStream();
        new PresentationPartWriter(presentation, plan, OoxmlConformance.Transitional).Write(output, scope);
        return Parse(output);
    }

    private static XElement WriteProperties(Presentation presentation, ModelNode? partNode)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PropertiesPart))
        {
            PresPropsPartMapper.Write(writer, new PreservedXmlEmitter(scope), presentation, partNode);
        }

        return Parse(stream);
    }

    private static XElement Parse(MemoryStream xml)
    {
        return XElement.Load(new MemoryStream(xml.ToArray()));
    }

    // One read of a presentation properties part with an extension list into a new presentation.
    private sealed class Properties : IDisposable
    {
        private readonly TestNode _partNode = new("presProps part");

        public Properties(string extensions)
            : this(extensions, s_mce)
        {
        }

        public Properties(string extensions, MceOptions? mce, bool declareOnRoot = true)
        {
            string declaration = declareOnRoot ? " xmlns:p14=\"" + P14 + "\"" : string.Empty;
            string xml = "<p:presentationPr xmlns:p=\"" + P + "\"" + declaration + "><p:extLst>" + extensions + "</p:extLst></p:presentationPr>";
            Presentation = Presentation.Create();
            Sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PropertiesPart, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, _partNode, scope);
            PresPropsPartMapper.Read(context, reader, Presentation, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public XElement Write()
        {
            return WriteProperties(Presentation, _partNode);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }
}
