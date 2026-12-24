// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai.TestKit;
using PowerSharp.Formats;
using PowerSharp.Testing;

namespace PowerSharp.Agents.TestKit;

/// <summary>
/// Plays a scenario: a deck, what a scripted model answers, and what a person does (TR-AGT-002). It uses the public API of the host only, a fixed ID source and a clock that stands
/// still, so that the same scenario gives the same transcript every time, and through every <see cref="ScenarioDoor"/>.
/// </summary>
/// <remarks>
/// A scenario is a JSON object:
/// <list type="bullet">
/// <item><c>about</c>: what it shows.</item>
/// <item><c>deck</c>: the titles of the slides, which are slide:256, slide:257 and so on, each with its title in shape:2.</item>
/// <item><c>approval</c>: <c>impact</c> (the default), <c>always</c> or <c>none</c>; <c>maxModelCalls</c> and <c>maxToolCalls</c>: the budget of a run.</item>
/// <item>
/// <c>model</c>: the answers, one for each call. <c>text</c> and <c>calls</c> (<c>id</c>, <c>tool</c>, <c>arguments</c>) are the answer, <c>fail</c> is a failure of the model
/// instead. <c>sees</c> is a list of texts that must be in the results that the model gets with this call. <c>meanwhile</c> is a list of steps that happen before the answer.
/// </item>
/// <item><c>pause</c>: the steps that happen when the operation <c>pause</c> of a batch is applied, not counting the dry run before it.</item>
/// <item>
/// <c>steps</c>: what the person does, one member each. <c>run</c> sends a message, with <c>currentSlide</c> and <c>selection</c>. <c>answer</c> answers the question of the
/// run with a payload, or cancels it with <see langword="null"/>. <c>edit</c> is a list of operations, <c>undo</c> and <c>redo</c> are numbers of steps, <c>cancel</c> cancels the
/// run, <c>advance</c> moves the clock, <c>expire</c> lets the time for an answer pass and reads what follows, <c>restart</c> ends the host and starts another one on the same stores. <c>expect</c> checks <c>outcome</c> of the last segment, or its
/// <c>error</c>, and the <c>titles</c> of the deck.
/// </item>
/// </list>
/// </remarks>
public sealed class ScenarioRunner : IAsyncDisposable
{
    /// <summary>The longest time that a scenario waits for the host. Nothing depends on it unless something is broken.</summary>
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(60);

    private readonly JsonElement _scenario;
    private readonly ScenarioDoor _door;
    private readonly AgentHostOptions _options;
    private readonly ScriptedChatClient _model;
    private readonly TestClock _clock = new();
    private readonly StringBuilder _transcript = new();
    private readonly StringBuilder _aside = new();
    private readonly AsyncLocal<bool> _isAside = new();
    private readonly List<Task> _background = [];
    private readonly Lock _moving = new();
    private AgentHost _host;
    private string _thread = string.Empty;
    private string _run = string.Empty;
    private string _question = string.Empty;
    private AgentEvent? _last;
    private int _pauses;

    /// <summary>Makes a runner for one scenario.</summary>
    /// <param name="json">The scenario.</param>
    /// <param name="configure">Changes the options of the host, for example its stores, or <see langword="null"/>.</param>
    /// <param name="door">The way into the host, or <see langword="null"/> for the host itself.</param>
    public ScenarioRunner(string json, Func<AgentHostOptions, AgentHostOptions>? configure = null, ScenarioDoor? door = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        _scenario = JsonElement.Parse(json);
        _door = door ?? new ScenarioDoor();
        var script = new ChatScript();
        foreach (JsonElement answer in Items(_scenario, "model"))
        {
            _ = script.Turn(turn => Read(turn, answer));
        }

        _model = script.CreateClient();
        RunBudget budget = RunBudget.Default;
        var options = new AgentHostOptions
        {
            ChatClientFactory = _ => _model,
            TimeProvider = _clock,
            IdSource = new FixedIdSource(),
            Approval = ApprovalPolicy.Default with { Mode = Enum.Parse<ApprovalMode>(Text(_scenario, "approval") ?? nameof(ApprovalMode.Impact), ignoreCase: true) },
            Budget = budget with
            {
                MaxModelCalls = _scenario.TryGetProperty("maxModelCalls", out JsonElement calls) ? calls.GetInt32() : budget.MaxModelCalls,
                MaxToolCalls = _scenario.TryGetProperty("maxToolCalls", out JsonElement tools) ? tools.GetInt32() : budget.MaxToolCalls,
            },
        };

        // No text is laid out: the fonts of a machine are its own, and what fits would be in the transcript.
        options = options with { Session = options.Session with { Layout = LayoutServices.None, Operations = new OperationRegistryBuilder().AddCore().Add(new PauseModule(Pause)).Build() } };
        _options = configure?.Invoke(options) ?? options;
        _host = new AgentHost(_options);
    }

    /// <summary>Gets who owns the deck.</summary>
    public static Principal Person { get; } = new("person-subject", "A Person");

    /// <summary>Gets the ID of the workspace.</summary>
    public string Workspace { get; private set; } = string.Empty;

    /// <summary>Gets what has happened so far: every event as JSON, a line for each step, and at the end the state and the thread.</summary>
    public string Transcript => _transcript.ToString();

    /// <summary>Plays the scenario to its end and checks that the model was asked as often as the script says.</summary>
    /// <returns>The transcript, for a snapshot.</returns>
    public async Task<string> RunAsync()
    {
        using (var file = new MemoryStream(MakeDeck()))
        {
            Workspace = (await _host.Workspaces.CreateFromStreamAsync(Person, file, "Scenario").AsTask().WaitAsync(s_patience)).Id;
        }

        _thread = (await _host.Threads.CreateAsync(Person, Workspace)).Id;
        foreach (JsonElement step in Items(_scenario, "steps"))
        {
            await PlayAsync(step).WaitAsync(s_patience);
        }

        await Task.WhenAll(_background).WaitAsync(s_patience);
        _model.VerifyAllConsumed();
        Write("state", (await _host.GetStateAsync(Person, Workspace)).ToJson());
        foreach (ThreadMessage message in (await _host.Threads.GetAsync(Person, Workspace, _thread)).Messages)
        {
            Write("message", message switch
            {
                UserMessage user => "user: " + user.Text,
                AssistantMessage answer => "assistant: " + answer.Text + string.Concat(answer.ToolCalls.Select(call => " [" + call.Id + " " + call.Name + "]")),
                ToolResultMessage result => "tool " + result.ToolCallId + (result.IsError ? " (error)" : string.Empty),
                InteractionMessage question => "question " + question.GetType().Name,
                _ => message.GetType().Name,
            });
        }

        return Transcript;
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync().ConfigureAwait(false);
        _model.Dispose();
    }

    private static JsonElement[] Items(JsonElement owner, string name)
    {
        return owner.TryGetProperty(name, out JsonElement items) ? [.. items.EnumerateArray()] : [];
    }

    private static string? Text(JsonElement owner, string name)
    {
        return owner.TryGetProperty(name, out JsonElement text) ? text.GetString() : null;
    }

    private void Write(string kind, string text)
    {
        lock (_transcript)
        {
            _ = (_isAside.Value ? _aside : _transcript).Append(kind).Append(": ").Append(text).Append('\n');
        }
    }

    private void Read(ChatTurn turn, JsonElement answer)
    {
        foreach (JsonElement text in Items(answer, "sees"))
        {
            string wanted = text.GetString()!;
            _ = turn.Expect("The model sees: " + wanted, request => request.Messages[^1].Contents
                .Any(content => content switch
                {
                    TextContent item => item.Text.Contains(wanted, StringComparison.Ordinal),
                    FunctionResultContent { Result: string item } => item.Contains(wanted, StringComparison.Ordinal),
                    _ => false,
                }));
        }

        _ = turn.Respond(_ =>
        {
            // After a wait the host asks again as soon as its timer fires, and then the clock may still be on its way.
            lock (_moving)
            {
            }

            PlayAside(answer, "meanwhile");

            if (answer.TryGetProperty("fail", out JsonElement reason))
            {
                _background.Add(PassRetryAsync(_clock.ActiveTimerCount));
                throw new HttpRequestException(reason.GetString());
            }

            var contents = new List<AIContent>();
            if (Text(answer, "text") is { } said)
            {
                contents.Add(new TextContent(said));
            }

            contents.AddRange(Items(answer, "calls").Select(call => new FunctionCallContent(
                call.GetProperty("id").GetString()!,
                call.GetProperty("tool").GetString()!,
                call.GetProperty("arguments").EnumerateObject().ToDictionary(member => member.Name, member => (object?)member.Value.Clone(), StringComparer.Ordinal))));
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, contents));
        });
    }

    // After a failure the host waits before it asks again. The clock moves when that wait has begun, and not before, so the times in the events are the same every time.
    private async Task PassRetryAsync(int timers)
    {
        while (_clock.ActiveTimerCount <= timers)
        {
            if (Volatile.Read(ref _last) is RunFinished or RunFailed)
            {
                return;
            }

            await Task.Delay(1);
        }

        lock (_moving)
        {
            _clock.Advance(TimeSpan.FromSeconds(30));
        }
    }

    private void Pause()
    {
        // The dry run that is made first to see what the batch does.
        if (++_pauses == 1)
        {
            return;
        }

        PlayAside(_scenario, "pause");
    }

    // The events of the run come on another thread, so what happens next to it is written down after them.
    private void PlayAside(JsonElement owner, string name)
    {
        _isAside.Value = true;
        try
        {
            foreach (JsonElement step in Items(owner, name))
            {
                PlayAsync(step).WaitAsync(s_patience).GetAwaiter().GetResult();
            }
        }
        finally
        {
            _isAside.Value = false;
        }
    }

    private async Task PlayAsync(JsonElement step)
    {
        JsonProperty action = step.EnumerateObject().First();
        Write("step", step.GetRawText().ReplaceLineEndings(" "));
        switch (action.Name)
        {
            case "run":
                var client = new ClientState
                {
                    CurrentSlide = Text(step, "currentSlide") is { } slide ? ElementRef.Parse(slide) : null,
                    Selection = [.. Items(step, "selection").Select(item => ElementRef.Parse(item.GetString()!))],
                };
                await ReadAsync(() => _door.StartAsync(_host, new RunRequest(Person, Workspace, _thread, [new TextInput(action.Value.GetString()!)], client)));
                break;
            case "answer":
                string question = _question;
                InteractionResponse response = action.Value.ValueKind == JsonValueKind.Null
                    ? new InteractionResponse(question, InteractionStatus.Cancelled)
                    : new InteractionResponse(question, InteractionStatus.Resolved, action.Value);
                await ReadAsync(() => _door.ResumeAsync(_host, new ResumeRequest(Person, _run, [response])));
                break;
            case "edit":
                UserEditResult edit = await _host.ApplyUserEditAsync(new UserEdit(Person, Workspace, await ReadEditAsync(action.Value), ChangeChannel.Web));
                Assert.IsNull(edit.ErrorCode);
                Write("edited", edit.VersionBefore.ToString(CultureInfo.InvariantCulture) + " to " + edit.VersionAfter.ToString(CultureInfo.InvariantCulture));
                break;
            case "undo" or "redo":
                var history = new UserHistoryEdit(Person, Workspace, await GetVersionAsync(), ChangeChannel.Web);
                int steps = action.Value.GetInt32();
                UserEditResult replay = await (action.Name == "undo" ? _host.UndoAsync(history, steps) : _host.RedoAsync(history, steps));
                Assert.AreEqual(steps, replay.Steps);
                break;
            case "cancel":
                // The end of the run, which this would wait for, can wait for the caller of this.
                Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref _last) is not null, s_patience), "No run has started.");
                _background.Add(_host.CancelRunAsync(Person, Volatile.Read(ref _run)).AsTask());
                break;
            case "expire":
                long sequence = _last!.Sequence;
                _clock.Advance(_options.Limits.InteractionTimeout);
                await ReadAsync(() => _door.AttachAsync(_host, Person, _run, sequence));
                break;
            case "advance":
                _clock.Advance(TimeSpan.Parse(action.Value.GetString()!, CultureInfo.InvariantCulture));
                break;
            case "restart":
                await _host.DisposeAsync();
                _host = new AgentHost(_options);
                break;
            case "expect":
                await CheckAsync(action.Value);
                break;
            default:
                Assert.Fail("No scenario has a step '" + action.Name + "'.");
                break;
        }
    }

    private async Task ReadAsync(Func<IAsyncEnumerable<AgentEvent>> start)
    {
        Volatile.Write(ref _last, null);
        try
        {
            await foreach (AgentEvent item in start())
            {
                Volatile.Write(ref _run, item.RunId);
                Volatile.Write(ref _last, item);
                _question = item is RunFinished { Interactions: [{ } question, ..] } ? question.Id : _question;
                Write("event", item.ToJson());
            }
        }
        catch (AgentHostException exception)
        {
            Write("refused", exception.Code.ToString());
        }

        lock (_transcript)
        {
            _ = _transcript.Append(_aside);
            _ = _aside.Clear();
        }
    }

    private async Task CheckAsync(JsonElement expected)
    {
        if (Text(expected, "outcome") is { } outcome)
        {
            Assert.AreEqual(outcome, (Volatile.Read(ref _last) as RunFinished)?.Outcome.ToString().ToLowerInvariant(), Transcript);
        }

        if (Text(expected, "error") is { } error)
        {
            Assert.AreEqual(error, (Volatile.Read(ref _last) as RunFailed)?.Code, Transcript);
        }

        if (expected.TryGetProperty("titles", out JsonElement titles))
        {
            AgentUiState state = await _host.GetStateAsync(Person, Workspace);
            CollectionAssert.AreEqual(titles.EnumerateArray().Select(title => title.GetString()).ToArray(), state.Slides.Select(item => item.Title).ToArray(), Transcript);
        }
    }

    private async Task<long> GetVersionAsync()
    {
        return (await _host.GetStateAsync(Person, Workspace)).Workspace.Version;
    }

    private async Task<ApplyRequest> ReadEditAsync(JsonElement operations)
    {
        ApplyRequest request = ReadOperations(operations);
        long version = await GetVersionAsync();
        return new ApplyRequest(request.Operations, request.Options with { IfMatchVersion = version });
    }

    private static ApplyRequest ReadOperations(JsonElement operations)
    {
        RequestReadResult read = RequestReader.Read(Encoding.UTF8.GetBytes("{\"ops\":" + operations.GetRawText() + "}"), OperationRegistry.Core);
        Assert.IsTrue(read.Succeeded, string.Join("; ", read.Errors));
        return read.Request!;
    }

    private byte[] MakeDeck()
    {
        using var deck = Presentation.Create(new CreateOptions { TimeProvider = _clock });
        foreach (JsonElement title in Items(_scenario, "deck"))
        {
            var operations = JsonElement.Parse("""[{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":TITLE}}]""".Replace("TITLE", title.GetRawText(), StringComparison.Ordinal));
            ApplyResult result = deck.Apply(ReadOperations(operations).Operations);
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        return file.ToArray();
    }
}
