// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PowerSharp.AgentInterface.Operations.Workbooks;

/// <summary>The operations that import from workbooks (spec 31 section 12.3).</summary>
internal sealed class WorkbookImportOperationModule : IOperationModule
{
    private WorkbookImportOperationModule()
    {
    }

    internal static WorkbookImportOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new WorkbookImportOperationModule());

    public string Name => "PowerSharp.Spreadsheet.Import";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<ImportWorkbookTableOperation>(
            "importWorkbookTable", "Tables", OperationFlags.None, WorkbookImportOperationJsonContext.Default.ImportWorkbookTableOperation,
            static () => Schema("importWorkbookTable"), ImportWorkbookOperations.Validate, ImportWorkbookOperations.Apply),
        new OperationDescriptor<ImportWorkbookChartOperation>(
            "importWorkbookChart", "Charts", OperationFlags.None, WorkbookImportOperationJsonContext.Default.ImportWorkbookChartOperation,
            static () => Schema("importWorkbookChart"), ImportWorkbookOperations.Validate, ImportWorkbookOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ImportWorkbookTableOperation))]
[JsonSerializable(typeof(ImportWorkbookChartOperation))]
internal sealed partial class WorkbookImportOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations say beyond the types of their members.</summary>
internal static class WorkbookImportSchemaConstraints
{
    private const string Bounds = """{ "description": "The frame on the slide. Leave it out for the size that the content has in the workbook." }""";
    private const string Provenance = """{ "description": "Keep the hash of the source and the range or chart, so that it can be refreshed later; true when absent." }""";

    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(ImportWorkbookTableOperation), null, """{ "examples": [ { "op": "importWorkbookTable", "source": { "path": "sales.xlsx" }, "range": "Sales!A1:D12", "slide": "slide:257" } ] }"""),
            new(typeof(ImportWorkbookTableOperation), "range", """{ "minLength": 1, "description": "One range as an A1 reference with the name of its sheet, a defined name, or a table such as Table1[#All]. At most 10000 cells." }"""),
            new(typeof(ImportWorkbookTableOperation), "bounds", Bounds),
            new(typeof(ImportWorkbookTableOperation), "applyCellStyles", """{ "description": "Keep the fonts, colors, fills and borders of the workbook; true when absent. false gives the table style of the deck." }"""),
            new(typeof(ImportWorkbookTableOperation), "firstRowIsHeader", """{ "description": "Whether the first row names the columns; found out from its look when absent." }"""),
            new(typeof(ImportWorkbookTableOperation), "recordProvenance", Provenance),
            new(typeof(ImportWorkbookChartOperation), null, """{ "examples": [ { "op": "importWorkbookChart", "source": { "path": "sales.xlsx" }, "sheet": "Sales", "chart": 0, "slide": "slide:257", "embedWorkbook": "referencedRanges" } ] }"""),
            new(typeof(ImportWorkbookChartOperation), "sheet", """{ "minLength": 1 }"""),
            new(typeof(ImportWorkbookChartOperation), "chart", """{ "description": "The name of the chart, or its position on the sheet from 0.", "type": [ "string", "integer" ], "minLength": 1, "minimum": 0 }"""),
            new(typeof(ImportWorkbookChartOperation), "bounds", Bounds),
            new(typeof(ImportWorkbookChartOperation), "embedWorkbook", """{ "type": "string", "enum": [ "full", "referencedRanges", "none" ], "default": "full", "description": "The workbook that the chart keeps: all of it, hidden sheets included; only the cells that the chart shows; or none, and then its data cannot be edited." }"""),
            new(typeof(ImportWorkbookChartOperation), "themeColors", """{ "type": "string", "enum": [ "destination", "source" ], "default": "destination", "description": "Take colors and fonts from the theme of the deck, or keep those of the workbook." }"""),
            new(typeof(ImportWorkbookChartOperation), "refreshCaches", """{ "description": "Show the present values of the cells instead of those saved with the chart; true when absent." }"""),
            new(typeof(ImportWorkbookChartOperation), "recordProvenance", Provenance),
        ];
        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}
