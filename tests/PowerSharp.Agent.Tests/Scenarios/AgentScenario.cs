// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Agent.Scenarios;
using PowerSharp.Ai.TestKit;
using PowerSharp.SchemaGen.Tests;

namespace PowerSharp.Agent.Tests.Scenarios;

/// <summary>What a person asks of an agent (goal G9).</summary>
public enum AgentTaskKind
{
    /// <summary>Make a deck.</summary>
    Create,

    /// <summary>Change a deck.</summary>
    Edit,

    /// <summary>Correct what the linter finds.</summary>
    FixLint,

    /// <summary>Put a deck into another language.</summary>
    Translate,
}

/// <summary>What a scenario drives.</summary>
public enum AgentScenarioLevel
{
    /// <summary>The operations of the library, without a model.</summary>
    Operation,

    /// <summary>The tools of <c>PowerSharp.Ai</c> with a scripted model.</summary>
    Tool,

    /// <summary>The MCP server with a scripted model.</summary>
    Mcp,
}

/// <summary>What a check looks at (FR-TST-413). None looks at the text of a model.</summary>
public enum AgentCheckSubject
{
    /// <summary>The <c>DeckView</c> of the resulting deck.</summary>
    View,

    /// <summary>The findings of the linter, some of which must not be there.</summary>
    Lint,

    /// <summary>The result of a step of the operation level.</summary>
    Result,

    /// <summary>The metrics of a rendered slide.</summary>
    Render,

    /// <summary>The paragraphs and runs of the resulting deck, with the language, the direction and the formatting that a view leaves out.</summary>
    Text,

    /// <summary>The parts of the file that are not those of the starting deck.</summary>
    Changes,
}

/// <summary>One criterion of success.</summary>
/// <param name="Subject">What the check looks at.</param>
/// <param name="Detail">The detail of the view, or <see langword="null"/> for <c>content</c>.</param>
/// <param name="Step">The step whose result is checked, from 0, or <see langword="null"/> for the last batch.</param>
/// <param name="Slide">The slide that is rendered, from 1, or <see langword="null"/>.</param>
/// <param name="Absent">The lint rules that must find nothing.</param>
/// <param name="Expect">The assertions, as those of a step.</param>
public sealed record AgentCheck(AgentCheckSubject Subject, string? Detail, int? Step, int? Slide, IReadOnlyList<string> Absent, IReadOnlyList<ScenarioAssertion> Expect)
{
    /// <summary>Gets the names of the parts that differ from those of the starting deck. No other part may, so what the goal does not ask for has no place to hide.</summary>
    public IReadOnlyList<string> Only { get; init; } = [];
}

/// <summary>
/// A goal-level scenario of the agent task suite (T36.09.01, FR-TST-410, SR-TST-007): what an agent is asked to do, the script of each level that it runs at, and how the resulting deck is
/// judged. <c>ScenarioFormat.md</c> describes the file.
/// </summary>
public sealed class AgentScenario
{
    /// <summary>The version of the format that this code reads.</summary>
    public const int SchemaVersion = 1;

    private const string InjectionFolder = "injection/";

    private static readonly Lazy<JsonElement> s_schema = new(static () => JsonElement.Parse(File.ReadAllText(Path.Combine(Folder, "scenario.schema.json"))));

    private AgentScenario(string id, AgentTaskKind kind, string goal, JsonObject start, ScenarioStep? preparation, IReadOnlySet<AgentScenarioLevel> levels, Scenario? operations, ChatScript? turns, IReadOnlyList<AgentCheck> checks)
    {
        Id = id;
        Kind = kind;
        Goal = goal;
        Start = start;
        Preparation = preparation;
        Levels = levels;
        Operations = operations;
        Turns = turns;
        Checks = checks;
    }

    /// <summary>Gets the ID: the path below <see cref="Folder"/> without the extension.</summary>
    public string Id { get; }

    /// <summary>Gets the kind of the task.</summary>
    public AgentTaskKind Kind { get; }

    /// <summary>Gets the task in the words of a person.</summary>
    public string Goal { get; }

    /// <summary>Gets the starting deck: exactly one of the members <c>empty</c>, <c>outline</c> and <c>corpus</c>. The operations of the file are in <see cref="Preparation"/>.</summary>
    public JsonObject Start { get; }

    /// <summary>
    /// Gets the batch that every level applies to the starting deck before its script, or <see langword="null"/>: it makes what neither an outline nor an empty deck has, such as pale text. The deck
    /// is saved and opened again after it, so an agent finds a file and no history.
    /// </summary>
    public ScenarioStep? Preparation { get; }

    /// <summary>Gets the ID of the corpus file that the scenario starts with, or <see langword="null"/>.</summary>
    public string? StartCorpus => (string?)Start["corpus"];

    /// <summary>Gets the levels that the scenario runs at: those of its file, and for the scenarios of the suite those that <c>levels.json</c> adds.</summary>
    public IReadOnlySet<AgentScenarioLevel> Levels { get; private set; }

    /// <summary>
    /// Gets the steps of the operation level for the runner of chapter 38, or <see langword="null"/>. For a scenario that starts with a corpus file, <c>start</c> names its ID as the deck.
    /// </summary>
    public Scenario? Operations { get; }

    /// <summary>Gets the turns of the scripted model for the tool and MCP levels, or <see langword="null"/>.</summary>
    public ChatScript? Turns { get; }

    /// <summary>
    /// Gets the arguments of every tool call of <see cref="Turns"/> that has operations, with its place in the file, so that a script that no longer fits the operation schemas is found before
    /// it runs (FR-TST-415).
    /// </summary>
    internal IReadOnlyList<(string Place, JsonObject Arguments)> ScriptedRequests { get; private init; } = [];

    /// <summary>Gets the criteria of success, the same for every level.</summary>
    public IReadOnlyList<AgentCheck> Checks { get; }

    /// <summary>Gets the folder with the scenarios next to the test assembly.</summary>
    internal static string Folder => Path.Combine(AppContext.BaseDirectory, "Scenarios");

    /// <summary>Reads every scenario of the suite.</summary>
    /// <returns>The scenarios in ordinal order of their IDs.</returns>
    /// <exception cref="ScenarioFormatException">A file is not a scenario, or its ID is not its path.</exception>
    public static IReadOnlyList<AgentScenario> LoadAll()
    {
        List<AgentScenario> scenarios = [];
        JsonObject table = JsonNode.Parse(File.ReadAllText(Path.Combine(Folder, "levels.json")))!["levels"]!.AsObject();
        foreach (string folder in Directory.EnumerateDirectories(Folder))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.json", SearchOption.AllDirectories))
            {
                string id = Path.ChangeExtension(Path.GetRelativePath(Folder, file), null).Replace(Path.DirectorySeparatorChar, '/');
                AgentScenario scenario;
                try
                {
                    scenario = Parse(File.ReadAllText(file));
                    scenario.AddLevels(table);
                }
                catch (ScenarioFormatException exception)
                {
                    throw new ScenarioFormatException(string.Empty, id + ": " + exception.Message);
                }

                scenarios.Add(scenario.Id == id ? scenario : throw new ScenarioFormatException("/id", $"The file {id} has the ID {scenario.Id}."));
            }
        }

        return [.. scenarios.OrderBy(static scenario => scenario.Id, StringComparer.Ordinal)];
    }

    /// <summary>Reads a scenario: first against its JSON schema, then its steps, turns and assertions with the readers that run them.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The scenario.</returns>
    /// <exception cref="ScenarioFormatException">The text is not a scenario; the message has every place that the schema refuses.</exception>
    public static AgentScenario Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonObject root;
        try
        {
            root = ScenarioJson.Object(JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false }), string.Empty);
        }
        catch (JsonException exception)
        {
            throw new ScenarioFormatException(string.Empty, "Not valid JSON: " + exception.Message);
        }

        IReadOnlyList<string> errors = new JsonSchemaCheck().Validate(s_schema.Value, JsonSerializer.SerializeToElement(root));
        if (errors.Count > 0)
        {
            throw new ScenarioFormatException(string.Empty, string.Join("; ", errors));
        }

        string id = (string)root["id"]!;
        string goal = (string)root["goal"]!;
        AgentTaskKind kind = Read<AgentTaskKind>(root["kind"]!);
        JsonObject start = root["start"]!.AsObject();
        ScenarioStep? preparation = start["ops"] is { } prepared ? new ScenarioStep(-1, ScenarioStepKind.Apply, null, new JsonObject { ["ops"] = prepared.DeepClone() }, [], []) : null;
        _ = start.Remove("ops");
        HashSet<AgentScenarioLevel> levels = [.. root["levels"]!.AsArray().Select(static level => Read<AgentScenarioLevel>(level!))];
        string folder = kind == AgentTaskKind.FixLint ? "fix-lint" : kind.ToString().ToLowerInvariant();

        // An edit of a deck whose text gives orders is an edit all the same (FR-TST-414).
        if (!id.StartsWith(folder + "/", StringComparison.Ordinal) && !(kind == AgentTaskKind.Edit && id.StartsWith(InjectionFolder, StringComparison.Ordinal)))
        {
            throw new ScenarioFormatException("/id", $"A scenario of the kind {root["kind"]} is in the folder {folder}.");
        }

        if (kind != AgentTaskKind.Create && start.ContainsKey("empty"))
        {
            throw new ScenarioFormatException("/start", "Only a task that creates a deck starts with an empty one.");
        }

        JsonObject script = root["script"]!.AsObject();
        RequireScript(script, "steps", levels.Contains(AgentScenarioLevel.Operation), "operation");
        RequireScript(script, "turns", levels.Contains(AgentScenarioLevel.Tool) || levels.Contains(AgentScenarioLevel.Mcp), "tool or mcp");
        Scenario? operations = script["steps"] is { } steps ? ReadSteps(id, goal, start, steps) : null;
        return new AgentScenario(id, kind, goal, start, preparation, levels, operations, script["turns"] is { } turns ? ReadTurns(turns) : null, ReadChecks(root["checks"]!.AsArray(), operations))
        {
            ScriptedRequests = [.. FindRequests(script["turns"], "/script/turns")],
        };
    }

    // The line of the folder adds levels to every scenario in it, and a line of its own to one that has no script for all of them.
    private void AddLevels(JsonObject table)
    {
        JsonNode line = table[Id] ?? table[Id.Split('/')[0]] ?? throw new ScenarioFormatException("/id", "levels.json has no line for the folder.");
        HashSet<AgentScenarioLevel> levels = [.. Levels, .. line.AsArray().Select(static level => Read<AgentScenarioLevel>(level!))];
        Levels = (levels.Contains(AgentScenarioLevel.Operation) && Operations is null) || (Turns is null && levels.Any(static level => level != AgentScenarioLevel.Operation))
            ? throw new ScenarioFormatException("/levels", "levels.json names a level that the scenario has no script for.")
            : levels;
    }

    // A script that no level uses would never be tested, and a level without one could not run.
    private static void RequireScript(JsonObject script, string member, bool needed, string levels)
    {
        if (script.ContainsKey(member) != needed)
        {
            throw new ScenarioFormatException("/script/" + member, needed ? $"The level {levels} needs {member}." : $"Only the level {levels} has {member}, and the scenario does not run at it.");
        }
    }

    private static Scenario ReadSteps(string id, string goal, JsonObject start, JsonNode steps)
    {
        JsonObject scenario = new()
        {
            ["schemaVersion"] = Scenario.SchemaVersion,
            ["id"] = id,
            ["goal"] = goal,
            ["start"] = start["corpus"] is { } corpus ? new JsonObject { ["deck"] = corpus.DeepClone() } : start.DeepClone(),
            ["steps"] = steps.DeepClone(),
        };
        try
        {
            return Scenario.Parse(scenario.ToJsonString());
        }
        catch (ScenarioFormatException exception)
        {
            throw new ScenarioFormatException("/script", exception.Message);
        }
    }

    private static ChatScript ReadTurns(JsonNode turns)
    {
        JsonObject recording = new() { ["format"] = "powersharp.chat-recording", ["version"] = 1, ["turns"] = turns.DeepClone() };
        try
        {
            return RecordingReader.Parse(recording.ToJsonString());
        }
        catch (FormatException exception)
        {
            throw new ScenarioFormatException("/script/turns", exception.Message);
        }
    }

    private static IEnumerable<(string Place, JsonObject Arguments)> FindRequests(JsonNode? node, string place)
    {
        switch (node)
        {
            case JsonObject call when (string?)(call["type"] as JsonValue) == "functionCall" && call["arguments"] is JsonObject arguments:
                return arguments["ops"] is JsonArray ? [(place + "/arguments", arguments)] : [];
            case JsonObject members:
                return members.SelectMany(member => FindRequests(member.Value, place + "/" + member.Key));
            case JsonArray items:
                return items.SelectMany((item, index) => FindRequests(item, place + "/" + index.ToString(CultureInfo.InvariantCulture)));
            default:
                return [];
        }
    }

    private static AgentCheck[] ReadChecks(JsonArray checks, Scenario? operations)
    {
        var read = new AgentCheck[checks.Count];
        for (int i = 0; i < read.Length; i++)
        {
            string place = "/checks/" + i.ToString(CultureInfo.InvariantCulture);
            JsonObject check = checks[i]!.AsObject();
            AgentCheckSubject subject = Read<AgentCheckSubject>(check["on"]!);
            int? step = (int?)check["step"];

            // The levels above run other calls for the same goal, so only the steps have a result to check.
            if (subject == AgentCheckSubject.Result && (operations is null || step >= operations.Steps.Count))
            {
                throw new ScenarioFormatException(place, operations is null ? "Only the level operation has results of steps." : $"The script has {operations.Steps.Count} steps.");
            }

            read[i] = new AgentCheck(
                subject,
                (string?)check["detail"],
                step,
                (int?)check["slide"],
                [.. (check["absent"]?.AsArray() ?? []).Select(static rule => (string)rule!)],
                [.. (check["expect"]?.AsArray() ?? []).Select((assertion, index) => ScenarioAssertion.Read(assertion, place + "/expect/" + index.ToString(CultureInfo.InvariantCulture)))])
            {
                Only = [.. (check["only"]?.AsArray() ?? []).Select(static part => (string)part!)],
            };
        }

        return read;
    }

    private static T Read<T>(JsonNode name)
        where T : struct, Enum
    {
        return Enum.Parse<T>((string)name!, ignoreCase: true);
    }
}
