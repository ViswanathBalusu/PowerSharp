// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.SchemaGen.Tests;

/// <summary>
/// The published schemas of raster output (T25.18.02, T25.18.05, FR-RAS-400): they take what the library reads and refuse what it refuses. That the committed files equal the generated ones is a
/// case of <see cref="SchemaDriftTests"/>.
/// </summary>
[TestClass]
public sealed class RasterSchemaTests
{
    private static readonly Lazy<IReadOnlyList<SchemaDocument>> s_documents = new(static () => SchemaGenerator.Generate(SchemaSources.Default));

    [TestMethod]
    [DataRow("raster-options", "{}")]
    [DataRow("raster-options", """{ "width": 1920, "height": 32768, "scale": 0.001, "dpi": 300, "maxLongEdge": 1 }""")]
    [DataRow("raster-options", """{ "format": "jpeg", "jpegQuality": 100, "background": "color", "backgroundColor": { "r": 0, "g": 0.5, "b": 1 } }""")]
    [DataRow("raster-options", """{ "format": "tiff", "pixelFormat": "indexed1", "tiffCompression": "ccittGroup4", "blackWhite": "floydSteinberg", "simulation": "luminance" }""")]
    [DataRow("tiff-options", """{ "raster": { "dpi": 200 }, "compression": "lzw", "pixelFormat": "rgb24", "writePageNames": false }""")]
    [DataRow("tiff-options", """{ "render": { "includeHiddenSlides": true, "pageLayout": { "type": "handout", "kind": "sixHorizontal" } } }""")]
    public void ValidDocuments_FitTheSchemaAndTheLibrary(string name, string json)
    {
        Assert.IsEmpty(Validate(name, json), string.Join("; ", Validate(name, json)));
        if (name == "tiff-options")
        {
            _ = TiffOptions.FromJson(json);
        }
        else
        {
            RasterOptions.FromJson(json).Validate();
        }
    }

    [TestMethod]
    [DataRow("raster-options", """{ "width": 0 }""")]
    [DataRow("raster-options", """{ "height": 32769 }""")]
    [DataRow("raster-options", """{ "maxLongEdge": 1.5 }""")]
    [DataRow("raster-options", """{ "scale": 0 }""")]
    [DataRow("raster-options", """{ "dpi": -96 }""")]
    [DataRow("raster-options", """{ "jpegQuality": 0 }""")]
    [DataRow("raster-options", """{ "jpegQuality": 101 }""")]
    [DataRow("raster-options", """{ "format": "tga" }""")]
    [DataRow("raster-options", """{ "pixelFormat": 5 }""")]
    [DataRow("raster-options", """{ "backgroundColor": { "r": 0, "g": 0 } }""")]
    [DataRow("raster-options", """{ "backgroundColor": { "r": 0, "g": 0, "b": 1.5 } }""")]
    [DataRow("raster-options", """{ "resolution": 300 }""")]
    [DataRow("tiff-options", """{ "raster": { "width": 0 } }""")]
    [DataRow("tiff-options", """{ "compression": "jpeg" }""")]
    [DataRow("raster-image-info", """{ "width": 10, "height": 10 }""")]
    public void InvalidDocuments_DoNotFit(string name, string json)
    {
        Assert.IsNotEmpty(Validate(name, json));
    }

    // What the options mean when a member is missing is in the schema, so that a model does not have to guess.
    [TestMethod]
    public void Defaults_AreThoseOfTheOptions()
    {
        JsonElement properties = Schema("raster-options").GetProperty("properties");
        var defaults = new RasterOptions();

        Assert.AreEqual(defaults.Dpi, properties.GetProperty("dpi").GetProperty("default").GetSingle());
        Assert.AreEqual(defaults.JpegQuality, properties.GetProperty("jpegQuality").GetProperty("default").GetInt32());
        Assert.AreEqual("rgba32", properties.GetProperty("pixelFormat").GetProperty("default").GetString());
        Assert.AreEqual(RasterLimits.Default.MaxRenderDimension, properties.GetProperty("width").GetProperty("maximum").GetInt32());

        // A document of the defaults alone fits the schema and gives the default options.
        string json = "{" + string.Join(",", properties.EnumerateObject()
            .Where(static property => property.Value.TryGetProperty("default", out _))
            .Select(static property => $"\"{property.Name}\":{property.Value.GetProperty("default").GetRawText()}")) + "}";
        Assert.IsEmpty(Validate("raster-options", json));

        // The format and the quality are the exceptions: a value that was set counts as set, also when it is the default (FR-RAS-328).
        Assert.AreEqual((defaults with { Format = defaults.Format, JpegQuality = defaults.JpegQuality }).ToJson(), RasterOptions.FromJson(json).ToJson());
        Assert.AreEqual("{\"format\":\"png\",\"jpegQuality\":90}", RasterOptions.FromJson(json).ToJson());
    }

    [TestMethod]
    public void ImageInfo_FitsItsSchema()
    {
        var info = new RasterImageInfo(1920, 1080, 144, RasterFormat.Png, RasterPixelFormat.Rgba32, RasterBackendKind.Managed, 7);

        Assert.IsEmpty(Validate("raster-image-info", info.ToJson()));
        Assert.HasCount(7, Schema("raster-image-info").GetProperty("required").EnumerateArray());
    }

    private static JsonElement Schema(string name)
    {
        return JsonElement.Parse(s_documents.Value.Single(document => document.Name == name).Text);
    }

    private static IReadOnlyList<string> Validate(string name, string json)
    {
        return JsonSchemaCheck.WithMetaSchemas().Validate(Schema(name), JsonElement.Parse(json));
    }
}
