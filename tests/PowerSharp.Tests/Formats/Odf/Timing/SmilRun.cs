// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Formats.Odf.Timing;

/// <summary>A slide whose timing is written as SMIL and read back, for the tests of T23.12.</summary>
internal sealed class SmilRun : IDisposable
{
    public static readonly XNamespace Anim = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";
    public static readonly XNamespace Smil = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";
    public static readonly XNamespace PresentationNs = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";

    private readonly Dictionary<string, byte[]> _sounds = new(StringComparer.Ordinal);
    private readonly List<OdfPackageRun> _packages = [];

    public SmilRun(OdfExtensions extensions = OdfExtensions.LibreOffice)
    {
        Sink = new CollectingDiagnosticsSink();
        Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        Profile = new OdfTargetProfile(OdfVersion.Odf13, extensions);
        Presentation = Presentation.Create();
        Slide = Presentation.Slides.Add(Presentation.Masters[0].Layouts[6]);
        Writer = new SmilTimingWriter(Profile, Scope, AddSound);
    }

    public CollectingDiagnosticsSink Sink { get; }

    public OperationScope Scope { get; }

    public OdfTargetProfile Profile { get; }

    public Presentation Presentation { get; }

    public Slide Slide { get; }

    public SmilTimingWriter Writer { get; }

    public MainSequence Main => Slide.GetOrCreateTiming().MainSequence;

    /// <summary>What the writer reported.</summary>
    public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

    /// <summary>A quiet second of sound.</summary>
    public static byte[] Wav()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + 800);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(8000);
        writer.Write((short)1);
        writer.Write((short)8);
        writer.Write("data"u8);
        writer.Write(800);
        writer.Write(new byte[800]);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Reads one page with the given animation elements: the shapes <c>a</c> (paragraphs <c>p0</c> to <c>p2</c>) and <c>b</c>, on the page <c>page</c>.</summary>
    public static (Slide Slide, OdfReadRun Run) Read(string animations, string properties = "", string soundChild = "", OdfReadRun? run = null)
    {
        const string Box = " svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\"";
        run ??= new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master);
        _ = run.ReadContent(
            "<draw:page xml:id=\"page\" draw:name=\"One\" draw:style-name=\"dp1\" draw:master-page-name=\"Default\"><draw:rect draw:style-name=\"gr1\" xml:id=\"a\"" + Box
            + "><text:p xml:id=\"p0\">One</text:p><text:p xml:id=\"p1\">Two</text:p><text:p text:id=\"p2\">Three</text:p></draw:rect><draw:rect xml:id=\"b-1.x\"" + Box + "/>"
            + animations + "</draw:page>",
            "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#336699\"/></style:style><style:style style:name=\"dp1\" style:family=\"drawing-page\"><style:drawing-page-properties " + properties + ">" + soundChild + "</style:drawing-page-properties></style:style>");
        return (run.Presentation.Slides[0], run);
    }

    /// <summary>The root of a timing tree with a main sequence that has these groups.</summary>
    public static string Main_(string groups)
    {
        return "<anim:par presentation:node-type=\"timing-root\" smil:dur=\"indefinite\" smil:restart=\"never\"><anim:seq presentation:node-type=\"main-sequence\" smil:dur=\"indefinite\">" + groups + "</anim:seq></anim:par>";
    }

    /// <summary>A click with one effect, as LibreOffice writes it.</summary>
    public static string Effect(string behaviors, string attributes = "presentation:node-type=\"on-click\" presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-appear\"", string begin = "next")
    {
        return "<anim:par smil:begin=\"" + begin + "\" smil:fill=\"hold\"><anim:par smil:begin=\"0s\" smil:fill=\"hold\"><anim:par smil:begin=\"0s\" smil:fill=\"hold\" " + attributes + ">" + behaviors + "</anim:par></anim:par></anim:par>";
    }

    /// <summary>The appearance of a target.</summary>
    public static string Appear(string target = "a", string more = "")
    {
        return "<anim:set smil:begin=\"0s\" smil:dur=\"0.001s\" smil:fill=\"hold\" smil:targetElement=\"" + target + "\"" + more + " smil:attributeName=\"visibility\" smil:to=\"visible\"/>";
    }

    /// <summary>The effects of a slide.</summary>
    public static ParallelTimeNode[] EffectsOf(Slide slide)
    {
        return [.. EffectNodes.Of(slide.Timing!).OfType<ParallelTimeNode>()];
    }

    /// <summary>A timing as PresentationML, with nodes and shapes counted in document order, so that two slides can be compared.</summary>
    public static XElement TreeOf(Slide slide)
    {
        Assert.IsNotNull(slide.Timing);
        TimingFixtures.Forget(slide.Timing);
        XElement tree = new TimingWriter().Write(slide.Timing)!;
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (XElement node in tree.Descendants(TimingXml.CommonNode))
        {
            string number = (nodes.Count + 1).ToString(CultureInfo.InvariantCulture);
            if (node.Attribute("id") is { } id)
            {
                nodes[id.Value] = number;
            }

            node.SetAttributeValue("id", number);
        }

        string[] shapes = [.. slide.Shapes.Shapes.Select(static shape => shape.Id.ToString(CultureInfo.InvariantCulture))];
        foreach (XAttribute reference in tree.Descendants().Attributes("spid"))
        {
            reference.Value = "shape" + Array.IndexOf(shapes, reference.Value).ToString(CultureInfo.InvariantCulture);
        }

        foreach (XAttribute reference in tree.Descendants().Where(static e => e.Name.LocalName == "tn").Attributes("val"))
        {
            reference.Value = nodes[reference.Value];
        }

        // #ppt_x and ppt_x are both x in SMIL.
        foreach (XAttribute text in tree.Descendants().Attributes().Where(static a => a.Value.Contains("#ppt_", StringComparison.Ordinal)))
        {
            text.Value = text.Value.Replace("#ppt_", "ppt_", StringComparison.Ordinal);
        }

        foreach (XAttribute path in tree.Descendants().Attributes("path"))
        {
            path.Value = MotionPath.Parse(path.Value).ToCanonicalString();
        }

        return tree;
    }

    /// <summary>The differences of the timings of two slides.</summary>
    public static string Compare(Slide expected, Slide actual)
    {
        if (actual.Timing is null)
        {
            return "no timing";
        }

        var differences = new List<string>();
        TimingFixtures.Differ(TreeOf(expected), TreeOf(actual), string.Empty, differences);
        return string.Join('\n', differences);
    }

    public AutoShape AddShape(string text = "One\nTwo\nThree")
    {
        return Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromCentimeters(4), Length.FromCentimeters(4), Length.FromCentimeters(8), Length.FromCentimeters(4)), text);
    }

    /// <summary>Writes the page with its shapes, their IDs, and its timing.</summary>
    public XElement Write(SmilPageTransition? transition = null)
    {
        using var buffer = new MemoryStream();
        PageShapeWriter? timing = Writer.ForSlide(Slide, new OdfThemeResolver(new Theme(), static _ => null, Scope.Diagnostics), transition);
        OdfXmlPartWriter.Write(
            buffer,
            OdfRootKind.Content,
            Profile.Version,
            xml =>
            {
                MasterPageWriter.Start(xml, OdfNamespace.Draw, "page");
                WriteId(Slide);
                MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "master-page-name", "Default");
                foreach (Shape shape in Slide.Shapes.Shapes)
                {
                    MasterPageWriter.Start(xml, OdfNamespace.Draw, "rect");
                    WriteId(shape);
                    MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "style-name", "gr1");
                    foreach (Paragraph paragraph in (shape as AutoShape)?.TextBody?.Paragraphs ?? [])
                    {
                        MasterPageWriter.Start(xml, OdfNamespace.Text, "p");
                        WriteId(paragraph);
                        xml.WriteString("x");
                        xml.WriteEndElement();
                    }

                    xml.WriteEndElement();
                }

                timing?.Invoke(xml, null!);
                xml.WriteEndElement();

                void WriteId(ModelNode node)
                {
                    if (Writer.FindId(node) is { } id)
                    {
                        xml.WriteAttributeString("xml", "id", null, id);
                    }
                }
            },
            Scope);
        return XElement.Parse(Encoding.UTF8.GetString(buffer.ToArray())).Elements().Single();
    }

    /// <summary>Writes the page and reads it into another presentation, which this run disposes.</summary>
    public (Slide Slide, OdfReadRun Run) RoundTrip()
    {
        XElement page = Write();
        var package = OdfPackageRun.Open([.. _sounds.Select(static sound => (sound.Key, sound.Value, "audio/wav"))]);
        _packages.Add(package);
        OdfReadRun run = package.Read;
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(page.ToString(System.Xml.Linq.SaveOptions.DisableFormatting), "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#336699\"/></style:style>");
        return (run.Presentation.Slides[0], run);
    }

    public void Dispose()
    {
        foreach (OdfPackageRun package in _packages)
        {
            package.Dispose();
        }

        Scope.Dispose();
        Presentation.Dispose();
    }

    private string AddSound(BlobId audio, string name)
    {
        string path = "Media/" + name;
        _sounds[path] = Wav();
        return path;
    }

    private sealed class Theme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return ColorSpec.FromSrgb(17, 34, 51);
        }
    }
}
