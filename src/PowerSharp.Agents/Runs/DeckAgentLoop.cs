// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Agents;

/// <summary>
/// The deck agent (FR-AGT-093): it calls the model, tells the subscribers what the model says while it says it, executes the tool calls and begins again, until the model
/// answers without a call. The model decides what to call; everything else is decided here.
/// </summary>
internal sealed class DeckAgentLoop(
    AgentHostOptions options, WorkspaceCatalog workspaces, ExportService exports, AgentRun run, RunTranscript transcript, InteractionGate gate, AgentTelemetry telemetry)
{
    private readonly ITokenEstimator _tokens = options.Tools.Tokens;
    private readonly RunCancellation _cancellation = run.Cancellation;
    private readonly RunBudgetTracker _budget = run.Budget;

    /// <summary>Works until the model is finished or calls a tool of the client.</summary>
    /// <returns>The calls that the client has to execute.</returns>
    /// <exception cref="OperationCanceledException">The run was stopped.</exception>
    /// <exception cref="AgentHostException">The run cannot go on.</exception>
    internal async Task<IReadOnlyList<string>> RunAsync(ClientState? client, IReadOnlyList<ClientContextEntry> clientContext, IReadOnlyList<ClientTool> clientTools)
    {
        _cancellation.Checkpoint("context");
        IReadOnlyList<StoredFile> uploads;
        string data;
        Workspace workspace;
        using (WorkspaceAccess access = await AcquireAsync(WorkspacePart.Deck).ConfigureAwait(false))
        {
            // The run keeps it in memory.
            workspace = access.Workspace;
            uploads = await StoreCall.RunAsync(
                () => options.ArtifactStore.ListAsync(run.Context.Principal, run.Context.WorkspaceId, StoredFileKind.Upload, _cancellation.Token), _cancellation.Token).ConfigureAwait(false);
            (data, long version) = await ContextBuilder
                .ReadDeckAsync(access, options, client, clientContext, uploads, transcript.Current.User!, _cancellation.Token).ConfigureAwait(false);
            run.Observed.Observe(version);
        }

        // Read while nobody waits for the deck: a picture takes its time.
        IReadOnlyList<AIContent> attachments = await new AttachmentBuilder(options)
            .BuildAsync(run.Context, transcript.Current.User!, uploads, _cancellation.Token).ConfigureAwait(false);
        var context = new ContextBuilder(transcript, options.Context, _tokens, data, attachments);
        using var sources = new AttachedDecks(options, run.Context, uploads);
        DisclosureBinding? disclosure = options.Disclosure is { } hook ? new DisclosureBinding(hook, options.TimeProvider, run.Id) : null;
        var decks = new RunDecks(workspaces, run, sources, disclosure);
        using var tools = new RunToolSet(options, decks, workspaces, run, gate, new RunExporter(exports, workspace, run, decks), clientTools);
        var decider = new ApprovalDecider(options.Approval, options.Approval.ModeFor(run.Context.Channel));
        var dispatcher = new ToolDispatcher(tools, run, new ApprovalExecutor(decider, gate, run, decks, transcript, new ApprovalPreviewRenderer(options), new BroughtTargets(options.Session)), telemetry);
        var failures = new RepeatedFailureGuard(options.Budget.MaxRepeatedFailures);
        IChatClient chat = CreateClient();
        while (true)
        {
            if (!transcript.HasRoom(1))
            {
                throw HostErrors.ThreadFull();
            }

            ModelAnswer answer = await CallModelAsync(chat, context, tools).ConfigureAwait(false);
            if (answer.Calls.Count == 0)
            {
                _budget.CheckTokens();
                await ReportAsync().ConfigureAwait(false);
                return [];
            }

            disclosure?.Observe(chat, answer);

            // All or none of the calls of an answer are executed as far as the limits go: a part of a plan can be worse than nothing.
            _budget.CheckTokens();
            _budget.TakeToolCalls(answer.Calls.Count);
            await ReportAsync().ConfigureAwait(false);
            await CallToolsAsync([.. answer.Calls.Where(call => !tools.IsForClient(call))], dispatcher, failures).ConfigureAwait(false);
            IReadOnlyList<string> pending = HandOver([.. answer.Calls.Where(tools.IsForClient)], dispatcher);
            if (pending.Count > 0)
            {
                return pending;
            }
        }
    }

    private static ToolResultMessage ToMessage(string id, DateTimeOffset now, string runId, string callId, string result, bool isError)
    {
        return new ToolResultMessage(id, now, runId, callId, result, isError);
    }

    private ValueTask<WorkspaceAccess> AcquireAsync(WorkspacePart part)
    {
        return workspaces.AcquireAsync(run.Context.Principal, run.Context.WorkspaceId, exclusive: false, _cancellation.Token, part);
    }

    // Tells what the run has used so far.
    private async ValueTask ReportAsync()
    {
        _cancellation.Checkpoint("report");
        using WorkspaceAccess access = await AcquireAsync(WorkspacePart.State).ConfigureAwait(false);
        run.Report(access, _budget.Usage);
    }

    private IChatClient CreateClient()
    {
        try
        {
            return options.ChatClientFactory(run.Context) ?? throw new InvalidOperationException("The factory returned no chat client.");
        }
        catch (Exception exception)
        {
            throw HostErrors.Model(exception);
        }
    }

    private async ValueTask<ModelAnswer> CallModelAsync(IChatClient chat, ContextBuilder context, RunToolSet tools)
    {
        ModelAnswer? last = null;
        var retry = new ModelCallRetry(options, _cancellation, _budget);
        return await retry.CallAsync(
            () =>
            {
                last = new ModelAnswer(options.Limits.MaxModelAnswerBytes);
                return ReadAnswerAsync(chat, last, context.Build(), tools);
            },
            () => last is { MessageId: not null }).ConfigureAwait(false);
    }

    private async ValueTask<ModelAnswer> ReadAnswerAsync(IChatClient chat, ModelAnswer answer, List<ChatMessage> messages, RunToolSet tools)
    {
        _budget.TakeModelCall();
        _cancellation.Checkpoint("model");
        var request = new ChatOptions { Tools = [.. tools.Declarations], ToolMode = tools.Declarations.Count == 0 ? null : ChatToolMode.Auto };
        bool isComplete = false;
        using AgentTelemetry.ModelSpan span = telemetry.StartModel(chat, messages);
        try
        {
            ModelStream stream = await ModelStream.OpenAsync(chat, messages, request, _cancellation.Token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                while (await stream.MoveNextAsync(_cancellation.Token).ConfigureAwait(false))
                {
                    _cancellation.Checkpoint("update");
                    Emit(answer, answer.Add(stream.Current));
                }
            }

            _cancellation.Checkpoint("answer");
            Emit(answer, answer.Complete());
            answer.ReadCalls(transcript, options);
            isComplete = true;
            return answer;
        }
        catch (Exception exception)
        {
            span.Fail(exception);
            throw;
        }
        finally
        {
            _budget.AddTokens(answer.Usage, Estimate(messages), _tokens.Count(answer.Text) + answer.Calls.Sum(call => (long)_tokens.Count(call.Json)));
            if (isComplete)
            {
                span.End(answer);
            }

            End(answer, tools);
        }
    }

    private void Emit(ModelAnswer answer, string text)
    {
        if (options.Reasoning == ReasoningPolicy.Forwarded && answer.NewReasoning.Length > 0)
        {
            if (answer.ReasoningId is null)
            {
                answer.ReasoningId = NewMessageId();
                run.Events.Add(new ReasoningStarted(answer.ReasoningId));
            }

            run.Events.Add(new ReasoningDelta(answer.ReasoningId, answer.NewReasoning));
        }

        if (text.Length > 0)
        {
            EndReasoning(answer);
            if (answer.MessageId is null)
            {
                answer.MessageId = NewMessageId();
                run.Events.Add(new TextStarted(answer.MessageId));
            }

            run.Events.Add(new TextDelta(answer.MessageId, text));
        }
    }

    private void EndReasoning(ModelAnswer answer)
    {
        if (answer.ReasoningId is { } id)
        {
            answer.ReasoningId = null;
            run.Events.Add(new ReasoningEnded(id));
        }
    }

    // Closes what was opened and keeps what a subscriber has seen, also when the answer broke off. The reasoning is not kept.
    private void End(ModelAnswer answer, RunToolSet tools)
    {
        EndReasoning(answer);
        if (answer.HasText)
        {
            run.Events.Add(new TextEnded(answer.MessageId!));
        }

        if (!answer.HasText && answer.Calls.Count == 0)
        {
            return;
        }

        string id = answer.MessageId ??= NewMessageId();
        bool hasRoom = transcript.HasRoom(1 + answer.Calls.Count);
        ThreadToolCall[] calls = hasRoom ? [.. answer.Calls.Select(call => new ThreadToolCall(call.Id, call.Name, call.Json) { IsClientCall = tools.IsForClient(call) })] : [];
        var message = new AssistantMessage(id, options.TimeProvider.GetUtcNow(), run.Id, answer.Text, Array.AsReadOnly(calls));
        transcript.Add(new ConversationTurn(message, reasoning: answer.Reasoning));
        if (!hasRoom)
        {
            throw HostErrors.ThreadFull();
        }

        foreach (ModelToolCall call in answer.Calls)
        {
            run.Events.Add(new ToolCallStarted(call.Id, call.Name, id));
            run.Events.Add(new ToolCallArgs(call.Id, call.Json));
            run.Events.Add(new ToolCallEnded(call.Id));
        }
    }

    // Read-only calls that follow each other run together; a change waits for all calls before it and holds up all after it. The results are told in the order of the calls.
    private async ValueTask CallToolsAsync(IReadOnlyList<ModelToolCall> all, ToolDispatcher dispatcher, RepeatedFailureGuard failures)
    {
        ConversationTurn turn = transcript.Turns[^1];
        for (int first = 0; first < all.Count;)
        {
            int next = first + 1;
            if (dispatcher.IsReadOnly(all[first]))
            {
                while (next < all.Count && dispatcher.IsReadOnly(all[next]))
                {
                    next++;
                }
            }

            _cancellation.Checkpoint("tool");
            long? version = run.Observed.Value;
            var calls = new Task<ToolOutcome>[next - first];
            for (int i = 0; i < calls.Length; i++)
            {
                ModelToolCall call = all[first + i];
                turn.MarkStarted(call.Id);
                calls[i] = Task.Run(() => dispatcher.CallAsync(call, _cancellation.Token));
            }

            // None of them may still use the workspace when the run ends.
            await Task.WhenAll((Task[])calls).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            for (int i = 0; i < calls.Length; i++)
            {
                ModelToolCall call = all[first + i];
                ToolOutcome outcome = await calls[i].ConfigureAwait(false);
                AddResult(turn, call, outcome);
                if (outcome.IsError)
                {
                    failures.OnFailure(call.Name, call.Json, version);
                }
            }

            _cancellation.Checkpoint("result");
            first = next;
        }
    }

    // The calls of the client come last, whatever their place in the answer: what the host does itself is done and told before the run ends for them.
    private IReadOnlyList<string> HandOver(IReadOnlyList<ModelToolCall> calls, ToolDispatcher dispatcher)
    {
        if (calls.Count == 0 || dispatcher.GetDecline() is not { } decline)
        {
            return [.. calls.Select(call => call.Id)];
        }

        foreach (ModelToolCall call in calls)
        {
            AddResult(transcript.Turns[^1], call, decline);
        }

        return [];
    }

    private void AddResult(ConversationTurn turn, ModelToolCall call, ToolOutcome outcome)
    {
        string id = NewMessageId();
        turn.Add(ToMessage(id, options.TimeProvider.GetUtcNow(), run.Id, call.Id, outcome.Json, outcome.IsError), outcome.Images);
        run.Events.Add(new ToolCallResult(id, call.Id, call.Name, outcome.Json, outcome.IsError));
    }

    private string NewMessageId()
    {
        return EntityId.New(options.IdSource, EntityKind.Message);
    }

    private long Estimate(List<ChatMessage> messages)
    {
        // Counted only when a limit depends on it.
        return options.Budget.MaxInputTokens is null
            ? 0
            : messages.Sum(message => message.Contents.Sum(content => content switch
            {
                TextContent text => (long)_tokens.Count(text.Text),
                FunctionResultContent { Result: string result } => _tokens.Count(result),
                FunctionCallContent call => 16 + _tokens.Count(call.Name),
                DataContent => HistoryBudget.TokensPerImage,
                _ => 0,
            }));
    }
}
