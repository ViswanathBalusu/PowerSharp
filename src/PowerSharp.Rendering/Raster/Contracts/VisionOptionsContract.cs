// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>
/// The JSON form of <see cref="VisionRenderOptions"/> (FR-RAS-402). A member that is missing keeps its default, and members with their default are not written.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class VisionOptionsContract
{
    private static readonly VisionRenderOptions s_defaults = new();

    public int? MaxLongEdge { get; set; }

    public long? MaxPixels { get; set; }

    public VisionImageFormat? Format { get; set; }

    public int? JpegQuality { get; set; }

    public VisionSimulation? Simulation { get; set; }

    public bool? Marks { get; set; }

    public bool? DebugMarks { get; set; }

    public bool? MarkOutlines { get; set; }

    public MarkScope? MarkScope { get; set; }

    public int? MaxPointMarks { get; set; }

    public int? MaxSummaryLength { get; set; }

    public string? Crop { get; set; }

    public int? CropPaddingPx { get; set; }

    public VisionChartOptions? Charts { get; set; }

    public RenderOptionsContract? Render { get; set; }

    internal static VisionOptionsContract From(VisionRenderOptions options)
    {
        return new VisionOptionsContract
        {
            MaxLongEdge = ContractValues.Set(options.MaxLongEdge, s_defaults.MaxLongEdge),
            MaxPixels = ContractValues.Set(options.MaxPixels, s_defaults.MaxPixels),
            Format = ContractValues.Set(options.Format, s_defaults.Format),
            JpegQuality = ContractValues.Set(options.JpegQuality, s_defaults.JpegQuality),
            Simulation = ContractValues.Set(options.Simulation, s_defaults.Simulation),
            Marks = ContractValues.Set(options.Marks, s_defaults.Marks),
            DebugMarks = ContractValues.Set(options.DebugMarks, s_defaults.DebugMarks),
            MarkOutlines = ContractValues.Set(options.MarkOutlines, s_defaults.MarkOutlines),
            MarkScope = ContractValues.Set(options.MarkScope, s_defaults.MarkScope),
            MaxPointMarks = ContractValues.Set(options.MaxPointMarks, s_defaults.MaxPointMarks),
            MaxSummaryLength = ContractValues.Set(options.MaxSummaryLength, s_defaults.MaxSummaryLength),
            Crop = options.Crop?.ToString(),
            CropPaddingPx = ContractValues.Set(options.CropPaddingPx, s_defaults.CropPaddingPx),
            Charts = VisionChartOptions.From(options.Render.Charts),
            Render = RenderOptionsContract.From(options.Render),
        };
    }

    internal VisionRenderOptions ToOptions()
    {
        ElementRef? crop = null;
        if (Crop is not null && !ElementRef.TryParse(Crop, out crop))
        {
            throw new JsonException("The value of crop is not a ref.");
        }

        RenderOptions render = Render?.ToOptions() ?? new RenderOptions();
        var options = new VisionRenderOptions
        {
            MaxLongEdge = MaxLongEdge ?? s_defaults.MaxLongEdge,
            MaxPixels = MaxPixels ?? s_defaults.MaxPixels,
            Format = Format ?? s_defaults.Format,
            JpegQuality = JpegQuality ?? s_defaults.JpegQuality,
            Simulation = Simulation ?? s_defaults.Simulation,
            Marks = Marks ?? s_defaults.Marks,
            DebugMarks = DebugMarks ?? s_defaults.DebugMarks,
            MarkOutlines = MarkOutlines ?? s_defaults.MarkOutlines,
            MarkScope = MarkScope ?? s_defaults.MarkScope,
            MaxPointMarks = MaxPointMarks ?? s_defaults.MaxPointMarks,
            MaxSummaryLength = MaxSummaryLength ?? s_defaults.MaxSummaryLength,
            Crop = crop,
            CropPaddingPx = CropPaddingPx ?? s_defaults.CropPaddingPx,
            Render = Charts is null ? render : render with { Charts = Charts.ToOptions() },
        };
        options.Validate();
        return options;
    }
}
