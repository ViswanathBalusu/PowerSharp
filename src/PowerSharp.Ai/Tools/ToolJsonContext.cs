// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Importing;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai;

// The arguments of the tools. The schemas next to the tools say what the members mean; a test keeps both alike.
// The members have setters: the source-generated reader passes every init-only member, so an absent one would lose its default value.
internal sealed record DescribePresentationArguments
{
    public string? Deck { get; set; }

    public DetailLevel Detail { get; set; } = DetailLevel.Content;

    public IReadOnlyList<string>? Scope { get; set; }

    public bool IncludeNotes { get; set; } = true;

    public bool IncludeHidden { get; set; }

    public bool UnicodeMath { get; set; }

    public int? MaxTokens { get; set; }
}

internal sealed record DescribeSlideArguments
{
    public string? Deck { get; set; }

    public required string Slide { get; set; }

    public DetailLevel Detail { get; set; } = DetailLevel.Content;

    public bool IncludeNotes { get; set; } = true;

    public bool UnicodeMath { get; set; }

    public int? MaxTokens { get; set; }
}

internal sealed record DeckArguments
{
    public string? Deck { get; set; }
}

internal sealed record FindTextArguments
{
    public string? Deck { get; set; }

    public required string Query { get; set; }

    public bool Regex { get; set; }

    public bool MatchCase { get; set; }

    public bool WholeWords { get; set; }

    public IReadOnlyList<string>? Scopes { get; set; }

    public IReadOnlyList<string>? Within { get; set; }

    public int MaxMatches { get; set; } = 100;
}

internal sealed record RenderSlideArguments
{
    public string? Deck { get; set; }

    public required string Slide { get; set; }

    public int? MaxLongEdge { get; set; }

    public bool Marks { get; set; } = true;

    public MarkScope MarkScope { get; set; } = MarkScope.TopLevelShapes;

    public string? Crop { get; set; }

    public VisionChartOptions? Charts { get; set; }

    public VisionImageFormat Format { get; set; } = VisionImageFormat.Png;
}

internal sealed record RenderContactSheetArguments
{
    public string? Deck { get; set; }

    public int? First { get; set; }

    public int? Last { get; set; }

    public int? Columns { get; set; }

    public int? MaxLongEdge { get; set; }

    public bool IncludeHidden { get; set; }

    public VisionImageFormat Format { get; set; } = VisionImageFormat.Png;
}

internal sealed record LintArguments
{
    public string? Deck { get; set; }

    public IReadOnlyList<string>? Scope { get; set; }

    public IReadOnlyList<string>? Rules { get; set; }

    public IReadOnlyList<DocumentFormat>? TargetFormats { get; set; }

    public string? RuleSet { get; set; }

    public DiagnosticSeverity MinSeverity { get; set; } = DiagnosticSeverity.Info;

    public int MaxFindings { get; set; } = 200;
}

internal sealed record BuildArguments
{
    public required JsonElement Outline { get; set; }

    public string? Template { get; set; }

    public string? Name { get; set; }

    public bool DryRun { get; set; }
}

internal sealed record UndoArguments
{
    public string? Deck { get; set; }

    public int Steps { get; set; } = 1;

    public bool DryRun { get; set; }
}

internal sealed record TargetArguments
{
    public string? Deck { get; set; }

    public required string Target { get; set; }
}

internal sealed record ScanArguments
{
    public string? Deck { get; set; }

    public IReadOnlyList<string>? Categories { get; set; }

    public ReportFormat Format { get; set; } = ReportFormat.Json;
}

internal sealed record AccessibilityArguments
{
    public string? Deck { get; set; }

    public string Standard { get; set; } = "wcag22";

    public ReportFormat Format { get; set; } = ReportFormat.Json;
}

internal sealed record BrandArguments
{
    public string? Deck { get; set; }

    public JsonElement? Kit { get; set; }

    public string? FromTemplate { get; set; }

    public ReportFormat Format { get; set; } = ReportFormat.Json;
}

internal sealed record GetSchemaArguments
{
    public string? Name { get; set; }
}

internal sealed record DiffArguments
{
    public required string Before { get; set; }

    public required string After { get; set; }

    public bool IncludeVisual { get; set; }

    public ReportFormat Format { get; set; } = ReportFormat.Json;
}

internal sealed record MergeArguments
{
    public required string Base { get; set; }

    public required string Ours { get; set; }

    public required string Theirs { get; set; }

    public string? Policy { get; set; }

    public bool DryRun { get; set; }
}

internal sealed record MarkdownArguments
{
    public required string Markdown { get; set; }

    public string? Template { get; set; }

    public string? SplitOn { get; set; }

    public bool DryRun { get; set; }
}

internal sealed record ImportSourceArguments
{
    public required ImportSourceJson Source { get; set; }

    public string? Deck { get; set; }
}

internal sealed record DeckAsCodeArguments
{
    public required JsonElement Document { get; set; }

    public bool DryRun { get; set; }
}

internal sealed record XliffArguments
{
    public string? Deck { get; set; }

    public string? Language { get; set; }

    public string? Granularity { get; set; }
}

internal sealed record OperationLogArguments
{
    public string? Deck { get; set; }

    public long? From { get; set; }

    public long? To { get; set; }
}

internal sealed record RehearsalArguments
{
    public string? Deck { get; set; }

    public double? WordsPerMinute { get; set; }
}

internal sealed record SourceArguments
{
    public string? Name { get; set; }

    public string? Text { get; set; }

    public string? Deck { get; set; }
}

internal sealed record GenerateArguments
{
    public required string Prompt { get; set; }

    public IReadOnlyList<SourceArguments>? Sources { get; set; }

    public string? Template { get; set; }

    public string? Name { get; set; }

    public string? Language { get; set; }

    public int? MaxSlides { get; set; }

    public ContentDensity Density { get; set; }
}

internal sealed record AltTextArguments
{
    public string? Deck { get; set; }

    public string? Language { get; set; }

    public bool DryRun { get; set; }
}

internal sealed record NotesArguments
{
    public string? Deck { get; set; }

    public string? Language { get; set; }

    public bool Overwrite { get; set; }

    public int TargetWords { get; set; } = 120;

    public bool DryRun { get; set; }
}

internal sealed record TranslateArguments
{
    public string? Deck { get; set; }

    public required string Language { get; set; }

    public bool InPlace { get; set; }

    public bool IncludeNotes { get; set; } = true;

    public bool IncludeAltText { get; set; } = true;

    public bool DryRun { get; set; }
}

internal sealed record SummarizeArguments
{
    public string? Deck { get; set; }

    public string? Language { get; set; }

    public int MaxStatements { get; set; } = 5;

    public bool IncludeSections { get; set; }
}

internal sealed record ReviewArguments
{
    public string? Deck { get; set; }

    public string? Language { get; set; }

    public int MaxFindings { get; set; } = 10;
}

internal sealed record AskArguments
{
    public string? Deck { get; set; }

    public required string Question { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    MaxDepth = ToolJson.MaxArgumentDepth,
    Converters =
    [
        typeof(DetailLevelConverter), typeof(MarkScopeConverter), typeof(ImageFormatConverter), typeof(SeverityConverter), typeof(ReportFormatConverter), typeof(DocumentFormatConverter),
        typeof(DensityConverter), typeof(DataTableConverter),
    ])]
[JsonSerializable(typeof(DescribePresentationArguments))]
[JsonSerializable(typeof(DescribeSlideArguments))]
[JsonSerializable(typeof(DeckArguments))]
[JsonSerializable(typeof(FindTextArguments))]
[JsonSerializable(typeof(RenderSlideArguments))]
[JsonSerializable(typeof(RenderContactSheetArguments))]
[JsonSerializable(typeof(LintArguments))]
[JsonSerializable(typeof(BuildArguments))]
[JsonSerializable(typeof(UndoArguments))]
[JsonSerializable(typeof(TargetArguments))]
[JsonSerializable(typeof(ScanArguments))]
[JsonSerializable(typeof(AccessibilityArguments))]
[JsonSerializable(typeof(BrandArguments))]
[JsonSerializable(typeof(GetSchemaArguments))]
[JsonSerializable(typeof(DiffArguments))]
[JsonSerializable(typeof(MergeArguments))]
[JsonSerializable(typeof(MarkdownArguments))]
[JsonSerializable(typeof(ImportSourceArguments))]
[JsonSerializable(typeof(DeckAsCodeArguments))]
[JsonSerializable(typeof(XliffArguments))]
[JsonSerializable(typeof(OperationLogArguments))]
[JsonSerializable(typeof(RehearsalArguments))]
[JsonSerializable(typeof(GenerateArguments))]
[JsonSerializable(typeof(AltTextArguments))]
[JsonSerializable(typeof(NotesArguments))]
[JsonSerializable(typeof(TranslateArguments))]
[JsonSerializable(typeof(SummarizeArguments))]
[JsonSerializable(typeof(ReviewArguments))]
[JsonSerializable(typeof(AskArguments))]
internal sealed partial class ToolJsonContext : JsonSerializerContext
{
    internal sealed class DetailLevelConverter() : JsonStringEnumConverter<DetailLevel>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class MarkScopeConverter() : JsonStringEnumConverter<MarkScope>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ImageFormatConverter() : JsonStringEnumConverter<VisionImageFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class SeverityConverter() : JsonStringEnumConverter<DiagnosticSeverity>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class DocumentFormatConverter() : JsonStringEnumConverter<DocumentFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class DensityConverter() : JsonStringEnumConverter<ContentDensity>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class DataTableConverter() : JsonStringEnumConverter<HiddenDataTableMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

    internal sealed class ReportFormatConverter() : JsonStringEnumConverter<ReportFormat>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
}
