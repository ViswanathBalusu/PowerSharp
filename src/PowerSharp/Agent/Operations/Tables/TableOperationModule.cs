// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>The table operations (spec 13 section 12.3).</summary>
internal sealed class TableOperationModule : IOperationModule
{
    private TableOperationModule()
    {
    }

    internal static TableOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new TableOperationModule());

    public string Name => "PowerSharp.Tables";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<AddTableOperation>(
            "addTable", "Tables", OperationFlags.None, TableOperationJsonContext.Default.AddTableOperation,
            static () => Schema("addTable"), AddTableOperations.Validate, AddTableOperations.Apply),
        new OperationDescriptor<SetCellsOperation>(
            "setCells", "Tables", OperationFlags.None, TableOperationJsonContext.Default.SetCellsOperation,
            static () => Schema("setCells"), SetCellsOperations.Validate, SetCellsOperations.Apply),
        new OperationDescriptor<SetTableStyleOperation>(
            "setTableStyle", "Tables", OperationFlags.Idempotent, TableOperationJsonContext.Default.SetTableStyleOperation,
            static () => Schema("setTableStyle"), SetTableStyleOperations.Validate, SetTableStyleOperations.Apply),
        new OperationDescriptor<SetTableBackgroundOperation>(
            "setTableBackground", "Tables", OperationFlags.Idempotent, TableOperationJsonContext.Default.SetTableBackgroundOperation,
            static () => Schema("setTableBackground"), SetTableBackgroundOperations.Validate, SetTableBackgroundOperations.Apply),
        new OperationDescriptor<SetCellFormatOperation>(
            "setCellFormat", "Tables", OperationFlags.Idempotent, TableOperationJsonContext.Default.SetCellFormatOperation,
            static () => Schema("setCellFormat"), SetCellFormatOperations.Validate, SetCellFormatOperations.Apply),
        new OperationDescriptor<InsertRowsOperation>(
            "insertRows", "Tables", OperationFlags.None, TableOperationJsonContext.Default.InsertRowsOperation,
            static () => Schema("insertRows"), InsertRowsOperations.Validate, InsertRowsOperations.Apply),
        new OperationDescriptor<InsertColumnsOperation>(
            "insertColumns", "Tables", OperationFlags.None, TableOperationJsonContext.Default.InsertColumnsOperation,
            static () => Schema("insertColumns"), InsertColumnsOperations.Validate, InsertColumnsOperations.Apply),
        new OperationDescriptor<DeleteRowsOperation>(
            "deleteRows", "Tables", OperationFlags.Destructive, TableOperationJsonContext.Default.DeleteRowsOperation,
            static () => Schema("deleteRows"), DeleteRowsOperations.Validate, DeleteRowsOperations.Apply),
        new OperationDescriptor<DeleteColumnsOperation>(
            "deleteColumns", "Tables", OperationFlags.Destructive, TableOperationJsonContext.Default.DeleteColumnsOperation,
            static () => Schema("deleteColumns"), DeleteColumnsOperations.Validate, DeleteColumnsOperations.Apply),
        new OperationDescriptor<MergeCellsOperation>(
            "mergeCells", "Tables", OperationFlags.None, TableOperationJsonContext.Default.MergeCellsOperation,
            static () => Schema("mergeCells"), MergeCellsOperations.Validate, MergeCellsOperations.Apply),
        new OperationDescriptor<SplitCellOperation>(
            "splitCell", "Tables", OperationFlags.None, TableOperationJsonContext.Default.SplitCellOperation,
            static () => Schema("splitCell"), SplitCellOperations.Validate, SplitCellOperations.Apply),
        new OperationDescriptor<SetColumnWidthOperation>(
            "setColumnWidth", "Tables", OperationFlags.Idempotent, TableOperationJsonContext.Default.SetColumnWidthOperation,
            static () => Schema("setColumnWidth"), SetColumnWidthOperations.Validate, SetColumnWidthOperations.Apply),
        new OperationDescriptor<SetRowHeightOperation>(
            "setRowHeight", "Tables", OperationFlags.Idempotent, TableOperationJsonContext.Default.SetRowHeightOperation,
            static () => Schema("setRowHeight"), SetRowHeightOperations.Validate, SetRowHeightOperations.Apply),
        new OperationDescriptor<AutoFitTableOperation>(
            "autoFitTable", "Tables", OperationFlags.Idempotent, TableOperationJsonContext.Default.AutoFitTableOperation,
            static () => Schema("autoFitTable"), AutoFitTableOperations.Validate, AutoFitTableOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

internal sealed class RowFormatSourceConverter() : JsonStringEnumConverter<RowFormatSource>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ColumnFormatSourceConverter() : JsonStringEnumConverter<ColumnFormatSource>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class MergeTextModeConverter() : JsonStringEnumConverter<MergeTextMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class TableAutoFitModeConverter() : JsonStringEnumConverter<TableAutoFitMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class TableFitModeConverter() : JsonStringEnumConverter<TableFitMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AddTableOperation))]
[JsonSerializable(typeof(SetCellsOperation))]
[JsonSerializable(typeof(SetTableStyleOperation))]
[JsonSerializable(typeof(SetTableBackgroundOperation))]
[JsonSerializable(typeof(SetCellFormatOperation))]
[JsonSerializable(typeof(CellFormatSpecJson))]
[JsonSerializable(typeof(InsertRowsOperation))]
[JsonSerializable(typeof(InsertColumnsOperation))]
[JsonSerializable(typeof(DeleteRowsOperation))]
[JsonSerializable(typeof(DeleteColumnsOperation))]
[JsonSerializable(typeof(MergeCellsOperation))]
[JsonSerializable(typeof(SplitCellOperation))]
[JsonSerializable(typeof(SetColumnWidthOperation))]
[JsonSerializable(typeof(SetRowHeightOperation))]
[JsonSerializable(typeof(AutoFitTableOperation))]
internal sealed partial class TableOperationJsonContext : JsonSerializerContext;
