// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Xps.Requests;

/// <summary>What the schema of <see cref="XpsExportRequest"/> says beyond the types: texts, ranges and names (spec 28 section 12.1, FR-XPS-110).</summary>
internal static class XpsExportRequestSchema
{
    /// <summary>Adds the table to the tables of the library.</summary>
    /// <param name="constraints">The tables so far.</param>
    /// <returns>All of them.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
            new(typeof(XpsExportRequest), "variant", """{ "enum": [ "xps", "oxps" ], "description": "xps for the format of Microsoft, or oxps for OpenXPS. The extension of the target decides when it is left out: .oxps gives oxps, everything else xps." }"""),
            Describe<XpsExportRequest>("fonts", "How fonts are embedded."),
            Describe<XpsExportRequest>("images", "How pictures are written."),
            Describe<XpsExportRequest>("documentOutline", "Whether the file has an outline of its sections and slides; the default is true."),
            Describe<XpsExportRequest>("thumbnail", "The small picture of the first page; the default is a PNG with 256 pixels. null writes none."),
            Describe<XpsExportRequest>("coreProperties", "Whether the title, the author and the other properties of the deck are written; the default is true."),
            Describe<XpsExportRequest>("reuseSharedContent", "Whether what several pages show is written once. The file is smaller and the export takes longer."),
            new(typeof(XpsExportRequest), "zipCompression", """{ "enum": [ "fastest", "optimal", "smallest" ], "description": "How much time the compression takes; the default is optimal." }"""),
            Describe<XpsFontsRequest>("embedding", "Whether fonts are embedded with the used characters only, the default, or whole."),
            Describe<XpsFontsRequest>("obfuscate", "Whether fonts are obfuscated, as the format recommends; the default is true. Fonts with restrictions always are."),
            Describe<XpsFontsRequest>("restricted", "What happens to text in a font that may not be embedded: outlines, the default, pictures or an error."),
            Describe<XpsFontsRequest>("syntheticBold", "How bold is made for fonts that do not have it."),
            new(typeof(XpsImagesRequest), "jpegQuality", """{ "minimum": 1, "maximum": 100, "description": "The quality of new JPEG data; the default is 95." }"""),
            Describe<XpsImagesRequest>("passThroughJpeg", "Whether JPEG data is copied as it is when it can be; the default is true."),
            new(typeof(XpsImagesRequest), "sufficientResolution", """{ "minimum": 36, "maximum": 2400, "description": "Pictures with more pixels per inch are made smaller; the default is 300. null keeps every pixel." }"""),
            Describe<XpsImagesRequest>("metafilesAsPng", "Whether metafiles become pictures instead of drawings."),
            new(typeof(XpsImagesRequest), "metafileRasterDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of such pictures; the default is 300." }"""),
            new(typeof(XpsImagesRequest), "rasterIslandDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of what cannot be drawn in XPS; the default is 300." }"""),
            new(typeof(XpsThumbnailRequest), "maxLongEdge", """{ "minimum": 32, "maximum": 1024, "description": "The longest edge in pixels; the default is 256." }"""),
            Describe<XpsThumbnailRequest>("format", "The format; the default is png."),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string text)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": " + "\"" + JsonEncodedText.Encode(text) + "\"" + " }");
    }
}
