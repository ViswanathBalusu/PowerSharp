// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PowerSharp.DeckAsCode;

/// <summary>The kind of a file with a page.</summary>
internal enum CodePageKind
{
    Slide,
    Layout,
    Master,
    Theme,
}

/// <summary>The kind of a shape, by its element.</summary>
internal enum CodeShapeKind
{
    Shape,
    Picture,
    Connector,
    Frame,
    Group,
    Other,
}

/// <summary>A deck as one document (spec 40 FR-ENH-024): the files of the folder with their paths, and the media.</summary>
internal sealed class DeckAsCodeContract
{
    public required int SchemaVersion { get; init; }

    public required DeckDocumentContract Deck { get; init; }

    public required IDictionary<string, PageDocumentContract> Pages { get; init; }

    public IDictionary<string, MediaContract>? Media { get; init; }
}

/// <summary>The content of a media file, or where it is.</summary>
internal sealed class MediaContract
{
    public string? Data { get; init; }

    public string? Blob { get; init; }

    public long? Size { get; init; }
}

/// <summary><c>deck.json</c>: what the deck has besides its pages.</summary>
internal sealed class DeckDocumentContract
{
    public required int SchemaVersion { get; init; }

    public required string ContentType { get; init; }

    public long? SlideWidth { get; set; }

    public long? SlideHeight { get; set; }

    public IReadOnlyList<uint>? Slides { get; set; }

    public IDictionary<string, string>? Namespaces { get; init; }

    public required string Markup { get; set; }

    public IReadOnlyList<RelationshipContract>? Relationships { get; init; }

    public IReadOnlyList<RelationshipContract>? PackageRelationships { get; init; }

    public IDictionary<string, PartContract>? Shared { get; init; }

    public IDictionary<string, string>? PartNames { get; init; }
}

/// <summary>The file of a slide, layout, master or theme.</summary>
internal sealed class PageDocumentContract
{
    public required int SchemaVersion { get; init; }

    public required CodePageKind Kind { get; init; }

    public required uint Id { get; init; }

    public string? ContentType { get; init; }

    public string? Name { get; set; }

    public bool? Hidden { get; set; }

    public IDictionary<string, string>? Namespaces { get; init; }

    public required string Markup { get; set; }

    public IReadOnlyList<ShapeContract>? Shapes { get; set; }

    public IReadOnlyList<RelationshipContract>? Relationships { get; init; }
}

/// <summary>A relationship of a page or part. It has one of the members that say where it leads.</summary>
internal sealed class RelationshipContract
{
    public required string Id { get; init; }

    public required string Type { get; init; }

    public string? Page { get; set; }

    public string? Shared { get; set; }

    public string? Same { get; set; }

    public string? External { get; set; }

    public string? Target { get; set; }

    public string? Fragment { get; set; }

    public PartContract? Part { get; set; }
}

/// <summary>A part that is not a page: its text or the name of its media file, and what it refers to.</summary>
internal sealed class PartContract
{
    public required string ContentType { get; init; }

    public string? Text { get; init; }

    public string? Media { get; init; }

    public IReadOnlyList<RelationshipContract>? Relationships { get; set; }
}

/// <summary>A shape. Lengths are in EMU, of which 12,700 are a point.</summary>
internal sealed class ShapeContract
{
    public required CodeShapeKind Kind { get; init; }

    public uint? Id { get; set; }

    public string? Name { get; set; }

    public string? Description { get; set; }

    public long? X { get; set; }

    public long? Y { get; set; }

    public long? Width { get; set; }

    public long? Height { get; set; }

    public string? Geometry { get; set; }

    public string? Fill { get; set; }

    public IReadOnlyList<ParagraphContract>? Text { get; set; }

    public IReadOnlyList<ShapeContract>? Shapes { get; set; }

    public string? Markup { get; set; }
}

/// <summary>A paragraph of a shape.</summary>
internal sealed class ParagraphContract
{
    public int? Level { get; set; }

    public IReadOnlyList<RunContract>? Runs { get; set; }

    public string? Properties { get; set; }

    public string? End { get; set; }

    public string? Markup { get; set; }
}

/// <summary>A run of text, a line break, or the markup of something else, such as a field.</summary>
internal sealed class RunContract
{
    public string? Text { get; set; }

    public bool? Break { get; set; }

    public bool? Bold { get; set; }

    public bool? Italic { get; set; }

    public decimal? Size { get; set; }

    public string? Color { get; set; }

    public string? Language { get; set; }

    public string? Format { get; set; }

    public string? Markup { get; set; }
}

internal sealed class CodePageKindConverter() : JsonStringEnumConverter<CodePageKind>(System.Text.Json.JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class CodeShapeKindConverter() : JsonStringEnumConverter<CodeShapeKind>(System.Text.Json.JsonNamingPolicy.CamelCase, allowIntegerValues: false);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    Converters = [typeof(CodePageKindConverter), typeof(CodeShapeKindConverter)])]
[JsonSerializable(typeof(DeckAsCodeContract))]
[JsonSerializable(typeof(DeckDocumentContract))]
[JsonSerializable(typeof(PageDocumentContract))]
internal sealed partial class DeckAsCodeJsonContext : JsonSerializerContext;
