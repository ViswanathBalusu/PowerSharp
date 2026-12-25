// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Hosting;

/// <summary>A tool that works only with a model: its name, and what makes it for the model of the host.</summary>
/// <param name="Name">The name of the tool.</param>
/// <param name="Create">Makes the tool; the options have the session. <see langword="null"/> when the model cannot do what the tool needs.</param>
internal sealed record FeatureTool(string Name, Func<McpModelOptions, ToolsetOptions, AIFunction?> Create);

/// <summary>
/// The model that the feature tools of the server run on (FR-AIS-113): the one that the host configured with <see cref="PowerSharpMcpServerOptions.Model"/> or
/// <see cref="McpServerBuilder.UseModel"/>, or none. The feature tools are listed only with a model, and the server never asks a client for its own.
/// </summary>
internal sealed class ModelSource(McpModelOptions? model, IReadOnlyList<FeatureTool> features)
{
    private const string FeatureFailed = "PSA3903";

    /// <summary>Makes the feature tools of one session; none without a model.</summary>
    internal IReadOnlyList<AIFunction> ToolsFor(ToolsetOptions options)
    {
        return model is null || !options.IncludeFeatureTools
            ? []
            : [.. features.Select(feature => feature.Create(model, options)).OfType<AIFunction>().Where(tool => !options.ReadOnly || tool is PowerSharpToolFunction { Annotations.ReadOnly: true })];
    }

    /// <summary>
    /// Gets how much longer than other tools a tool may take, or <see langword="null"/> for a tool that needs no model: the time that the budget has for the model
    /// (<see cref="Timeout.InfiniteTimeSpan"/> for no limit).
    /// </summary>
    internal TimeSpan? ExtraTimeOf(string name)
    {
        return model is not null && features.Any(feature => string.Equals(feature.Name, name, StringComparison.Ordinal)) ? model.Budget.MaxDuration : null;
    }

    /// <summary>Gives the error of a call to a feature tool that there is not, because there is no model; <see langword="null"/> for any other name.</summary>
    internal ToolError? Unconfigured(string name)
    {
        return model is null && features.Any(feature => string.Equals(feature.Name, name, StringComparison.Ordinal))
            ? new ToolError(FeatureFailed, "No model is configured, so the server cannot run '" + name + "'.")
            {
                Hint = "Ask the operator to configure a model: set PowerSharpMcpServerOptions.Model, or call UseModel on the builder, with an IChatClient. "
                    + "Without one, do the work with your own model and the other tools; the prompts of the server say how.",
            }
            : null;
    }
}
