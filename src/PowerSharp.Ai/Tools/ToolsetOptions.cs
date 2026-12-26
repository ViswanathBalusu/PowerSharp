// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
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

    /// <summary>
    /// Gets whether the other tools of spec 40 section 12 are offered too: <c>diff_decks</c>, <c>merge_decks</c>, <c>sanitize_document</c>, <c>bind_template</c>, <c>extract_binding_schema</c>,
    /// <c>pseudo_localize</c>, <c>preview_reflow</c>, <c>export_deck_as_code</c>, <c>import_deck_as_code</c>, <c>export_xliff</c>, <c>export_operation_log</c> and
    /// <c>estimate_rehearsal</c>, and with their services <c>import_markdown</c> (<see cref="MarkdownImporter"/>) and <c>read_provenance</c> (<see cref="ProvenanceReader"/>).
    /// <c>describe_import_source</c> (spec 31 section 12.2) is among them; it reads PDF files only with <see cref="PdfSourceReader"/>.
    /// A session whose operations include <c>addProvenance</c>, which <c>PowerSharp.Provenance</c> has for hosts with a signer, has <c>add_provenance</c> too.
    /// The other operations of that section need no tool of their own: <c>apply_operations</c> has them. The default is <see langword="false"/>; the MCP server always offers them.
    /// </summary>
    public bool IncludeEnhancementTools { get; init; }

    /// <summary>
    /// Gets whether the tools that need a model are offered where there is one: <c>generate_presentation</c>, <c>generate_alt_text</c>, <c>generate_notes</c>, <c>translate_presentation</c>,
    /// <c>summarize_presentation</c>, <c>review_presentation</c> and <c>ask_presentation</c> (spec 39 section 5). An agent run has the model of the run, and an MCP server the one that is
    /// configured for it; <see cref="PowerSharpTools.Create"/> itself has none and offers none. The default is <see langword="true"/>. Single ones go away with <see cref="Exclude"/>.
    /// </summary>
    public bool IncludeFeatureTools { get; init; } = true;

    /// <summary>Gets what the tools that need a model run on, or <see langword="null"/> for no such tools. A host sets it.</summary>
    internal FeatureToolSettings? Features { get; init; }

    /// <summary>
    /// Gets what makes a deck from Markdown for the tool <c>import_markdown</c>, which <c>PowerSharp.Import.Markdown</c> implements as <c>ImportMarkdownOperation.RunAsync</c>,
    /// or <see langword="null"/> (the default) for no such tool.
    /// </summary>
    public MarkdownDeckImport? MarkdownImporter { get; init; }

    /// <summary>
    /// Gets what tells where the content of a deck comes from, as JSON, for the tool <c>read_provenance</c>, which <c>PowerSharp.Provenance</c> implements as
    /// <c>ReadProvenanceTool.Run</c>, or <see langword="null"/> (the default) for no such tool.
    /// </summary>
    public Func<Presentation, string>? ProvenanceReader { get; init; }

    /// <summary>
    /// Gets what describes a PDF file, as JSON, for the tool <c>describe_import_source</c>, which <c>PowerSharp.Conversion</c> implements as <c>ImportOperations.DescribePdf</c>, or
    /// <see langword="null"/> (the default) for a host that does not import PDF files. The stream belongs to the tool.
    /// </summary>
    public Func<Stream, CancellationToken, string>? PdfSourceReader { get; init; }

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
