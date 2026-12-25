// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Agent.Tests.Drivers;
using PowerSharp.Agent.Tests.Scenarios;
using PowerSharp.Agent.Tests.Suite;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;

namespace PowerSharp.AgentRecord;

/// <summary>What a recording gave.</summary>
/// <param name="Scenario">The scenario with the recorded script.</param>
/// <param name="Problems">Why the script would fail in the suite: the checks that do not hold, or a deck other than that of the operation level. A person decides what to do with it.</param>
internal sealed record Recording(JsonObject Scenario, IReadOnlyList<string> Problems);

/// <summary>
/// Runs the goal of a scenario with a real model and writes what it did as the script of the tool and MCP levels (T36.27.03, FR-TST-416). The client of the model comes from the caller. No test and no
/// CI job may call a live model (TR-AIS-001), so the tool refuses to work when the environment variable <c>CI</c> is set.
/// </summary>
internal static class RecordScenario
{
    internal const string Usage = """
        Usage: powersharp-agent-record <scenario.json> --client <assembly.dll> --out <file> [--max-requests <n>]

        Runs the goal of the scenario with a model and writes the scenario with the recorded turns. The scenario may have no levels, no script and no turns yet.

          --client <assembly.dll>  An assembly of yours with one public class that implements IChatClient and has a constructor without parameters.
                                   It configures the model itself; keep its key out of the repository.
          --out <file>             The file to write. It must not exist.
          --max-requests <n>       The most requests to the model, 20 by default.

        Exit codes: 0 recorded, 1 recorded with a script that would fail in the suite, 2 not recorded.
        """;

    private const int DefaultMaxRequests = 20;

    // As the scenarios of the suite are written: two spaces, and text of every language as it is.
    private static readonly JsonSerializerOptions s_file = new() { WriteIndented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Runs the command line.</summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="output">Receives the report.</param>
    /// <param name="error">Receives why nothing was recorded.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> RunAsync(IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrEmpty(environment("CI")))
        {
            await error.WriteLineAsync("Not recorded: the environment variable CI is set, and CI never calls a live model (FR-TST-416).").ConfigureAwait(false);
            return 2;
        }

        if (!TryRead(arguments, out string scenario, out string client, out string target, out int maxRequests))
        {
            await error.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        try
        {
            if (File.Exists(target))
            {
                throw new IOException("The file " + target + " exists.");
            }

            string text = await File.ReadAllTextAsync(scenario, cancellationToken).ConfigureAwait(false);
            using IChatClient model = CreateClient(client);
            Recording recording = await RecordAsync(text, model, maxRequests, cancellationToken).ConfigureAwait(false);
            var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
            await using (file.ConfigureAwait(false))
            {
                var writer = new StreamWriter(file);
                await using (writer.ConfigureAwait(false))
                {
                    await writer.WriteAsync(recording.Scenario.ToJsonString(s_file) + "\n").ConfigureAwait(false);
                }
            }

            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Recorded {recording.Scenario["script"]!["turns"]!.AsArray().Count} turns into {target}.")).ConfigureAwait(false);
            foreach (string problem in recording.Problems)
            {
                await output.WriteLineAsync("Problem: " + problem).ConfigureAwait(false);
            }

            return recording.Problems.Count == 0 ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException or FormatException or InvalidOperationException or HttpRequestException or ChatScriptException)
        {
            await error.WriteLineAsync("Not recorded: " + exception.Message).ConfigureAwait(false);
            return 2;
        }
    }

    /// <summary>Runs the goal of a scenario with a model and gives the scenario with what the model did as its turns.</summary>
    /// <param name="scenario">The scenario as JSON. Levels, script and turns may be missing; turns that are there are replaced.</param>
    /// <param name="model">The model. It belongs to the caller.</param>
    /// <param name="maxRequests">The most requests before the recording is given up.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The recording.</returns>
    /// <exception cref="FormatException">The text is no scenario.</exception>
    /// <exception cref="InvalidOperationException">The model did something that no script can repeat.</exception>
    /// <exception cref="ChatScriptException">The model does not come to an end.</exception>
    internal static async Task<Recording> RecordAsync(string scenario, IChatClient model, int maxRequests = DefaultMaxRequests, CancellationToken cancellationToken = default)
    {
        JsonObject file;
        AgentScenario task;
        byte[]? deck;
        try
        {
            file = Prepare(scenario);
            task = AgentScenario.Parse(file.ToJsonString());
            deck = task.StartCorpus is { } id ? Testing.Corpus.Corpus.Default.Files.Single(item => item.Id == id).ReadAllBytes() : null;
        }
        catch (Exception exception) when (exception is ScenarioFormatException or JsonException)
        {
            throw new FormatException(exception.Message, exception);
        }

        var problems = new List<string>();
        using var recorder = new Recorder(model);
        try
        {
            AgentLevelRun run = await ToolLevelDriver.RunAsync(
                task,
                deck,
                async (session, defects) =>
                {
                    recorder.Session = session;
                    IReadOnlyList<AIFunction> tools = ToolLevelDriver.CreateTools(session, defects);
                    FunctionCallLoopResult result = await FunctionCallLoop.RunAsync(
                        recorder, [new ChatMessage(ChatRole.User, task.Goal)], new ChatOptions { Tools = [.. tools] }, maxRequests, cancellationToken: cancellationToken).ConfigureAwait(false);

                    // A model gets over such a call, but the suite takes it for a mistake of the script.
                    problems.AddRange(result.Invocations.Where(static call => !call.Succeeded).Select(static call => "The call of " + call.Name + " failed: " + (call.Exception?.Message ?? call.ResultText)));
                }).ConfigureAwait(false);
            if (task.Operations is not null && CrossLevelConsistency.FindDifference((await new OperationLevelDriver().RunAsync(task, deck).ConfigureAwait(false)).Deck, run.Deck) is { } difference)
            {
                problems.Add("The deck is not that of the operation level: " + difference);
            }

            problems.AddRange(ScenarioChecks.Evaluate(task, run, deck));
        }
        catch (AgentStepException exception)
        {
            problems.Add(exception.Message);
        }

        file["script"]!["turns"] = recorder.Turns;
        try
        {
            _ = AgentScenario.Parse(file.ToJsonString());
        }
        catch (ScenarioFormatException exception)
        {
            throw new InvalidOperationException("The recorded script is no scenario: " + exception.Message, exception);
        }

        return new Recording(file, problems);
    }

    // A scenario that nobody has scripted yet gets the levels of the tools, and a turn that is replaced, so that the reader of the suite takes it.
    private static JsonObject Prepare(string scenario)
    {
        JsonObject file = JsonNode.Parse(scenario) as JsonObject ?? throw new FormatException("A scenario is a JSON object.");
        JsonObject script = file["script"] as JsonObject ?? [];
        var levels = new JsonArray();
        if (script.ContainsKey("steps"))
        {
            levels.Add("operation");
        }

        levels.Add("tool");
        levels.Add("mcp");
        script["turns"] = new JsonArray(new JsonObject { ["response"] = new JsonObject { ["text"] = "-" } });
        file["levels"] = levels;
        file["script"] = script;

        // The checks stay last, as in the other files.
        if (file["checks"] is { } checks)
        {
            _ = file.Remove("checks");
            file["checks"] = checks;
        }

        return file;
    }

    private static bool TryRead(IReadOnlyList<string> arguments, out string scenario, out string client, out string target, out int maxRequests)
    {
        (scenario, client, target, maxRequests) = (string.Empty, string.Empty, string.Empty, DefaultMaxRequests);
        for (int i = 0; i < arguments.Count; i++)
        {
            string? value = i + 1 < arguments.Count ? arguments[i + 1] : null;
            switch (arguments[i])
            {
                case "--client" when value is not null:
                    client = value;
                    i++;
                    break;
                case "--out" when value is not null:
                    target = value;
                    i++;
                    break;
                case "--max-requests" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out maxRequests) && maxRequests > 0:
                    i++;
                    break;
                case var path when scenario.Length == 0 && !path.StartsWith('-'):
                    scenario = path;
                    break;
                default:
                    return false;
            }
        }

        return scenario.Length > 0 && client.Length > 0 && target.Length > 0;
    }

    private static IChatClient CreateClient(string path)
    {
        path = Path.GetFullPath(path);
        var resolver = new AssemblyDependencyResolver(path);
        AssemblyLoadContext.Default.Resolving += (context, name) => resolver.ResolveAssemblyToPath(name) is { } file ? context.LoadFromAssemblyPath(file) : null;
        Type[] clients =
        [
            .. AssemblyLoadContext.Default.LoadFromAssemblyPath(path).GetExportedTypes()
                .Where(static type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IChatClient)) && type.GetConstructor(Type.EmptyTypes) is not null),
        ];
        if (clients.Length != 1)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture, $"{path} has {clients.Length} public classes that implement IChatClient and have a constructor without parameters. It needs exactly one."));
        }

        try
        {
            return (IChatClient)Activator.CreateInstance(clients[0])!;
        }
        catch (TargetInvocationException exception)
        {
            throw new InvalidOperationException("The client could not be made: " + (exception.InnerException ?? exception).Message, exception);
        }
    }

    /// <summary>Hands the requests on to the model and keeps, for each, what a script expects of the request and what it answers.</summary>
    private sealed class Recorder(IChatClient model) : DelegatingChatClient(model)
    {
        private int _calls;

        internal JsonArray Turns { get; } = [];

        internal PresentationSession? Session { get; set; }

        public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            ChatMessage[] request = [.. messages];
            ChatResponse response = await base.GetResponseAsync(request, options, cancellationToken).ConfigureAwait(false);
            var calls = new JsonArray();
            var tools = new SortedSet<string>(StringComparer.Ordinal);
            foreach (FunctionCallContent call in response.Messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>())
            {
                _ = tools.Add(call.Name);
                calls.Add(new JsonObject
                {
                    ["type"] = "functionCall",
                    ["callId"] = "c" + (++_calls).ToString(CultureInfo.InvariantCulture),
                    ["name"] = call.Name,
                    ["arguments"] = Arguments(call),
                });
            }

            var expected = new JsonObject { ["roles"] = new JsonArray([.. request.Select(static message => JsonValue.Create(message.Role.Value))]) };
            if (tools.Count > 0)
            {
                expected["toolsInclude"] = new JsonArray([.. tools.Select(static tool => JsonValue.Create(tool))]);
            }

            // What a model says beside its calls says nothing about the deck, and no check may depend on it (FR-TST-413).
            Turns.Add(new JsonObject
            {
                ["request"] = expected,
                ["response"] = calls.Count == 0
                    ? new JsonObject { ["text"] = "Done." }
                    : new JsonObject { ["messages"] = new JsonArray(new JsonObject { ["role"] = "assistant", ["contents"] = calls }) },
            });

            // One message, as in the script: the roles of the next request are those that a replay has.
            return calls.Count == 0 || response.Messages.Count == 1 ? response : new ChatResponse(new ChatMessage(ChatRole.Assistant, [.. response.Messages.SelectMany(static message => message.Contents)]));
        }

        // The handle of a deck is another one in each run. A tool takes the only deck when it gets none.
        private JsonObject Arguments(FunctionCallContent call)
        {
            JsonObject arguments = call.Arguments is null ? [] : JsonSerializer.SerializeToNode(call.Arguments, AIJsonUtilities.DefaultOptions)!.AsObject();
            if (arguments["deck"] is not null)
            {
                if (Session!.GetDecks().Count > 1)
                {
                    throw new InvalidOperationException("The model used several decks. Their handles are others in each run, so no script can repeat the call of " + call.Name + ".");
                }

                _ = arguments.Remove("deck");
            }

            return arguments;
        }
    }
}
