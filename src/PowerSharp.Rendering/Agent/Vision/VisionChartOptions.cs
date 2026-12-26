// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Vision;

/// <summary>
/// The <c>charts</c> object of agents: what charts have in a render or an export that PowerPoint does not draw (spec 17 section 12.3). The JSON of
/// <see cref="VisionRenderOptions"/>, the tool <c>render_slide</c> and export requests have it with the same members. The deck stays as it is.
/// </summary>
/// <remarks>A member that is <see langword="null"/> or missing keeps the default of <see cref="ChartRenderOptions"/>. A member that does not exist is refused.</remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VisionChartOptions
{
    /// <summary>Gets a value indicating whether series and points differ by pattern, dash and symbol as well as by color (<see cref="ChartRenderOptions.ColorVisionSafe"/>).</summary>
    public bool? ColorVisionSafe { get; init; }

    /// <summary>Gets a value indicating whether data labels that cover each other move to a free place (<see cref="ChartRenderOptions.ResolveLabelCollisions"/>).</summary>
    public bool? ResolveLabelCollisions { get; init; }

    /// <summary>Gets when tagged output has the data of a chart as a table for screen readers (<see cref="ChartAccessibilityOptions.DataTable"/>). Images have no such table.</summary>
    public HiddenDataTableMode? DataTable { get; init; }

    /// <summary>Makes the options of the chart renderer.</summary>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="DataTable"/> is not defined.</exception>
    public ChartRenderOptions ToOptions()
    {
        ChartRenderOptions defaults = ChartRenderOptions.Default;
        return defaults with
        {
            ColorVisionSafe = ColorVisionSafe ?? defaults.ColorVisionSafe,
            ResolveLabelCollisions = ResolveLabelCollisions ?? defaults.ResolveLabelCollisions,
            Accessibility = DataTable is { } mode ? defaults.Accessibility with { DataTable = mode } : defaults.Accessibility,
        };
    }

    /// <summary>Makes the object of options, or <see langword="null"/> when all that it can say is the default.</summary>
    internal static VisionChartOptions? From(ChartRenderOptions options)
    {
        ChartRenderOptions defaults = ChartRenderOptions.Default;
        var charts = new VisionChartOptions
        {
            ColorVisionSafe = options.ColorVisionSafe == defaults.ColorVisionSafe ? null : options.ColorVisionSafe,
            ResolveLabelCollisions = options.ResolveLabelCollisions == defaults.ResolveLabelCollisions ? null : options.ResolveLabelCollisions,
            DataTable = options.Accessibility.DataTable == defaults.Accessibility.DataTable ? null : options.Accessibility.DataTable,
        };
        return charts == new VisionChartOptions() ? null : charts;
    }

    /// <summary>Gets what the schemas say about the members beyond their types.</summary>
    internal static SchemaConstraint[] GetSchemaConstraints()
    {
        return
        [
            Describe("colorVisionSafe", "Whether patterns, dashes and symbols tell the series of charts apart besides their colors; the default is false."),
            Describe("resolveLabelCollisions", "Whether data labels of charts that cover each other move to a free place; the default is false."),
            Describe("dataTable", "When a tagged file has the data of each chart as a table for screen readers: auto, the default, in a tagged PDF; always; or off. Images have none."),
        ];

        static SchemaConstraint Describe(string property, string text)
        {
            return new SchemaConstraint(typeof(VisionChartOptions), property, "{ \"description\": \"" + JsonEncodedText.Encode(text) + "\" }");
        }
    }
}
