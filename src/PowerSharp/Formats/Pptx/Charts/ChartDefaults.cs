// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// What an absent element of <c>c:chartSpace</c> and <c>c:chart</c> means (the reader-default column of spec 16 table 5.14.1, SR-CHM-130). The defaults of axes, groups and series are with
/// their readers.
/// </summary>
internal static class ChartDefaults
{
    /// <summary><c>c:date1904</c> absent: the 1900 date system.</summary>
    public const bool Date1904 = false;

    /// <summary><c>c:style</c> absent: style 2.</summary>
    public const int Style = 2;

    /// <summary><c>c:dispBlanksAs</c> absent: blanks are zero.</summary>
    public const BlanksDisplay DisplayBlanksAs = BlanksDisplay.Zero;

    /// <summary>
    /// What a <c>CT_Boolean</c> without <c>val</c> means, and also an absent element whose default is that of the type (<c>c:roundedCorners</c>, <c>c:autoTitleDeleted</c>,
    /// <c>c:plotVisOnly</c>, <c>c:showDLblsOverMax</c>): true, except in documents of Office 2007.
    /// </summary>
    /// <param name="isOffice2007">Whether <c>AppVersion</c> of the document is 12.x.</param>
    /// <returns>The value.</returns>
    public static bool AbsentBoolean(bool isOffice2007)
    {
        return !isOffice2007;
    }
}
