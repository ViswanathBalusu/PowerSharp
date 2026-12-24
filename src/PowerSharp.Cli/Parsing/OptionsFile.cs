// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Cli.Parsing;

/// <summary>Reads JSON files with options and checks them against their published schema (FR-LOW-158).</summary>
internal static class OptionsFile
{
    internal const string ConvertOptions = "convert-options";
    internal const string LintConfig = "lint-config";

    private const int MaxBytes = 1 << 20;
    private const int MaxShown = 10;

    /// <summary>Reads a file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="schema">The name of the schema.</param>
    /// <exception cref="InputException">The file cannot be read.</exception>
    /// <exception cref="UsageException">The file is not JSON, or not what the schema asks for.</exception>
    public static JsonElement Read(string path, string schema)
    {
        byte[] bytes = InputFiles.ReadAll(path, MaxBytes, "The options file is greater than 1 MiB.");
        JsonElement options;
        try
        {
            ReadOnlyMemory<byte> text = bytes.AsSpan().StartsWith("\uFEFF"u8) ? bytes.AsMemory(3) : bytes;
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false });
            options = document.RootElement.Clone();
        }
        catch (JsonException exception)
        {
            throw new UsageException("The options file is not valid JSON" + (exception.LineNumber is { } line ? string.Create(CultureInfo.InvariantCulture, $", line {line + 1}") : string.Empty) + ".");
        }

        JsonSchemaValidationResult result = JsonSchemaValidator.Create(Schema(schema)).Validate(options);
        return result.IsValid
            ? options
            : throw new UsageException(
                "The options file does not follow the schema " + schema + ":"
                + string.Concat(result.Violations.Take(MaxShown).Select(static violation => "\n  " + (violation.InstancePointer.Length == 0 ? "/" : violation.InstancePointer) + ": " + violation.Message)));
    }

    private static JsonElement Schema(string name)
    {
        using Stream stream = typeof(OptionsFile).Assembly.GetManifestResourceStream(name + ".schema.json")
            ?? throw new InvalidOperationException("The program has no schema " + name + ".");
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }
}
