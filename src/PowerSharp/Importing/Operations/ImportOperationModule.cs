// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Importing;

/// <summary>The operations on what was imported (spec 31 section 12.3).</summary>
internal sealed class ImportOperationModule : IOperationModule
{
    private ImportOperationModule()
    {
    }

    internal static ImportOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new ImportOperationModule());

    public string Name => "PowerSharp.Importing";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<RefreshImportedOperation>(
            "refreshImported", "Deck", OperationFlags.Destructive | OperationFlags.Idempotent, ImportOperationJsonContext.Default.RefreshImportedOperation,
            static () => Schema("refreshImported"), RefreshImportedOperations.Validate, RefreshImportedOperations.Apply),
        new OperationDescriptor<MergeTextBoxesOperation>(
            "mergeTextBoxes", "Shapes", OperationFlags.Destructive, ImportOperationJsonContext.Default.MergeTextBoxesOperation,
            static () => Schema("mergeTextBoxes"), MergeTextBoxesOperations.Validate, MergeTextBoxesOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RefreshImportedOperation))]
[JsonSerializable(typeof(MergeTextBoxesOperation))]
internal sealed partial class ImportOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations say beyond the types of their members.</summary>
internal static class ImportSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ImportSourceJson), null, """{ "description": "Where the file comes from: exactly one of blob, dataUri and path. A file that needs a password is refused; the user gives the password to the host.", "minProperties": 1, "maxProperties": 1 }"""),
            new(typeof(ImportSourceJson), "blob", """{ "pattern": "^(blob:)?[0-9a-fA-F]{8,64}$", "description": "The hash of a file that the host put into the presentation." }"""),
            new(typeof(ImportSourceJson), "dataUri", """{ "pattern": "^data:" }"""),
            new(typeof(ImportSourceJson), "path", """{ "minLength": 1, "description": "A path that the host resolves." }"""),
            new(typeof(RefreshImportedOperation), null, """{ "examples": [ { "op": "refreshImported", "target": "slide:257/shape:4", "source": { "path": "sales.xlsx" } } ] }"""),
            new(typeof(RefreshImportedOperation), "target", """{ "description": "A table or chart that was imported with recordProvenance." }"""),
            new(typeof(RefreshImportedOperation), "reapplyStyles", """{ "description": "Give the cells of a table the look of the workbook again. Formatting made on the slide is lost." }"""),
            new(typeof(MergeTextBoxesOperation), null, """{ "examples": [ { "op": "mergeTextBoxes", "targets": [ "slide:257/shape:4", "slide:257/shape:5" ] } ] }"""),
            new(typeof(MergeTextBoxesOperation), "targets", """{ "minItems": 2, "maxItems": 100, "description": "Text boxes of one slide, all in the same group or in none. The first one in the order stays." }"""),
            new(typeof(MergeTextBoxesOperation), "order", """{ "default": "reading", "description": "Join the texts as they are read on the slide, or as targets lists them." }"""),
        ];
        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
