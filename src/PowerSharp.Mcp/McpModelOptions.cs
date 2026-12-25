// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Primitives;

namespace PowerSharp.Mcp;

/// <summary>
/// The model of a <see cref="PowerSharpMcpServer"/> (FR-AIS-113). Tools that need a model run on it and are listed only when there is one. The server never asks the client for
/// its model: the prompts let that one do the same work with the other tools.
/// </summary>
/// <remarks>
/// The tools are <c>generate_presentation</c>, <c>generate_alt_text</c>, <c>generate_notes</c>, <c>translate_presentation</c>, <c>summarize_presentation</c>, <c>review_presentation</c> and
/// <c>ask_presentation</c>. What they read of a deck goes to the model. <see cref="ToolsetOptions.IncludeFeatureTools"/> switches all of them off, <see cref="ToolsetOptions.Exclude"/> single ones.
/// </remarks>
public sealed record McpModelOptions : OptionsBase
{
    /// <summary>Gets the client that calls the model. It belongs to the host, which disposes it after the server.</summary>
    public required IChatClient Client { get; init; }

    /// <summary>Gets the ID of the model, or <see langword="null"/> for the default of the client.</summary>
    public string? ModelId { get; init; }

    /// <summary>
    /// Gets what one call of a tool may spend. A call of a tool that needs a model may take the time of the budget longer than <see cref="PowerSharpMcpServerOptions.CallTimeout"/>.
    /// </summary>
    public AiBudget Budget { get; init; } = AiBudget.Default;

    /// <summary>Gets what finds personal data in the texts that go to the model, such as <see cref="PatternRedactor"/>, or <see langword="null"/>, the default, to send texts as they are.</summary>
    public IRedactor? Redactor { get; init; }

    /// <summary>
    /// Gets what makes the vectors with which <c>ask_presentation</c> finds the slides that match a question, or <see langword="null"/>, the default, to compare words. It belongs to the host.
    /// </summary>
    public IEmbeddingGenerator<string, Embedding<float>>? EmbeddingGenerator { get; init; }

    /// <summary>Gets a value indicating whether the model accepts images. When it is <see langword="false"/>, there is no <c>generate_alt_text</c>, and the model reviews decks by their text only.</summary>
    public bool AcceptsImages { get; init; } = true;

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Client, nameof(Client));
        RequireNotNull(Budget, nameof(Budget));
        Budget.Validate();
        if (ModelId is not null && string.IsNullOrWhiteSpace(ModelId))
        {
            ThrowInvalid(nameof(ModelId), "ModelId must not be empty.");
        }
    }
}
