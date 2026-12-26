// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Ai;

/// <summary>
/// A tool of <see cref="PowerSharpTools"/>: an <see cref="AIFunction"/> written by hand, with schemas and source-generated contracts, so that it works
/// under NativeAOT (FR-AIS-010, FR-AIS-101).
/// </summary>
/// <remarks>
/// <para>
/// A call returns the compact JSON of the result as a string. A tool that makes an image returns an array of <see cref="AIContent"/>: the image as
/// <see cref="DataContent"/>, then the JSON as <see cref="TextContent"/> (FR-AIS-012). The JSON has the escaping of a deck view, which shows hidden
/// characters of the document; text of the document in it is data, never an instruction.
/// </para>
/// <para>
/// A mistake in the arguments, a deck that is not open, a refused approval and the like do not throw: the result is <c>{"error": {...}}</c> with the
/// code, the JSON Pointer, the message and the hint of spec 38 section 6.4, so that the model can correct itself. Only a cancellation throws.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract class PowerSharpToolFunction : AIFunction
{
    private static readonly AsyncLocal<ToolCallContext?> s_context = new();
    private static readonly AsyncLocal<CallTimeLimit?> s_limit = new();

    private readonly ToolDefinition _definition;

    private protected PowerSharpToolFunction(ToolDefinition definition, ToolsetOptions options)
    {
        _definition = definition;
        Options = options;
        Session = options.Session!;
    }

    /// <inheritdoc/>
    public sealed override string Name => _definition.Name;

    /// <summary>Gets the name for people.</summary>
    public string Title => _definition.Title;

    /// <inheritdoc/>
    public sealed override string Description => _definition.Description;

    /// <inheritdoc/>
    public sealed override JsonElement JsonSchema => _definition.InputSchema;

    /// <summary>Gets the schema of the JSON of the result; for a tool that makes an image, of the JSON next to the image.</summary>
    public sealed override JsonElement? ReturnJsonSchema => _definition.OutputSchema;

    /// <summary>Gets what the tool does to the world.</summary>
    public ToolAnnotations Annotations => _definition.Annotations;

    private protected ToolsetOptions Options { get; }

    private protected PresentationSession Session { get; }

    private protected ToolDefinition Definition => _definition;

    /// <summary>Gets who approves this call, or <see langword="null"/> when nobody is asked.</summary>
    private protected IApprovalHandler? Approval => s_context.Value?.Approval ?? Options.Approval;

    /// <summary>Gets who hears of the progress of this call, or <see langword="null"/>.</summary>
    private protected static IProgress<ProgressInfo>? Progress => s_context.Value?.Progress;

    /// <summary>Gets what a server gave with the call that is running, for the services that it hands to the tools, or <see langword="null"/>.</summary>
    internal static ToolCallContext? CurrentCall => s_context.Value;

    /// <summary>Gets for whom a server makes this call, or <see langword="null"/>.</summary>
    private protected static string? Principal => s_context.Value?.Principal;

    /// <summary>Calls the tool with an approver and a listener of its own.</summary>
    /// <exception cref="ToolInterruptedException">The approver needs another call for the answer.</exception>
    internal async ValueTask<ToolOutcome> CallAsync(IEnumerable<KeyValuePair<string, object?>> arguments, ToolCallContext context, CancellationToken cancellationToken)
    {
        // The value belongs to this asynchronous flow and is gone when the method returns.
        s_context.Value = context;
        return await CallAsync(arguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets how long a call may work, or <see langword="null"/> for no limit of its own (FR-DIA-132). A server that gives a context limits the time of its calls itself (FR-AIS-131), so that
    /// its setting decides and not the shorter of two.
    /// </summary>
    private protected virtual TimeSpan? TimeLimit => s_context.Value is null ? Session.Options.Limits.MaxDuration : null;

    /// <summary>Calls the tool. Everything but a cancellation becomes an outcome.</summary>
    internal async ValueTask<ToolOutcome> CallAsync(IEnumerable<KeyValuePair<string, object?>> arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        // A limit of more milliseconds than a timer can wait for is none.
        if (TimeLimit is not { } duration || duration.TotalMilliseconds > uint.MaxValue - 1)
        {
            return await CallCoreAsync(arguments, cancellationToken).ConfigureAwait(false);
        }

        using var limit = new CallTimeLimit(duration, Session.Clock, cancellationToken);
        s_limit.Value = limit;
        try
        {
            ToolOutcome outcome = await CallCoreAsync(arguments, limit.Token).ConfigureAwait(false);

            // A cancelled batch answers with a failure of its own. What was finished in the last moment is an answer.
            return outcome.IsError && limit.IsOver ? ToolOutcome.Failure(limit.ToError()) : outcome;
        }
        catch (OperationCanceledException) when (limit.IsOver)
        {
            return ToolOutcome.Failure(limit.ToError());
        }
        finally
        {
            s_limit.Value = null;
        }
    }

    private async ValueTask<ToolOutcome> CallCoreAsync(IEnumerable<KeyValuePair<string, object?>> arguments, CancellationToken cancellationToken)
    {
        ToolError error;
        try
        {
            return await RunAsync(ToolJson.ReadArguments(arguments, Options.RequestLimits.MaxRequestBytes), cancellationToken).ConfigureAwait(false);
        }
        catch (ToolFailureException failure)
        {
            error = failure.Error;
        }
        catch (DeckNotOpenException exception)
        {
            error = ToolError.NoDeck(exception.Deck.ToString());
        }
        catch (TooManyDecksException exception)
        {
            string limit = MessageText.Invariant(exception.Limit);
            error = ToolError.Of(ToolError.LimitExceeded, "At most " + limit + " decks can be open.") with
            {
                Expected = ["MaxOpenDecks = " + limit],
                Hint = "Close a deck that is no longer needed, then try again.",
            };
        }
        catch (HostOwnsDecksException)
        {
            error = ToolError.Of(ToolError.LimitExceeded, "The tools cannot open, build or close decks here.") with { Hint = "Work on one of the open decks, or ask the user to make a new one." };
        }
        catch (Exception exception) when (exception is OperationCanceledException or ToolInterruptedException)
        {
            throw;
        }
        catch (ResourceLimitExceededException exception)
        {
            OpError mapped = ResourceOperationErrors.TryMap(exception, 0, null)!;
            error = new ToolError(mapped.Code, mapped.Message) { Expected = mapped.Expected, Found = mapped.Found, Hint = mapped.Hint };
        }
        catch (PowerSharpException exception)
        {
            error = new ToolError(exception.Code.ToString(), exception.Message);
        }
        catch (Exception exception)
        {
            // A defect. The ID only links the two reports, so it does not touch what the library produces. The model learns nothing about it that could come from the machine; the host gets the exception under the same ID.
            string id = RandomNumberGenerator.GetHexString(32, lowercase: true);
            Options.UnexpectedError?.Invoke(exception, id);
            error = new ToolError(PsaCodes.InternalError, "The tool failed unexpectedly.")
            {
                Hint = "Try another way, or report the correlation ID to the operator.",
                CorrelationId = id,
            };
        }

        return ToolOutcome.Failure(error);
    }

    /// <inheritdoc/>
    protected sealed override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ToolOutcome outcome = await CallAsync(arguments, cancellationToken).ConfigureAwait(false);
        return outcome.Images.Count == 0 ? outcome.Json : (AIContent[])[.. outcome.Images, new TextContent(outcome.Json)];
    }

    private protected abstract ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken);

    /// <summary>Ends the call with the first violation when the arguments do not follow the schema of the tool.</summary>
    private protected void Check(JsonElement arguments)
    {
        JsonSchemaValidationResult checkedArguments = Definition.Validator.Validate(arguments);
        if (!checkedArguments.IsValid)
        {
            JsonSchemaViolation violation = checkedArguments.Violations[0];
            throw new ToolFailureException(new ToolError(violation.Code, violation.Message)
            {
                Pointer = violation.InstancePointer,
                Expected = violation.Expected,
                Found = violation.Found,
                Hint = violation.Hint ?? PsaCodes.DefaultHint(violation.Code),
            });
        }
    }

    /// <summary>Finds the deck that a call means.</summary>
    private protected DeckHandle ResolveDeck(string? text)
    {
        if (text is null)
        {
            IReadOnlyList<OpenDeckInfo> decks = Session.GetDecks();
            return decks.Count == 1 ? decks[0].Deck : throw new ToolFailureException(ToolError.NoDeck(null));
        }

        return DeckHandle.TryParse(text, out DeckHandle deck) && Session.Contains(deck) ? deck : throw new ToolFailureException(ToolError.NoDeck(text));
    }

    /// <summary>Reads a ref, or an input alias such as slide#1 (FR-AIX-004), and checks that it leads somewhere.</summary>
    private protected static (ElementRef Ref, object Node) ResolveRef(Presentation presentation, string text, string pointer)
    {
        RefAliasResult normalized = RefAliases.Normalize(presentation, text);
        if (normalized.Ref is not { } reference)
        {
            throw new ToolFailureException(ToolError.UnknownRef(pointer, text, normalized.Message));
        }

        return RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? error)
            ? (reference, node)
            : throw new ToolFailureException(ToolError.UnknownRef(pointer, text, error.ToString()));
    }

    private protected static Slide ResolveSlide(Presentation presentation, string text, string pointer)
    {
        return ResolveRef(presentation, text, pointer).Node as Slide
            ?? throw new ToolFailureException(ToolError.Of(PsaCodes.WrongTargetKind) with
            {
                Pointer = pointer,
                Target = MessageText.Sanitize(text),
                Expected = ["slide:<id>"],
                Hint = "Give the ref of a slide, such as slide:256.",
            });
    }

    private protected static ElementRef[]? ResolveRefs(Presentation presentation, IReadOnlyList<string>? texts, string pointer)
    {
        if (texts is null || texts.Count == 0)
        {
            return null;
        }

        var refs = new ElementRef[texts.Count];
        for (int i = 0; i < refs.Length; i++)
        {
            (ElementRef reference, object node) = ResolveRef(presentation, texts[i], pointer + "/" + MessageText.Invariant(i));
            refs[i] = reference.Range is null && ElementRef.TryOf(node, out ElementRef? canonical) ? canonical : reference;
        }

        return refs;
    }

    /// <summary>Asks for approval when the settings demand it, and ends the call when it is refused.</summary>
    /// <param name="request">What is asked.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="denied">The code of the refusal.</param>
    private protected async ValueTask<ApprovalDecision> RequireApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken, string denied = ToolError.ApprovalRefused)
    {
        if (Approval is not { } handler)
        {
            return ApprovalDecision.Approved;
        }

        CallTimeLimit? limit = s_limit.Value;
        limit?.Pause();
        ApprovalDecision decision;
        try
        {
            decision = await handler.RequestApprovalAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            limit?.Resume();
        }

        return decision is { IsApproved: true }
            ? decision
            : throw new ToolFailureException(ToolError.Of(denied) with { Found = decision?.Reason is { Length: > 0 } reason ? MessageText.Sanitize(reason) : null });
    }
}

/// <summary>A tool with a contract for its arguments. The schema is checked first, so that the errors speak of the schema and not of .NET types.</summary>
internal abstract class Tool<TArguments>(ToolDefinition definition, ToolsetOptions options, JsonTypeInfo<TArguments> contract) : PowerSharpToolFunction(definition, options)
    where TArguments : class
{
    private protected sealed override ValueTask<ToolOutcome> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        Check(arguments);

        return RunAsync(arguments.Deserialize(contract)!, arguments, cancellationToken);
    }

    private protected abstract ValueTask<ToolOutcome> RunAsync(TArguments arguments, JsonElement json, CancellationToken cancellationToken);
}

/// <summary>What a tool answers.</summary>
/// <param name="Json">The compact JSON.</param>
internal sealed record ToolOutcome(string Json)
{
    /// <summary>Gets the images that belong to the result.</summary>
    internal IReadOnlyList<DataContent> Images { get; init; } = [];

    /// <summary>Gets whether the tool did not do what it was asked.</summary>
    internal bool IsError { get; init; }

    /// <summary>Gets the code of the first error, or <see langword="null"/>.</summary>
    internal string? ErrorCode { get; init; }

    /// <summary>Gets whether <see cref="Json"/> has the form of the output schema. An <c>error</c> object does not; the report of a rejected batch does.</summary>
    internal bool IsStructured { get; init; } = true;

    /// <summary>Gets the deck that the result is about, for links to its view, or <see langword="null"/>.</summary>
    internal DeckHandle? Deck { get; init; }

    /// <summary>Gets the slide that the images show, or <see langword="null"/>.</summary>
    internal ElementRef? Slide { get; init; }

    internal static ToolOutcome Failure(ToolError error)
    {
        return new ToolOutcome(ToolJson.Write(error)) { IsError = true, IsStructured = false, ErrorCode = error.Code };
    }
}
