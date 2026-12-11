// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;

namespace PowerSharp.Testing.Tests.Reporting;

/// <summary>
/// A hand-written check of the parts of the SARIF 2.1.0 JSON schema (OASIS sarif-schema-2.1.0.json, errata 01) that
/// the harness logs use: the required properties, the types, the enumerations and minimums, and
/// <c>additionalProperties: false</c> of each object (the schema allows only the listed properties, plus
/// <c>properties</c> bags that are free-form). The schema file itself is not downloaded; tests must not need the network.
/// </summary>
internal static class SarifSchemaChecker
{
    private static readonly string[] s_levels = ["none", "note", "warning", "error"];

    /// <summary>Checks a log and returns the violations (an empty list when it is valid).</summary>
    public static List<string> Check(string json)
    {
        List<string> errors = [];
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        Object(root, "#", ["$schema", "version", "runs", "inlineExternalProperties", "properties"], ["version", "runs"], errors);
        if (root.ValueKind != JsonValueKind.Object)
        {
            return errors;
        }

        if (root.TryGetProperty("version", out JsonElement version) && !(version.ValueKind == JsonValueKind.String && version.GetString() == "2.1.0"))
        {
            errors.Add("#/version: must be the constant \"2.1.0\".");
        }

        if (root.TryGetProperty("$schema", out JsonElement schema))
        {
            Uri(schema, "#/$schema", errors);
        }

        if (Array(root, "runs", "#", errors) is { } runs)
        {
            int i = 0;
            foreach (JsonElement run in runs.EnumerateArray())
            {
                CheckRun(run, $"#/runs/{i++}", errors);
            }
        }

        return errors;
    }

    private static void CheckRun(JsonElement run, string path, List<string> errors)
    {
        if (!Object(run, path, ["tool", "invocations", "results", "artifacts", "properties", "automationDetails", "language", "originalUriBaseIds", "logicalLocations", "taxonomies", "columnKind"], ["tool"], errors))
        {
            return;
        }

        JsonElement tool = run.GetProperty("tool");
        if (Object(tool, path + "/tool", ["driver", "extensions", "properties"], ["driver"], errors))
        {
            JsonElement driver = tool.GetProperty("driver");
            if (Object(driver, path + "/tool/driver", ["name", "version", "semanticVersion", "informationUri", "rules", "properties", "fullName", "organization", "product", "shortDescription", "fullDescription", "guid", "notifications", "taxa", "language"], ["name"], errors))
            {
                String(driver, "name", path + "/tool/driver", errors);
                if (Array(driver, "rules", path + "/tool/driver", errors) is { } rules)
                {
                    int i = 0;
                    foreach (JsonElement rule in rules.EnumerateArray())
                    {
                        CheckRule(rule, $"{path}/tool/driver/rules/{i++}", errors);
                    }
                }
            }
        }

        if (Array(run, "invocations", path, errors) is { } invocations)
        {
            int i = 0;
            foreach (JsonElement invocation in invocations.EnumerateArray())
            {
                CheckInvocation(invocation, $"{path}/invocations/{i++}", errors);
            }
        }

        if (Array(run, "results", path, errors) is { } results)
        {
            int i = 0;
            foreach (JsonElement result in results.EnumerateArray())
            {
                CheckResult(result, $"{path}/results/{i++}", run, errors);
            }
        }
    }

    private static void CheckRule(JsonElement rule, string path, List<string> errors)
    {
        if (!Object(rule, path, ["id", "name", "shortDescription", "fullDescription", "defaultConfiguration", "helpUri", "help", "properties", "deprecatedIds", "guid", "messageStrings", "relationships", "deprecatedGuids", "deprecatedNames"], ["id"], errors))
        {
            return;
        }

        String(rule, "id", path, errors);
        foreach (string text in new[] { "shortDescription", "fullDescription" })
        {
            if (rule.TryGetProperty(text, out JsonElement description) && Object(description, $"{path}/{text}", ["text", "markdown", "properties"], ["text"], errors))
            {
                String(description, "text", $"{path}/{text}", errors);
            }
        }

        if (rule.TryGetProperty("defaultConfiguration", out JsonElement configuration)
            && Object(configuration, path + "/defaultConfiguration", ["enabled", "level", "rank", "parameters", "properties"], [], errors))
        {
            Level(configuration, path + "/defaultConfiguration", errors);
        }

        Bag(rule, path, errors);
    }

    private static void CheckInvocation(JsonElement invocation, string path, List<string> errors)
    {
        if (!Object(
            invocation,
            path,
            ["executionSuccessful", "commandLine", "arguments", "startTimeUtc", "endTimeUtc", "properties", "exitCode", "toolExecutionNotifications", "toolConfigurationNotifications", "workingDirectory", "environmentVariables", "machine", "account", "processId", "executableLocation", "responseFiles", "stdin", "stdout", "stderr", "stdoutStderr", "exitCodeDescription", "exitSignalName", "exitSignalNumber", "processStartFailureMessage", "ruleConfigurationOverrides", "notificationConfigurationOverrides"],
            ["executionSuccessful"],
            errors))
        {
            return;
        }

        if (invocation.TryGetProperty("executionSuccessful", out JsonElement successful) && successful.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            errors.Add(path + "/executionSuccessful: must be a boolean.");
        }

        foreach (string time in new[] { "startTimeUtc", "endTimeUtc" })
        {
            if (invocation.TryGetProperty(time, out JsonElement value)
                && !(value.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)))
            {
                errors.Add($"{path}/{time}: must be a date-time string.");
            }
        }

        Bag(invocation, path, errors);
    }

    private static void CheckResult(JsonElement result, string path, JsonElement run, List<string> errors)
    {
        if (!Object(result, path, ["message", "ruleId", "ruleIndex", "level", "locations", "properties", "kind", "rule", "analysisTarget", "guid", "correlationGuid", "occurrenceCount", "partialFingerprints", "fingerprints", "stacks", "codeFlows", "graphs", "graphTraversals", "relatedLocations", "suppressions", "baselineState", "rank", "attachments", "hostedViewerUri", "workItemUris", "provenance", "fixes", "taxa", "webRequest", "webResponse"], ["message"], errors))
        {
            return;
        }

        JsonElement message = result.GetProperty("message");
        if (Object(message, path + "/message", ["text", "markdown", "id", "arguments", "properties"], [], errors)
            && !message.TryGetProperty("text", out _) && !message.TryGetProperty("id", out _))
        {
            errors.Add(path + "/message: needs text or id.");
        }

        if (message.TryGetProperty("text", out JsonElement text) && text.ValueKind != JsonValueKind.String)
        {
            errors.Add(path + "/message/text: must be a string.");
        }

        Level(result, path, errors);
        if (result.TryGetProperty("ruleIndex", out JsonElement ruleIndex))
        {
            if (ruleIndex.ValueKind != JsonValueKind.Number || !ruleIndex.TryGetInt32(out int index) || index < -1)
            {
                errors.Add(path + "/ruleIndex: must be an integer >= -1.");
            }
            else if (result.TryGetProperty("ruleId", out JsonElement ruleId))
            {
                // SARIF 3.27.6: when both are present, the rule at ruleIndex in tool.driver.rules has that id.
                if (!run.TryGetProperty("tool", out JsonElement tool)
                    || !tool.TryGetProperty("driver", out JsonElement driver)
                    || !driver.TryGetProperty("rules", out JsonElement rules)
                    || index >= rules.GetArrayLength()
                    || !rules[index].TryGetProperty("id", out JsonElement id)
                    || id.GetString() != ruleId.GetString())
                {
                    errors.Add(path + "/ruleIndex: does not point at the rule ruleId.");
                }
            }
        }

        if (Array(result, "locations", path, errors) is { } locations)
        {
            int i = 0;
            foreach (JsonElement location in locations.EnumerateArray())
            {
                CheckLocation(location, $"{path}/locations/{i++}", errors);
            }
        }

        Bag(result, path, errors);
    }

    private static void CheckLocation(JsonElement location, string path, List<string> errors)
    {
        if (!Object(location, path, ["id", "physicalLocation", "logicalLocations", "message", "annotations", "properties"], [], errors))
        {
            return;
        }

        if (!location.TryGetProperty("physicalLocation", out JsonElement physical)
            || !Object(physical, path + "/physicalLocation", ["address", "artifactLocation", "region", "contextRegion", "properties"], [], errors))
        {
            return;
        }

        if (physical.TryGetProperty("artifactLocation", out JsonElement artifact)
            && Object(artifact, path + "/physicalLocation/artifactLocation", ["uri", "uriBaseId", "index", "description", "properties"], [], errors)
            && artifact.TryGetProperty("uri", out JsonElement uri))
        {
            Uri(uri, path + "/physicalLocation/artifactLocation/uri", errors);
        }

        if (physical.TryGetProperty("region", out JsonElement region)
            && Object(region, path + "/physicalLocation/region", ["startLine", "startColumn", "endLine", "endColumn", "charOffset", "charLength", "byteOffset", "byteLength", "snippet", "message", "sourceLanguage", "properties"], [], errors))
        {
            foreach (string name in new[] { "startLine", "startColumn", "endLine", "endColumn" })
            {
                if (region.TryGetProperty(name, out JsonElement value) && (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < 1))
                {
                    errors.Add($"{path}/physicalLocation/region/{name}: must be an integer >= 1.");
                }
            }
        }
    }

    private static bool Object(JsonElement element, string path, string[] allowed, string[] required, List<string> errors)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add(path + ": must be an object.");
            return false;
        }

        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (System.Array.IndexOf(allowed, property.Name) < 0)
            {
                errors.Add($"{path}: property '{property.Name}' is not allowed (additionalProperties is false).");
            }
        }

        bool complete = true;
        foreach (string name in required)
        {
            if (!element.TryGetProperty(name, out _))
            {
                errors.Add($"{path}: required property '{name}' is missing.");
                complete = false;
            }
        }

        return complete;
    }

    private static JsonElement? Array(JsonElement owner, string name, string path, List<string> errors)
    {
        if (!owner.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            errors.Add($"{path}/{name}: must be an array.");
            return null;
        }

        return value;
    }

    private static void String(JsonElement owner, string name, string path, List<string> errors)
    {
        if (owner.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.String)
        {
            errors.Add($"{path}/{name}: must be a string.");
        }
    }

    private static void Uri(JsonElement value, string path, List<string> errors)
    {
        if (value.ValueKind != JsonValueKind.String || !System.Uri.TryCreate(value.GetString(), UriKind.RelativeOrAbsolute, out _))
        {
            errors.Add(path + ": must be a URI reference string.");
        }
    }

    private static void Level(JsonElement owner, string path, List<string> errors)
    {
        if (owner.TryGetProperty("level", out JsonElement level)
            && !(level.ValueKind == JsonValueKind.String && System.Array.IndexOf(s_levels, level.GetString()) >= 0))
        {
            errors.Add(path + "/level: must be one of none, note, warning, error.");
        }
    }

    private static void Bag(JsonElement owner, string path, List<string> errors)
    {
        if (owner.TryGetProperty("properties", out JsonElement bag) && bag.ValueKind != JsonValueKind.Object)
        {
            errors.Add(path + "/properties: must be an object.");
        }
    }
}
