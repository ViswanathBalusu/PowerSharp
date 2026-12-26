// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Import.Html.Operations;

/// <summary>
/// The operations that import HTML, <c>importHtml</c> and <c>importHtmlSlides</c> (spec 31 section 12.3). A host adds the module to its registry with
/// <see cref="OperationRegistryBuilder.Add(IOperationModule)"/>, as the operations of the core library do not depend on this package.
/// </summary>
public sealed class HtmlImportOperationModule : IOperationModule
{
    private HtmlImportOperationModule()
    {
    }

    /// <summary>Gets the module.</summary>
    public static HtmlImportOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new HtmlImportOperationModule());

    /// <inheritdoc/>
    public string Name => "PowerSharp.Import.Html";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ImportHtmlOperation>(
            "importHtml", "Text", OperationFlags.Destructive, HtmlImportOperationJsonContext.Default.ImportHtmlOperation,
            static () => Schema("importHtml"), ImportHtmlOperations.Validate, ImportHtmlOperations.Apply),
        new OperationDescriptor<ImportHtmlSlidesOperation>(
            "importHtmlSlides", "Slides", OperationFlags.None, HtmlImportOperationJsonContext.Default.ImportHtmlSlidesOperation,
            static () => Schema("importHtmlSlides"), ImportHtmlOperations.Validate, ImportHtmlOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ImportHtmlOperation))]
[JsonSerializable(typeof(ImportHtmlSlidesOperation))]
internal sealed partial class HtmlImportOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations say beyond the types of their members.</summary>
internal static class HtmlImportSchemaConstraints
{
    private const string Html = """{ "description": "The HTML itself, at most 1 MiB. Give either html or source. No script runs and nothing is loaded from the network." }""";
    private const string BaseUri = """{ "description": "The absolute address that relative links and images start from; that of the base element of the document when absent." }""";

    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ImportHtmlOperation), null, """{ "examples": [ { "op": "importHtml", "target": "slide:257/shape:4", "html": "<p>Sales grew by <b>12 %</b>.</p><ul><li>North</li><li>South</li></ul>", "insert": "replace" } ] }"""),
            new(typeof(ImportHtmlOperation), "target", """{ "description": "A shape or table cell with text, or its text." }"""),
            new(typeof(ImportHtmlOperation), "html", Html),
            new(typeof(ImportHtmlOperation), "insert", """{ "type": "string", "enum": [ "append", "replace", "at" ], "default": "append", "description": "After the text, in its place, or before the paragraph that paragraph names. A text without content is replaced." }"""),
            new(typeof(ImportHtmlOperation), "paragraph", """{ "minimum": 0, "description": "For insert at: the index from 0 to the number of paragraphs." }"""),
            new(typeof(ImportHtmlOperation), "baseUri", BaseUri),
            new(typeof(ImportHtmlOperation), "images", """{ "type": "string", "enum": [ "ignore", "altText" ], "default": "ignore", "description": "Leave images out, or put their alternative text into the text. Pictures need importHtmlSlides." }"""),
            new(typeof(ImportHtmlOperation), "inheritFormatting", """{ "description": "Write only what the document formats itself, so that the text looks like that around it; true when absent. false writes everything that a browser would show." }"""),
            new(typeof(ImportHtmlSlidesOperation), null, """{ "examples": [ { "op": "importHtmlSlides", "html": "<h1>Results</h1><p>Sales grew.</p><table><tr><th>Region<th>Sales<tr><td>North<td>12</table>" } ] }"""),
            new(typeof(ImportHtmlSlidesOperation), "html", Html),
            new(typeof(ImportHtmlSlidesOperation), "position", """{ "minimum": 0, "description": "The index of the first new slide; at the end when absent. Not together with startSlide." }"""),
            new(typeof(ImportHtmlSlidesOperation), "startSlide", """{ "description": "A slide whose text the content continues before new slides are made after it." }"""),
            new(typeof(ImportHtmlSlidesOperation), "layout", """{ "description": "The layout of the new slides, with a placeholder for text; the first one with a title and text when absent." }"""),
            new(typeof(ImportHtmlSlidesOperation), "splitAtHeading", """{ "minimum": 0, "maximum": 6, "description": "Headings up to this level start a slide and become its title: 1 for h1, 2 for h1 and h2, 0 for none; 1 when absent." }"""),
            new(typeof(ImportHtmlSlidesOperation), "overflow", """{ "type": "string", "enum": [ "split", "shrink", "none" ], "default": "split", "description": "Continue content that is too much on another slide, make its text smaller, or let it run over." }"""),
            new(typeof(ImportHtmlSlidesOperation), "tablesAsShapes", """{ "description": "Make a table of each table; true when absent. false makes a paragraph of each row." }"""),
            new(typeof(ImportHtmlSlidesOperation), "images", """{ "type": "string", "enum": [ "ignore", "altText", "pictures" ], "default": "ignore", "description": "Leave images out, use their alternative text, or make pictures of those in data URLs and of those that the host resolves." }"""),
            new(typeof(ImportHtmlSlidesOperation), "baseUri", BaseUri),
        ];
        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
