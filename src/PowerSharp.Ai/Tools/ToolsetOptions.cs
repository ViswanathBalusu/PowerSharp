// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Ai.Export;
using PowerSharp.Primitives;

namespace PowerSharp.Ai;

/// <summary>The settings of <see cref="PowerSharpTools.Create"/>.</summary>
public sealed record ToolsetOptions : OptionsBase
{
    /// <summary>The default of <see cref="MaxResultTokens"/>.</summary>
    public const int DefaultMaxResultTokens = 16_000;

    /// <summary>The default of <see cref="MaxRenderPixels"/>.</summary>
    public const long DefaultMaxRenderPixels = 16_000_000;

    /// <summary>Gets the defaults. They have no session, which <see cref="PowerSharpTools.Create"/> needs.</summary>
    public static ToolsetOptions Default { get; } = new();

    /// <summary>Gets the session whose decks the tools work on.</summary>
    public PresentationSession? Session { get; init; }

    /// <summary>
    /// Gets what asks for approval, or <see langword="null"/>, the default, which lets every call go on: the host that calls the tools is then the one
    /// to ask, by the <see cref="PowerSharpToolFunction.Annotations"/>.
    /// </summary>
    public IApprovalHandler? Approval { get; init; }

    /// <summary>Gets which calls need the approval.</summary>
    public ApprovalScope ApprovalScope { get; init; } = ApprovalScope.Destructive;

    /// <summary>Gets the names of the tools to offer, or <see langword="null"/> for all of them.</summary>
    public IReadOnlyCollection<string>? Include { get; init; }

    /// <summary>Gets the names of tools not to offer.</summary>
    public IReadOnlyCollection<string> Exclude { get; init; } = [];

    /// <summary>Gets whether only the built-in tools that change nothing are offered. <see cref="AdditionalTools"/> are the choice of the host and stay.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// Gets whether the tools that report on a deck without changing it are offered too: <c>inspect_document</c>, <c>scan_security</c>, <c>check_accessibility</c>, <c>check_brand_kit</c>
    /// and <c>derive_brand_kit</c> (spec 40 section 12). The default is <see langword="false"/>, because every tool costs tokens in every call of a model; the MCP server always offers them.
    /// </summary>
    public bool IncludeReportTools { get; init; }

    /// <summary>Gets further tools of the host, which come after the built-in ones and must not share a name with them.</summary>
    public IReadOnlyList<AIFunction> AdditionalTools { get; init; } = [];

    /// <summary>Gets the most estimated tokens of the JSON of a result (FR-AIS-102). What does not fit is left out, and the result names it.</summary>
    public int MaxResultTokens { get; init; } = DefaultMaxResultTokens;

    /// <summary>Gets what estimates the tokens; <see cref="HeuristicTokenEstimator"/> by default.</summary>
    public ITokenEstimator Tokens { get; init; } = HeuristicTokenEstimator.Default;

    /// <summary>Gets the most pixels of an image, whatever the model asks for (FR-AIS-131).</summary>
    public long MaxRenderPixels { get; init; } = DefaultMaxRenderPixels;

    /// <summary>Gets the size limits of the arguments of a call and of a batch.</summary>
    public RequestLimits RequestLimits { get; init; } = RequestLimits.Default;

    /// <summary>Gets the origin tag of the changes that the tools make (<see cref="SessionCommit.Origin"/>), or <see langword="null"/>.</summary>
    public string? Origin { get; init; }

    /// <summary>
    /// Gets what is told about an exception that is a defect rather than a mistake of the model, with the correlation ID that the model sees instead of
    /// the exception, or <see langword="null"/>.
    /// </summary>
    public Action<Exception, string>? UnexpectedError { get; init; }

    /// <summary>
    /// Gets what exports decks, which <c>PowerSharp.Conversion</c> implements as <c>ExportOperations.Default</c>, or <see langword="null"/> (the default) for no tool <c>export_presentation</c>
    /// (spec 39 section 4.1).
    /// </summary>
    public IPresentationExporter? Exporter { get; init; }

    /// <summary>Gets where exports may write and where their secrets come from. <see cref="Exporter"/> needs it.</summary>
    public ExportHostServices? ExportHost { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        if (Exporter is not null && ExportHost is null)
        {
            ThrowInvalid(nameof(ExportHost), "An exporter needs ExportHost, which says where exports may write.");
        }

        if (!Enum.IsDefined(ApprovalScope))
        {
            ThrowInvalid(nameof(ApprovalScope), "ApprovalScope is not a defined value.");
        }

        RequireNotNull(Exclude, nameof(Exclude));
        RequireNotNull(AdditionalTools, nameof(AdditionalTools));
        RequireAtLeast(MaxResultTokens, 256, nameof(MaxResultTokens));
        RequireNotNull(Tokens, nameof(Tokens));
        RequireAtLeast(MaxRenderPixels, 1, nameof(MaxRenderPixels));
        RequireNotNull(RequestLimits, nameof(RequestLimits));
    }
}
