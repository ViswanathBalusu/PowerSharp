// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Layout;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>
/// The vertical offset of superscript and subscript text (FR-LYT-294): the baseline fraction of the size of the run, not of the
/// reduced size that draws it. Itemization applies the reduced size.
/// </summary>
internal static class BaselineShift
{
    /// <summary>Gets how far the baseline of a run is raised; negative lowers it.</summary>
    internal static float GetRisePt(LayoutRunStyle style, float fontScale = 1)
    {
        return style.BaselineShift * AutofitScaling.ScaleSize(style.SizePt, fontScale);
    }
}
#pragma warning restore PSR003
