// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

/// <summary>The first slide of a PPTX package: its XML and the means to compare its relationship identifiers across packages.</summary>
/// <param name="Xml">The XML of the slide part.</param>
/// <param name="RelationshipKey">Gives the key of a relationship identifier of the slide: type, mode and target, with an internal target made absolute (NR-36-05).</param>
internal sealed record EffectPackageSlide(string Xml, Func<string, string> RelationshipKey);

/// <summary>
/// The deck of the end-to-end effects round trip (T10.03.08): the deck of <see cref="RepairDeck"/> whose first slide holds one shape for each fixture of
/// <see cref="EffectFixtureCatalog"/>, named by the fixture identifier, with the fixture element in its shape properties, and the image parts and relationships that the fixtures
/// name. The package is built in memory with the independent OPC builder of the test utilities, so it uses no type of the library and the Conformance project, which sees no
/// internals (FR-TST-010), compiles it in. The helpers read a package back with <see cref="ZipArchive"/> only, never with the code under test.
/// </summary>
internal static class EffectFixturePackage
{
    private const string Odr = EffectFixtureCatalog.R + "/";
    private const string HdPhotoRelationship = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";

    // A 1 x 1 PNG; the library only has to carry the bytes.
    private static readonly byte[] s_png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    // The signature of a JPEG XR (HD Photo) file and a few bytes more.
    private static readonly byte[] s_hdPhoto = [0x49, 0x49, 0xBC, 0x01, 0x08, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00];

    /// <summary>The XML of the first slide: one shape for each fixture.</summary>
    /// <param name="fixtures">The fixtures.</param>
    /// <returns>The slide part.</returns>
    public static string SlideXml(IEnumerable<EffectFixture> fixtures)
    {
        ArgumentNullException.ThrowIfNull(fixtures);
        var shapes = new System.Text.StringBuilder();
        int id = 2;
        foreach (EffectFixture fixture in fixtures)
        {
            _ = shapes
                .Append("<p:sp><p:nvSpPr><p:cNvPr id=\"")
                .Append(id.ToString(CultureInfo.InvariantCulture))
                .Append("\" name=\"")
                .Append(fixture.Id)
                .Append("\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm>")
                .Append("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>")
                .Append(fixture.Xml)
                .Append("</p:spPr></p:sp>");
            id++;
        }

        return "<p:sld xmlns:p=\"" + EffectFixtureCatalog.P + "\" xmlns:a=\"" + EffectFixtureCatalog.A + "\" xmlns:r=\"" + EffectFixtureCatalog.R + "\" xmlns:a14=\"" + EffectFixtureCatalog.A14
            + "\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree></p:cSld></p:sld>";
    }

    /// <summary>Builds the package.</summary>
    /// <param name="fixtures">The fixtures, or <see langword="null"/> for all of <see cref="EffectFixtureCatalog.All"/>.</param>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] Build(IEnumerable<EffectFixture>? fixtures = null)
    {
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide1, SlideXml(fixtures ?? EffectFixtureCatalog.All)).Build();
        BuilderPart slide = builder.Parts.Single(static p => string.Equals(p.PartName, RepairDeck.Slide1, StringComparison.Ordinal));
        _ = slide.AddRelationship(Odr + "image", "../media/image1.png", id: EffectFixtureCatalog.PngId);
        _ = slide.AddRelationship(HdPhotoRelationship, "../media/hdphoto1.wdp", id: EffectFixtureCatalog.HdPhotoId);
        _ = slide.AddRelationship(Odr + "image", EffectFixtureCatalog.LinkTarget, OpcTargetMode.External, EffectFixtureCatalog.LinkId);
        builder.AddPart(new BuilderPart(EffectFixtureCatalog.PngPart, "image/png", s_png));
        builder.AddPart(new BuilderPart(EffectFixtureCatalog.HdPhotoPart, "image/vnd.ms-photo", s_hdPhoto));
        return builder.Build();
    }

    /// <summary>Reads the first slide of a package, the one that the first <c>p:sldId</c> of the presentation names, with <see cref="ZipArchive"/> only.</summary>
    /// <param name="package">The bytes of the PPTX package.</param>
    /// <returns>The slide.</returns>
    public static EffectPackageSlide ReadFirstSlide(byte[] package)
    {
        ArgumentNullException.ThrowIfNull(package);
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        string presentation = ResolveTarget(string.Empty, RelationshipsOf(archive, string.Empty, "officeDocument").First().Target);
        XDocument presentationXml = LoadEntry(archive, presentation);
        XNamespace p = EffectFixtureCatalog.P;
        XNamespace r = EffectFixtureCatalog.R;
        string slideRelationship = presentationXml.Descendants(p + "sldId").First().Attribute(r + "id")!.Value;
        string presentationFolder = Folder(presentation);
        (string Id, string Type, string Target, bool External) target = ReadRelationships(archive, presentation).Single(x => string.Equals(x.Id, slideRelationship, StringComparison.Ordinal));
        string slide = ResolveTarget(presentationFolder, target.Target);

        var keys = ReadRelationships(archive, slide).ToDictionary(
            static x => x.Id,
            x => RelationshipKey(x.Type, x.External, x.Target, Folder(slide)),
            StringComparer.Ordinal);
        string xml = LoadEntry(archive, slide).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        return new EffectPackageSlide(xml, id => keys.TryGetValue(id, out string? key) ? key : "(no relationship " + id + ")");
    }

    /// <summary>Indexes the shapes of the XML of a slide by name, so that the elements of many fixtures are found without parsing the slide again.</summary>
    /// <param name="slideXml">The slide part.</param>
    /// <returns>The shape properties of each shape that has a name.</returns>
    public static IReadOnlyDictionary<string, XElement> IndexShapes(string slideXml)
    {
        ArgumentNullException.ThrowIfNull(slideXml);
        XNamespace p = EffectFixtureCatalog.P;
        var shapes = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (XElement shape in XDocument.Parse(slideXml).Descendants(p + "sp"))
        {
            string? name = (string?)shape.Element(p + "nvSpPr")?.Element(p + "cNvPr")?.Attribute("name");
            XElement? properties = shape.Element(p + "spPr");
            if (name is not null && properties is not null)
            {
                shapes.TryAdd(name, properties);
            }
        }

        return shapes;
    }

    /// <summary>Finds the element of a fixture among the indexed shapes of a slide.</summary>
    /// <param name="shapes">The shapes, from <see cref="IndexShapes"/>.</param>
    /// <param name="fixture">The fixture.</param>
    /// <returns>The element as text, or <see langword="null"/> when the slide has no shape of that name or the shape has no such element.</returns>
    public static string? FindFixtureElement(IReadOnlyDictionary<string, XElement> shapes, EffectFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(fixture);
        XNamespace a = EffectFixtureCatalog.A;
        string name = fixture.Kind switch
        {
            EffectFixtureKind.EffectList => "effectLst",
            EffectFixtureKind.EffectDag => "effectDag",
            _ => "blipFill",
        };
        return shapes.TryGetValue(fixture.Id, out XElement? properties) ? properties.Element(a + name)?.ToString(System.Xml.Linq.SaveOptions.DisableFormatting) : null;
    }
    /// <summary>The key by which relationships of two packages are matched: type, mode and target (spec 36 FR-TST-091, NR-36-05), with an internal target made absolute.</summary>
    /// <param name="type">The relationship type.</param>
    /// <param name="external">Whether the target is outside the package.</param>
    /// <param name="target">The target as written in the relationships part.</param>
    /// <param name="sourceFolder">The folder of the source part, without a leading slash (<c>ppt/slides</c>).</param>
    /// <returns>The key.</returns>
    public static string RelationshipKey(string type, bool external, string target, string sourceFolder = "ppt/slides")
    {
        return type + "|" + (external ? "external|" + target : "internal|" + ResolveTarget(sourceFolder, target));
    }

    // ---- reading the package ------------------------------------------------------------------------------------------------------------

    private static XDocument LoadEntry(ZipArchive archive, string partName)
    {
        ZipArchiveEntry entry = archive.GetEntry(partName.TrimStart('/')) ?? throw new InvalidOperationException("The package has no part " + partName + ".");
        using Stream stream = entry.Open();
        return XDocument.Load(stream);
    }

    private static IEnumerable<(string Id, string Type, string Target, bool External)> RelationshipsOf(ZipArchive archive, string source, string typeSuffix)
    {
        return ReadRelationships(archive, source).Where(r => r.Type.EndsWith("/" + typeSuffix, StringComparison.Ordinal));
    }

    private static List<(string Id, string Type, string Target, bool External)> ReadRelationships(ZipArchive archive, string source)
    {
        string folder = Folder(source);
        string name = source.Length == 0 ? string.Empty : source[(source.LastIndexOf('/') + 1)..];
        string part = (folder.Length == 0 ? string.Empty : folder + "/") + "_rels/" + name + ".rels";
        var result = new List<(string, string, string, bool)>();
        ZipArchiveEntry? entry = archive.GetEntry(part.TrimStart('/'));
        if (entry is null)
        {
            return result;
        }

        using Stream stream = entry.Open();
        foreach (XElement relationship in XDocument.Load(stream).Root!.Elements())
        {
            result.Add(
                (
                    (string)relationship.Attribute("Id")!,
                    (string)relationship.Attribute("Type")!,
                    (string)relationship.Attribute("Target")!,
                    string.Equals((string?)relationship.Attribute("TargetMode"), "External", StringComparison.Ordinal)));
        }

        return result;
    }

    // The folder of a part name without a leading slash ("ppt/slides" for "/ppt/slides/slide1.xml"), empty for the package root.
    private static string Folder(string partName)
    {
        string trimmed = partName.TrimStart('/');
        int slash = trimmed.LastIndexOf('/');
        return slash < 0 ? string.Empty : trimmed[..slash];
    }

    // An internal relationship target resolved against the folder of its source, without a leading slash.
    private static string ResolveTarget(string folder, string target)
    {
        var segments = new List<string>();
        if (!target.StartsWith('/'))
        {
            segments.AddRange(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        }

        foreach (string segment in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == "..")
            {
                if (segments.Count > 0)
                {
                    segments.RemoveAt(segments.Count - 1);
                }
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        return string.Join('/', segments);
    }
}
