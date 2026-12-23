// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Tables;
using static PowerSharp.AgentInterface.Operations.Tables.TableOperationErrors;

namespace PowerSharp.AgentInterface.Operations.Tables;

/// <summary>Sets or clears the fill and the effects of a table as a whole (spec 13 section 12.3, FR-TBL-419). Cell formats stay.</summary>
public sealed record SetTableBackgroundOperation() : DeckOperation("setTableBackground")
{
    /// <summary>Gets the ref of the table.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the fill behind all cells; <c>inherit</c> gives the table the background of its style again. <see langword="null"/> keeps it.</summary>
    public FillSpecJson? Fill { get; init; }

    /// <summary>Gets the effects of the table; effects that are not named keep their declared values. <see langword="null"/> keeps them.</summary>
    public EffectsSpecJson? Effects { get; init; }
}

internal static class SetTableBackgroundOperations
{
    private static readonly ConditionalWeakTable<SetTableBackgroundOperation, Tuple<FillRequest?, EffectsRequest?>> s_parsed = [];

    public static void Validate(SetTableBackgroundOperation operation, ValidationContext context)
    {
        _ = TryTable(context, operation.Target, out Table? table);
        if (operation.Fill is null && operation.Effects is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/fill", "setTableBackground has nothing to set.", expected: ["fill", "effects"], found: "none", hint: "Give a fill, effects, or both.");
            return;
        }

        var reader = new SpecReader(context);
        FillRequest? fill = operation.Fill is { } wanted ? FillRequest.Parse(reader, wanted.Value, "/fill", FillUse.Background) : null;
        EffectsRequest? effects = operation.Effects is { } given ? EffectsRequest.Parse(reader, given.Value, "/effects") : null;
        if (effects is { Inherit: false, None: false } && table?.Effects is EffectDag)
        {
            context.Report(
                "PSA1009", "/effects", PsaCodes.Format("PSA1009", "The table has an effect graph, which cannot be edited effect by effect."), operation.Target,
                ["effects none or inherit"], "effectDag", "Remove the graph with \"none\" or \"inherit\" first.");
        }

        s_parsed.AddOrUpdate(operation, Tuple.Create(fill, effects));
    }

    public static void Apply(SetTableBackgroundOperation operation, ApplyContext context)
    {
        (FillRequest? fill, EffectsRequest? effects) = s_parsed.TryGetValue(operation, out Tuple<FillRequest?, EffectsRequest?>? parsed)
            ? parsed
            : throw new InvalidOperationException("The background was not parsed.");
        Table table = context.ResolveTarget<Table>(operation.Target);
        var reference = ElementRef.Of(table);
        context.ReportChanging(reference);
        if (fill is not null)
        {
            table.Background = fill.Inherit ? null : fill.Resolve(context, BoxOf(table));
        }

        if (effects is not null)
        {
            table.Effects = effects.Apply(table.Effects, () => table.GetEffectiveTableFormat().Effects.Value as EffectList ?? EffectList.Empty, merge: true);
        }

        context.ReportChanged(reference);
    }

    private static Size2D BoxOf(Table table)
    {
        long width = 0;
        long height = 0;
        foreach (TableColumn column in table.Columns)
        {
            width = Math.Min(width + column.Width.Emu, Length.MaxCoordinate.Emu);
        }

        foreach (TableRow row in table.Rows)
        {
            height = Math.Min(height + row.Height.Emu, Length.MaxCoordinate.Emu);
        }

        return new Size2D(new Length(width), new Length(height));
    }
}
