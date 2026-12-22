// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Pictures;

/// <summary><see cref="PictureFrame.SetLink"/> (T14.10.04, spec 14 FR-IMG-072, FR-IMG-075): the link changes and nothing else, and it is written and read back as it was given.</summary>
[TestClass]
public sealed class LinkEditingTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";

    private static PictureFrame NewFrame(Presentation presentation, PictureFill fill)
    {
        var frame = new PictureFrame { Fill = fill };
        AddSlide(presentation).Shapes.Shapes.Add(frame);
        return frame;
    }

    // Writes the fill as the blipFill of a part and reads it back through the relationships that the writer made.
    private static Blip RoundTrip(PictureFill fill)
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, OoxmlConformance.Transitional))
        {
            var namespaces = new NamespaceOrder("p", "http://schemas.openxmlformats.org/presentationml/2006/main");
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            writer.StartRoot("root", namespaces);
            Assert.IsTrue(FillWriter.Write(writer, fill, new RelationshipBlipWriteHost(relationships, static _ => null), null));
            writer.EndElement();
            writer.Complete();
        }

        var host = new RelationshipBlipHost(relationships, static _ => null);
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(stream.ToArray()), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (FillReader.IsFillChoice(reader))
            {
                return ((PictureFill)FillReader.Read(context, reader, host).Fill!).Blip;
            }
        }

        Assert.Fail("No fill was written: " + Encoding.UTF8.GetString(stream.ToArray()));
        return null!;
    }

    [TestMethod]
    [DataRow("pictures/company%20logo.png")]
    [DataRow("..\\media\\logo.png")]
    [DataRow("file:///C:/pictures/logo.png")]
    [DataRow("https://Example.COM/a/logo.png?size=2#top")]
    public void ALink_IsStoredAsItIsGiven_AndSurvivesWritingAndReading(string target)
    {
        using Presentation presentation = NewPresentation();
        PictureFrame frame = NewFrame(presentation, new PictureFill(new Blip()));

        frame.SetLink(new Uri(target, UriKind.RelativeOrAbsolute));

        Assert.AreEqual(target, frame.Fill.Blip.Link!.OriginalString);
        Assert.AreEqual(target, RoundTrip(frame.Fill).Link!.OriginalString);
    }

    [TestMethod]
    public void SettingAndClearing_LeavesTheEmbeddedImageAndTheFillAsTheyWere()
    {
        using Presentation presentation = NewPresentation();
        PresentationImage image = presentation.Images.Add(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0 });
        var fill = new PictureFill(new Blip(image.Reference, effects: [new GrayscaleEffect()]), RelativeRect.None, rotateWithShape: true);
        PictureFrame frame = NewFrame(presentation, fill);
        long version = presentation.Version;

        frame.SetLink(new Uri("logo.png", UriKind.Relative));

        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(fill with { Blip = fill.Blip with { Link = new Uri("logo.png", UriKind.Relative) } }, frame.Fill);

        version = presentation.Version;
        frame.SetLink(new Uri("logo.png", UriKind.Relative));
        Assert.AreEqual(version, presentation.Version, "The same link changes nothing.");

        frame.SetLink(null);
        Assert.AreEqual(fill, frame.Fill);
    }

    [TestMethod]
    public void ALinkThatDiffersOnlyInWhatUriEqualityIgnores_IsStillStored()
    {
        using Presentation presentation = NewPresentation();
        PictureFrame frame = NewFrame(presentation, new PictureFill(new Blip(link: new Uri("https://example.com/a.png#one"))));

        frame.SetLink(new Uri("https://EXAMPLE.com/a.png#two"));

        Assert.AreEqual("https://EXAMPLE.com/a.png#two", frame.Fill.Blip.Link!.OriginalString);
    }

    [TestMethod]
    public void AnEmptyLink_IsRefused()
    {
        using Presentation presentation = NewPresentation();
        PictureFrame frame = NewFrame(presentation, new PictureFill(new Blip()));

        Assert.ThrowsExactly<ArgumentException>(() => frame.SetLink(new Uri(string.Empty, UriKind.Relative)));
    }
}
