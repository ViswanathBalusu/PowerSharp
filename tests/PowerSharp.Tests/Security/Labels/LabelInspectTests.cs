// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security.Labels;

/// <summary>
/// Labels in <c>Inspect</c> (T32.10.05, FR-SEC-188, IR-SEC-003, spec 32 section 6.5): the labels of an unencrypted OOXML package are listed from the label metadata part and the legacy
/// <c>MSIP_Label_*</c> properties, with no password and without reading a slide part. A recording stream under the package answers "no slide parts are read": the slides hold a sentinel in the
/// middle of 300 kB of text, and no read of the inspection may overlap it, while a control read of the same stream shows that the recorder sees reads at all.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-188")]
[Requirement("FR-SEC-182")]
[Requirement("IR-SEC-003")]
public sealed class LabelInspectTests
{
    private const string Ns = "http://schemas.microsoft.com/office/2020/mipLabelMetadata";
    private const string IdA = "3f2c8a14-7b51-4e9d-a6c0-1d8e5f7b9a23";
    private const string IdB = "c1a47e90-2f6b-4d38-9e05-6a8b3f1d7c24";
    private const string SiteA = "9b6e2d41-5c83-4a07-8f1e-b3d0a7c4e592";
    private const string SiteB = "74a0c5e3-91d2-4b68-a3f7-0e2d8c6b1f49";
    private const string Action = "5e1d0c7a-2b94-4f36-8a71-c6d3e9f04b58";
    private const string Prefix = "MSIP_Label_";

    private const string PresentationType = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideType = "application/vnd.openxmlformats-officedocument.presentationml.slide+xml";
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string LabelsType = "http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels";
    private const string CustomType = Odr + "custom-properties";
    private const string CustomContentType = "application/vnd.openxmlformats-officedocument.custom-properties+xml";
    private const string Sentinel = "PSSLIDE-SENTINEL-7Q4Z-NOT-FOR-INSPECT";

    private static readonly Guid s_idA = new(IdA);
    private static readonly Guid s_idB = new(IdB);
    private static readonly Guid s_siteA = new(SiteA);
    private static readonly Guid s_siteB = new(SiteB);

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string LabelList(string content)
    {
        return "<clbl:labelList xmlns:clbl=\"" + Ns + "\">" + content + "</clbl:labelList>";
    }

    private static string Label(string id, string enabled, string method, string site, string? bits = null, string? removed = null)
    {
        return "<clbl:label id=\"{" + id + "}\" enabled=\"" + enabled + "\" method=\"" + method + "\" siteId=\"{" + site + "}\""
            + (bits is null ? string.Empty : " contentBits=\"" + bits + "\"")
            + (removed is null ? string.Empty : " removed=\"" + removed + "\"")
            + "/>";
    }

    private static string Property(int pid, string name, string variant)
    {
        return "<property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"" + pid + "\" name=\"" + name + "\">" + variant + "</property>";
    }

    private static string Text(string value)
    {
        return "<vt:lpwstr>" + value + "</vt:lpwstr>";
    }

    private static string CustomProperties(string content)
    {
        return "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
            + content + "</Properties>";
    }

    // A deck of a presentation part and two slides whose size and sentinel make a read of them visible.
    private static OpcBuilder Deck(string? labelPart = null, string? customPart = null)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml", id: "rId1");
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            PresentationType,
            "<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:sldSz cx=\"9144000\" cy=\"6858000\"/></p:presentation>");
        presentation.AddRelationship(Odr + "slide", "slides/slide1.xml");
        presentation.AddRelationship(Odr + "slide", "slides/slide2.xml");
        builder.AddPart(presentation);
        builder.AddPart("/ppt/slides/slide1.xml", SlideType, SlideXml(1));
        builder.AddPart("/ppt/slides/slide2.xml", SlideType, SlideXml(2));
        if (labelPart is not null)
        {
            builder.AddPackageRelationship(LabelsType, "docMetadata/LabelInfo.xml", id: "rId5");
            builder.AddPart("/docMetadata/LabelInfo.xml", "application/vnd.ms-office.classificationlabels+xml", labelPart);
        }

        if (customPart is not null)
        {
            builder.AddPackageRelationship(CustomType, "docProps/custom.xml", id: "rId6");
            builder.AddPart("/docProps/custom.xml", CustomContentType, customPart);
        }

        return builder;
    }

    private static string SlideXml(int number)
    {
        string filler = new('x', 150_000);
        return "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><!--" + filler + Sentinel + number + filler + "--></p:sld>";
    }

    private static int[] SentinelOffsets(byte[] bytes)
    {
        byte[] needle = Encoding.ASCII.GetBytes(Sentinel);
        var found = new List<int>();
        for (int i = 0; i + needle.Length <= bytes.Length; i++)
        {
            if (bytes.AsSpan(i, needle.Length).SequenceEqual(needle))
            {
                found.Add(i);
            }
        }

        return [.. found];
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public SecurityInspection Inspect(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            return SecurityInspector.Inspect(stream, Scope, "deck.pptx", new EncryptionServices());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // A stream that remembers which bytes were read.
    private sealed class RecordingStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public List<(long Start, int Count)> Reads { get; } = [];

        // The number of different bytes that were read: the container is searched from both ends more than once, and a repeated read of the directory is no more of the file.
        public long BytesRead
        {
            get
            {
                long total = 0;
                long end = 0;
                foreach ((long start, int count) in Reads.Where(static read => read.Count > 0).OrderBy(static read => read.Start))
                {
                    long from = Math.Max(start, end);
                    long to = start + count;
                    if (to > from)
                    {
                        total += to - from;
                        end = to;
                    }
                }

                return total;
            }
        }

        public bool Touches(long offset, int length)
        {
            return Reads.Any(read => read.Start < offset + length && offset < read.Start + read.Count);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            long start = Position;
            int read = base.Read(buffer, offset, count);
            Reads.Add((start, read));
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            long start = Position;
            int read = base.Read(buffer);
            Reads.Add((start, read));
            return read;
        }

        public override int ReadByte()
        {
            long start = Position;
            int value = base.ReadByte();
            if (value >= 0)
            {
                Reads.Add((start, 1));
            }

            return value;
        }
    }

    // ---- no slide parts are read ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_ListsTheLabelsOfThePart_WithoutReadingAnyOfTheSlides()
    {
        using var run = new Run();
        byte[] bytes = Deck(LabelList(Label(IdA, "1", "Privileged", SiteA, "3", "0") + Label(IdB, "0", "Standard", SiteB, "12", "1"))).Build();
        int[] slides = SentinelOffsets(bytes);
        Assert.AreEqual(2, slides.Length, "The slides are stored, so their text is visible in the bytes.");
        using var recording = new RecordingStream(bytes);

        SecurityInspection inspection = SecurityInspector.Inspect(recording, run.Scope, "deck.pptx", new EncryptionServices());

        Assert.IsNotNull(inspection.Labels);
        Assert.AreEqual(2, inspection.Labels.Count);
        Assert.AreEqual(new InspectedLabel(s_idA, s_siteA, true, false, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Footer, null, null, null), inspection.Labels[0]);
        Assert.AreEqual(new InspectedLabel(s_idB, s_siteB, false, true, LabelAssignmentMethod.Standard, ContentMarkings.Watermark | ContentMarkings.Encryption, null, null, null), inspection.Labels[1]);
        Assert.AreEqual(true, inspection.HasSensitivityLabels);
        Assert.IsFalse(inspection.IsEncrypted);
        foreach (int offset in slides)
        {
            Assert.IsFalse(recording.Touches(offset, Sentinel.Length + 1), "No byte of a slide part may be read.");
        }

        Assert.IsTrue(recording.BytesRead < bytes.Length / 4, $"Inspect read {recording.BytesRead} of {bytes.Length} bytes; the two slides are most of them.");
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void TheRecorder_SeesAReadOfASlide()
    {
        byte[] bytes = Deck(LabelList(string.Empty)).Build();
        using var recording = new RecordingStream(bytes);

        using (var archive = new ZipArchive(recording, ZipArchiveMode.Read, leaveOpen: true))
        {
            using Stream entry = archive.GetEntry("ppt/slides/slide1.xml")!.Open();
            using var reader = new StreamReader(entry);
            Assert.IsTrue(reader.ReadToEnd().Contains(Sentinel, StringComparison.Ordinal));
        }

        Assert.IsTrue(recording.Touches(SentinelOffsets(bytes)[0], Sentinel.Length), "The control: reading a slide is seen.");
    }

    [TestMethod]
    public void Inspect_NeedsNoPassword_ForALabelledPackageThatIsNotEncrypted()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Deck(LabelList(Label(IdA, "1", "Standard", SiteA))).Build());

        Assert.IsFalse(inspection.IsPasswordProtected);
        Assert.AreEqual(1, inspection.Labels!.Count);
    }

    [TestMethod]
    public void Inspect_APackageWithoutLabels_ListsNone()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Deck().Build());

        Assert.AreEqual(false, inspection.HasSensitivityLabels);
        Assert.IsNotNull(inspection.Labels);
        Assert.AreEqual(0, inspection.Labels.Count);
    }

    [TestMethod]
    public void Inspect_AnEmptyLabelPart_HasTheLabelPartAndNoLabel()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Deck(LabelList(string.Empty)).Build());

        Assert.AreEqual(true, inspection.HasSensitivityLabels);
        Assert.AreEqual(0, inspection.Labels!.Count);
    }

    // ---- legacy properties (FR-SEC-182) -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_LegacyPropertiesOnly_ListTheLabel()
    {
        using var run = new Run();
        string custom = CustomProperties(
            Property(2, "Author", Text("someone"))
            + Property(3, Prefix + IdA + "_Enabled", Text("true"))
            + Property(4, Prefix + IdA + "_SetDate", Text("2021-03-04T05:06:07Z"))
            + Property(5, Prefix + IdA + "_Method", Text("Privileged"))
            + Property(6, Prefix + IdA + "_Name", Text("Confidential"))
            + Property(7, Prefix + IdA + "_SiteId", Text(SiteA))
            + Property(8, Prefix + IdA + "_ActionId", Text(Action))
            + Property(9, Prefix + IdA + "_ContentBits", Text("5"))
            + Property(10, "Numbers", "<vt:vector size=\"1\" baseType=\"i4\"><vt:i4>1</vt:i4></vt:vector>"));

        SecurityInspection inspection = run.Inspect(Deck(customPart: custom).Build());

        Assert.AreEqual(true, inspection.HasSensitivityLabels, "Labels without a part are labels.");
        InspectedLabel label = inspection.Labels!.Single();
        Assert.AreEqual(
            new InspectedLabel(
                s_idA,
                s_siteA,
                true,
                false,
                LabelAssignmentMethod.Privileged,
                ContentMarkings.Header | ContentMarkings.Watermark,
                "Confidential",
                new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero),
                new Guid(Action)),
            label);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Inspect_MixedFile_MergesTheLegacyDataIntoTheLabelOfThePart_AndThePartWins()
    {
        using var run = new Run();
        string custom = CustomProperties(
            Property(2, Prefix + IdA + "_Enabled", Text("false"))
            + Property(3, Prefix + IdA + "_Method", Text("Privileged"))
            + Property(4, Prefix + IdA + "_Name", Text("From the properties"))
            + Property(5, Prefix + IdA + "_ContentBits", Text("8"))
            + Property(6, Prefix + IdB + "_SiteId", Text(SiteB))
            + Property(7, Prefix + IdB + "_Name", Text("Not in the part")));

        SecurityInspection inspection = run.Inspect(Deck(LabelList(Label(IdA, "1", "Standard", SiteA, "1")), custom).Build());

        InspectedLabel label = inspection.Labels!.Single();
        Assert.AreEqual(s_idA, label.Id);
        Assert.IsTrue(label.Enabled);
        Assert.AreEqual(LabelAssignmentMethod.Standard, label.Method);
        Assert.AreEqual(ContentMarkings.Header, label.ContentMarkings);
        Assert.AreEqual("From the properties", label.Name);
        run.Sink.AssertNone();
    }

    [TestMethod]
    public void Inspect_ValuesOfOtherTypesInTheLegacyProperties_AreRead()
    {
        using var run = new Run();
        string custom = CustomProperties(
            Property(2, Prefix + IdA + "_Enabled", "<vt:bool>true</vt:bool>")
            + Property(3, Prefix + IdA + "_SiteId", Text("{" + SiteA.ToUpperInvariant() + "}"))
            + Property(4, Prefix + IdA + "_ContentBits", "<vt:i4>2</vt:i4>")
            + Property(5, Prefix + IdA + "_SetDate", "<vt:filetime>2021-03-04T05:06:07Z</vt:filetime>"));

        InspectedLabel label = run.Inspect(Deck(customPart: custom).Build()).Labels!.Single();

        Assert.IsTrue(label.Enabled);
        Assert.AreEqual(s_siteA, label.SiteId);
        Assert.AreEqual(ContentMarkings.Footer, label.ContentMarkings);
        Assert.AreEqual(new DateTimeOffset(2021, 3, 4, 5, 6, 7, TimeSpan.Zero), label.SetDate);
    }

    // ---- damaged parts ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Inspect_AMalformedLabel_IsReportedAndLeftOut()
    {
        using var run = new Run();
        string part = LabelList(
            Label(IdA, "1", "Standard", SiteA)
            + "<clbl:label id=\"not-a-guid\" enabled=\"1\" method=\"Standard\" siteId=\"{" + SiteA + "}\"/>"
            + Label(IdB, "maybe", "Standard", SiteA)
            + Label(IdB, "1", "Privileged", SiteB));

        SecurityInspection inspection = run.Inspect(Deck(part).Build());

        CollectionAssert.AreEqual(new[] { s_idA, s_idB }, inspection.Labels!.Select(static label => label.Id).ToArray());
        Assert.AreEqual(s_siteB, inspection.Labels![1].SiteId);
        run.Sink.AssertCodes("PS3212", "PS3212");
    }

    [TestMethod]
    public void Inspect_ALabelThatRepeatsAnEarlierPair_IsReportedAndLeftOut()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Deck(LabelList(Label(IdA, "1", "Standard", SiteA) + Label(IdA, "0", "Privileged", SiteA))).Build());

        Assert.AreEqual(1, inspection.Labels!.Count);
        Assert.IsTrue(inspection.Labels[0].Enabled);
        run.Sink.AssertCodes("PS3212");
    }

    [TestMethod]
    public void Inspect_ALabelPartThatIsNotWellFormed_GivesNoLabelAndPS2103()
    {
        using var run = new Run();
        string part = "<clbl:labelList xmlns:clbl=\"" + Ns + "\">" + Label(IdA, "1", "Standard", SiteA) + "<clbl:label id=";

        SecurityInspection inspection = run.Inspect(Deck(part).Build());

        Assert.AreEqual(0, inspection.Labels!.Count, "Nothing of a damaged part is half-read.");
        Assert.AreEqual(true, inspection.HasSensitivityLabels);
        run.Sink.AssertCodes("PS2103");
        run.Sink.AssertPart("PS2103", "/docMetadata/LabelInfo.xml");
    }

    [TestMethod]
    public void Inspect_ALabelPartWithAnotherRoot_GivesNoLabel()
    {
        using var run = new Run();

        SecurityInspection inspection = run.Inspect(Deck("<other xmlns=\"" + Ns + "\">" + Label(IdA, "1", "Standard", SiteA) + "</other>").Build());

        Assert.AreEqual(0, inspection.Labels!.Count);
    }

    [TestMethod]
    public void Inspect_ACustomPartThatIsNotWellFormed_IsReportedAndTheLabelsOfThePartStay()
    {
        using var run = new Run();
        string custom = CustomProperties(Property(2, Prefix + IdA + "_Name", Text("x"))).Replace("</Properties>", "<broken", StringComparison.Ordinal);

        SecurityInspection inspection = run.Inspect(Deck(LabelList(Label(IdA, "1", "Standard", SiteA)), custom).Build());

        Assert.AreEqual(1, inspection.Labels!.Count);
        Assert.IsNull(inspection.Labels[0].Name, "Nothing of a damaged properties part is used.");
        run.Sink.AssertCodes("PS2103");
    }

    [TestMethod]
    public void Inspect_TooManyLabels_ThrowsTheLimitException()
    {
        using var run = new Run();
        var content = new StringBuilder();
        for (int i = 0; i < 257; i++)
        {
            _ = content.Append(Label(new Guid(i + 1, 0, 0, [1, 2, 3, 4, 5, 6, 7, 8]).ToString("D"), "1", "Standard", SiteA));
        }

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Inspect(Deck(LabelList(content.ToString())).Build()));
    }
}
