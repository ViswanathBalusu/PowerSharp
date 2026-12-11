// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// A deterministic fake <see cref="IChatClient"/> that replays a <see cref="ChatScript"/> (TR-AIS-001, TR-AIS-005): the
/// N-th request is served by the N-th scripted turn, after the turn checked the request's messages, tools, response
/// format and options. It never touches the network, the clock or a random source.
/// </summary>
/// <remarks>
/// <para>
/// Both <see cref="GetResponseAsync"/> and <see cref="GetStreamingResponseAsync"/> consume one turn, and a turn answers
/// either call (see <see cref="ChatTurn"/>). A request that does not match its turn, and a request after the last turn,
/// fail with a <see cref="ChatScriptException"/> that names the turn number and describes the request. The exception is
/// also remembered in <see cref="Failures"/> so that <see cref="VerifyAllConsumed"/> still fails when the code under test
/// swallows it. Every request is recorded in <see cref="Requests"/> for assertions after the run.
/// </para>
/// <para>
/// A request is recorded and matched when the method is called, also for streaming; the failure of a streaming call
/// surfaces on the first step of the enumeration, as it does for provider clients. When the cancellation token of a
/// request is already cancelled and the turn does not fail, the call throws <see cref="OperationCanceledException"/>
/// after the turn was consumed; a stream checks the token before every chunk. The client is safe to call from several
/// threads, though turns are consumed in the order in which the calls arrive.
/// </para>
/// </remarks>
public sealed class ScriptedChatClient : IChatClient
{
    /// <summary>The model ID that <see cref="ChatClientMetadata.DefaultModelId"/> reports unless the client was created with another.</summary>
    public const string DefaultModelId = "scripted-model";

    /// <summary>The provider name that <see cref="ChatClientMetadata.ProviderName"/> reports.</summary>
    public const string ProviderName = "PowerSharp.Ai.TestKit";

    private readonly ChatTurn[] _turns;
    private readonly ChatClientMetadata _metadata;
    private readonly object _gate = new();
    private readonly List<RecordedChatRequest> _requests = [];
    private readonly List<ChatScriptException> _failures = [];
    private int _consumed;

    /// <summary>Initializes a client that replays <paramref name="script"/>; later changes to the script do not reach the client.</summary>
    /// <param name="script">The script.</param>
    /// <param name="modelId">The model ID that the client reports as its default.</param>
    /// <exception cref="InvalidOperationException">A turn has no outcome.</exception>
    public ScriptedChatClient(ChatScript script, string modelId = DefaultModelId)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentException.ThrowIfNullOrEmpty(modelId);
        _turns = [.. script.Turns];
        for (int i = 0; i < _turns.Length; i++)
        {
            _turns[i].Validate(i + 1);
        }

        _metadata = new ChatClientMetadata(ProviderName, providerUri: null, defaultModelId: modelId);
    }

    /// <summary>Gets the number of turns in the script.</summary>
    public int TurnCount => _turns.Length;

    /// <summary>Gets the number of turns that served a request.</summary>
    public int ConsumedTurnCount
    {
        get
        {
            lock (_gate)
            {
                return _consumed;
            }
        }
    }

    /// <summary>Gets the number of turns that no request has reached yet.</summary>
    public int RemainingTurnCount => _turns.Length - ConsumedTurnCount;

    /// <summary>Gets the requests received so far, in order, including those that did not match the script.</summary>
    public IReadOnlyList<RecordedChatRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Gets the script violations seen so far: requests that did not match their turn and requests after the last turn.</summary>
    public IReadOnlyList<ChatScriptException> Failures
    {
        get
        {
            lock (_gate)
            {
                return [.. _failures];
            }
        }
    }

    /// <summary>Fails when the code under test did not use the whole script: a violation was seen, or turns are left over.</summary>
    /// <exception cref="ChatScriptException">A request violated the script, or some turns were never requested.</exception>
    public void VerifyAllConsumed()
    {
        ChatScriptException[] failures = [.. Failures];
        if (failures.Length > 0)
        {
            string details = string.Join("\n\n", failures.Select(static failure => failure.Message));
            throw new ChatScriptException(
                string.Create(CultureInfo.InvariantCulture, $"ScriptedChatClient: the script was violated {failures.Length} time(s); the first violation follows.\n{details}"),
                failures[0]);
        }

        int consumed = ConsumedTurnCount;
        if (consumed < _turns.Length)
        {
            string next = _turns[consumed].Label(consumed + 1, _turns.Length);
            throw new ChatScriptException(
                string.Create(CultureInfo.InvariantCulture, $"ScriptedChatClient: {_turns.Length - consumed} of {_turns.Length} scripted turns were never requested; the first unused one is {next}. Only {consumed} request(s) arrived."));
        }
    }

    /// <inheritdoc />
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return GetResponseCoreAsync(messages, options, cancellationToken);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(messages);

        // The request is recorded and matched now; a mismatch surfaces on the first step of the enumeration.
        ChatTurn? turn = null;
        RecordedChatRequest? request = null;
        ChatScriptException? error = null;
        try
        {
            (turn, request) = Begin(messages, options, isStreaming: true, cancellationToken);
        }
        catch (ChatScriptException exception)
        {
            error = exception;
        }

        return StreamCoreAsync(turn, request, error, cancellationToken);
    }

    /// <inheritdoc />
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceKey is not null)
        {
            return null;
        }

        if (serviceType == typeof(ChatClientMetadata))
        {
            return _metadata;
        }

        return serviceType.IsInstanceOfType(this) ? this : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        // Nothing to release; disposing does not verify the script (call VerifyAllConsumed).
    }

    private static string Inv(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private async Task<ChatResponse> GetResponseCoreAsync(IEnumerable<ChatMessage> messages, ChatOptions? options, CancellationToken cancellationToken)
    {
        (ChatTurn turn, RecordedChatRequest request) = Begin(messages, options, isStreaming: false, cancellationToken);
        if (turn.HasImmediateFailure)
        {
            if (turn.IsWaitForCancellation)
            {
                EnsureCancellable(turn, request, cancellationToken);
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }

            throw turn.CreateException(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (turn.HasLateFailure)
        {
            throw turn.LateException;
        }

        return turn.BuildResponse(request);
    }

    private async IAsyncEnumerable<ChatResponseUpdate> StreamCoreAsync(
        ChatTurn? turn,
        RecordedChatRequest? request,
        ChatScriptException? error,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (error is not null || turn is null || request is null)
        {
            throw (Exception?)error ?? new InvalidOperationException("The request was not matched to a turn.");
        }

        if (turn.HasImmediateFailure)
        {
            if (turn.IsWaitForCancellation)
            {
                EnsureCancellable(turn, request, cancellationToken);
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            }

            throw turn.CreateException(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ChatResponseUpdate> updates = turn.BuildUpdates(request);
        int limit = updates.Count;
        if (turn.HasLateFailure)
        {
            limit = turn.ChunksBeforeFailure;
            if (limit > updates.Count)
            {
                throw Record(new ChatScriptException(
                    Inv($"ScriptedChatClient: {turn.Label(request.Number, _turns.Length)} fails after {limit} chunk(s), but its outcome has only {updates.Count}.\n  {request.Describe()}")));
            }
        }

        for (int i = 0; i < limit; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return updates[i];
        }

        if (turn.HasLateFailure)
        {
            throw turn.LateException;
        }
    }

    private (ChatTurn Turn, RecordedChatRequest Request) Begin(IEnumerable<ChatMessage> messages, ChatOptions? options, bool isStreaming, CancellationToken cancellationToken)
    {
        ChatMessage[] snapshot = [.. messages];
        ChatTurn? turn = null;
        RecordedChatRequest request;
        int number;
        lock (_gate)
        {
            number = _requests.Count + 1;
            request = new RecordedChatRequest(number, isStreaming, snapshot, options?.Clone(), cancellationToken);
            _requests.Add(request);
            if (_consumed < _turns.Length)
            {
                turn = _turns[_consumed];
                _consumed++;
            }
        }

        if (turn is null)
        {
            throw Record(new ChatScriptException(
                Inv($"ScriptedChatClient: request {number} arrived but the script has only {_turns.Length} turn(s) and all of them were consumed.\n  {request.Describe()}")));
        }

        // The expectations are user code; they run outside the lock.
        List<string> mismatches = turn.Check(request);
        if (mismatches.Count > 0)
        {
            string details = string.Join("\n", mismatches.Select(static mismatch => "  - " + mismatch));
            throw Record(new ChatScriptException(
                Inv($"ScriptedChatClient: the request does not match {turn.Label(number, _turns.Length)}.\n{details}\n  {request.Describe()}")));
        }

        return (turn, request);
    }

    private void EnsureCancellable(ChatTurn turn, RecordedChatRequest request, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
        {
            throw Record(new ChatScriptException(
                Inv($"ScriptedChatClient: {turn.Label(request.Number, _turns.Length)} waits for cancellation, but the request carries no cancellable token, so it would wait forever.\n  {request.Describe()}")));
        }
    }

    private ChatScriptException Record(ChatScriptException exception)
    {
        lock (_gate)
        {
            _failures.Add(exception);
        }

        return exception;
    }
}
