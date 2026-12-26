// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Import.Pdf.Operations;

/// <summary>
/// The operation that imports pages of a PDF file, <c>importPdfPages</c> (spec 31 section 12.3). A host adds the module to its registry with
/// <see cref="OperationRegistryBuilder.Add(IOperationModule)"/>, as the operations of the core library do not depend on this package.
/// </summary>
public sealed class PdfImportOperationModule : IOperationModule
{
    private PdfImportOperationModule(Func<BlobStore, IRasterIslandRenderer>? rasterizer)
    {
        Operations =
        [
            new OperationDescriptor<ImportPdfPagesOperation>(
                "importPdfPages", "Slides", OperationFlags.None, PdfImportOperationJsonContext.Default.ImportPdfPagesOperation,
                static () => Schema("importPdfPages"),
                (operation, context) => ImportPdfPagesOperations.Validate(operation, context, rasterizer),
                (operation, context) => ImportPdfPagesOperations.Apply(operation, context, rasterizer)),
        ];
    }

    /// <summary>Gets the module without a rasterizer: the modes <c>picture</c> and <c>pictureWithText</c> give the error PSA3113.</summary>
    public static PdfImportOperationModule Instance { get; } = new(null);

    /// <inheritdoc/>
    public string Name => "PowerSharp.Import.Pdf";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations { get; }

    /// <summary>Makes a module with a rasterizer, which draws pages for the modes with pictures and the marks that no shape can show.</summary>
    /// <typeparam name="TRasterizer">The type of the rasterizer, so that a host does not need the interface of the drawing layer.</typeparam>
    /// <param name="rasterizer">What <see cref="PdfImportOptions.Rasterizer"/> says; each import calls it once at most.</param>
    /// <returns>The module.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="rasterizer"/> is <see langword="null"/>.</exception>
    public static PdfImportOperationModule Create<TRasterizer>(Func<BlobStore, TRasterizer> rasterizer)
        where TRasterizer : class, IRasterIslandRenderer
    {
        ArgumentNullException.ThrowIfNull(rasterizer);
        return new PdfImportOperationModule(rasterizer);
    }

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ImportPdfPagesOperation))]
internal sealed partial class PdfImportOperationJsonContext : JsonSerializerContext;

/// <summary>What the schema of the operation says beyond the types of its members.</summary>
internal static class PdfImportSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ImportPdfPagesOperation), null, """{ "examples": [ { "op": "importPdfPages", "source": { "path": "report.pdf" }, "pages": "1-3,5" } ] }"""),
            new(typeof(ImportPdfPagesOperation), "source", """{ "description": "The PDF file. There is no member for a password: the host opens an encrypted file." }"""),
            new(typeof(ImportPdfPagesOperation), "pages", """{ "default": "all", "examples": [ "all", "1-3,5,9-" ], "description": "Pages and ranges from 1, separated by commas; each page becomes one slide, in this order. At most 200 pages." }"""),
            new(typeof(ImportPdfPagesOperation), "mode", """{ "type": "string", "enum": [ "editable", "picture", "pictureWithText", "auto" ], "default": "editable", "description": "Shapes and text that can be edited, a picture of each page, a picture with invisible text over it, or for each page what suits it. The modes with pictures need a host that can draw pages." }"""),
            new(typeof(ImportPdfPagesOperation), "position", """{ "minimum": 0, "description": "The index of the first new slide; at the end when absent." }"""),
            new(typeof(ImportPdfPagesOperation), "layout", """{ "description": "The layout of the new slides; a blank one when absent." }"""),
            new(typeof(ImportPdfPagesOperation), "fit", """{ "type": "string", "enum": [ "contain", "cover", "stretch", "none" ], "default": "contain", "description": "How a page of another size is put on the slide." }"""),
            new(typeof(ImportPdfPagesOperation), "resizeSlides", """{ "description": "Give all slides of the presentation the size of the first page; when absent, only a presentation without slides gets it." }"""),
            new(typeof(ImportPdfPagesOperation), "textGrouping", """{ "type": [ "string", "null" ], "enum": [ "lines", "paragraphs", "blocks", null ], "default": "blocks", "description": "What one text box holds." }"""),
            new(typeof(ImportPdfPagesOperation), "textMode", """{ "type": "string", "enum": [ "editable", "outlines", "hybrid" ], "default": "editable", "description": "Text, the outlines of the letters as shapes, or text where the characters are known and outlines elsewhere." }"""),
            new(typeof(ImportPdfPagesOperation), "detectTables", """{ "description": "Make tables of text in a grid of lines; false when absent." }"""),
            new(typeof(ImportPdfPagesOperation), "semanticPlaceholders", """{ "description": "Put the title and the text of a page into the placeholders of layout; false when absent." }"""),
            new(typeof(ImportPdfPagesOperation), "recordProvenance", """{ "description": "Record the hash of the file and the page on the new slides and shapes; true when absent." }"""),
        ];
        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
