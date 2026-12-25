// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Svg.Requests;

/// <summary>What the schemas of <see cref="SvgExportRequest"/> and <see cref="EmfExportRequest"/> say beyond the types: texts, ranges and names (spec 29 section 12.1).</summary>
internal static class SvgExportRequestSchema
{
    private const string Shapes = """{ "maxItems": 1000, "description": "Refs of shapes, such as slide:256/shape:4. Each is written as a file of its own in place of the slides." }""";

    /// <summary>Adds the table to the tables of the library.</summary>
    /// <param name="constraints">The tables so far.</param>
    /// <returns>All of them.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
            new(typeof(SvgExportRequest), "preset", """{ "enum": [ "default", "simple", "wysiwyg" ], "description": "Where the other members start: default, simple for programs that know little of SVG, or wysiwyg for the same look everywhere." }"""),
            new(typeof(SvgExportRequest), "profile", """{ "enum": [ "svg1.1", "svg2" ], "description": "The version; the default is svg1.1." }"""),
            new(typeof(SvgExportRequest), "text", """{ "enum": [ "text", "outlines" ], "description": "Whether text stays text, the default, or becomes shapes." }"""),
            new(typeof(SvgExportRequest), "fonts", """{ "enum": [ "embedWoff2", "embedWoff", "link", "system" ], "description": "Whether fonts are in the file, the default, in files next to it (link), or those of the viewer (system)." }"""),
            new(typeof(SvgExportRequest), "effects", """{ "enum": [ "filters", "raster", "drop" ], "description": "Whether shadows and other effects are filters, the default, pictures, or left out." }"""),
            new(typeof(SvgExportRequest), "images", """{ "enum": [ "dataUri", "external" ], "description": "Whether pictures are in the file, the default, or in files next to it." }"""),
            Describe<SvgExportRequest>("size", "The size of the root element; the default is in pixels."),
            Describe<SvgExportRequest>("responsive", "Whether the drawing fills its container."),
            Describe<SvgExportRequest>("accessibility", "Whether titles, roles and labels are written; the default is true."),
            Describe<SvgExportRequest>("deleteCroppedAreas", "Whether what is cropped from pictures is removed from the file; the default is true."),
            Describe<SvgExportRequest>("splitRectGradients", "Whether gradients of rectangles are drawn exactly instead of as pictures; the default is true."),
            Describe<SvgExportRequest>("metafilesAsImages", "Whether metafiles become pictures instead of drawings."),
            new(typeof(SvgExportRequest), "jpegQuality", """{ "minimum": 1, "maximum": 100, "description": "The quality of new JPEG data; the default is 95." }"""),
            new(typeof(SvgExportRequest), "sufficientResolution", """{ "minimum": 36, "maximum": 2400, "description": "Pictures with more pixels per inch are made smaller; the default is 220. null keeps every pixel." }"""),
            new(typeof(SvgExportRequest), "metafileRasterDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of metafiles that become pictures; the default is 220." }"""),
            new(typeof(SvgExportRequest), "rasterIslandDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of what cannot be drawn in SVG; the default is 220." }"""),
            new(typeof(SvgExportRequest), "idPrefix", """{ "pattern": "^([A-Za-z][A-Za-z0-9_-]{0,31})?$", "description": "The start of every ID, for several drawings in one page." }"""),
            new(typeof(SvgExportRequest), "coordinateDecimals", """{ "minimum": 0, "maximum": 6, "description": "The digits after the point of coordinates; the default is 3." }"""),
            new(typeof(SvgExportRequest), "fileNamePattern", """{ "maxLength": 64, "pattern": "^[^{}]*\\{0\\}[^{}]*\\.svg$", "description": "The names of the files; {0} is the number of the slide. The default is slide-{0}.svg." }"""),
            Describe<SvgExportRequest>("sharedResources", "Whether a picture or font that several slides use is one file; the default is true."),
            Describe<SvgExportRequest>("shapeExport", "How the shapes of shapes are written."),
            new(typeof(SvgExportRequest), "shapes", Shapes),
            new(typeof(SvgExportRequest), "shapeAttributes", """{ "maxItems": 1000, "description": "The ID, classes, data attributes and label of single shapes. Event handlers and scripts are refused." }"""),
            new(typeof(SvgSizeRequest), "unit", """{ "enum": [ "in", "cm", "mm", "pt", "pc", "em", "ex", "px", "%" ], "description": "The unit of width and height; the default is px." }"""),
            new(typeof(SvgSizeRequest), "emSizePoints", """{ "minimum": 1, "maximum": 144, "description": "The points of one em; the default is 12." }"""),
            new(typeof(SvgSizeRequest), "pixelsPerInch", """{ "minimum": 24, "maximum": 1200, "description": "The pixels of one inch; the default is 96." }"""),
            Describe<ShapeExportRequest>("useFrameSize", "Whether the page is the frame of the shape instead of everything that it draws."),
            Describe<ShapeExportRequest>("useFrameRotation", "Whether the shape keeps its rotation; the default is true."),
            Describe<SvgShapeAttributesRequest>("ref", "The ref of the shape, such as slide:256/shape:4."),
            Describe<SvgShapeAttributesRequest>("id", "The ID, a name of XML without a colon."),
            Describe<SvgShapeAttributesRequest>("classes", "The class names: letters, digits, _ and -, not starting with a digit or -."),
            Describe<SvgShapeAttributesRequest>("data", "The data attributes by their names without data-: lowercase letters, digits and -."),
            Describe<SvgShapeAttributesRequest>("ariaLabel", "The label for assistive technology."),
            Describe<EmfExportRequest>("mode", "Whether the file has the records of both generations, the default, or of one."),
            Describe<EmfExportRequest>("text", "Whether text becomes shapes, the default, or glyphs that need the same fonts where the file is shown."),
            new(typeof(EmfExportRequest), "referenceDpi", """{ "minimum": 72, "maximum": 600, "description": "The resolution of the coordinates; the default is 600. The size of the picture stays the same." }"""),
            new(typeof(EmfExportRequest), "rasterIslandDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of what cannot be drawn in EMF; the default is 220." }"""),
            Describe<EmfExportRequest>("images", "How pictures are compressed; the default is png."),
            new(typeof(EmfExportRequest), "jpegQuality", """{ "minimum": 1, "maximum": 100, "description": "The quality of new JPEG data; the default is 95." }"""),
            new(typeof(EmfExportRequest), "sufficientResolution", """{ "minimum": 36, "maximum": 2400, "description": "Pictures with more pixels per inch are made smaller; the default is 220. null keeps every pixel." }"""),
            new(typeof(EmfExportRequest), "description", """{ "maxLength": 256, "description": "The title in the file; the title of the slide when it is left out." }"""),
            new(typeof(EmfExportRequest), "fileNamePattern", """{ "maxLength": 64, "pattern": "^[^{}]*\\{0\\}[^{}]*\\.emf$", "description": "The names of the files; {0} is the number of the slide. The default is slide-{0}.emf." }"""),
            Describe<EmfExportRequest>("shapeExport", "How the shapes of shapes are written."),
            new(typeof(EmfExportRequest), "shapes", Shapes),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string text)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": " + "\"" + JsonEncodedText.Encode(text) + "\"" + " }");
    }
}
