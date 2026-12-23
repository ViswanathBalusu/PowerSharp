// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai.Tests;

/// <summary>Checks JSON against a schema of a tool.</summary>
internal static class Schemas
{
    internal static void AssertValid(JsonElement schema, JsonElement value, string what)
    {
        JsonSchemaValidationResult result = JsonSchemaValidator.Create(schema).Validate(value);
        Assert.IsTrue(result.IsValid, what + ": " + string.Join("; ", result.Violations.Take(5).Select(static item => item.InstancePointer + " " + item.Message)) + "\n" + value);
    }
}
