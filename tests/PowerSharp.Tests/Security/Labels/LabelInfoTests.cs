// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Security.Labels;

/// <summary>
/// The sensitivity label metadata part (T32.10.02, FR-SEC-180, FR-SEC-181, FR-SEC-183, FR-SEC-189, SR-SEC-012): <c>/docMetadata/LabelInfo.xml</c> with its relationship and content type read
/// into the labels of a presentation and written back with the attribute order, the GUID case and the extensions of the file, removed when no label remains, and malformed labels kept with
/// PS3212.
/// </summary>
/// <remarks>
/// There are no fixtures that Microsoft 365 produced in the repository. Every document here is written by hand from the part as spec 32 describes it (root <c>clbl:labelList</c>, namespace
/// <c>http://schemas.microsoft.com/office/2020/mipLabelMetadata</c>, one <c>clbl:label</c> with <c>id</c>, <c>enabled</c>, <c>method</c>, <c>siteId</c>, <c>contentBits</c> and <c>removed</c>), in
/// the form in which a writer of this library emits it; the byte-for-byte round trip of real files is left to the fixtures of TR-SEC-001, which are missing.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-180")]
[Requirement("FR-SEC-181")]
[Requirement("FR-SEC-183")]
[Requirement("SR-SEC-012")]
public sealed class LabelInfoTests
{
    private const string Ns = "http://schemas.microsoft.com/office/2020/mipLabelMetadata";
    private const string PartName = "/docMetadata/LabelInfo.xml";
    private const string LabelType = "application/vnd.ms-office.classificationlabels+xml";
    private const string LabelRelationship = "http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels";
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string Main = "/ppt/presentation.xml";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string IdA = "{3F2C8A14-7B51-4E9D-A6C0-1D8E5F7B9A23}";
    private const string IdB = "{c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24}";
    private const string Site = "{9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592}";

    private static readonly Guid s_seed = new("2d8f41a7-6c03-4b95-8e1a-f4c7d92b0356");
    private static readonly Guid s_idA = new("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23");
    private static readonly Guid s_idB = new("c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24");
    private static readonly Guid s_idC = new("0d9a3b65-48c2-4f71-b0e8-5a7c1d3e9f46");
    private static readonly Guid s_site = new("9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592");

    // The label namespace joins the understood namespaces of the reader that reads the part (the wiring does this for a load).
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default.With(Ns) };

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Label(string id, string enabled, string method, string site, string? bits, string? removed, string attributesAfter = "", string content = "")
    {
        string text = "<clbl:label id=\"" + id + "\" enabled=\"" + enabled + "\" method=\"" + method + "\" siteId=\"" + site + "\""
            + (bits is null ? string.Empty : " contentBits=\"" + bits + "\"")
            + (removed is null ? string.Empty : " removed=\"" + removed + "\"")
            + attributesAfter;
        return content.Length == 0 ? text + " />" : text + ">" + content + "</clbl:label>";
    }

    private static string List(string content, string attributes = "", string extraNamespaces = "")
    {
        return Declaration + "<clbl:labelList xmlns:clbl=\"" + Ns + "\"" + extraNamespaces + attributes + ">" + content + "</clbl:labelList>";
    }

    private static string WritePart(Presentation presentation)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            LabelInfoWriter.Write(writer, new PreservedXmlEmitter(scope), presentation.Security, presentation.Security);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The preserved fragments of other namespaces carry their own declarations: the comparison is of the infoset (names, attribute order, text) without the declarations.
    private static void AssertSameXml(string expected, string actual)
    {
        Assert.IsTrue(XNode.DeepEquals(WithoutDeclarations(expected), WithoutDeclarations(actual)), actual);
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

    private static Guid[] Ids(Presentation presentation)
    {
        return [.. presentation.Security.SensitivityLabels.Select(static label => label.Id)];
    }

    // One read of one part into a new presentation: the preserved content of the list goes to its security settings, as the wiring does.
    private sealed class Loaded : IDisposable
    {
        public Loaded(string xml)
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink = new RecordingDiagnosticsSink();
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, Presentation.Security, scope);
            Result = LabelInfoReader.Read(context, reader, Presentation.Security, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public LabelInfoReadResult Result { get; }

        public SensitivityLabelCollection Labels => Presentation.Security.SensitivityLabels;

        public string Write()
        {
            return WritePart(Presentation);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_Labels_MapEveryAttributeInFileOrder()
    {
        string xml = List(
            Label(IdA, "1", "Privileged", Site, "3", "0")
            + Label(IdB, "0", "Standard", Site, "12", "1"));

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.Result.IsLabelList);
        Assert.AreEqual(2, loaded.Result.Labels);
        Assert.AreEqual(0, loaded.Result.Malformed);
        CollectionAssert.AreEqual(new[] { s_idA, s_idB }, Ids(loaded.Presentation));
        SensitivityLabel first = loaded.Labels[0];
        Assert.AreEqual(s_site, first.SiteId);
        Assert.IsTrue(first.Enabled);
        Assert.IsFalse(first.Removed);
        Assert.AreEqual(LabelAssignmentMethod.Privileged, first.Method);
        Assert.AreEqual(ContentMarkings.Header | ContentMarkings.Footer, first.ContentMarkings);
        SensitivityLabel second = loaded.Labels[1];
        Assert.IsFalse(second.Enabled);
        Assert.IsTrue(second.Removed);
        Assert.AreEqual(LabelAssignmentMethod.Standard, second.Method);
        Assert.AreEqual(ContentMarkings.Watermark | ContentMarkings.Encryption, second.ContentMarkings);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_BooleansInTheLongForm_AreAccepted()
    {
        using var loaded = new Loaded(List(Label(IdA, "true", "Standard", Site, "0", "false")));

        Assert.IsTrue(loaded.Labels[0].Enabled);
        Assert.IsFalse(loaded.Labels[0].Removed);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_MissingContentBitsAndRemoved_ReadAsNoMarkingsAndNotRemoved()
    {
        using var loaded = new Loaded(List(Label(IdA, "1", "Standard", Site, bits: null, removed: null)));

        Assert.AreEqual(1, loaded.Labels.Count);
        Assert.AreEqual(ContentMarkings.None, loaded.Labels[0].ContentMarkings);
        Assert.IsFalse(loaded.Labels[0].Removed);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_AnEmptyListAndAForeignRoot_ReadNothing()
    {
        using var empty = new Loaded(Declaration + "<clbl:labelList xmlns:clbl=\"" + Ns + "\"/>");
        Assert.IsTrue(empty.Result.IsLabelList);
        Assert.AreEqual(0, empty.Labels.Count);
        empty.Sink.AssertNone();

        using var foreign = new Loaded(Declaration + "<clbl:labels xmlns:clbl=\"" + Ns + "\">" + Label(IdA, "1", "Standard", Site, "0", "0") + "</clbl:labels>");
        Assert.IsFalse(foreign.Result.IsLabelList);
        Assert.AreEqual(0, foreign.Labels.Count);
        foreign.Sink.AssertCodes("PS2108");
    }

    [TestMethod]
    public void Read_ContentBitsBeyondTheMarkings_AreKeptForTheWriter()
    {
        using var loaded = new Loaded(List(Label(IdA, "1", "Standard", Site, "17", "0")));

        SensitivityLabel label = loaded.Labels[0];
        Assert.AreEqual(ContentMarkings.Header, label.ContentMarkings);
        loaded.Sink.AssertNone();

        // Unchanged: the file's text. Changed markings: the new markings with the bit that the model has no member for.
        Assert.IsTrue(loaded.Write().Contains("contentBits=\"17\"", StringComparison.Ordinal));
        label.ContentMarkings = ContentMarkings.Footer;
        Assert.IsTrue(loaded.Write().Contains("contentBits=\"18\"", StringComparison.Ordinal));
    }

    // ---- malformed labels (FR-SEC-189, PS3212) ----------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MalformedLabels_AreReportedWithPs3212LeftOutAndKeptWhereTheyStood()
    {
        string nil = "{00000000-0000-0000-0000-000000000000}";
        string xml = List(
            Label(nil, "1", "Standard", Site, "0", "0")
            + Label(IdA, "1", "Standard", Site, "0", "0")
            + Label("not-a-guid", "1", "Standard", Site, "0", "0")
            + Label(IdB, "1", "Public", Site, "0", "0")
            + Label(IdB, "yes", "Standard", Site, "0", "0")
            + Label(IdB, "1", "Standard", Site, "abc", "0")
            + Label(IdB, "1", "Standard", Site, "-1", "0")
            + Label(IdB, "1", "Standard", Site, "0", "2")
            + "<clbl:label id=\"" + IdB + "\" enabled=\"1\" method=\"Standard\" />"
            + Label(IdB, "1", "Standard", Site, "4", "0")
            + Label(IdA.ToLowerInvariant(), "0", "Privileged", Site, "8", "1")
            + Label("3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a2", "1", "Standard", Site, "0", "0"));

        using var loaded = new Loaded(xml);

        // The two valid labels are the labels; the lower-case repeat of the first one's pair is a repeat, not a label.
        CollectionAssert.AreEqual(new[] { s_idA, s_idB }, Ids(loaded.Presentation));
        Assert.AreEqual(2, loaded.Result.Labels);
        Assert.AreEqual(10, loaded.Result.Malformed);
        loaded.Sink.AssertCodes(Enumerable.Repeat("PS3212", 10).ToArray());
        Assert.AreEqual(ContentMarkings.Watermark, loaded.Labels[1].ContentMarkings);
        Assert.IsTrue(loaded.Presentation.Security.HasPreserved);

        // Nothing is lost: the part comes back as it was, the malformed labels where they stood.
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void Read_ALabelThatRepeatsAPair_KeepsTheFirstAndPreservesTheRepeat()
    {
        string xml = List(Label(IdA, "1", "Standard", Site, "0", "0") + Label(IdA, "0", "Privileged", Site, "1", "1"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(1, loaded.Labels.Count);
        Assert.AreEqual(LabelAssignmentMethod.Standard, loaded.Labels[0].Method);
        loaded.Sink.AssertCodes("PS3212");
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void Read_ThePartIsKeptWhenOnlyMalformedLabelsRemain_AndWrittenWithThem()
    {
        string xml = List(Label("nope", "1", "Standard", Site, "0", "0"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(0, loaded.Labels.Count);
        Assert.IsTrue(LabelInfoWriter.HasContent(loaded.Presentation.Security, loaded.Presentation.Security));
        AssertSameXml(xml, loaded.Write());
    }

    // ---- extensions and unknown content (FR-SEC-181) ----------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ExtensionsAndUnknownContent_AreKeptAndWrittenBack()
    {
        string xml = List(
            "<clbl:other a=\"1\"/>"
            + Label(IdA, "1", "Standard", Site, "0", "0", " note=\"n\"", "<clbl:ext uri=\"{4B0E7F31-2C5D-4A8B-9E16-D07A3C5B8F24}\"><clbl:data k=\"v\">text</clbl:data></clbl:ext><clbl:ext uri=\"two\"/>")
            + Label(IdB, "1", "Standard", Site, "0", "0")
            + "<clbl:tail/>",
            attributes: " version=\"2\"");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(2, loaded.Labels.Count);
        Assert.IsTrue(loaded.Labels[0].HasPreserved);
        Assert.IsFalse(loaded.Labels[1].HasPreserved);
        loaded.Sink.AssertNone();

        // The write leaves everything where it was, the attributes of the list and of the label included.
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void Read_ExtensionsInAnotherNamespace_AreKeptWhenTheRootNamesItIgnorable()
    {
        string xml = List(
            Label(IdA, "1", "Standard", Site, "0", "0", string.Empty, "<clbl:ext uri=\"u\"><v:payload xmlns:v=\"urn:test:v\" a=\"1\"><v:child>t</v:child></v:payload></clbl:ext>"),
            attributes: " mc:Ignorable=\"v\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:v=\"urn:test:v\"");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(1, loaded.Labels.Count);
        Assert.IsTrue(loaded.Labels[0].HasPreserved);
        string written = loaded.Write();
        Assert.IsTrue(written.Contains("<v:payload", StringComparison.Ordinal), written);
        Assert.IsTrue(written.Contains("<v:child>t</v:child>", StringComparison.Ordinal), written);
        loaded.Sink.AssertNone();
    }

    // ---- limits ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_MoreThan256Labels_ThrowsTheLimitException()
    {
        var content = new StringBuilder();
        for (int i = 1; i <= 257; i++)
        {
            _ = content.Append(Label("{" + new Guid(i, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8).ToString("D") + "}", "1", "Standard", Site, "0", "0"));
        }

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => new Loaded(List(content.ToString())));

        Assert.AreEqual("MaxLabelsPerDocument", exception.LimitId.Name);
        Assert.AreEqual(256L, exception.ConfiguredValue);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_LabelsOfTheModel_AreTheExactPartWithTheAttributesInSchemaOrder()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        SensitivityLabelCollection labels = presentation.Security.SensitivityLabels;
        _ = labels.Set(s_idA, s_site, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark);
        SensitivityLabel second = labels.Set(s_idB, s_site, LabelAssignmentMethod.Standard);
        second.Enabled = false;
        _ = labels.Set(s_idC, s_site, LabelAssignmentMethod.Standard, ContentMarkings.Encryption);
        _ = labels.Remove(s_idC);

        string text = WritePart(presentation);

        string expected = Declaration
            + "<clbl:labelList xmlns:clbl=\"" + Ns + "\">"
            + "<clbl:label id=\"{3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23}\" enabled=\"1\" method=\"Privileged\" siteId=\"{9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592}\" contentBits=\"5\" removed=\"0\" />"
            + "<clbl:label id=\"{c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24}\" enabled=\"0\" method=\"Standard\" siteId=\"{9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592}\" contentBits=\"0\" removed=\"0\" />"
            + "<clbl:label id=\"{0d9a3b65-48c2-4f71-b0e8-5a7c1d3e9f46}\" enabled=\"1\" method=\"Standard\" siteId=\"{9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592}\" contentBits=\"8\" removed=\"1\" />"
            + "</clbl:labelList>";
        Assert.AreEqual(expected, text);
    }

    [TestMethod]
    public void Write_ADeletedLabel_IsNotWrittenAndAMarkedOneIs()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        SensitivityLabelCollection labels = presentation.Security.SensitivityLabels;
        _ = labels.Set(s_idA, s_site, LabelAssignmentMethod.Standard);
        _ = labels.Set(s_idB, s_site, LabelAssignmentMethod.Standard);
        _ = labels.Remove(s_idA, LabelRemoval.Delete);
        _ = labels.Remove(s_idB);

        string text = WritePart(presentation);

        Assert.IsFalse(text.Contains(IdA, StringComparison.OrdinalIgnoreCase), text);
        Assert.IsTrue(text.Contains("removed=\"1\"", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void HasContent_IsTrueOnlyWhileALabelOrPreservedListContentRemains()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        SecuritySettings settings = presentation.Security;

        Assert.IsFalse(LabelInfoWriter.HasContent(settings, settings));
        _ = settings.SensitivityLabels.Set(s_idA, s_site, LabelAssignmentMethod.Standard);
        Assert.IsTrue(LabelInfoWriter.HasContent(settings, settings));
        _ = settings.SensitivityLabels.Remove(s_idA);
        Assert.IsTrue(LabelInfoWriter.HasContent(settings, settings), "a label that is marked removed is still a label (FR-SEC-184)");
        settings.SensitivityLabels.Clear();
        Assert.IsFalse(LabelInfoWriter.HasContent(settings, settings));
        Assert.IsFalse(LabelInfoWriter.HasContent(settings));
    }

    // ---- round trip (SR-SEC-012) -------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_AFileInTheWriterForm_IsByteIdenticalWhenUnchanged()
    {
        // Hand-written in the form of a Microsoft 365 file as spec 32 describes it: upper-case and lower-case GUIDs, the markings and removed flags set.
        string xml = List(
            Label("{3F2C8A14-7B51-4E9D-A6C0-1D8E5F7B9A23}", "1", "Privileged", "{9B6E2D41-5C83-4A07-8F1E-B3D0A7C4E592}", "0", "0")
            + Label(IdB, "1", "Standard", Site, "7", "0")
            + Label("{0d9a3b65-48c2-4f71-b0e8-5a7c1d3e9f46}", "0", "Standard", Site, "0", "1"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_TheLexicalFormsOfTheFile_SurviveWhileTheValuesAreUnchanged()
    {
        // No braces, upper case, long booleans and no contentBits or removed: each is the file's own choice.
        string xml = List(
            Label("3F2C8A14-7B51-4E9D-A6C0-1D8E5F7B9A23", "true", "Standard", "9B6E2D41-5C83-4A07-8F1E-B3D0A7C4E592", bits: null, removed: null)
            + Label(IdB, "false", "Privileged", Site, "00", "false"));

        using var loaded = new Loaded(xml);

        Assert.AreEqual(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AChangedValue_IsWrittenInTheCanonicalForm_AndTheRestKeepsItsText()
    {
        string xml = List(
            Label("3F2C8A14-7B51-4E9D-A6C0-1D8E5F7B9A23", "true", "Standard", Site, bits: null, removed: null)
            + Label(IdB, "true", "Privileged", Site, "00", "false"));
        using var loaded = new Loaded(xml);

        loaded.Labels[0].Removed = true;
        loaded.Labels[0].Enabled = false;
        loaded.Labels[1].ContentMarkings = ContentMarkings.Footer;
        loaded.Labels[1].Method = LabelAssignmentMethod.Standard;

        string expected = List(
            Label("3F2C8A14-7B51-4E9D-A6C0-1D8E5F7B9A23", "0", "Standard", Site, bits: null, removed: "1")
            + Label(IdB, "true", "Standard", Site, "2", "false"));
        Assert.AreEqual(expected, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_ALabelSetOverALoadedOne_KeepsTheGuidCaseOfTheFile()
    {
        using var loaded = new Loaded(List(Label(IdA, "0", "Standard", Site, "0", "1")));

        SensitivityLabel label = loaded.Labels.Set(s_idA, s_site, LabelAssignmentMethod.Privileged, ContentMarkings.Header);

        string expected = List(Label(IdA, "1", "Privileged", Site, "1", "0"));
        Assert.AreEqual(expected, loaded.Write());
        Assert.AreSame(label, loaded.Labels[0]);
    }

    // ---- the package wiring (FR-SEC-180, FR-SEC-183) -----------------------------------------------------------------------------------

    private static (OpcBuilder Builder, BuilderPart Main) NewDeck(string? labelPart, string? contentType = LabelType)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var main = new BuilderPart(Main, PresentationType, "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"/>");
        builder.AddPart(main);
        if (labelPart is not null)
        {
            builder.AddPackageRelationship(LabelRelationship, "docMetadata/LabelInfo.xml");
            builder.AddPart(new BuilderPart(PartName, contentType!, labelPart));
        }

        return (builder, main);
    }

    // One load: the package, its part graph and dispatch, a read context that does not know the label namespace, and a new presentation.
    private sealed class Load : IDisposable
    {
        private readonly MemoryStream _source;

        public Load(OpcBuilder builder)
        {
            _source = new MemoryStream(builder.Build());
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Package = OpcPackage.Open(_source, PackageReadOptions.Default, Scope);
            Graph = PartGraph.Build(Package, Scope);
            Parts = PartDispatcher.DispatchAll(Graph, Scope);
            Context = new PptxReadContext(Scope);
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink.Clear();
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OpcPackage Package { get; }

        public PartGraph Graph { get; }

        public IReadOnlyList<DispatchedPart> Parts { get; }

        public PptxReadContext Context { get; }

        public Presentation Presentation { get; }

        public SecuritySettings Settings => Presentation.Security;

        public LoadedLabelInfo? Read(SourcePartTracker? tracker = null)
        {
            return LabelInfoWiring.Read(Context, Parts, Settings, tracker);
        }

        public PartNameAllocator Reserved()
        {
            var names = new PartNameAllocator();
            foreach (PartGraphNode node in Graph.Nodes)
            {
                _ = names.Reserve(node.Name);
            }

            return names;
        }

        public void Dispose()
        {
            Package.Dispose();
            Scope.Dispose();
            _source.Dispose();
        }
    }

    private static byte[] ContentOf(LabelInfoPlan plan)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        plan.Part!.Write(stream, scope, OoxmlConformance.Transitional);
        return stream.ToArray();
    }

    [TestMethod]
    public void Wiring_Read_FindsThePartByItsContentTypeAndReadsTheLabels()
    {
        string xml = List(Label(IdA, "1", "Privileged", Site, "1", "0"));
        (OpcBuilder builder, _) = NewDeck(xml);

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();

        Assert.IsNotNull(source);
        Assert.AreEqual(PartName, source.Part.Value);
        Assert.IsTrue(source.Usable);
        Assert.AreEqual(1, load.Settings.SensitivityLabels.Count);
        Assert.AreEqual(s_idA, load.Settings.SensitivityLabels[0].Id);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Wiring_Read_KeepsTheExtensionsWithoutPs2110ThoughTheContextDoesNotKnowTheNamespace()
    {
        string xml = List(Label(IdA, "1", "Standard", Site, "0", "0", string.Empty, "<clbl:ext uri=\"u\"><clbl:data k=\"v\"/></clbl:ext>"));
        (OpcBuilder builder, _) = NewDeck(xml);

        using Load load = new(builder);
        _ = load.Read();

        Assert.IsTrue(load.Settings.SensitivityLabels[0].HasPreserved);
        load.Sink.AssertNone();
    }

    [TestMethod]
    public void Wiring_Read_APackageWithoutThePartReadsNothing()
    {
        (OpcBuilder builder, _) = NewDeck(null);

        using Load load = new(builder);

        Assert.IsNull(load.Read());
        Assert.AreEqual(0, load.Settings.SensitivityLabels.Count);
    }

    [TestMethod]
    public void Wiring_Plan_UnchangedLabels_AreCopiedVerbatimAndAnEditRewritesThePart()
    {
        string xml = List(Label(IdA, "1", "Privileged", Site, "1", "0"));
        (OpcBuilder builder, _) = NewDeck(xml);

        using Load load = new(builder);
        using var tracker = SourcePartTracker.RegisterGraph(load.Graph);
        LoadedLabelInfo? source = load.Read(tracker);
        tracker.Attach(load.Presentation);
        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), source);

        Assert.IsNotNull(plan.Part);
        Assert.AreEqual(PartName, plan.Part.Entry.Name.Value);
        Assert.AreEqual(PartName, plan.Part.Entry.Part.Source!.Value.Value);
        Assert.AreEqual(LabelType, plan.Part.Entry.Part.ContentType);
        Assert.AreEqual(xml, Encoding.UTF8.GetString(ContentOf(plan)));
        Assert.IsTrue(Decide(load, tracker, plan).IsVerbatim);

        load.Settings.SensitivityLabels[0].Method = LabelAssignmentMethod.Standard;

        Assert.IsFalse(Decide(load, tracker, plan).IsVerbatim);
    }

    private static EntryDecision Decide(Load load, SourcePartTracker tracker, LabelInfoPlan plan)
    {
        PartGraphNode mainNode = load.Graph.Nodes[0];
        var parts = new List<PlannedPart>
        {
            new(mainNode.Name, mainNode.Part.ContentType, [.. mainNode.Part.Relationships]) { Source = mainNode.Name },
            plan.Part!.Entry.Part,
        };
        DirtyPartPlan planned = DirtyPartPlanner.Plan(tracker, parts, plan.RelatePackage([.. load.Package.Relationships]));
        Assert.IsTrue(planned.TryGetPart(plan.Part.Entry.Name, out PartDecision? decision));
        return decision!.Content;
    }

    [TestMethod]
    public void Wiring_Plan_NoLabelsLeft_WritesNoPartAndDropsThePackageRelationship()
    {
        (OpcBuilder builder, _) = NewDeck(List(Label(IdA, "1", "Standard", Site, "0", "0")));

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();
        load.Settings.SensitivityLabels.Clear();
        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), source);

        Assert.IsNull(plan.Part);
        ImmutableArray<Relationship> relationships = plan.RelatePackage([.. load.Package.Relationships]);
        Assert.AreEqual(1, relationships.Length);
        Assert.AreEqual(Odr + "officeDocument", relationships[0].Type);
    }

    [TestMethod]
    public void Wiring_Plan_ANewDeck_TakesTheFixedNameAndAddsTheRelationshipWithTheNextIdentifier()
    {
        (OpcBuilder builder, _) = NewDeck(null);

        using Load load = new(builder);
        _ = load.Read();
        _ = load.Settings.SensitivityLabels.Set(s_idA, s_site, LabelAssignmentMethod.Standard);
        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), null);

        Assert.IsNotNull(plan.Part);
        Assert.AreEqual(PartName, plan.Part.Entry.Name.Value);
        Assert.IsNull(plan.Part.Entry.Part.Source);
        Assert.AreEqual(
            List("<clbl:label id=\"{3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23}\" enabled=\"1\" method=\"Standard\" siteId=\"{9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592}\" contentBits=\"0\" removed=\"0\" />"),
            Encoding.UTF8.GetString(ContentOf(plan)));

        ImmutableArray<Relationship> relationships = plan.RelatePackage([.. load.Package.Relationships]);
        Assert.AreEqual(2, relationships.Length);
        Relationship added = relationships[1];
        Assert.AreEqual("rId2", added.Id);
        Assert.AreEqual(LabelRelationship, added.Type);
        Assert.AreEqual("docMetadata/LabelInfo.xml", added.Target);
        Assert.AreEqual(TargetMode.Internal, added.TargetMode);
        Assert.AreEqual(PartName, added.ResolvedTarget!.Value.Value);
    }

    [TestMethod]
    public void Wiring_RelatePackage_KeepsTheLoadedRelationshipAndItsIdentifier()
    {
        (OpcBuilder builder, _) = NewDeck(List(Label(IdA, "1", "Standard", Site, "0", "0")));

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();
        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), source);
        ImmutableArray<Relationship> existing = [.. load.Package.Relationships];

        ImmutableArray<Relationship> relationships = plan.RelatePackage(existing);

        Assert.IsTrue(existing.SequenceEqual(relationships));
        Assert.AreEqual(2, relationships.Length);
    }

    [TestMethod]
    public void Wiring_Plan_APartThatIsNotWellFormed_IsReportedWithPs2103AndCopiedAsRead()
    {
        string damaged = Declaration + "<clbl:labelList xmlns:clbl=\"" + Ns + "\"><clbl:label id=\"" + IdA;
        (OpcBuilder builder, _) = NewDeck(damaged);

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();

        Assert.IsNotNull(source);
        Assert.IsFalse(source.Usable);
        Assert.AreEqual(0, load.Settings.SensitivityLabels.Count);
        load.Sink.AssertCodes("PS2103");

        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), source);

        Assert.IsNotNull(plan.Part);
        Assert.AreEqual(damaged, Encoding.UTF8.GetString(ContentOf(plan)));
    }

    [TestMethod]
    public void Wiring_Plan_ALabelSetAfterAnUnreadablePart_IsWrittenFromTheModel()
    {
        (OpcBuilder builder, _) = NewDeck(Declaration + "<clbl:labelList xmlns:clbl=\"" + Ns + "\"><");

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();
        _ = load.Settings.SensitivityLabels.Set(s_idB, s_site, LabelAssignmentMethod.Privileged);
        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), source);

        Assert.AreEqual(List(Label(IdB, "1", "Privileged", Site, "0", "0")), Encoding.UTF8.GetString(ContentOf(plan)));
        Assert.IsNull(plan.Part!.Entry.Part.Source);
    }

    [TestMethod]
    public void Wiring_Read_ThePartWithAnotherRoot_IsKeptAsReadWithPs2108()
    {
        string xml = Declaration + "<clbl:other xmlns:clbl=\"" + Ns + "\"/>";
        (OpcBuilder builder, _) = NewDeck(xml);

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();

        Assert.IsFalse(source!.Usable);
        load.Sink.AssertCodes("PS2108");
        Assert.AreEqual(xml, Encoding.UTF8.GetString(ContentOf(LabelInfoWiring.Plan(load.Settings, load.Reserved(), source))));
    }

    [TestMethod]
    public void Wiring_Plan_APartWithOnlyMalformedLabels_IsKeptAndWrittenWithThem()
    {
        string xml = List(Label("nope", "1", "Standard", Site, "0", "0"));
        (OpcBuilder builder, _) = NewDeck(xml);

        using Load load = new(builder);
        LoadedLabelInfo? source = load.Read();
        LabelInfoPlan plan = LabelInfoWiring.Plan(load.Settings, load.Reserved(), source);

        load.Sink.AssertCodes("PS3212");
        Assert.IsNotNull(plan.Part);
        AssertSameXml(xml, Encoding.UTF8.GetString(ContentOf(plan)));
    }

    [TestMethod]
    public void Null_Arguments_Throw()
    {
        (OpcBuilder builder, _) = NewDeck(null);
        using Load load = new(builder);

        Assert.ThrowsExactly<ArgumentNullException>(() => LabelInfoWiring.Read(null!, load.Parts, load.Settings));
        Assert.ThrowsExactly<ArgumentNullException>(() => LabelInfoWiring.Read(load.Context, null!, load.Settings));
        Assert.ThrowsExactly<ArgumentNullException>(() => LabelInfoWiring.Read(load.Context, load.Parts, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => LabelInfoWiring.Plan(null!, new PartNameAllocator(), null));
        Assert.ThrowsExactly<ArgumentNullException>(() => LabelInfoWiring.Plan(load.Settings, null!, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => LabelInfoWriter.HasContent(null!));
        Assert.ThrowsExactly<ArgumentException>(() => new LabelInfoPlan(null).RelatePackage(default));
    }
}
