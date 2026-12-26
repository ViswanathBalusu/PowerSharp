// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>What happens to the graphic frames of a presentation that the binary format has no records for (spec 22 section 4.16).</summary>
/// <remarks>
/// <para>
/// PS2244 <c>smartArt</c>, PS2245 <c>chart</c>, PS2260 <c>math</c>, PS2261 <c>ink</c>, PS2262 <c>zoom</c> and PS2263 for 3D models and all other frames: <see cref="FrameForms"/> says what
/// stands in the file for them, the drawing shapes, a picture or text, and what is left out because there is no picture (FR-PPT-358, FR-PPT-359, FR-PPT-360, FR-PPT-366).
/// </para>
/// <para>
/// PS2246 <c>media.trim</c>, <c>media.fade</c> and <c>media.bookmarks</c>: the objects of the format play a sound or movie as a whole. The start, volume and other settings are in the timing.
/// </para>
/// <para>
/// PS2249 <c>table.style</c>: a table becomes a group of cells and lines with the formatting that is in effect. With <see cref="PptSaveOptions.WriteRoundTripRecords"/> the group
/// also has the DrawingML of the table, which names the style, and nothing is lost (FR-PPT-362). Without them the text of the cells that a merged cell covers is lost too, as <c>table.coveredText</c>,
/// and a table that runs from right to left comes back with its columns in the order in which they stand on the slide, as <c>table.rightToLeft</c>.
/// </para>
/// </remarks>
internal sealed class GraphicFrameLossRules : IPptLossRule
{
    private static readonly TextLossRules s_text = new();
    private static readonly FormattingLossRules s_formatting = new(ModelFeatureSource.Instance);

    /// <summary>The feature key of a table style that becomes direct formatting.</summary>
    internal const string TableStyleFeature = "table.style";

    /// <summary>The feature key of the direction of a table, which the group of its cells does not state.</summary>
    internal const string RightToLeftFeature = "table.rightToLeft";

    /// <inheritdoc/>
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        if (element is Shape shape && recorder.Forms.Get(shape) is { } form)
        {
            foreach (FrameLoss loss in form.Losses)
            {
                recorder.Report(loss.Code, loss.Kind, loss.Severity, loss.Feature, loss.Action, loss.Occurrences);
            }
        }

        if (element is Table table)
        {
            PlanCells(table, recorder);
        }

        if (element is MediaFrame media)
        {
            PlanMedia(media, recorder);
        }

        if (element is Table { Style: not NoTableStyle } && !recorder.Options.WriteRoundTripRecords)
        {
            recorder.Report("PS2249", ConversionLossKind.Flattened, LossSeverity.Info, TableStyleFeature, "written as formatting of the cells");
        }

        // One column has no order.
        if (element is Table { Options.RightToLeft: true, Columns.Count: > 1 } && !recorder.Options.WriteRoundTripRecords)
        {
            recorder.Report("PS2249", ConversionLossKind.Flattened, LossSeverity.Info, RightToLeftFeature, "written with the columns in the order in which they are seen, from the left");
        }
    }

    // The cells are shapes in the file, so what their text and fill lose is what a shape loses.
    private static void PlanCells(Table table, PptLossRecorder recorder)
    {
        int solids = 0;
        foreach (TablePart part in TableGroupWriter.Create(table).Parts)
        {
            if (part.Cell is not { } cell)
            {
                continue;
            }

            if (cell.TextBody is { } body)
            {
                s_text.PlanBody(body, recorder);
            }

            EffectiveCellFormat format = table.GetEffectiveCellFormat(cell.RowIndex, cell.ColumnIndex);
            solids += format.Cell3D.Value is null ? 0 : 1;
            if (TableGroupWriter.GetFill(cell, format) is GradientFill { Stops.Count: > 0 } gradient)
            {
                s_formatting.PlanFill(ModelFeatureSource.ToFacts(gradient, table.Tree?.Parent as SlideBase), recorder);
            }
        }

        int covered = recorder.Options.WriteRoundTripRecords ? 0 : table.Rows.Sum(static row => row.Cells.Count(static cell => cell.MergeState.IsContinuation && cell.TextBody?.GetPlainText().Length > 0));
        if (covered > 0)
        {
            recorder.Report("PS2249", ConversionLossKind.Dropped, LossSeverity.Info, "table.coveredText", "omitted; a merged cell covers it", covered);
        }

        if (solids > 0)
        {
            recorder.Report("PS2241", ConversionLossKind.Dropped, LossSeverity.Major, "table.cell3D", "omitted", solids);
        }
    }

    private static void PlanMedia(MediaFrame media, PptLossRecorder recorder)
    {
        if (media.Trim != default)
        {
            recorder.Report("PS2246", ConversionLossKind.Dropped, LossSeverity.Major, "media.trim", "omitted; the whole file plays");
        }

        if (media.Fade != default)
        {
            recorder.Report("PS2246", ConversionLossKind.Dropped, LossSeverity.Minor, "media.fade", "omitted");
        }

        if (media.Bookmarks.Count > 0)
        {
            recorder.Report("PS2246", ConversionLossKind.Dropped, LossSeverity.Minor, "media.bookmarks", "omitted", media.Bookmarks.Count);
        }
    }
}
