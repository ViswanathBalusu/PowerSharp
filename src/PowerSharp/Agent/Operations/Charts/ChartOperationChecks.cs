// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;

namespace PowerSharp.AgentInterface.Operations.Charts;

/// <summary>Where in a chart the target of an operation is. The same place is found in a copy of the chart.</summary>
internal sealed record ChartPath(Chart Chart, object Node, int Series = -1, int Point = -1, AxisRole? Axis = null, int Index = -1)
{
    public static ChartPath? Of(object node)
    {
        switch (node)
        {
            case ChartFrame frame:
                return new ChartPath(frame.Chart, frame.Chart);
            case Chart chart:
                return new ChartPath(chart, chart);
            case ChartSeries series:
                return new ChartPath(series.Chart, series, IndexOf(series.Chart.Series, series));
            case ChartDataPoint point:
                return new ChartPath(point.Series.Chart, point, IndexOf(point.Series.Chart.Series, point.Series), point.Index);
            case ChartAxis axis:
                return new ChartPath(axis.Chart, axis, Axis: axis.Role);
            case Trendline trendline:
                {
                    ChartSeries owner = SeriesAbove(trendline)!;
                    return new ChartPath(owner.Chart, trendline, IndexOf(owner.Chart.Series, owner), Index: IndexOf(owner.Trendlines, trendline));
                }

            case DataLabel label:
                {
                    ChartSeries? owner = SeriesAbove(label);
                    return owner is null ? null : new ChartPath(owner.Chart, label, IndexOf(owner.Chart.Series, owner), label.Index);
                }

            case ChartTitle title:
                return new ChartPath(title.Chart, title, Axis: (title.Parent as ChartAxis)?.Role);
            case LegendEntry entry:
                return new ChartPath(entry.Chart, entry, Index: entry.Index);
            case ChartElement element:
                {
                    ChartSeries? owner = SeriesAbove(element);
                    return new ChartPath(element.Chart, element, owner is null ? -1 : IndexOf(owner.Chart.Series, owner));
                }

            default:
                return null;
        }
    }

    private static ChartSeries? SeriesAbove(ModelNode node)
    {
        for (ModelNode? current = node.Parent; current is not null; current = current.Parent)
        {
            if (current is ChartSeries series)
            {
                return series;
            }
        }

        return null;
    }

    private static int IndexOf<T>(IReadOnlyList<T> items, T item)
        where T : class
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>Reports what is wrong with an operation; the edit returns after it.</summary>
internal delegate void ChartFault(string code, string pointer, string detail, string? expected = null, string? found = null, string? hint = null);

/// <summary>An edit of a chart through the typed API. It runs on a copy to validate and on the chart to apply.</summary>
internal delegate void ChartEdit(Chart chart, ChartPath path, ChartFault fault);

internal static class ChartOperationChecks
{
    public static string Say(FormattableString text)
    {
        return text.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Finds the chart of a target.</summary>
    public static ChartPath? TryPath(ValidationContext context, string target, string pointer = "/target")
    {
        if (!context.TryResolveTarget(target, pointer, out _, out object? node))
        {
            return null;
        }

        if (ChartPath.Of(node) is { } path && path.Chart.IsReadable)
        {
            return path;
        }

        context.Report(
            ChartErrorCodes.NotSupportedByKind,
            pointer,
            PsaCodes.Format(ChartErrorCodes.NotSupportedByKind, "The target is not a chart or a part of one."),
            target,
            ["chart"],
            node.GetType().Name,
            "Use a chart ref from the DeckView, such as slide:256/shape:4/chart.");
        return null;
    }

    /// <summary>Tells whether the target is a series, a point and so on; reports PSA1606 otherwise.</summary>
    public static bool Is<T>(ValidationContext context, ChartPath path, string target, string wanted)
    {
        if (path.Node is T)
        {
            return true;
        }

        context.Report(
            ChartErrorCodes.NotSupportedByKind,
            "/target",
            PsaCodes.Format(ChartErrorCodes.NotSupportedByKind, "The target is not " + wanted + "."),
            target,
            [wanted],
            path.Node.GetType().Name,
            "Use the ref of " + wanted + " from the DeckView.");
        return false;
    }

    /// <summary>
    /// Runs the edit on a copy of the chart, so that everything that the typed API refuses is an error of the validation and the chart stays
    /// as it is.
    /// </summary>
    public static bool Trial(ValidationContext context, ChartPath path, string target, ChartEdit edit)
    {
        if (path.Chart.IsPivotChart)
        {
            Report(context, ChartErrorCodes.PivotChart, "/target", "The chart shows a pivot table.", target);
            return false;
        }

        bool failed = false;
        void Fault(string code, string pointer, string detail, string? expected, string? found, string? hint)
        {
            failed = true;
            context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected is null ? null : [expected], found, hint ?? Remedy(code));
        }

        try
        {
            edit(new ChartCloner().Clone(path.Chart), path, Fault);
        }
        catch (ChartCombinationException exception)
        {
            Report(context, ChartErrorCodes.CombinationNotAllowed, "/type", exception.Message, target);
            return false;
        }
        catch (FormulaSyntaxException exception)
        {
            Report(context, ChartErrorCodes.FormulaSyntax, "", exception.Message, target);
            return false;
        }
        catch (InvalidCellReferenceException exception)
        {
            Report(context, ChartErrorCodes.InvalidCellReference, "", exception.Message, target);
            return false;
        }
        catch (FormulaCircularReferenceException exception)
        {
            Report(context, ChartErrorCodes.CircularReference, "", exception.Message, target);
            return false;
        }
        catch (ResourceLimitExceededException exception)
        {
            Report(context, ChartErrorCodes.LimitExceeded, "", exception.Message, target);
            return false;
        }
        catch (ChartWorkbookException exception)
        {
            Report(context, ChartErrorCodes.WorkbookNotEditable, "/target", exception.Message, target);
            return false;
        }
        catch (FeatureNotSupportedException exception)
        {
            Report(context, path.Chart.Kind == ChartKind.Extended ? ChartErrorCodes.ExtendedNotSupported : ChartErrorCodes.NotSupportedByKind, "", exception.Message, target);
            return false;
        }
        catch (ArgumentOutOfRangeException exception)
        {
            Report(context, ChartErrorCodes.OutOfRange, "", exception.Message, target);
            return false;
        }
        catch (ArgumentException exception)
        {
            Report(context, ChartErrorCodes.DataShapeInvalid, "", exception.Message, target);
            return false;
        }
        catch (InvalidOperationException exception)
        {
            Report(context, ChartErrorCodes.NotSupportedByKind, "", exception.Message, target);
            return false;
        }

        return !failed;
    }

    public static void Report(ValidationContext context, string code, string pointer, string detail, string? target, string? found = null, string? expected = null, string? hint = null)
    {
        context.Report(code, pointer, PsaCodes.Format(code, detail), target, expected is null ? null : [expected], found, hint ?? Remedy(code));
    }

    /// <summary>The hint of a code whose facts give none of their own.</summary>
    public static string Remedy(string code)
    {
        string remedy = PsaCodes.Get(code).Remediation;
        return remedy.Length > 0 ? remedy : "Give a value that the message and the schema of the operation allow.";
    }

    /// <summary>Validates an operation on a chart or a part of it: resolves, checks and tries it.</summary>
    public static bool Check(ValidationContext context, string target, ChartEdit edit)
    {
        return TryPath(context, target) is { } path && Trial(context, path, target, edit);
    }

    /// <summary>Applies the edit that was validated and reports the chart as changed.</summary>
    public static ChartPath Run(ApplyContext context, string target, ChartEdit edit)
    {
        ChartPath path = ChartPath.Of(context.ResolveTarget<object>(target))!;
        var reference = ElementRef.Of(path.Chart);
        context.ReportChanging(reference);
        edit(path.Chart, path, static (code, _, detail, _, _, _) => throw new InvalidOperationException(code + " was not found by the validation: " + detail));
        context.ReportChanged(reference);
        return path;
    }

    /// <summary>The series of a path in a chart or in its copy.</summary>
    public static ChartSeries SeriesOf(Chart chart, ChartPath path)
    {
        return chart.Series[path.Series];
    }
}
