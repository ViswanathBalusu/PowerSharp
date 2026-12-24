// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Threading;
using PowerSharp.DeckAsCode;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>What the published schema <c>deck-as-code</c> says beyond the types (T40.05.01), and the validator that an import uses.</summary>
internal static class DeckAsCodeSchema
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "deck-as-code";

    private const string Color = """{ "pattern": "^(#[0-9A-Fa-f]{6}|[a-z][A-Za-z0-9]*)$", "description": "#RRGGBB or the name of a theme color, such as accent1" }""";

    private static JsonSchemaValidator? s_validator;

    /// <summary>Gets the validator of the single-file document. A file of a folder is a member of it.</summary>
    internal static JsonSchemaValidator Validator(JsonSchemaLimits limits)
    {
        return Volatile.Read(ref s_validator) ?? Create();

        JsonSchemaValidator Create()
        {
            var made = JsonSchemaValidator.Create(
                AgentSchemas.TryGetText(SchemaName, out string? text) ? JsonElement.Parse(text) : throw new InvalidOperationException("The schema '" + SchemaName + "' is not embedded in the assembly."),
                limits);
            return Interlocked.CompareExchange(ref s_validator, made, null) ?? made;
        }
    }

    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        const string Version = """{ "const": 1, "description": "The version of the format." }""";
        const string Length = """{ "minimum": -27273042316900, "maximum": 27273042316900, "description": "In EMU: 12700 are a point, 914400 an inch." }""";
        SchemaConstraint[] constraints =
        [
            new(typeof(DeckAsCodeContract), "schemaVersion", Version),
            new(typeof(DeckAsCodeContract), "pages", """{ "maxProperties": 10000, "description": "The page files by their paths, such as slides/0001-256.json: place, then ID." }"""),
            new(typeof(DeckAsCodeContract), "media", """{ "maxProperties": 10000, "description": "The media by their names: the SHA-256 of the content and an extension." }"""),
            new(typeof(MediaContract), "data", """{ "description": "The content as base64." }"""),
            new(typeof(MediaContract), "blob", """{ "pattern": "^sha256:[0-9a-f]{64}$", "description": "The content is beside the document." }"""),
            new(typeof(MediaContract), "size", """{ "minimum": 0, "description": "The bytes of content that is beside the document." }"""),
            new(typeof(DeckDocumentContract), "schemaVersion", Version),
            new(typeof(DeckDocumentContract), "contentType", """{ "minLength": 1, "description": "The content type of the presentation, which tells a deck from a template or a show." }"""),
            new(typeof(DeckDocumentContract), "slideWidth", Length),
            new(typeof(DeckDocumentContract), "slideHeight", Length),
            new(typeof(DeckDocumentContract), "slides", """{ "description": "The IDs of the slides in their order. Each has a file and a relationship of the deck." }"""),
            new(typeof(DeckDocumentContract), "namespaces", """{ "description": "The prefixes of the markup in this file." }"""),
            new(typeof(DeckDocumentContract), "markup", """{ "minLength": 1, "description": "The p:presentation element without what other members have." }"""),
            new(typeof(DeckDocumentContract), "relationships", """{ "description": "What the presentation refers to." }"""),
            new(typeof(DeckDocumentContract), "packageRelationships", """{ "description": "What the file as a whole refers to, such as its properties." }"""),
            new(typeof(DeckDocumentContract), "shared", """{ "description": "Parts that several files refer to, by their names in the package." }"""),
            new(typeof(DeckDocumentContract), "partNames", """{ "description": "The names in the package, by page and relationship. A part without one gets a new name." }"""),
            new(typeof(PageDocumentContract), "schemaVersion", Version),
            new(typeof(PageDocumentContract), "id", """{ "description": "The ID, which the name of the file ends in." }"""),
            new(typeof(PageDocumentContract), "contentType", """{ "minLength": 1, "description": "The content type when it is not the usual one." }"""),
            new(typeof(PageDocumentContract), "hidden", """{ "description": "Whether a show leaves the slide out." }"""),
            new(typeof(PageDocumentContract), "namespaces", """{ "description": "The prefixes of the markup in this file." }"""),
            new(typeof(PageDocumentContract), "markup", """{ "minLength": 1, "description": "The root element of the page without what other members have." }"""),
            new(typeof(PageDocumentContract), "shapes", """{ "description": "The shapes from back to front." }"""),
            new(typeof(PageDocumentContract), "relationships", """{ "description": "What the page refers to. The markup names them by their IDs." }"""),
            new(typeof(RelationshipContract), "id", """{ "minLength": 1 }"""),
            new(typeof(RelationshipContract), "type", """{ "minLength": 1, "description": "The URI of the relationship type." }"""),
            new(typeof(RelationshipContract), "page", """{ "description": "A page such as slide:256, layout:2147483649, master:2147483648 or theme:1, or deck." }"""),
            new(typeof(RelationshipContract), "shared", """{ "description": "A member of shared in deck.json." }"""),
            new(typeof(RelationshipContract), "same", """{ "description": "A part that another relationship has, such as slide:256/rId2." }"""),
            new(typeof(RelationshipContract), "external", """{ "description": "An address outside of the deck, such as that of a link. An import does not open it." }"""),
            new(typeof(RelationshipContract), "target", """{ "description": "A target that the deck does not have." }"""),
            new(typeof(PartContract), "contentType", """{ "minLength": 1 }"""),
            new(typeof(PartContract), "text", """{ "description": "The whole text of the part." }"""),
            new(typeof(PartContract), "media", """{ "pattern": "^[0-9a-f]{64}\\.[a-z0-9]{1,8}$", "description": "The name of the media file with the content." }"""),
            new(typeof(ShapeContract), "id", """{ "description": "The ID, which is unique on the page." }"""),
            new(typeof(ShapeContract), "description", """{ "description": "The alternative text." }"""),
            new(typeof(ShapeContract), "x", Length),
            new(typeof(ShapeContract), "y", Length),
            new(typeof(ShapeContract), "width", Length),
            new(typeof(ShapeContract), "height", Length),
            new(typeof(ShapeContract), "geometry", """{ "pattern": "^[A-Za-z][A-Za-z0-9]*$", "description": "The preset geometry, such as rect, without adjustments." }"""),
            new(typeof(ShapeContract), "fill", Color),
            new(typeof(ShapeContract), "text", """{ "description": "The paragraphs." }"""),
            new(typeof(ShapeContract), "shapes", """{ "description": "The shapes of a group from back to front." }"""),
            new(typeof(ShapeContract), "markup", """{ "description": "The element without what other members have. Missing when there is nothing else to say." }"""),
            new(typeof(ParagraphContract), "level", """{ "minimum": 0, "maximum": 8 }"""),
            new(typeof(ParagraphContract), "properties", """{ "description": "The a:pPr element without the level." }"""),
            new(typeof(ParagraphContract), "end", """{ "description": "The a:endParaRPr element." }"""),
            new(typeof(ParagraphContract), "markup", """{ "description": "The whole a:p element, in place of all other members." }"""),
            new(typeof(RunContract), "break", """{ "description": "A line break in place of text." }"""),
            new(typeof(RunContract), "size", """{ "minimum": 1, "maximum": 4000, "description": "The size of the text in points." }"""),
            new(typeof(RunContract), "color", Color),
            new(typeof(RunContract), "format", """{ "description": "The a:rPr element without what other members have." }"""),
            new(typeof(RunContract), "markup", """{ "description": "Another element, such as a field, in place of all other members." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
