// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Conversion;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>What happens to the graphic frames of a presentation that the binary format has no records for (spec 22 section 4.16).</summary>
/// <remarks>
/// PS2249 <c>table.style</c>: a table becomes a group of cells and lines with the formatting that is in effect. With <see cref="PptSaveOptions.WriteRoundTripRecords"/> the group
/// also has the DrawingML of the table, which names the style, and nothing is lost (FR-PPT-362).
/// </remarks>
internal sealed class GraphicFrameLossRules : IPptLossRule
{
    /// <summary>The feature key of a table style that becomes direct formatting.</summary>
    internal const string TableStyleFeature = "table.style";

    /// <inheritdoc/>
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        if (element is Table { Style: not NoTableStyle } && !recorder.Options.WriteRoundTripRecords)
        {
            recorder.Report("PS2249", ConversionLossKind.Flattened, LossSeverity.Info, TableStyleFeature, "written as formatting of the cells");
        }
    }
}
