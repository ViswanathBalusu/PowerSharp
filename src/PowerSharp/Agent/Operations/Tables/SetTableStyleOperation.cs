// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Sets the style of a table and the parts of it that show (spec 13 section 12.3, FR-TBL-416). Formatting of single cells stays.</summary>
public sealed record SetTableStyleOperation() : DeckOperation("setTableStyle")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the style: a name, a style ID or <c>none</c>. <see langword="null"/> keeps it.</summary>
    public string? Style { get; init; }

    /// <summary>Gets the parts of the style to show or hide.</summary>
    public TableOptionsJson? Options { get; init; }
}

internal static class SetTableStyleOperations
{
    public static void Validate(SetTableStyleOperation operation, ValidationContext context)
    {
        _ = TryTable(context, operation.Target, out _);
        _ = TableStyleNames.Check(context, operation.Style, "/style");
        if (operation.Style is null && (operation.Options is null || operation.Options == new TableOptionsJson()))
        {
            context.Report(PsaCodes.SchemaViolation, "/style", "setTableStyle has nothing to set.", expected: ["style", "options"], found: "none", hint: "Give a style, or at least one option such as firstRow.");
        }
    }

    public static void Apply(SetTableStyleOperation operation, ApplyContext context)
    {
        Table table = context.ResolveTarget<Table>(operation.Target);
        if (operation.Style is { } style)
        {
            table.Style = TableStyleNames.Find(context.Presentation, style);
        }

        table.Options = operation.Options?.Change(table.Options) ?? table.Options;
        context.ReportChanged(ElementRef.Of(table));
    }
}
