// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;

namespace PowerSharp.Mcp.Server;

/// <summary>
/// The features of spec 39 section 5 as tools of the server (FR-AIS-113): those of <see cref="Ai.FeatureTools"/> on the model that the host has configured. Each of them can run as a task,
/// and asks the person behind the client before it writes over content, or builds a deck from an outline.
/// </summary>
internal static class FeatureTools
{
    /// <summary>Gets the tools, in the order in which they are listed.</summary>
    internal static IReadOnlyList<FeatureTool> All { get; } =
    [
        .. Ai.FeatureTools.All.Select(static tool => new FeatureTool(
            tool.Name,
            (model, options) => Ai.FeatureTools.IsPossible(tool.Name, model.AcceptsImages) ? tool.Create(options, SettingsOf(model)) : null)),
    ];

    private static FeatureToolSettings SettingsOf(McpModelOptions model)
    {
        return new FeatureToolSettings
        {
            Client = model.Client,
            ModelId = model.ModelId,
            Budget = model.Budget,
            Redactor = model.Redactor,
            EmbeddingGenerator = model.EmbeddingGenerator,
            AcceptsImages = model.AcceptsImages,
        };
    }
}
