// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// One turn of a <see cref="ChatScript"/>: what the request must look like (the expectations) and what the client does
/// about it (a response, streamed chunks, or a failure). Every method returns the turn for chaining.
/// </summary>
/// <remarks>
/// <para>
/// A turn has an outcome: a response (<c>Respond*</c>), streamed chunks (<see cref="Stream"/>, <see cref="StreamText"/>), or a
/// failure (<see cref="Throw"/>, <see cref="Cancel"/>, <see cref="WaitForCancellation"/>). A response and chunks can both be
/// given; the non-streaming call uses the response (or joins the chunks when there is none) and the streaming call uses
/// the chunks (or splits the response when there are none). A failure excludes both, except
/// <see cref="ThrowAfterChunks"/>, which fails after some chunks of the outcome were delivered.
/// </para>
/// <para>
/// Response and chunk instances are handed out as they are, so a script that is replayed by several clients should use
/// the factory overloads. Expectations are checked in the order in which they were added and all mismatches of a request
/// are reported together.
/// </para>
/// </remarks>
public sealed class ChatTurn
{
    private readonly List<Expectation> _expectations = [];
    private Func<RecordedChatRequest, ChatResponse>? _response;
    private IReadOnlyList<ChatResponseUpdate>? _updates;
    private FailureKind _failure;
    private Exception? _exception;
    private int _chunksBeforeFailure = -1;
    private Exception? _lateException;

    private enum FailureKind
    {
        None,
        Throw,
        Cancel,
        WaitForCancellation,
    }

    /// <summary>Gets the name that failure messages show next to the turn number, or <see langword="null"/>.</summary>
    public string? Name { get; private set; }

    internal bool HasImmediateFailure => _failure != FailureKind.None;

    internal bool IsWaitForCancellation => _failure == FailureKind.WaitForCancellation;

    internal bool HasLateFailure => _lateException is not null;

    /// <summary>Gives the turn a name for failure messages.</summary>
    /// <param name="name">A short description of what the turn stands for, for example <c>"plan the deck"</c>.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Named(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        return this;
    }

    // ------------------------------------------------------------------ expectations

    /// <summary>Expects the request to come through <see cref="IChatClient.GetStreamingResponseAsync"/>.</summary>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectStreaming()
    {
        return AddExpectation("streaming request", static request => request.IsStreaming ? null : "expected a streaming request but the call was non-streaming");
    }

    /// <summary>Expects the request to come through <see cref="IChatClient.GetResponseAsync"/>.</summary>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectNonStreaming()
    {
        return AddExpectation("non-streaming request", static request => request.IsStreaming ? "expected a non-streaming request but the call was streaming" : null);
    }

    /// <summary>Expects the request to carry exactly the given number of messages.</summary>
    /// <param name="count">The number of messages.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectMessageCount(int count)
    {
        return AddExpectation(
            "message count",
            request => request.Messages.Count == count ? null : Inv($"expected {count} messages but the request has {request.Messages.Count}"));
    }

    /// <summary>Expects the roles of the request's messages to be exactly the given sequence.</summary>
    /// <param name="roles">The roles, in message order.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectRoles(params ChatRole[] roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        ChatRole[] expected = [.. roles];
        return AddExpectation(
            "message roles",
            request =>
            {
                string[] actual = [.. request.Messages.Select(static message => message.Role.Value)];
                string[] wanted = [.. expected.Select(static role => role.Value)];
                return actual.SequenceEqual(wanted, StringComparer.Ordinal) ? null : $"expected roles [{string.Join(", ", wanted)}] but the request has [{string.Join(", ", actual)}]";
            });
    }

    /// <summary>Expects the message at <paramref name="index"/> to have the given role and exactly the given text.</summary>
    /// <param name="index">The position in the request's messages; <c>^1</c> is the last message.</param>
    /// <param name="role">The expected role.</param>
    /// <param name="text">The expected <see cref="ChatMessage.Text"/>, compared ordinally.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectMessage(Index index, ChatRole role, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return AddExpectation(
            Inv($"message {index}"),
            request =>
            {
                if (!TryGetMessage(request, index, out ChatMessage? message, out string? problem))
                {
                    return problem;
                }

                if (message.Role != role)
                {
                    return $"expected role {role.Value} but it is {message.Role.Value}";
                }

                return string.Equals(message.Text, text, StringComparison.Ordinal) ? null : $"expected text \"{text}\" but it is \"{message.Text}\"";
            });
    }

    /// <summary>Expects the text of the message at <paramref name="index"/> to contain a substring.</summary>
    /// <param name="index">The position in the request's messages; <c>^1</c> is the last message.</param>
    /// <param name="substring">The text that must occur, compared ordinally.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectMessageContains(Index index, string substring)
    {
        ArgumentException.ThrowIfNullOrEmpty(substring);
        return AddExpectation(
            Inv($"message {index} contains text"),
            request =>
            {
                if (!TryGetMessage(request, index, out ChatMessage? message, out string? problem))
                {
                    return problem;
                }

                return message.Text.Contains(substring, StringComparison.Ordinal) ? null : $"expected the text to contain \"{substring}\" but it is \"{message.Text}\"";
            });
    }

    /// <summary>Expects the message at <paramref name="index"/> to hold content of type <typeparamref name="TContent"/>.</summary>
    /// <typeparam name="TContent">The content type, for example <see cref="FunctionResultContent"/>.</typeparam>
    /// <param name="index">The position in the request's messages; <c>^1</c> is the last message.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectMessageHasContent<TContent>(Index index)
        where TContent : AIContent
    {
        return AddExpectation(
            Inv($"message {index} has {typeof(TContent).Name}"),
            request =>
            {
                if (!TryGetMessage(request, index, out ChatMessage? message, out string? problem))
                {
                    return problem;
                }

                return message.Contents.OfType<TContent>().Any() ? null : $"expected {typeof(TContent).Name} content but it holds [{string.Join(", ", message.Contents.Select(static content => content.GetType().Name))}]";
            });
    }

    /// <summary>Expects the request to offer exactly the tools with the given names, in any order.</summary>
    /// <param name="names">The tool names.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectTools(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        string[] expected = [.. names.Order(StringComparer.Ordinal)];
        return AddExpectation(
            "tools offered",
            request =>
            {
                string[] actual = [.. request.ToolNames.Order(StringComparer.Ordinal)];
                if (actual.SequenceEqual(expected, StringComparer.Ordinal))
                {
                    return null;
                }

                string[] missing = [.. expected.Except(actual, StringComparer.Ordinal)];
                string[] unexpected = [.. actual.Except(expected, StringComparer.Ordinal)];
                return $"expected tools [{string.Join(", ", expected)}] but the request offers [{string.Join(", ", actual)}] (missing [{string.Join(", ", missing)}], unexpected [{string.Join(", ", unexpected)}])";
            });
    }

    /// <summary>Expects the request to offer at least the tools with the given names.</summary>
    /// <param name="names">The tool names that must be present.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectToolsInclude(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        string[] expected = [.. names];
        return AddExpectation(
            "tools offered include",
            request =>
            {
                string[] missing = [.. expected.Except(request.ToolNames, StringComparer.Ordinal)];
                return missing.Length == 0 ? null : $"expected the tools [{string.Join(", ", missing)}] but the request offers [{string.Join(", ", request.ToolNames)}]";
            });
    }

    /// <summary>Expects the request to offer no tools.</summary>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectNoTools()
    {
        return AddExpectation("no tools", static request => request.ToolNames.Count == 0 ? null : $"expected no tools but the request offers [{string.Join(", ", request.ToolNames)}]");
    }

    /// <summary>Expects the request to ask for no particular response format.</summary>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectNoResponseFormat()
    {
        return AddExpectation("no response format", static request => request.ResponseFormat is null ? null : $"expected no response format but the request asks for {RecordedChatRequest.DescribeFormat(request.ResponseFormat)}");
    }

    /// <summary>Expects the request to ask for plain text (<see cref="ChatResponseFormat.Text"/>).</summary>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectTextResponseFormat()
    {
        return AddExpectation("text response format", static request => request.ResponseFormat is ChatResponseFormatText ? null : $"expected the text response format but the request asks for {RecordedChatRequest.DescribeFormat(request.ResponseFormat)}");
    }

    /// <summary>Expects the request to ask for JSON, with or without a schema.</summary>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectJsonResponseFormat()
    {
        return AddExpectation("json response format", static request => request.ResponseFormat is ChatResponseFormatJson ? null : $"expected a json response format but the request asks for {RecordedChatRequest.DescribeFormat(request.ResponseFormat)}");
    }

    /// <summary>Expects the request to ask for JSON that follows a schema.</summary>
    /// <param name="schemaName">The schema name the request must carry, or <see langword="null"/> to accept any (also none).</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectJsonSchema(string? schemaName = null)
    {
        return AddExpectation(
            schemaName is null ? "json schema response format" : $"json schema response format '{schemaName}'",
            request =>
            {
                if (request.ResponseFormat is not ChatResponseFormatJson { Schema: not null } json)
                {
                    return $"expected a json schema response format but the request asks for {RecordedChatRequest.DescribeFormat(request.ResponseFormat)}";
                }

                return schemaName is null || string.Equals(json.SchemaName, schemaName, StringComparison.Ordinal) ? null : $"expected the schema name '{schemaName}' but it is '{json.SchemaName}'";
            });
    }

    /// <summary>Expects the options of the request to name a model.</summary>
    /// <param name="modelId">The expected <see cref="ChatOptions.ModelId"/>.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectModelId(string modelId)
    {
        ArgumentException.ThrowIfNullOrEmpty(modelId);
        return AddExpectation(
            "model id",
            request => string.Equals(request.Options?.ModelId, modelId, StringComparison.Ordinal) ? null : $"expected model '{modelId}' but the options name '{request.Options?.ModelId ?? "(none)"}'");
    }

    /// <summary>Expects the options of the request to satisfy a condition.</summary>
    /// <param name="description">What the condition checks, for the failure message, for example <c>"temperature is 0"</c>.</param>
    /// <param name="condition">Receives the options (<see langword="null"/> when none were passed) and returns whether they are right.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ExpectOptions(string description, Func<ChatOptions?, bool> condition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(condition);
        return AddExpectation("options: " + description, request => condition(request.Options) ? null : "the options do not satisfy the condition");
    }

    /// <summary>Expects the request to satisfy a condition of your own.</summary>
    /// <param name="description">What the condition checks, for the failure message.</param>
    /// <param name="condition">Receives the request and returns whether it is right.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Expect(string description, Func<RecordedChatRequest, bool> condition)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentNullException.ThrowIfNull(condition);
        return AddExpectation(description, request => condition(request) ? null : "the request does not satisfy the condition");
    }

    /// <summary>
    /// Expects the request to pass an assertion of your own. An <see cref="AssertFailedException"/> from it becomes the
    /// mismatch of the turn, with its message; other exceptions propagate unchanged.
    /// </summary>
    /// <param name="assertion">Receives the request and asserts on it.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Expect(Action<RecordedChatRequest> assertion)
    {
        ArgumentNullException.ThrowIfNull(assertion);
        return AddExpectation(
            "custom assertion",
            request =>
            {
                try
                {
                    assertion(request);
                    return null;
                }
                catch (AssertFailedException exception) when (exception is not ChatScriptException)
                {
                    return exception.Message;
                }
            });
    }

    // ------------------------------------------------------------------ responses

    /// <summary>Answers with an assistant message of the given text.</summary>
    /// <param name="text">The reply; a structured output is the JSON text.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Respond(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Respond(new ChatMessage(ChatRole.Assistant, text));
    }

    /// <summary>Answers with a message.</summary>
    /// <param name="message">The reply message.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Respond(ChatMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return Respond(new ChatResponse(message) { FinishReason = ChatFinishReason.Stop });
    }

    /// <summary>Answers with a response.</summary>
    /// <param name="response">The reply, handed out as it is.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Respond(ChatResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return Respond(_ => response);
    }

    /// <summary>Answers with a response that is built from the request.</summary>
    /// <param name="factory">Builds the reply; it runs once per request that is served by this turn.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Respond(Func<RecordedChatRequest, ChatResponse> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        RequireNoFailure("a response");
        if (_response is not null)
        {
            throw new InvalidOperationException("The turn already has a response.");
        }

        _response = factory;
        return this;
    }

    /// <summary>Answers with an assistant message of the given content.</summary>
    /// <param name="contents">The content items of the reply.</param>
    /// <returns>This turn.</returns>
    public ChatTurn RespondWithContents(params AIContent[] contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        return Respond(new ChatMessage(ChatRole.Assistant, [.. contents]));
    }

    /// <summary>Answers with a request to call one function (the finish reason is <see cref="ChatFinishReason.ToolCalls"/>).</summary>
    /// <param name="name">The function name.</param>
    /// <param name="arguments">The arguments, or <see langword="null"/> for none.</param>
    /// <param name="callId">The call ID; <see langword="null"/> gives <c>call_&lt;request number&gt;</c>.</param>
    /// <returns>This turn.</returns>
    public ChatTurn RespondWithFunctionCall(string name, IDictionary<string, object?>? arguments = null, string? callId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return Respond(request => ToolCallResponse([new FunctionCallContent(callId ?? Inv($"call_{request.Number}"), name, arguments)]));
    }

    /// <summary>Answers with a request to call several functions at once.</summary>
    /// <param name="calls">The calls.</param>
    /// <returns>This turn.</returns>
    public ChatTurn RespondWithFunctionCalls(params FunctionCallContent[] calls)
    {
        ArgumentNullException.ThrowIfNull(calls);
        FunctionCallContent[] copy = [.. calls];
        return Respond(_ => ToolCallResponse(copy));
    }

    /// <summary>Streams the given updates to a streaming request.</summary>
    /// <param name="updates">The chunks, yielded in order.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Stream(params ChatResponseUpdate[] updates)
    {
        ArgumentNullException.ThrowIfNull(updates);
        RequireNoFailure("streamed chunks");
        if (_updates is not null)
        {
            throw new InvalidOperationException("The turn already has streamed chunks.");
        }

        _updates = [.. updates];
        return this;
    }

    /// <summary>Streams the given text chunks, as assistant text updates, to a streaming request.</summary>
    /// <param name="chunks">The text pieces, yielded in order; they join to the reply text.</param>
    /// <returns>This turn.</returns>
    public ChatTurn StreamText(params string[] chunks)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        ChatResponseUpdate[] updates = [.. chunks.Select(static chunk => new ChatResponseUpdate(ChatRole.Assistant, chunk))];
        if (updates.Length > 0)
        {
            updates[^1].FinishReason = ChatFinishReason.Stop;
        }

        return Stream(updates);
    }

    // ------------------------------------------------------------------ failures

    /// <summary>Fails the call with an exception: the task of <see cref="IChatClient.GetResponseAsync"/> faults, the enumeration of a stream throws on its first step.</summary>
    /// <param name="exception">The exception to throw.</param>
    /// <returns>This turn.</returns>
    public ChatTurn Throw(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        SetFailure(FailureKind.Throw);
        _exception = exception;
        return this;
    }

    /// <summary>Fails the call with an <see cref="OperationCanceledException"/> that carries the request's cancellation token, as a provider does when the caller cancels.</summary>
    /// <returns>This turn.</returns>
    public ChatTurn Cancel()
    {
        SetFailure(FailureKind.Cancel);
        return this;
    }

    /// <summary>
    /// Makes the call wait until the caller cancels the token it passed, then fails with the resulting
    /// <see cref="OperationCanceledException"/>. A request without a cancellable token fails the script instead of waiting forever.
    /// </summary>
    /// <returns>This turn.</returns>
    public ChatTurn WaitForCancellation()
    {
        SetFailure(FailureKind.WaitForCancellation);
        return this;
    }

    /// <summary>
    /// Delivers the first <paramref name="chunkCount"/> chunks of the outcome to a streaming request and then throws; a non-streaming
    /// request throws at once. Without <see cref="Stream"/> the chunks are those of the response.
    /// </summary>
    /// <param name="chunkCount">How many updates are yielded before the failure; zero or more.</param>
    /// <param name="exception">The exception to throw.</param>
    /// <returns>This turn.</returns>
    public ChatTurn ThrowAfterChunks(int chunkCount, Exception exception)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(chunkCount);
        ArgumentNullException.ThrowIfNull(exception);
        if (_failure != FailureKind.None)
        {
            throw new InvalidOperationException("The turn already fails before it responds.");
        }

        if (_lateException is not null)
        {
            throw new InvalidOperationException("The turn already fails after some chunks.");
        }

        _chunksBeforeFailure = chunkCount;
        _lateException = exception;
        return this;
    }

    // ------------------------------------------------------------------ used by the client

    internal int ChunksBeforeFailure => _chunksBeforeFailure;

    internal Exception LateException => _lateException!;

    internal string Label(int number, int total)
    {
        return Name is null ? Inv($"turn {number} of {total}") : Inv($"turn {number} of {total} ('{Name}')");
    }

    internal void Validate(int number)
    {
        if (_failure == FailureKind.None && _response is null && _updates is null)
        {
            throw new InvalidOperationException(Inv($"Scripted turn {number}{(Name is null ? string.Empty : " ('" + Name + "')")} has no outcome: call Respond, Stream, Throw, Cancel or WaitForCancellation."));
        }
    }

    internal List<string> Check(RecordedChatRequest request)
    {
        var mismatches = new List<string>();
        foreach (Expectation expectation in _expectations)
        {
            string? mismatch = expectation.Check(request);
            if (mismatch is not null)
            {
                mismatches.Add(expectation.Description + ": " + mismatch);
            }
        }

        return mismatches;
    }

    internal Exception CreateException(CancellationToken cancellationToken)
    {
        return _failure is FailureKind.Cancel or FailureKind.WaitForCancellation ? new OperationCanceledException(cancellationToken) : _exception!;
    }

    internal ChatResponse BuildResponse(RecordedChatRequest request)
    {
        if (_response is not null)
        {
            return _response(request);
        }

        return _updates!.ToChatResponse();
    }

    internal IReadOnlyList<ChatResponseUpdate> BuildUpdates(RecordedChatRequest request)
    {
        if (_updates is not null)
        {
            return _updates;
        }

        return [.. _response!(request).ToChatResponseUpdates()];
    }

    private static ChatResponse ToolCallResponse(IList<AIContent> calls)
    {
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, calls)) { FinishReason = ChatFinishReason.ToolCalls };
    }

    private static bool TryGetMessage(RecordedChatRequest request, Index index, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ChatMessage? message, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? problem)
    {
        int position = index.GetOffset(request.Messages.Count);
        if (position < 0 || position >= request.Messages.Count)
        {
            message = null;
            problem = Inv($"the request has {request.Messages.Count} messages, so there is no message at {index}");
            return false;
        }

        message = request.Messages[position];
        problem = null;
        return true;
    }

    private static string Inv(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private ChatTurn AddExpectation(string description, Func<RecordedChatRequest, string?> check)
    {
        _expectations.Add(new Expectation(description, check));
        return this;
    }

    private void RequireNoFailure(string what)
    {
        if (_failure != FailureKind.None)
        {
            throw new InvalidOperationException($"The turn fails before it answers, so it cannot also have {what}.");
        }
    }

    private void SetFailure(FailureKind kind)
    {
        if (_failure != FailureKind.None)
        {
            throw new InvalidOperationException("The turn already has a failure.");
        }

        if (_response is not null || _updates is not null || _lateException is not null)
        {
            throw new InvalidOperationException("The turn already has a response or chunks, so it cannot also fail before it answers.");
        }

        _failure = kind;
    }

    private sealed record Expectation(string Description, Func<RecordedChatRequest, string?> Check);
}
