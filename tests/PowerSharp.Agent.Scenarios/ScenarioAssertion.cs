// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agent.Scenarios;

/// <summary>
/// Finds a value in the JSON of a step result: <c>ref</c> goes to the element with that ref wherever it is, <c>at</c> is a JSON Pointer from there, <c>where</c> keeps the items of
/// an array that have the given members, and <c>get</c> is a JSON Pointer into the one item that is left.
/// </summary>
internal static class ScenarioSelector
{
    internal static readonly string[] Members = ["ref", "at", "where", "get"];

    /// <summary>Finds the value.</summary>
    /// <param name="result">The result of the step.</param>
    /// <param name="selector">The members <c>ref</c>, <c>at</c>, <c>where</c> and <c>get</c>.</param>
    /// <param name="pointer">Where the selector is in the scenario.</param>
    /// <param name="value">The value, which can be the JSON null.</param>
    /// <param name="problem">Why there is no value.</param>
    /// <returns>Whether there is a value.</returns>
    internal static bool TryFind(JsonNode? result, JsonObject selector, string pointer, out JsonNode? value, out string? problem)
    {
        value = result;
        problem = null;
        if (selector["ref"] is { } reference)
        {
            string text = ScenarioJson.Text(reference, pointer + "/ref");
            value = FindRef(result, text);
            if (value is null)
            {
                problem = "The result has no element with the ref " + text + ".";
                return false;
            }
        }

        if (selector["at"] is { } at && !TryFollow(ref value, at.GetValue<string>(), pointer + "/at", out problem))
        {
            return false;
        }

        if (selector["where"] is { } where)
        {
            JsonObject members = ScenarioJson.Object(where, pointer + "/where");
            if (value is not JsonArray items)
            {
                problem = "where needs an array, but the value is " + ScenarioJson.Write(value);
                return false;
            }

            value = new JsonArray([.. items.Where(item => Matches(members, item)).Select(static item => item?.DeepClone())]);
        }

        if (selector["get"] is { } get)
        {
            if (value is not JsonArray { Count: 1 } single)
            {
                problem = "get needs exactly one item, but there are " + ((value as JsonArray)?.Count ?? 0).ToString(CultureInfo.InvariantCulture) + ".";
                return false;
            }

            value = single[0];
            return TryFollow(ref value, get.GetValue<string>(), pointer + "/get", out problem);
        }

        return true;
    }

    /// <summary>Whether a value has what is expected: an object needs the given members and may have more, everything else must be equal.</summary>
    internal static bool Matches(JsonNode? expected, JsonNode? found)
    {
        return expected is JsonObject members
            ? found is JsonObject other && members.All(member => other.TryGetPropertyValue(member.Key, out JsonNode? value) && Matches(member.Value, value))
            : JsonNode.DeepEquals(expected, found);
    }

    private static bool TryFollow(ref JsonNode? value, string path, string pointer, out string? problem)
    {
        problem = null;
        if (path.Length == 0)
        {
            return true;
        }

        if (path[0] != '/')
        {
            throw new ScenarioFormatException(pointer, "A JSON Pointer starts with '/'.");
        }

        string walked = string.Empty;
        foreach (string raw in path[1..].Split('/'))
        {
            string step = raw.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (value is JsonObject members && members.TryGetPropertyValue(step, out JsonNode? member))
            {
                value = member;
            }
            else if (value is JsonArray items && int.TryParse(step, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < items.Count)
            {
                value = items[index];
            }
            else
            {
                string has = value switch
                {
                    JsonObject o => "an object with " + string.Join(", ", o.Select(static entry => entry.Key)),
                    JsonArray a => "an array of " + a.Count.ToString(CultureInfo.InvariantCulture),
                    _ => ScenarioJson.Write(value),
                };
                problem = "There is no '" + step + "' at " + (walked.Length == 0 ? "the start" : walked) + ", which is " + has + ".";
                return false;
            }

            walked += "/" + raw;
        }

        return true;
    }

    private static JsonNode? FindRef(JsonNode? node, string reference)
    {
        switch (node)
        {
            case JsonObject members:
                if (members["ref"] is JsonValue value && value.GetValueKind() == JsonValueKind.String && value.GetValue<string>() == reference)
                {
                    return members;
                }

                return members.Select(member => FindRef(member.Value, reference)).FirstOrDefault(static found => found is not null);
            case JsonArray items:
                return items.Select(item => FindRef(item, reference)).FirstOrDefault(static found => found is not null);
            default:
                return null;
        }
    }
}

/// <summary>One condition about the result of a step: a place (<see cref="ScenarioSelector"/>) and one of the tests <c>equals</c>, <c>contains</c>, <c>exists</c>, <c>count</c>, <c>atLeast</c> and <c>atMost</c>.</summary>
public sealed class ScenarioAssertion
{
    private static readonly string[] s_tests = ["equals", "contains", "exists", "count", "atLeast", "atMost"];

    private readonly JsonObject _source;
    private readonly string _pointer;
    private readonly string _test;

    private ScenarioAssertion(JsonObject source, string pointer, string test)
    {
        _source = source;
        _pointer = pointer;
        _test = test;
    }

    internal static ScenarioAssertion Read(JsonNode? node, string pointer)
    {
        JsonObject source = ScenarioJson.Object(node, pointer);
        ScenarioJson.OnlyMembers(source, pointer, [.. ScenarioSelector.Members, .. s_tests]);
        string[] tests = [.. s_tests.Where(source.ContainsKey)];
        return tests.Length == 1 ? new ScenarioAssertion(source, pointer, tests[0]) : throw new ScenarioFormatException(pointer, "An assertion has exactly one of " + string.Join(", ", s_tests) + ".");
    }

    /// <summary>Checks the condition.</summary>
    /// <param name="result">The result of the step.</param>
    /// <param name="substitute">Puts the bound names into the assertion.</param>
    /// <returns><see langword="null"/> when it holds, or the message and the difference.</returns>
    internal (string Message, string Diff)? Check(JsonNode? result, Func<JsonNode?, string, JsonNode?> substitute)
    {
        JsonObject source = ScenarioJson.Object(substitute(_source, _pointer), _pointer);
        bool found = ScenarioSelector.TryFind(result, source, _pointer, out JsonNode? value, out string? problem);
        JsonNode? expected = source[_test];
        if (_test == "exists")
        {
            // A filter that keeps nothing found nothing.
            bool exists = found && !(source.ContainsKey("where") && !source.ContainsKey("get") && value is JsonArray { Count: 0 });
            return exists == ScenarioJson.Flag(expected, _pointer + "/exists")
                ? null
                : Failure(exists ? "The value is there, but must not be." : problem ?? "No item has the given members.", exists ? value : null, null);
        }

        if (!found)
        {
            return Failure(problem!, null, expected);
        }

        switch (_test)
        {
            case "equals":
                return JsonNode.DeepEquals(expected, value) ? null : Failure("The value differs.", value, expected);
            case "contains":
                bool contains = value is JsonArray items
                    ? items.Any(item => ScenarioSelector.Matches(expected, item))
                    : value?.GetValueKind() == JsonValueKind.String
                        ? value.GetValue<string>().Contains(ScenarioJson.Text(expected, _pointer + "/contains"), StringComparison.Ordinal)
                        : value is JsonObject && ScenarioSelector.Matches(expected, value);
                return contains ? null : Failure("The value does not contain what is expected.", value, expected);
            case "count":
                int count = (value as JsonArray)?.Count ?? -1;
                return count == ScenarioJson.Integer(expected, _pointer + "/count")
                    ? null
                    : Failure(count < 0 ? "count needs an array." : "There are " + count.ToString(CultureInfo.InvariantCulture) + " items.", value, expected);
            default:
                double limit = Number(expected) ?? throw new ScenarioFormatException(_pointer + "/" + _test, "A number is needed.");
                return Number(value) is { } number && (_test == "atLeast" ? number >= limit : number <= limit) ? null : Failure("The value is out of the limit.", value, expected);
        }
    }

    private static double? Number(JsonNode? node)
    {
        return node?.GetValueKind() == JsonValueKind.Number ? double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture) : null;
    }

    private (string Message, string Diff) Failure(string message, JsonNode? found, JsonNode? expected)
    {
        return (_pointer + " " + _source.ToJsonString(ScenarioJson.Compact) + ": " + message, UnifiedDiff.Create(ScenarioJson.Write(expected), ScenarioJson.Write(found), "expected (" + _test + ")", "found"));
    }
}
