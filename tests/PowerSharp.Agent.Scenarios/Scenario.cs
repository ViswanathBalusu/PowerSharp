// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Agent.Scenarios;

/// <summary>A scenario file that does not follow <c>ScenarioFormat.md</c>: a defect of the script, never of the library.</summary>
public sealed class ScenarioFormatException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="place">The JSON Pointer of the place in the scenario.</param>
    /// <param name="message">What is wrong there.</param>
    public ScenarioFormatException(string place, string message)
        : base((place.Length == 0 ? "/" : place) + ": " + message)
    {
    }
}

/// <summary>What a step does.</summary>
public enum ScenarioStepKind
{
    /// <summary>Makes the starting deck; the member <c>start</c>, never an entry of <c>steps</c>.</summary>
    Start,

    /// <summary>Reads the deck as a <c>DeckView</c>.</summary>
    Describe,

    /// <summary>Applies a batch of operations.</summary>
    Apply,

    /// <summary>Builds a new deck from an outline, which takes the place of the deck so far.</summary>
    Build,

    /// <summary>Checks the deck with the lint rules.</summary>
    Lint,

    /// <summary>Applies the suggested operations of a lint rule and checks that its findings clear.</summary>
    Fix,

    /// <summary>Renders a slide for a vision model.</summary>
    Render,

    /// <summary>Names the current state.</summary>
    Checkpoint,

    /// <summary>Undoes one batch, or all of them back to a checkpoint.</summary>
    Undo,

    /// <summary>Redoes the batch that was undone last.</summary>
    Redo,

    /// <summary>Saves the deck and loads it again.</summary>
    Reopen,
}

/// <summary>One step of a scenario: what to do, and what must hold for its result.</summary>
/// <param name="Index">The position in <c>steps</c>, or -1 for the start.</param>
/// <param name="Kind">What the step does.</param>
/// <param name="Note">What the step is for, or <see langword="null"/>.</param>
/// <param name="Body">The members of the step as the file has them.</param>
/// <param name="Expect">The assertions about the result, in order.</param>
/// <param name="Bind">Names and the places of the result that they take their value from, for later steps.</param>
public sealed record ScenarioStep(
    int Index,
    ScenarioStepKind Kind,
    string? Note,
    JsonObject Body,
    IReadOnlyList<ScenarioAssertion> Expect,
    IReadOnlyList<KeyValuePair<string, JsonObject>> Bind)
{
    /// <summary>Gets the JSON Pointer of the step in its file.</summary>
    public string Place => Index < 0 ? "/start" : "/steps/" + Index.ToString(CultureInfo.InvariantCulture);

    /// <summary>Returns the name of the step in a report, for example <c>step 3 (apply, Shorten the title)</c>.</summary>
    /// <returns>The name.</returns>
    public override string ToString()
    {
        string kind = Kind.ToString().ToLowerInvariant();
        string note = Note is null ? string.Empty : ", " + Note;
        return Index < 0 ? "start" : "step " + (Index + 1).ToString(CultureInfo.InvariantCulture) + " (" + kind + note + ")";
    }
}

/// <summary>A scripted agent task (TR-AIX-005): a starting deck and the steps an agent takes. <c>ScenarioFormat.md</c> describes the file.</summary>
public sealed class Scenario
{
    /// <summary>The version of the format that this code reads.</summary>
    public const int SchemaVersion = 1;

    private static readonly string[] s_common = ["do", "note", "expect", "bind"];

    // The members of each step beside the common ones. An unknown member is an error, so that a misspelt assertion cannot pass.
    private static readonly Dictionary<ScenarioStepKind, string[]> s_members = new()
    {
        [ScenarioStepKind.Start] = ["empty", "outline", "deck"],
        [ScenarioStepKind.Describe] = ["detail", "scope", "includeHidden", "maxTokens"],
        [ScenarioStepKind.Apply] = ["ops", "atomic", "dryRun", "ifMatchVersion", "lint", "status"],
        [ScenarioStepKind.Build] = ["outline"],
        [ScenarioStepKind.Lint] = ["rules", "scope", "thresholds", "targetFormats"],
        [ScenarioStepKind.Fix] = ["rule", "scope", "thresholds", "targetFormats", "rounds", "brandKit"],
        [ScenarioStepKind.Render] = ["slide", "marks", "crop", "keepAs", "compareTo"],
        [ScenarioStepKind.Checkpoint] = ["name"],
        [ScenarioStepKind.Undo] = ["to"],
        [ScenarioStepKind.Redo] = [],
        [ScenarioStepKind.Reopen] = [],
    };

    private Scenario(string id, string goal, ScenarioStep start, ScenarioStep[] steps)
    {
        Id = id;
        Goal = goal;
        Start = start;
        Steps = steps;
    }

    /// <summary>Gets the ID: the path below <c>Scenarios</c> without the extension.</summary>
    public string Id { get; }

    /// <summary>Gets the task in words, as a user would give it to an agent.</summary>
    public string Goal { get; }

    /// <summary>Gets the step that makes the starting deck.</summary>
    public ScenarioStep Start { get; }

    /// <summary>Gets the steps after it.</summary>
    public IReadOnlyList<ScenarioStep> Steps { get; }

    /// <summary>Reads a scenario.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The scenario.</returns>
    /// <exception cref="ScenarioFormatException">The text is not a scenario.</exception>
    public static Scenario Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException exception)
        {
            throw new ScenarioFormatException(string.Empty, "Not valid JSON: " + exception.Message);
        }

        JsonObject scenario = ScenarioJson.Object(root, string.Empty);
        ScenarioJson.OnlyMembers(scenario, string.Empty, ["schemaVersion", "id", "goal", "start", "steps"]);
        if (scenario["schemaVersion"] is not JsonValue version || !version.TryGetValue(out int number) || number != SchemaVersion)
        {
            throw new ScenarioFormatException("/schemaVersion", "This runner reads version 1.");
        }

        JsonArray entries = ScenarioJson.Array(scenario["steps"], "/steps");
        if (entries.Count == 0)
        {
            throw new ScenarioFormatException("/steps", "A scenario has at least one step.");
        }

        ScenarioStep start = ReadStep(ScenarioJson.Object(scenario["start"], "/start"), -1);
        var steps = new ScenarioStep[entries.Count];
        for (int i = 0; i < steps.Length; i++)
        {
            steps[i] = ReadStep(ScenarioJson.Object(entries[i], "/steps/" + i.ToString(CultureInfo.InvariantCulture)), i);
        }

        return new Scenario(ScenarioJson.Text(scenario["id"], "/id"), ScenarioJson.Text(scenario["goal"], "/goal"), start, steps);
    }

    private static ScenarioStep ReadStep(JsonObject body, int index)
    {
        string pointer = index < 0 ? "/start" : "/steps/" + index.ToString(CultureInfo.InvariantCulture);
        ScenarioStepKind kind = ScenarioStepKind.Start;
        if (index >= 0)
        {
            string name = ScenarioJson.Text(body["do"], pointer + "/do");
            if (!s_members.Keys.Any(known => known != ScenarioStepKind.Start && Name(known) == name))
            {
                throw new ScenarioFormatException(
                    pointer + "/do", "There is no step '" + name + "'; use one of " + string.Join(", ", s_members.Keys.Where(static known => known != ScenarioStepKind.Start).Select(Name)) + ".");
            }

            kind = s_members.Keys.First(known => Name(known) == name);
        }

        ScenarioJson.OnlyMembers(body, pointer, [.. s_members[kind], .. s_common.Where(member => index >= 0 || member != "do")]);
        var expect = new List<ScenarioAssertion>();
        if (body["expect"] is { } assertions)
        {
            int i = 0;
            foreach (JsonNode? item in ScenarioJson.Array(assertions, pointer + "/expect"))
            {
                expect.Add(ScenarioAssertion.Read(item, pointer + "/expect/" + i.ToString(CultureInfo.InvariantCulture)));
                i++;
            }
        }

        var bind = new List<KeyValuePair<string, JsonObject>>();
        if (body["bind"] is { } names)
        {
            foreach ((string name, JsonNode? place) in ScenarioJson.Object(names, pointer + "/bind"))
            {
                JsonObject selector = ScenarioJson.Object(place, pointer + "/bind/" + name);
                ScenarioJson.OnlyMembers(selector, pointer + "/bind/" + name, ScenarioSelector.Members);
                bind.Add(new(name, selector));
            }
        }

        return new ScenarioStep(index, kind, body["note"] is { } note ? ScenarioJson.Text(note, pointer + "/note") : null, body, expect, bind);

        static string Name(ScenarioStepKind kind)
        {
            return kind.ToString().ToLowerInvariant();
        }
    }
}

/// <summary>Reads the parts of a scenario, with the place of what is wrong.</summary>
internal static class ScenarioJson
{
    internal static JsonSerializerOptions Indented { get; } = new() { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static JsonSerializerOptions Compact { get; } = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static JsonObject Object(JsonNode? node, string pointer)
    {
        return node as JsonObject ?? throw new ScenarioFormatException(pointer, "An object is needed.");
    }

    internal static JsonArray Array(JsonNode? node, string pointer)
    {
        return node as JsonArray ?? throw new ScenarioFormatException(pointer, "An array is needed.");
    }

    internal static string Text(JsonNode? node, string pointer)
    {
        return node is JsonValue value && value.TryGetValue(out string? text) && text.Length > 0 ? text : throw new ScenarioFormatException(pointer, "A text that is not empty is needed.");
    }

    internal static int Integer(JsonNode? node, string pointer)
    {
        return node is JsonValue value && value.TryGetValue(out int number) ? number : throw new ScenarioFormatException(pointer, "An integer is needed.");
    }

    internal static bool Flag(JsonNode? node, string pointer)
    {
        return node is JsonValue value && value.TryGetValue(out bool flag) ? flag : throw new ScenarioFormatException(pointer, "true or false is needed.");
    }

    internal static void OnlyMembers(JsonObject value, string pointer, IReadOnlyCollection<string> allowed)
    {
        foreach ((string name, _) in value)
        {
            if (!allowed.Contains(name))
            {
                throw new ScenarioFormatException(pointer + "/" + name, "The member is not known here; use one of " + string.Join(", ", allowed) + ".");
            }
        }
    }

    internal static string Write(JsonNode? node)
    {
        return node is null ? "null" : node.ToJsonString(Indented);
    }
}
