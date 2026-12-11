// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using Microsoft.Extensions.AI;

namespace PowerSharp.Ai.TestKit;

/// <summary>
/// Builds a <see cref="ChatScript"/> for a function-calling conversation (T39.16.02, TR-AIS-005): the scripted model emits tool
/// calls round by round, the next request must carry the matching <see cref="FunctionResultContent"/>s, the script asserts on them,
/// and the model continues with the next calls or the final answer. Together with <see cref="FunctionCallLoop"/> it tests a
/// tool set end to end without a live model.
/// </summary>
/// <remarks>
/// <para>
/// Every <see cref="Call"/> or <see cref="CallAll"/> starts a round and becomes one turn of the script; <see cref="Finish(string)"/>
/// is the last turn. From the second turn on, the request is checked for the history of the previous round: every call of that
/// round must be in the messages, and exactly one result for each call ID must follow. The <c>ExpectResult*</c> methods add
/// assertions on those results; they apply to the most recent round. Call IDs are deterministic: <c>call_N</c> for a round
/// of one call and <c>call_N_M</c> for the M-th call of a parallel round, where N is the round (and request) number; an explicit ID wins.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// ScriptedChatClient client = new FunctionCallScript()
///     .Call("add_slide", new Dictionary&lt;string, object?&gt; { ["title"] = "Intro" })
///     .ExpectResultContains("add_slide", "slide-1")
///     .Finish("Added the slide.")
///     .CreateClient();
/// FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(client, messages, new ChatOptions { Tools = tools });
/// </code>
/// </example>
public sealed class FunctionCallScript
{
    private readonly List<Round> _rounds = [];
    private Action<ChatTurn>? _firstRequest;
    private Action<ChatTurn>? _everyRequest;
    private Action<ChatTurn>? _finish;
    private bool _finished;

    /// <summary>Gets the number of rounds of tool calls so far.</summary>
    public int RoundCount => _rounds.Count;

    /// <summary>Adds expectations to the first request, for example the user message and the tools that are offered.</summary>
    /// <param name="configure">Adds expectations to the first turn.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript ExpectFirstRequest(Action<ChatTurn> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _firstRequest = configure;
        return this;
    }

    /// <summary>Adds expectations to every request, for example that the same tools are offered each time.</summary>
    /// <param name="configure">Adds expectations to each turn.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript ExpectEveryRequest(Action<ChatTurn> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _everyRequest = configure;
        return this;
    }

    /// <summary>Starts a round in which the model asks for one function call.</summary>
    /// <param name="name">The function name.</param>
    /// <param name="arguments">The arguments, or <see langword="null"/> for none.</param>
    /// <param name="callId">The call ID; <see langword="null"/> gives <c>call_N</c>.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript Call(string name, IDictionary<string, object?>? arguments = null, string? callId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        RequireOpen();
        _rounds.Add(new Round([new PlannedCall(callId ?? Inv($"call_{_rounds.Count + 1}"), name, arguments)]));
        return this;
    }

    /// <summary>Starts a round in which the model asks for several calls at once; the loop runs them in the given order.</summary>
    /// <param name="calls">The calls as (name, arguments) pairs. Their IDs are <c>call_N_1</c>, <c>call_N_2</c> and so on.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript CallAll(params (string Name, IDictionary<string, object?>? Arguments)[] calls)
    {
        ArgumentNullException.ThrowIfNull(calls);
        ArgumentOutOfRangeException.ThrowIfZero(calls.Length);
        RequireOpen();
        int round = _rounds.Count + 1;
        PlannedCall[] planned = [.. calls.Select((call, index) => new PlannedCall(Inv($"call_{round}_{index + 1}"), call.Name, call.Arguments))];
        _rounds.Add(new Round(planned));
        return this;
    }

    /// <summary>Asserts on the result that the most recent round's call received.</summary>
    /// <param name="callIdOrName">The call ID, or the function name when the round has only one call of that name.</param>
    /// <param name="assertion">Receives the result from the next request and asserts on it, for example with <c>Assert</c> methods.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript ExpectResult(string callIdOrName, Action<FunctionResultContent> assertion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callIdOrName);
        ArgumentNullException.ThrowIfNull(assertion);
        Round round = CurrentRound();
        PlannedCall call = round.Resolve(callIdOrName);
        round.Assertions.Add(new ResultAssertion(call, assertion));
        return this;
    }

    /// <summary>Expects the result text of a call to be exactly <paramref name="expectedText"/> (see <see cref="ResultText"/>).</summary>
    /// <param name="callIdOrName">The call ID, or the function name when it is unique in the round.</param>
    /// <param name="expectedText">The expected text, compared ordinally.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript ExpectResultText(string callIdOrName, string expectedText)
    {
        ArgumentNullException.ThrowIfNull(expectedText);
        return ExpectResult(callIdOrName, result =>
        {
            string actual = ResultText(result);
            if (!string.Equals(actual, expectedText, StringComparison.Ordinal))
            {
                Assert.Fail($"expected the result text \"{expectedText}\" but it is \"{actual}\"");
            }
        });
    }

    /// <summary>Expects the result text of a call to contain a substring (see <see cref="ResultText"/>).</summary>
    /// <param name="callIdOrName">The call ID, or the function name when it is unique in the round.</param>
    /// <param name="substring">The text that must occur, compared ordinally.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript ExpectResultContains(string callIdOrName, string substring)
    {
        ArgumentException.ThrowIfNullOrEmpty(substring);
        return ExpectResult(callIdOrName, result =>
        {
            string actual = ResultText(result);
            if (!actual.Contains(substring, StringComparison.Ordinal))
            {
                Assert.Fail($"expected the result text to contain \"{substring}\" but it is \"{actual}\"");
            }
        });
    }

    /// <summary>Expects the call to have failed: the result carries the exception that the function threw (or that the call was unknown).</summary>
    /// <param name="callIdOrName">The call ID, or the function name when it is unique in the round.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript ExpectError(string callIdOrName)
    {
        return ExpectResult(callIdOrName, static result =>
        {
            if (result.Exception is null && !ResultText(result).StartsWith("Error:", StringComparison.Ordinal))
            {
                Assert.Fail($"expected an error result but it is \"{ResultText(result)}\"");
            }
        });
    }

    /// <summary>Ends the conversation with an assistant reply.</summary>
    /// <param name="text">The final answer.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript Finish(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Finish(turn => turn.Respond(text));
    }

    /// <summary>Ends the conversation with a turn that you set up, for example one that also asserts on the last request.</summary>
    /// <param name="configure">Adds expectations and the outcome to the final turn.</param>
    /// <returns>This script.</returns>
    public FunctionCallScript Finish(Action<ChatTurn> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        RequireOpen();
        _finish = configure;
        _finished = true;
        return this;
    }

    /// <summary>Builds the script.</summary>
    /// <returns>A script with one turn per round plus the final turn.</returns>
    /// <exception cref="InvalidOperationException">The script has no final answer (<see cref="Finish(string)"/>).</exception>
    public ChatScript ToScript()
    {
        if (!_finished)
        {
            throw new InvalidOperationException("The function-call script has no final turn: end it with Finish(...).");
        }

        var script = new ChatScript();
        for (int index = 0; index <= _rounds.Count; index++)
        {
            int number = index + 1;
            Round? previous = index == 0 ? null : _rounds[index - 1];
            Round? current = index < _rounds.Count ? _rounds[index] : null;
            script.Turn(turn =>
            {
                turn.Named(current is null ? "final answer" : Inv($"tool calls of round {number}"));
                if (previous is null)
                {
                    _firstRequest?.Invoke(turn);
                }
                else
                {
                    turn.Expect(request => CheckResults(previous, request));
                }

                _everyRequest?.Invoke(turn);
                if (current is null)
                {
                    _finish!(turn);
                }
                else
                {
                    PlannedCall[] calls = [.. current.Calls];
                    turn.Respond(_ => ToolCalls(calls));
                }
            });
        }

        return script;
    }

    /// <summary>Builds the script and creates a client for it.</summary>
    /// <param name="modelId">The model ID that the client reports.</param>
    /// <returns>The client.</returns>
    public ScriptedChatClient CreateClient(string modelId = ScriptedChatClient.DefaultModelId)
    {
        return ToScript().CreateClient(modelId);
    }

    /// <summary>Reads the text of a function result: a string as it is, a JSON value as its text, <see langword="null"/> as the empty string.</summary>
    /// <param name="result">The result content.</param>
    /// <returns>The text.</returns>
    public static string ResultText(FunctionResultContent result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return result.Result switch
        {
            null => string.Empty,
            string text => text,
            System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.String } element => element.GetString() ?? string.Empty,
            System.Text.Json.JsonElement element => element.GetRawText(),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            object other => other.ToString() ?? string.Empty,
        };
    }

    private static ChatResponse ToolCalls(PlannedCall[] calls)
    {
        AIContent[] contents =
        [
            .. calls.Select(static call => new FunctionCallContent(call.CallId, call.Name, call.Arguments is null ? null : new Dictionary<string, object?>(call.Arguments, StringComparer.Ordinal))),
        ];
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, contents)) { FinishReason = ChatFinishReason.ToolCalls };
    }

    private static void CheckResults(Round previous, RecordedChatRequest request)
    {
        List<string> problems = [];
        FunctionCallContent[] seenCalls = [.. request.Messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>()];
        FunctionResultContent[] seenResults = [.. request.Messages.SelectMany(static message => message.Contents).OfType<FunctionResultContent>()];
        foreach (PlannedCall call in previous.Calls)
        {
            if (!seenCalls.Any(seen => seen.CallId == call.CallId && seen.Name == call.Name))
            {
                problems.Add($"the history does not contain the call {call.Name}({call.CallId}) that the script emitted");
            }

            FunctionResultContent[] results = [.. seenResults.Where(result => result.CallId == call.CallId)];
            if (results.Length != 1)
            {
                problems.Add(Inv($"expected exactly one result for the call {call.Name}({call.CallId}) but the request has {results.Length}"));
                continue;
            }

            foreach (ResultAssertion assertion in previous.Assertions.Where(assertion => assertion.Call == call))
            {
                try
                {
                    assertion.Check(results[0]);
                }
                catch (AssertFailedException exception)
                {
                    problems.Add($"result of {call.Name}({call.CallId}): {exception.Message}");
                }
            }
        }

        string[] expectedIds = [.. previous.Calls.Select(static call => call.CallId)];
        string[] unexpected = [.. seenResults.Select(static result => result.CallId).Where(id => !expectedIds.Contains(id, StringComparer.Ordinal) && !seenCalls.Any(call => call.CallId == id)).Distinct(StringComparer.Ordinal)];
        if (unexpected.Length > 0)
        {
            problems.Add($"the request has results for calls that were never emitted: [{string.Join(", ", unexpected)}]");
        }

        if (problems.Count > 0)
        {
            Assert.Fail(string.Join("; ", problems));
        }
    }

    private static string Inv(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    private Round CurrentRound()
    {
        if (_rounds.Count == 0 || _finished)
        {
            throw new InvalidOperationException("ExpectResult applies to the most recent Call or CallAll; add one first and do it before Finish.");
        }

        return _rounds[^1];
    }

    private void RequireOpen()
    {
        if (_finished)
        {
            throw new InvalidOperationException("The function-call script is already finished; add rounds before Finish.");
        }
    }

    private sealed record PlannedCall(string CallId, string Name, IDictionary<string, object?>? Arguments);

    private sealed record ResultAssertion(PlannedCall Call, Action<FunctionResultContent> Check);

    private sealed class Round(IReadOnlyList<PlannedCall> calls)
    {
        public IReadOnlyList<PlannedCall> Calls { get; } = calls;

        public List<ResultAssertion> Assertions { get; } = [];

        public PlannedCall Resolve(string callIdOrName)
        {
            PlannedCall[] byId = [.. Calls.Where(call => string.Equals(call.CallId, callIdOrName, StringComparison.Ordinal))];
            if (byId.Length == 1)
            {
                return byId[0];
            }

            PlannedCall[] byName = [.. Calls.Where(call => string.Equals(call.Name, callIdOrName, StringComparison.Ordinal))];
            return byName.Length switch
            {
                1 => byName[0],
                0 => throw new InvalidOperationException($"The round has no call with the ID or name '{callIdOrName}'; its calls are [{string.Join(", ", Calls.Select(static call => call.Name + "(" + call.CallId + ")"))}]."),
                _ => throw new InvalidOperationException($"The round has several calls named '{callIdOrName}'; use a call ID."),
            };
        }
    }
}
