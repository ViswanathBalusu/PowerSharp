// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Ai;

/// <summary>What the tools that need a model run on (FR-AIS-113, FR-AGT-105).</summary>
internal sealed record FeatureToolSettings
{
    /// <summary>Gets the client that calls the model. It belongs to the host.</summary>
    internal required IChatClient Client { get; init; }

    /// <summary>Gets the ID of the model, or <see langword="null"/> for the default of the client.</summary>
    internal string? ModelId { get; init; }

    /// <summary>Gets what one call of a tool may spend.</summary>
    internal AiBudget Budget { get; init; } = AiBudget.Default;

    /// <summary>Gets what finds personal data in the texts that go to the model, or <see langword="null"/>.</summary>
    internal IRedactor? Redactor { get; init; }

    /// <summary>Gets what makes the vectors for questions about a deck, or <see langword="null"/> to compare words.</summary>
    internal IEmbeddingGenerator<string, Embedding<float>>? EmbeddingGenerator { get; init; }

    /// <summary>Gets whether the model accepts images. Without them there is no tool for alternative texts, and a review reads only.</summary>
    internal bool AcceptsImages { get; init; } = true;

    /// <summary>Gets what is told of each step of a feature: the tool and the step. What it returns is disposed at the end of the step.</summary>
    internal Func<string, string, IDisposable>? BeginStep { get; init; }
}

/// <summary>
/// The features of <see cref="PresentationAssistant"/> as tools, for the MCP server and for the runs of an agent host. Each of them reads a copy of the deck, so nobody waits for a
/// model, and changes the deck with one batch at the version that the copy was made of, or not at all.
/// </summary>
internal static class FeatureTools
{
    internal const string Generate = "generate_presentation";
    internal const string AltText = "generate_alt_text";
    internal const string Notes = "generate_notes";
    internal const string Translate = "translate_presentation";
    internal const string Summarize = "summarize_presentation";
    internal const string Review = "review_presentation";
    internal const string Ask = "ask_presentation";

    /// <summary>The tools, in the order in which they are offered.</summary>
    internal static IReadOnlyList<(string Name, Func<ToolsetOptions, FeatureToolSettings, PowerSharpToolFunction> Create)> All { get; } =
    [
        (Generate, static (options, settings) => new GeneratePresentationTool(options, settings)),
        (AltText, static (options, settings) => new GenerateAltTextTool(options, settings)),
        (Notes, static (options, settings) => new GenerateNotesTool(options, settings)),
        (Translate, static (options, settings) => new TranslatePresentationTool(options, settings)),
        (Summarize, static (options, settings) => new SummarizePresentationTool(options, settings)),
        (Review, static (options, settings) => new ReviewPresentationTool(options, settings)),
        (Ask, static (options, settings) => new AskPresentationTool(options, settings)),
    ];

    /// <summary>Gets the names, also of tools that are not offered because there is no model.</summary>
    internal static IReadOnlyList<string> Names { get; } = [.. All.Select(static tool => tool.Name)];

    internal static IEnumerable<PowerSharpToolFunction> Create(ToolsetOptions options, FeatureToolSettings settings)
    {
        return All.Where(tool => IsPossible(tool.Name, settings.AcceptsImages)).Select(tool => tool.Create(options, settings));
    }

    /// <summary>Tells whether a tool works with a model that accepts images or none.</summary>
    internal static bool IsPossible(string name, bool acceptsImages)
    {
        return acceptsImages || name != AltText;
    }

    /// <summary>Tells whether a call asks for an approval where only what takes something away needs one, or a person looks at an outline first.</summary>
    internal static bool Asks(string name, Func<string, bool> isSet)
    {
        return name == Generate || (name == Notes && isSet("overwrite") && !isSet("dryRun")) || (name == Translate && isSet("inPlace") && !isSet("dryRun"));
    }
}

/// <summary>What the tools of the features have in common: the settings of a run, the copy of the deck, the errors and the report of what was used.</summary>
internal abstract class FeatureTool<TArguments>(ToolDefinition definition, ToolsetOptions options, FeatureToolSettings settings, JsonTypeInfo<TArguments> contract) : BatchTool(definition, options)
    where TArguments : class
{
    /// <summary>The members of a result that every feature has.</summary>
    protected const string UsageProperty = """
        "usage": {
          "type": "object",
          "description": "What the model was used for this call.",
          "properties": { "calls": { "type": "integer" }, "inputTokens": { "type": "integer" }, "outputTokens": { "type": "integer" } },
          "required": ["calls", "inputTokens", "outputTokens"]
        }
        """;

    protected const string StatementsSchema = """
        { "type": "array", "items": { "type": "object", "properties": { "text": { "type": "string" }, "refs": { "type": "array", "items": { "type": "string" } } }, "required": ["text", "refs"] } }
        """;

    protected const string FindingsProperty = """
        "findings": {
          "type": "array",
          "description": "What the linter still finds.",
          "items": {
            "type": "object",
            "properties": { "ruleId": { "type": "string" }, "severity": { "type": "string" }, "ref": { "type": "string" }, "message": { "type": "string" } },
            "required": ["ruleId", "severity", "ref", "message"]
          }
        }
        """;

    // What the approval shows is for a person, who reads no more than this.
    private const int MaxWrittenLines = 60;

    /// <summary>What a call kept before it asked, so that the call with the answer goes on with it.</summary>
    protected sealed record Proposal(DeckHandle Deck, long Version, AiFeatureResult Result);

    private protected FeatureToolSettings Settings => settings;

    // The budget of the feature ends its calls of the model. What the library does before and after them has the time of any other tool.
    private protected override TimeSpan? TimeLimit => base.TimeLimit is { } own && settings.Budget.MaxDuration != Timeout.InfiniteTimeSpan ? own + settings.Budget.MaxDuration : null;

    private protected sealed override async ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        Check(arguments);
        try
        {
            return await RunAsync(arguments.Deserialize(contract)!, cancellationToken).ConfigureAwait(false);
        }
        catch (PowerSharpAiException exception)
        {
            if (exception.InnerException is ToolInterruptedException interrupted)
            {
                ExceptionDispatchInfo.Throw(interrupted);
            }

            throw new ToolFailureException(ToError(exception));
        }
    }

    private protected abstract ValueTask<ToolOutcome> RunAsync(TArguments arguments, CancellationToken cancellationToken);

    /// <summary>Gives the options of a feature what the host has set.</summary>
    private protected T Configure<T>(T options)
        where T : AiFeatureOptions
    {
        return options with
        {
            Client = settings.Client,
            ModelId = settings.ModelId,
            Budget = settings.Budget,
            Redactor = settings.Redactor,
            Tokens = Options.Tokens,
            TimeProvider = Session.Clock,
        };
    }

    /// <summary>Runs a part of the work that a person can follow.</summary>
    private protected async ValueTask<T> StepAsync<T>(string step, double fraction, ProgressPhase phase, Func<ValueTask<T>> work)
    {
        Progress?.Report(new ProgressInfo(phase, fraction, 0, null, ProgressUnit.Items));
        using IDisposable? told = settings.BeginStep?.Invoke(Name, step);
        return await work().ConfigureAwait(false);
    }

    private protected static void RequireLanguage(string? language)
    {
        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            throw new ToolFailureException(ToolError.Argument("/language", "The language is not a well-formed BCP 47 tag.") with { Expected = ["de-DE", "fr"], Found = MessageText.Sanitize(language) });
        }
    }

    /// <summary>Copies a deck, so that the model can take its time. A deck that the caller has not seen in its present version is not worth the calls.</summary>
    private protected async ValueTask<(Presentation Copy, long Version)> CopyAsync(DeckHandle deck, bool willChange, CancellationToken cancellationToken)
    {
        if (willChange)
        {
            (long now, bool isCurrent) = await Session.CheckVersionAsync(deck, cancellationToken).ConfigureAwait(false);
            if (!isCurrent)
            {
                throw Stale(now);
            }
        }

        return await Session.UseAsync(
            deck, open => (InMemoryCopy.Of(open.Presentation, cancellationToken: cancellationToken), open.Presentation.Version), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ends the call when the session has no room for a new deck, before the model works for nothing.</summary>
    private protected void RequireRoom()
    {
        if (Session.GetDecks().Count >= Session.Options.MaxOpenDecks)
        {
            throw new TooManyDecksException(Session.Options.MaxOpenDecks);
        }
    }

    /// <summary>Gives a new deck to the session.</summary>
    private protected (DeckHandle Deck, long Version) Keep(Presentation presentation, string? name = null)
    {
        long version = presentation.Version;
        try
        {
            return (Session.Add(presentation, name), version);
        }
        catch
        {
            presentation.Dispose();
            throw;
        }
    }

    /// <summary>Has a feature work on a copy of a deck, and then makes its changes on the deck itself, after the approval that they need.</summary>
    private protected async ValueTask<ToolOutcome> ChangeAsync<TResult>(
        DeckHandle deck,
        bool dryRun,
        string step,
        Func<Presentation, Task<TResult>> work,
        Func<TResult, FeatureBatch> describe,
        CancellationToken cancellationToken)
        where TResult : AiFeatureResult
    {
        Proposal proposal;
        if (CurrentCall?.Proposal is Proposal { Result: TResult } kept && kept.Deck == deck)
        {
            proposal = kept;
        }
        else
        {
            (Presentation copy, long version) = await CopyAsync(deck, willChange: true, cancellationToken).ConfigureAwait(false);
            using (copy)
            {
                proposal = new Proposal(deck, version, await StepAsync(step, 0.1, ProgressPhase.Reading, async () => await work(copy).ConfigureAwait(false)).ConfigureAwait(false));
            }
        }

        FeatureBatch batch = describe((TResult)proposal.Result);
        FeatureBatch reported = batch with
        {
            Extend = root =>
            {
                batch.Extend(root);
                AddUsage(root, proposal.Result.Usage);
            },
        };
        if (!dryRun)
        {
            CurrentCall?.Keep?.Invoke(proposal);
        }

        var request = new ApplyRequest(proposal.Result.Operations, new ApplyOptions(DryRun: dryRun, IfMatchVersion: proposal.Version, Lint: false));

        // Not a step of its own: a person can be asked in it, and a run that waits has none that goes on.
        Progress?.Report(new ProgressInfo(ProgressPhase.Applying, 0.9, 0, null, ProgressUnit.Operations));
        return await ApplyAsync(deck, request, Describe(proposal.Result.Operations), cancellationToken, reported).ConfigureAwait(false);
    }

    /// <summary>Writes what the model wrote for the person who approves it: one line for each text, and not more than somebody reads.</summary>
    private protected static string? Lines(IReadOnlyCollection<string> lines)
    {
        if (lines.Count == 0)
        {
            return null;
        }

        IEnumerable<string> shown = lines.Take(MaxWrittenLines);
        return string.Join('\n', lines.Count > MaxWrittenLines ? shown.Append("and " + MessageText.Invariant(lines.Count - MaxWrittenLines) + " more") : shown);
    }

    /// <summary>Makes one line of a text of a model or a deck. Nothing in it can look like another line or hide.</summary>
    private protected static string Line(string text)
    {
        const int MaxLength = 300;
        string line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        bool isLong = line.Length > MaxLength;
        int length = isLong ? MaxLength - (char.IsHighSurrogate(line[MaxLength - 1]) ? 1 : 0) : line.Length;
        return MessageText.Escape(line.AsSpan(0, length)) + (isLong ? MessageText.Ellipsis : string.Empty);
    }

    private protected static void AddUsage(JsonObject root, UsageSummary usage)
    {
        root["usage"] = new JsonObject { ["calls"] = usage.Calls, ["inputTokens"] = usage.InputTokens, ["outputTokens"] = usage.OutputTokens };
    }

    private protected static JsonArray Refs(IEnumerable<ElementRef> refs)
    {
        return new JsonArray([.. refs.Select(static item => (JsonNode)item.ToString())]);
    }

    private protected static JsonArray Statements(IEnumerable<CitedStatement> statements)
    {
        return new JsonArray([.. statements.Select(static item => (JsonNode)new JsonObject { ["text"] = item.Text, ["refs"] = Refs(item.Citations) })]);
    }

    private protected static JsonArray Findings(IEnumerable<PowerSharp.AgentInterface.Lint.LintFinding> findings)
    {
        return new JsonArray(
        [
            .. findings.Select(static item => (JsonNode)new JsonObject
            {
                ["ruleId"] = item.RuleId,
                ["severity"] = NameOf(item.Severity),
                ["ref"] = item.Ref.ToString(),
                ["message"] = item.Message,
            }),
        ]);
    }

    private protected static string NameOf(DiagnosticSeverity severity)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(severity.ToString());
    }

    private protected ToolOutcome Finish(JsonObject root, DeckHandle? deck, params TrimmableList[] lists)
    {
        return new ToolOutcome(new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(ToolJson.Write(root), lists)) { Deck = deck };
    }

    private protected static ToolFailureException Stale(long found)
    {
        return new ToolFailureException(ToolError.Of(PsaCodes.StaleRead) with { Found = MessageText.Invariant(found) });
    }

    private protected ToolError ToError(PowerSharpAiException exception)
    {
        // The message is text of the library. What the client threw can hold an address or a key, so it goes to the host only, with the ID that the caller sees.
        string? id = null;
        if (exception.Cause is AiFailureCause.Client or AiFailureCause.Feature)
        {
            id = RandomNumberGenerator.GetHexString(32, lowercase: true);
            Options.UnexpectedError?.Invoke(exception, id);
        }

        return new ToolError(exception.Code.ToString(), exception.Message)
        {
            CorrelationId = id,
            Hint = exception.Cause switch
            {
                AiFailureCause.Budget => "Ask for less at once, or do the work with your own model and the other tools.",
                AiFailureCause.InvalidAnswer => "Try the call once more, or do the work with your own model and the other tools.",
                AiFailureCause.Client => "Report the correlation ID to the operator, or do the work with your own model and the other tools.",
                _ => "Do the work with the other tools, or report the correlation ID to the operator.",
            },
        };
    }

    // As the options of a feature describe it: the operations that wait for the approval.
    private JsonElement Describe(IReadOnlyList<DeckOperation> operations)
    {
        var ops = new JsonArray([.. operations.Select(operation => JsonSerializer.SerializeToNode(operation, Session.Options.Operations.OperationTypeInfo))]);
        return JsonElement.Parse(ToolJson.Write(new JsonObject { ["ops"] = ops }), new JsonDocumentOptions { MaxDepth = 1_024 });
    }
}
