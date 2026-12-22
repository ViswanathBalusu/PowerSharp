// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// The URIs of the extensions in chart parts (spec 16 table 5.9), as [MS-ODRAWXML] revision 35.0 (2026-10-06) lists them in sections 2.2.1 and 2.24.
/// Those of the mapped extensions are also the spelling that PowerPoint 16.0 writes. They are compared without regard to case and braces (<see cref="AreSame"/>).
/// </summary>
internal static class ChartExtensionUris
{
    /// <summary><c>c14:invertSolidFillFmt</c> in <c>c:ser</c> of bar and bubble charts.</summary>
    public const string InvertedFill = "{6F2FDCE9-48DA-4B69-8628-5D25D57E5C99}";

    /// <summary><c>c14:pivotOptions</c> in <c>c:chartSpace</c>; preserved.</summary>
    public const string PivotOptions = "{781A3756-C4B2-4CAC-9D66-4F8BD8637D16}";

    /// <summary>The <c>c15</c> extension of <c>c:ser</c>, of the chart groups (filtered series) and of references (<c>c15:fullRef</c>, <c>c15:levelRef</c>, <c>c15:formulaRef</c>).</summary>
    public const string Filtering = "{02D57815-91ED-43cb-92C2-25804820EDAC}";

    /// <summary>The <c>c15</c> extension of <c>c:dLbls</c> and <c>c:dLbl</c>.</summary>
    public const string DataLabels = "{CE6537A1-D6FC-4f65-9D91-7224C49458BB}";

    /// <summary><c>c15:pivotSource</c> in <c>c:chartSpace</c>; preserved.</summary>
    public const string PivotSource = "{723BEF56-08C2-4564-9609-F4CBC75E7E54}";

    /// <summary><c>c15:numFmt</c> in the axes; preserved.</summary>
    public const string AxisNumberFormat = "{F40574EE-89B7-4290-83BB-5DA773EAF853}";

    /// <summary><c>c15:autoCat</c> in <c>c:strLit</c>; preserved.</summary>
    public const string AutomaticCategories = "{E218EAE0-A670-482B-9A64-EF95B99D9540}";

    /// <summary><c>c16:uniqueId</c> in <c>c:ser</c>, and preserved in <c>c:dPt</c> and <c>c:dLbl</c>.</summary>
    public const string UniqueId = "{C3380CC4-5D6E-409C-BE32-E72D297353CC}";

    /// <summary><c>c16:pivotOptions16</c> in <c>c:chartSpace</c>; preserved.</summary>
    public const string PivotOptions16 = "{E28EC0CA-F0BB-4C9C-879D-F8772B89E7AC}";

    /// <summary><c>c16r3:dataDisplayOptions16</c> in <c>c:chart</c>.</summary>
    public const string DataDisplayOptions = "{56B9EC1D-385E-4148-901F-78D8002777C0}";

    /// <summary>Compares two URIs without regard to case and braces (SR-CHM-080).</summary>
    /// <param name="first">The first URI.</param>
    /// <param name="second">The second URI.</param>
    /// <returns><see langword="true"/> when they name the same extension.</returns>
    public static bool AreSame(string? first, string? second)
    {
        return first is not null && second is not null
            && System.MemoryExtensions.Equals(PptxExtensionTable.StripBraces(first), PptxExtensionTable.StripBraces(second), System.StringComparison.OrdinalIgnoreCase);
    }
}
