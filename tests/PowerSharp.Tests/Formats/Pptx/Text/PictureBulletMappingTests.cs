// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the mapping of <c>a:buBlip</c> to <see cref="Bullet.Picture"/> and back (T11.29.01, FR-TXT-063, SR-TXT-063, SR-TXT-164, spec 14 SR-IMG-041, FR-IMG-070): through the paragraph
/// property reader and writer, which also serve the levels of list styles, and through the text body reader and writer. The documents and the expected texts are written by hand from
/// <c>CT_TextBlipBullet</c> and <c>CT_Blip</c> of ECMA-376 Part 1 (the identifiers of relationships are the ones that the collections of the fixtures hand out: <c>rId</c> and a number in
/// the order of addition).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-063")]
[Requirement("SR-TXT-063")]
[Requirement("SR-TXT-164")]
[Requirement("SR-IMG-041")]
public sealed class PictureBulletMappingTests
{
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string Ext = "<a:extLst><a:ext uri=\"{28A0092B-C50C-407E-A947-70E740481C1C}\"><a14:useLocalDpi xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" val=\"0\"/></a:ext></a:extLst>";

    private static readonly ImageReference s_first = Image("/ppt/media/image1.png", "first bytes");
    private static readonly ImageReference s_second = Image("/ppt/media/image2.png", "second bytes");
    private static readonly ImageReference s_third = Image("/ppt/media/image3.png", "third bytes");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static ImageReference Image(string partName, string content)
    {
        return new ImageReference(BlobId.Compute(Encoding.UTF8.GetBytes(content)), "image/png", partName);
    }

    // The part of the fixtures: rId1 and rId2 lead to images of the package, rId5 to an image part that is not in it, rId6 to a hyperlink.
    private static RelationshipBlipHost ReadHost(List<(ImageReference Image, ModelNode Owner, string Id)>? preserved = null)
    {
        var relationships = new RelationshipCollection(PartName.Parse(TextReadHarness.PartName));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId1");
        _ = relationships.Add(ImageType, "../media/image2.png", TargetMode.Internal, "rId2");
        _ = relationships.Add(ImageType, "../media/missing.png", TargetMode.Internal, "rId5");
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.com/", TargetMode.External, "rId6");
        var images = new Dictionary<string, ImageReference>(StringComparer.Ordinal)
        {
            [s_first.PartName!] = s_first,
            [s_second.PartName!] = s_second,
        };

        return new RelationshipBlipHost(
            relationships,
            part => images.TryGetValue(part.Value, out ImageReference image) ? image : null,
            recordPreserved: preserved is null ? null : (image, owner, id) => preserved.Add((image, owner, id)));
    }

    private static RelationshipBlipWriteHost WriteHost(out RelationshipCollection relationships)
    {
        relationships = new RelationshipCollection(PartName.Parse(TextReadHarness.PartName));
        return new RelationshipBlipWriteHost(relationships, static image => image.PartName is { } name ? PartName.Parse(name) : null);
    }

    private static ParagraphProperties Read(string pPr, out RecordingDiagnosticsSink sink, IBlipReadHost? host = null, bool withRecorder = true)
    {
        using TextReadHarness harness = new(pPr);
        var target = new ParagraphProperties();
        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, target, withRecorder ? harness.Recorder : null, images: host);
        harness.Finish();
        sink = harness.Sink;
        return target;
    }

    private static ParagraphProperties Read(string pPr, IBlipReadHost? host)
    {
        ParagraphProperties target = Read(pPr, out RecordingDiagnosticsSink sink, host);
        sink.AssertNone();
        return target;
    }

    // Writes the properties as the content of a part root that declares a and r, and returns the content without namespace declarations.
    private static string Write(ParagraphProperties source, IBlipWriteHost? images, bool withEmitter = true, string element = "pPr")
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextPropertiesWriteHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName))
        {
            _ = emitter.Plan(source);
            var namespaces = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
            _ = namespaces.UseKnown("r");
            emitter.StartRoot(writer, "txBody", namespaces);
            ParagraphPropertiesWriter.Write(writer, scope, TextPropertiesWriteHarness.PartName, element, source, withEmitter ? emitter : null, images: images);
            writer.EndElement();
            writer.Complete();
        }

        sink.AssertNone();
        return Content(stream);
    }

    private static string Content(MemoryStream stream)
    {
        string part = Encoding.UTF8.GetString(stream.ToArray());
        int start = part.IndexOf('>', part.IndexOf("<a:txBody", StringComparison.Ordinal)) + 1;
        int end = part.LastIndexOf("</a:txBody>", StringComparison.Ordinal);
        return TextPropertiesWriteHarness.WithoutDeclarations(part[start..end]);
    }

    private static int Count(string text, string needle)
    {
        int count = 0;
        for (int at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    // ---- reading ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void BuBlip_WithAnEmbeddedImage_BecomesAPictureBulletAndKeepsNothingAsRawXml()
    {
        ParagraphProperties target = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip></a:pPr>", ReadHost());

        var bullet = (Bullet.Picture)target.Bullet!;
        Assert.AreEqual(s_first, bullet.Image);
        Assert.IsFalse(target.HasPreserved);
    }

    [TestMethod]
    public void BuBlip_ReadsOnTheLevelsOfAListStyleToo()
    {
        foreach (string element in new[] { "defPPr", "lvl1pPr", "lvl9pPr" })
        {
            ParagraphProperties target = Read("<a:" + element + "><a:buBlip><a:blip r:embed=\"rId2\"/></a:buBlip></a:" + element + ">", ReadHost());

            Assert.AreEqual(s_second, ((Bullet.Picture)target.Bullet!).Image, element);
        }
    }

    [TestMethod]
    public void BuBlip_WithoutAHost_IsKeptAsRawXml_AsBefore()
    {
        ParagraphProperties target = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip></a:pPr>", out RecordingDiagnosticsSink sink, host: null);

        Assert.IsNull(target.Bullet);
        Assert.AreEqual("Element a:buBlip BeforeChild(0)", TextReadHarness.Describe(target.Preserved.Single()));
        sink.AssertNone();
    }

    [TestMethod]
    public void BuBlip_WhoseImageLeadsNowhere_IsReportedAndKeptAsRawXmlWhereItStood()
    {
        // rId9 has no relationship, rId5 leads to a part that is not an image of the package, rId6 is a hyperlink, and an empty identifier names nothing.
        foreach (string embed in new[] { "rId9", "rId5", "rId6", string.Empty })
        {
            ParagraphProperties target = Read("<a:pPr><a:buClrTx/><a:buBlip><a:blip r:embed=\"" + embed + "\"/></a:buBlip></a:pPr>", out RecordingDiagnosticsSink sink, ReadHost());

            Assert.IsNull(target.Bullet, embed);
            Assert.AreEqual("Element a:buBlip BeforeChild(1)", TextReadHarness.Describe(target.Preserved.Single()), embed);
            _ = sink.Only("PS1003");
        }
    }

    [TestMethod]
    public void BuBlip_WithoutABlip_IsReportedAndKept()
    {
        ParagraphProperties target = Read("<a:pPr><a:buBlip/></a:pPr>", out RecordingDiagnosticsSink sink, ReadHost());

        Assert.IsNull(target.Bullet);
        Assert.HasCount(1, target.Preserved);
        _ = sink.Only("PS1003");
    }

    [TestMethod]
    public void BuBlip_TakesTheKindGroup_SoALaterChoiceIsADuplicate()
    {
        ParagraphProperties target = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip><a:buChar char=\"x\"/></a:pPr>", out RecordingDiagnosticsSink sink, ReadHost());

        Assert.AreEqual(s_first, ((Bullet.Picture)target.Bullet!).Image);
        _ = sink.Only("PS1103");

        // And the other way round: the first choice stays, the picture is the duplicate and is dropped without a trace.
        ParagraphProperties first = Read("<a:pPr><a:buChar char=\"x\"/><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip></a:pPr>", out RecordingDiagnosticsSink second, ReadHost());
        Assert.AreEqual("x", ((Bullet.Character)first.Bullet!).Char);
        Assert.IsFalse(first.HasPreserved);
        _ = second.Only("PS1103");
    }

    [TestMethod]
    public void BuBlip_WithoutARecorder_StillGivesThePictureBullet()
    {
        ParagraphProperties target = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId2\"/></a:buBlip></a:pPr>", out RecordingDiagnosticsSink sink, ReadHost(), withRecorder: false);

        Assert.AreEqual(s_second, ((Bullet.Picture)target.Bullet!).Image);
        sink.AssertNone();
    }

    [TestMethod]
    public void BuBlip_KeepsTheAnchorsOfTheContentThatFollowsIt()
    {
        ParagraphProperties target = Read(
            "<a:pPr><a:buClrTx/><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip><a:tabLst/><x:late/></a:pPr>", out RecordingDiagnosticsSink sink, ReadHost());

        Assert.IsInstanceOfType<Bullet.Picture>(target.Bullet);
        Assert.AreEqual("Element x:late BeforeChild(3)", TextReadHarness.Describe(target.Preserved.Single()));
        Assert.IsEmpty(sink.With("PS1003"));
        Assert.IsEmpty(sink.With("PS1103"));
    }

    [TestMethod]
    public void BuBlip_RecordsTheOtherImagesInsideItsBlipAsUsedThroughTheOwner()
    {
        var preserved = new List<(ImageReference Image, ModelNode Owner, string Id)>();
        string blip = "<a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing r:embed=\"rId2\"/></a:ext></a:extLst></a:blip>";

        ParagraphProperties target = Read("<a:pPr><a:buBlip>" + blip + "</a:buBlip></a:pPr>", ReadHost(preserved));

        Assert.AreEqual(s_first, ((Bullet.Picture)target.Bullet!).Image);
        Assert.HasCount(1, preserved);
        Assert.AreEqual(s_second, preserved[0].Image);
        Assert.AreSame(target, preserved[0].Owner);
        Assert.AreEqual("rId2", preserved[0].Id);
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PictureBullet_OfTheModel_IsWrittenAsABuBlipWithTheRelationshipOfItsImage()
    {
        var source = new ParagraphProperties { Bullet = new Bullet.Picture(s_second) };

        string written = Write(source, WriteHost(out RelationshipCollection relationships));

        Assert.AreEqual("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\" /></a:buBlip></a:pPr>", written);
        Relationship relationship = relationships.Single();
        Assert.AreEqual("rId1", relationship.Id);
        Assert.AreEqual(ImageType, relationship.Type);
        Assert.IsTrue(relationship.Target.EndsWith("media/image2.png", StringComparison.Ordinal), relationship.Target);
    }

    [TestMethod]
    public void PictureBullet_SitsAmongTheOtherBulletGroupsInSchemaOrder()
    {
        var source = new ParagraphProperties
        {
            Bullet = new Bullet.Picture(s_first),
            BulletColor = new BulletColor.FollowText(),
            BulletSize = new BulletSize.FollowText(),
            BulletFont = new BulletTypeface.FollowText(),
        };
        source.SetTabStops([]);

        string written = Write(source, WriteHost(out _));

        Assert.AreEqual(
            "<a:pPr><a:buClrTx /><a:buSzTx /><a:buFontTx /><a:buBlip><a:blip r:embed=\"rId1\" /></a:buBlip><a:tabLst /></a:pPr>",
            written);
    }

    [TestMethod]
    public void PictureBullet_WithoutAHost_IsLeftOutAndNothingElseMoves()
    {
        var source = new ParagraphProperties { Bullet = new Bullet.Picture(s_first), Alignment = TextAlignment.Center };
        source.SetTabStops([]);

        Assert.AreEqual("<a:pPr algn=\"ctr\"><a:tabLst /></a:pPr>", Write(source, images: null));
    }

    [TestMethod]
    public void PictureBullet_OfAnImageThatTheSaveDoesNotWrite_IsLeftOut()
    {
        var relationships = new RelationshipCollection(PartName.Parse(TextReadHarness.PartName));
        var host = new RelationshipBlipWriteHost(relationships, static _ => null);
        var source = new ParagraphProperties { Bullet = new Bullet.Picture(s_first), BulletColor = new BulletColor.FollowText() };

        Assert.AreEqual("<a:pPr><a:buClrTx /></a:pPr>", Write(source, host));
        Assert.IsEmpty(relationships);
    }

    [TestMethod]
    public void PictureBullet_Read_IsWrittenBackWithTheBlipExtensions_AndTheRelationshipsOfThePartThatIsWritten()
    {
        string blip = "<a:blip r:embed=\"rId2\">" + Ext + "</a:blip>";
        ParagraphProperties read = Read("<a:pPr><a:buBlip>" + blip + "</a:buBlip></a:pPr>", ReadHost());

        string written = Write(read, WriteHost(out RelationshipCollection relationships));

        // The identifier of the part that was read (rId2) is replaced by the one of the part that is written (rId1, the first relationship there).
        Assert.AreEqual(
            "<a:pPr><a:buBlip><a:blip r:embed=\"rId1\">" + Ext.Replace(" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"", string.Empty, StringComparison.Ordinal)
                + "</a:blip></a:buBlip></a:pPr>",
            written.Replace("<a14:useLocalDpi val=\"0\" />", "<a14:useLocalDpi val=\"0\"/>", StringComparison.Ordinal));
        Assert.IsTrue(relationships.Single().Target.EndsWith("media/image2.png", StringComparison.Ordinal));
    }

    [TestMethod]
    public void PictureBullet_Read_AndTheImageReplaced_IsWrittenWithTheNewImageAndTheOldExtensions()
    {
        ParagraphProperties read = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\">" + Ext + "</a:blip></a:buBlip></a:pPr>", ReadHost());
        read.Bullet = (Bullet.Picture)read.Bullet! with { Image = s_third };

        string written = Write(read, WriteHost(out RelationshipCollection relationships));

        Assert.AreEqual(1, Count(written, "r:embed=\"rId1\""), written);
        Assert.AreEqual(1, Count(written, "a14:useLocalDpi"), written);
        Relationship relationship = relationships.Single();
        Assert.IsTrue(relationship.Target.EndsWith("media/image3.png", StringComparison.Ordinal), relationship.Target);
    }

    [TestMethod]
    public void PictureBullet_Read_WithAnotherImageInsideItsBlip_WritesBothRelationships()
    {
        string blip = "<a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing r:embed=\"rId2\"/></a:ext></a:extLst></a:blip>";
        ParagraphProperties read = Read("<a:pPr><a:buBlip>" + blip + "</a:buBlip></a:pPr>", ReadHost());

        string written = Write(read, WriteHost(out RelationshipCollection relationships));

        Assert.AreEqual(1, Count(written, "r:embed=\"rId1\""), written);
        Assert.AreEqual(1, Count(written, "r:embed=\"rId2\""), written);
        string[] targets = [.. relationships.Select(static r => r.Target)];
        Assert.HasCount(2, targets);
        Assert.IsTrue(targets[0].EndsWith("media/image1.png", StringComparison.Ordinal), targets[0]);
        Assert.IsTrue(targets[1].EndsWith("media/image2.png", StringComparison.Ordinal), targets[1]);
    }

    [TestMethod]
    public void PictureBullet_Cloned_WithAnImageMap_WritesTheMappedImagesAndKeepsTheSourceUntouched()
    {
        string blip = "<a:blip r:embed=\"rId1\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:thing r:embed=\"rId2\"/></a:ext></a:extLst></a:blip>";
        ParagraphProperties read = Read("<a:pPr><a:buBlip>" + blip + "</a:buBlip></a:pPr>", ReadHost());
        var map = new TextCloneMap(image: static image => image == s_first ? s_third : image);

        ParagraphProperties copy = TextCloning.CloneParagraphProperties(read, map);

        Assert.AreEqual(s_third, ((Bullet.Picture)copy.Bullet!).Image);
        Assert.AreEqual(s_first, ((Bullet.Picture)read.Bullet!).Image);
        string written = Write(copy, WriteHost(out RelationshipCollection relationships));
        string[] targets = [.. relationships.Select(static r => r.Target)];
        Assert.HasCount(2, targets);
        Assert.IsTrue(targets[0].EndsWith("media/image3.png", StringComparison.Ordinal), targets[0]);
        Assert.IsTrue(targets[1].EndsWith("media/image2.png", StringComparison.Ordinal), targets[1]);
        Assert.AreEqual(1, Count(written, "<a:buBlip"), written);

        string writtenSource = Write(read, WriteHost(out RelationshipCollection sourceRelationships));
        Assert.IsTrue(sourceRelationships.ToArray()[0].Target.EndsWith("media/image1.png", StringComparison.Ordinal), writtenSource);
    }
    [TestMethod]
    public void PictureBullet_RoundTrips_ThroughReadWriteRead()
    {
        ParagraphProperties first = Read("<a:pPr marL=\"100\"><a:buClr><a:srgbClr val=\"FF0000\"/></a:buClr><a:buBlip><a:blip r:embed=\"rId2\"/></a:buBlip></a:pPr>", ReadHost());
        string written = Write(first, WriteHost(out RelationshipCollection writtenRelationships));

        // Read the written text against the relationships that the write made.
        var images = new Dictionary<string, ImageReference>(StringComparer.Ordinal) { [s_second.PartName!] = s_second };
        var host = new RelationshipBlipHost(writtenRelationships, part => images.TryGetValue(part.Value, out ImageReference image) ? image : null);
        ParagraphProperties second = Read(written, host);

        Assert.AreEqual(first.Bullet, second.Bullet);
        Assert.AreEqual(first.MarginLeft, second.MarginLeft);
        Assert.AreEqual(written, Write(second, WriteHost(out _)));
    }

    // ---- a bullet that is set replaces a kept one (the acceptance criterion of S11.29) ------------------------------------------------------

    [TestMethod]
    public void SettingABullet_ReplacesAnUnresolvedBuBlipTheReaderKept()
    {
        ParagraphProperties read = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId9\"/></a:buBlip></a:pPr>", out _, ReadHost());
        Assert.IsNull(read.Bullet);
        Assert.AreEqual("<a:pPr>" + KeptBuBlip("rId9") + "</a:pPr>", Write(read, WriteHost(out _)), "Unedited, the kept element is written back where it stood.");

        read.Bullet = new Bullet.Character("-");

        string written = Write(read, WriteHost(out _));
        Assert.AreEqual("<a:pPr><a:buChar char=\"-\" /></a:pPr>", written);
    }

    [TestMethod]
    public void SettingAPictureBullet_ReplacesAnBuBlipThatWasKeptForWantOfAHost()
    {
        ParagraphProperties read = Read("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip></a:pPr>", out _, host: null);
        Assert.HasCount(1, read.Preserved);

        read.Bullet = new Bullet.Picture(s_second);

        string written = Write(read, WriteHost(out RelationshipCollection relationships));
        Assert.AreEqual("<a:pPr><a:buBlip><a:blip r:embed=\"rId1\" /></a:buBlip></a:pPr>", written);
        Assert.AreEqual(1, Count(written, "<a:buBlip"), written);
        Assert.IsTrue(relationships.Single().Target.EndsWith("media/image2.png", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AParagraphIsNeverWrittenWithTwoBullets()
    {
        // Every way to get a bullet and a kept buBlip into one set of properties: none writes two kinds.
        string[] kinds = ["buNone", "buChar", "buAutoNum", "buBlip"];
        Bullet[] bullets = [new Bullet.None(), new Bullet.Character("*"), new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod), new Bullet.Picture(s_first)];
        foreach (IBlipReadHost? host in new IBlipReadHost?[] { null, ReadHost() })
        {
            foreach (string embed in new[] { "rId1", "rId9" })
            {
                foreach (Bullet bullet in bullets)
                {
                    ParagraphProperties read = Read("<a:pPr><a:buBlip><a:blip r:embed=\"" + embed + "\"/></a:buBlip></a:pPr>", out _, host);
                    read.Bullet = bullet;

                    string written = Write(read, WriteHost(out _));

                    int total = kinds.Sum(kind => Count(written, "<a:" + kind + " ") + Count(written, "<a:" + kind + ">") + Count(written, "<a:" + kind + "/>"));
                    Assert.AreEqual(1, total, written);
                }
            }
        }
    }

    [TestMethod]
    public void AKeptBuBlip_IsDroppedFromTheWriteOnlyWhileABulletIsSet_AndOtherPreservedContentStays()
    {
        ParagraphProperties read = Read("<a:pPr><x:before/><a:buBlip><a:blip r:embed=\"rId9\"/></a:buBlip><x:after/></a:pPr>", out _, ReadHost());
        read.Bullet = new Bullet.None();

        string written = Write(read, WriteHost(out _));

        // The unresolved buBlip is not a mapped child, so all three preserved or mapped items share the first gap: the preserved ones, then the bullet.
        Assert.AreEqual("<a:pPr><x:before /><x:after /><a:buNone /></a:pPr>", written.Replace("<x:before/>", "<x:before />", StringComparison.Ordinal).Replace("<x:after/>", "<x:after />", StringComparison.Ordinal));
    }

    private static string KeptBuBlip(string embed)
    {
        return "<a:buBlip><a:blip r:embed=\"" + embed + "\" /></a:buBlip>";
    }

    // ---- through the text body ----------------------------------------------------------------------------------------------------------

    private const string Body =
        "<a:txBody><a:bodyPr/><a:lstStyle><a:lvl2pPr><a:buBlip><a:blip r:embed=\"rId2\"/></a:buBlip></a:lvl2pPr></a:lstStyle>"
        + "<a:p><a:pPr><a:buBlip><a:blip r:embed=\"rId1\"/></a:buBlip></a:pPr><a:r><a:t>x</a:t></a:r></a:p></a:txBody>";

    private static TextBody ReadBody(string body, IBlipReadHost? images, out TextBodyReadResult details, out RecordingDiagnosticsSink sink)
    {
        using TextReadHarness harness = new(body);
        TextBody result = TextBodyReader.Read(
            harness.Context,
            harness.Reader,
            new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName))),
            out details,
            harness.Recorder,
            listStyle: images is null ? null : (context, reader, recorder, target) => ReadListStyleLevels(context, reader, recorder, target, images),
            imageHost: images);
        harness.Finish();
        sink = harness.Sink;
        return result;
    }

    // What the mapper of list styles (T11.04.01) does for each level: the same paragraph property reader, with the image host of the part.
    private static void ReadListStyleLevels(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder? recorder, ListStyle target, IBlipReadHost images)
    {
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        while (!isEmpty && reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType == XmlNodeType.Element && reader.LocalName.StartsWith("lvl", StringComparison.Ordinal))
            {
                int level = reader.LocalName[3] - '1';
                ParagraphPropertiesReader.Read(context, reader, target.GetOrCreateLevel(level), recorder, images: images);
            }
        }
    }

    private static string WriteBody(TextBody body, IBlipWriteHost? images)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextPropertiesWriteHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "txBody", namespaces);
            ListStyleElementWriter listStyle = (w, e, prefix, style) =>
            {
                w.StartElement(prefix, "lstStyle");
                for (int level = 0; level < 9; level++)
                {
                    if (style.GetLevel(level) is { } properties)
                    {
                        ParagraphPropertiesWriter.Write(w, scope, TextPropertiesWriteHarness.PartName, "lvl" + (level + 1) + "pPr", properties, e, images: images);
                    }
                }

                w.EndElement();
            };
            TextBodyWriter.Write(
                writer, scope, TextPropertiesWriteHarness.PartName, "a", body, new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName))), emitter, null, listStyle, imageHost: images);
            writer.EndElement();
            writer.Complete();
        }

        sink.AssertNone();
        return Content(stream);
    }

    [TestMethod]
    public void TextBody_ReadsThePictureBulletsOfParagraphsAndListStyleLevels_AndTheUsageHelperSeesAllOfThem()
    {
        TextBody body = ReadBody(Body, ReadHost(), out _, out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.AreEqual(s_first, ((Bullet.Picture)body.Paragraphs[0].Properties.Bullet!).Image);
        Assert.AreEqual(s_second, ((Bullet.Picture)body.ListStyle.GetLevel(1)!.Bullet!).Image);
        CollectionAssert.AreEqual(new[] { s_second, s_first }, BulletImages.Of(body).Select(static found => found.Image).ToArray());
    }

    [TestMethod]
    public void TextBody_WithoutAnImageHost_KeepsEveryBuBlipAsRawXml()
    {
        TextBody body = ReadBody(Body.Replace("<a:lstStyle><a:lvl2pPr><a:buBlip><a:blip r:embed=\"rId2\"/></a:buBlip></a:lvl2pPr></a:lstStyle>", "<a:lstStyle/>", StringComparison.Ordinal), null, out _, out _);

        Assert.IsNull(body.Paragraphs[0].Properties.Bullet);
        Assert.HasCount(1, body.Paragraphs[0].Properties.Preserved);
        Assert.IsEmpty(BulletImages.Of(body));
    }

    [TestMethod]
    public void TextBody_RoundTripsItsPictureBullets_WithTheRelationshipsOfThePartThatIsWritten()
    {
        TextBody body = ReadBody(Body, ReadHost(), out _, out _);

        string written = WriteBody(body, WriteHost(out _));

        // The list style is written first, so its image takes rId1 and the paragraph's takes rId2.
        Assert.AreEqual(
            "<a:txBody><a:bodyPr /><a:lstStyle><a:lvl2pPr><a:buBlip><a:blip r:embed=\"rId1\" /></a:buBlip></a:lvl2pPr></a:lstStyle>"
            + "<a:p><a:pPr><a:buBlip><a:blip r:embed=\"rId2\" /></a:buBlip></a:pPr><a:r><a:t>x</a:t></a:r></a:p></a:txBody>",
            written);
    }

    [TestMethod]
    public void TextBody_WritesAPictureBulletOfTheModel_AndDeclaresTheRelationshipsPrefixOnTheRoot()
    {
        var body = new TextBody();
        Paragraph paragraph = body.AddParagraph("x");
        paragraph.Properties.Bullet = new Bullet.Picture(s_third);
        body.ListStyle.GetOrCreateLevel(0).Bullet = new Bullet.Picture(s_first);

        string written = WriteBody(body, WriteHost(out RelationshipCollection relationships));

        Assert.AreEqual(2, Count(written, "<a:buBlip>"), written);
        Assert.AreEqual(2, relationships.Count);
        Assert.Contains("r:embed=\"rId1\"", written);
        Assert.Contains("r:embed=\"rId2\"", written);
    }
}
