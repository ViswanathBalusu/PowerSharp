// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;

namespace PowerSharp.Ai;

/// <summary>What every feature that uses a model takes: the client, the model, the settings of the calls and the budget (spec 39 section 5, FR-AIS-153).</summary>
/// <remarks>The library has no client of its own and opens no connection: all calls go through <see cref="Client"/>, which belongs to the caller and is not disposed.</remarks>
[ModelHierarchy]
public abstract record AiFeatureOptions : OptionsBase
{
    private protected AiFeatureOptions()
    {
    }

    /// <summary>Gets the client that calls the model. A feature needs one.</summary>
    public IChatClient? Client { get; init; }

    /// <summary>Gets the ID of the model, which goes before the one of <see cref="ChatOptions"/>, or <see langword="null"/> for that one or the default of the client.</summary>
    public string? ModelId { get; init; }

    /// <summary>Gets the settings that every call starts from, such as the temperature or a seed. Each call gets a copy; the object itself is not changed.</summary>
    public ChatOptions? ChatOptions { get; init; }

    /// <summary>Gets what the run may spend.</summary>
    public AiBudget Budget { get; init; } = AiBudget.Default;

    /// <summary>Gets how often an answer that does not fit its schema goes back to the model with the errors, 2 unless it is set (FR-AIS-070).</summary>
    public int MaxRepairs { get; init; } = 2;

    /// <summary>
    /// Gets a value indicating whether calls have the JSON Schema of the answer as <see cref="Microsoft.Extensions.AI.ChatOptions.ResponseFormat"/>, which is the default. Set it to
    /// <see langword="false"/> for a client that refuses such calls instead of ignoring the format; answers are checked against the schema either way.
    /// </summary>
    public bool SendResponseFormat { get; init; } = true;

    /// <summary>
    /// Gets the seed of calls whose <see cref="ChatOptions"/> have none, so that equal calls give answers that are as equal as the client allows; 0 unless it is set. Use
    /// <see langword="null"/> for a client that refuses calls with a seed.
    /// </summary>
    public long? Seed { get; init; } = 0;

    /// <summary>Gets how large the prompts are: <see cref="AiPromptProfile.Standard"/> unless it is set, or <see cref="AiPromptProfile.Compact"/> for small and local models (FR-AIS-151).</summary>
    public AiPromptProfile Profile { get; init; } = AiPromptProfile.Standard;

    /// <summary>Gets what estimates tokens when the client does not report them.</summary>
    public ITokenEstimator Tokens { get; init; } = HeuristicTokenEstimator.Default;

    /// <summary>Gets the clock.</summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets what is told of every change that the feature makes, in the transaction of the change, or <see langword="null"/> for nothing. <see cref="ProvenanceDisclosureHook"/> marks
    /// the changes in the presentation (FR-AIS-207).
    /// </summary>
    public IAiDisclosureHook? Disclosure { get; init; }

    /// <summary>
    /// Gets what finds personal data in the texts that go to the model, such as <see cref="PatternRedactor"/>, or <see langword="null"/>, the default, to send texts as they are (FR-AIS-203).
    /// The model gets placeholders, and the values are put back into its answers. Images are sent as they are.
    /// </summary>
    public IRedactor? Redactor { get; init; }

    /// <summary>
    /// Gets who is asked before the feature changes the presentation that it was given, or <see langword="null"/>, the default, to ask nobody (FR-AIS-202). The request has the operations
    /// and what a dry run of them found. A refusal ends the feature with <see cref="AiFailureCause.Refused"/>, and with a handler a run that cannot finish changes nothing. Features that
    /// make a new presentation or change none do not ask. The time that the answer takes does not count against the budget.
    /// </summary>
    public IApprovalHandler? Approval { get; init; }

    /// <summary>
    /// Gets a value indicating whether the feature only tries what it would do: it calls the model, and its result lists the changes, but the presentation stays as it is and neither
    /// <see cref="Approval"/> nor <see cref="Disclosure"/> is called (FR-AIS-202). A dry run that cannot finish has no partial result. It makes no difference to features that make a new
    /// presentation or change none.
    /// </summary>
    public bool DryRun { get; init; }

    /// <summary>
    /// Gets a value indicating whether the spans of the run hold the prompts and the answers. The default is <see langword="false"/>, because they have the content of the presentation
    /// (FR-AIS-206).
    /// </summary>
    public bool LogContent { get; init; }

    /// <inheritdoc/>
    public override void Validate()
    {
        if (Client is null)
        {
            ThrowInvalid(nameof(Client), "The feature needs a client that calls the model.");
        }

        if (ModelId is not null && string.IsNullOrWhiteSpace(ModelId))
        {
            ThrowInvalid(nameof(ModelId), "ModelId must not be empty.");
        }

        RequireNotNull(Budget, nameof(Budget));
        Budget.Validate();
        RequireAtLeast(MaxRepairs, 0, nameof(MaxRepairs));
        RequireNotNull(Profile, nameof(Profile));
        RequireNotNull(Tokens, nameof(Tokens));
        RequireNotNull(TimeProvider, nameof(TimeProvider));
    }

    /// <summary>Makes the settings of one call, which the feature may change.</summary>
    internal ChatOptions CreateChatOptions()
    {
        ChatOptions options = ChatOptions?.Clone() ?? new ChatOptions();
        options.ModelId = ModelId ?? options.ModelId;
        options.Seed ??= Seed;
        return options;
    }
}
