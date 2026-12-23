// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tables;

/// <summary>
/// The 74 built-in table styles of PowerPoint (spec 13 section 3.3, IR-TBL-005). A table refers to one of them by its GUID (<c>a:tableStyleId</c>).
/// </summary>
public enum BuiltInTableStyle
{
    /// <summary>PowerPoint's style &quot;No Style, No Grid&quot;.</summary>
    NoStyleNoGrid = 0,

    /// <summary>PowerPoint's style &quot;No Style, Table Grid&quot;.</summary>
    NoStyleTableGrid = 1,

    /// <summary>PowerPoint's style &quot;Themed Style 1 - Accent 1&quot;.</summary>
    ThemedStyle1Accent1 = 2,

    /// <summary>PowerPoint's style &quot;Themed Style 1 - Accent 2&quot;.</summary>
    ThemedStyle1Accent2 = 3,

    /// <summary>PowerPoint's style &quot;Themed Style 1 - Accent 3&quot;.</summary>
    ThemedStyle1Accent3 = 4,

    /// <summary>PowerPoint's style &quot;Themed Style 1 - Accent 4&quot;.</summary>
    ThemedStyle1Accent4 = 5,

    /// <summary>PowerPoint's style &quot;Themed Style 1 - Accent 5&quot;.</summary>
    ThemedStyle1Accent5 = 6,

    /// <summary>PowerPoint's style &quot;Themed Style 1 - Accent 6&quot;.</summary>
    ThemedStyle1Accent6 = 7,

    /// <summary>PowerPoint's style &quot;Themed Style 2 - Accent 1&quot;.</summary>
    ThemedStyle2Accent1 = 8,

    /// <summary>PowerPoint's style &quot;Themed Style 2 - Accent 2&quot;.</summary>
    ThemedStyle2Accent2 = 9,

    /// <summary>PowerPoint's style &quot;Themed Style 2 - Accent 3&quot;.</summary>
    ThemedStyle2Accent3 = 10,

    /// <summary>PowerPoint's style &quot;Themed Style 2 - Accent 4&quot;.</summary>
    ThemedStyle2Accent4 = 11,

    /// <summary>PowerPoint's style &quot;Themed Style 2 - Accent 5&quot;.</summary>
    ThemedStyle2Accent5 = 12,

    /// <summary>PowerPoint's style &quot;Themed Style 2 - Accent 6&quot;.</summary>
    ThemedStyle2Accent6 = 13,

    /// <summary>PowerPoint's style &quot;Light Style 1&quot;.</summary>
    LightStyle1 = 14,

    /// <summary>PowerPoint's style &quot;Light Style 1 - Accent 1&quot;.</summary>
    LightStyle1Accent1 = 15,

    /// <summary>PowerPoint's style &quot;Light Style 1 - Accent 2&quot;.</summary>
    LightStyle1Accent2 = 16,

    /// <summary>PowerPoint's style &quot;Light Style 1 - Accent 3&quot;.</summary>
    LightStyle1Accent3 = 17,

    /// <summary>PowerPoint's style &quot;Light Style 1 - Accent 4&quot;.</summary>
    LightStyle1Accent4 = 18,

    /// <summary>PowerPoint's style &quot;Light Style 1 - Accent 5&quot;.</summary>
    LightStyle1Accent5 = 19,

    /// <summary>PowerPoint's style &quot;Light Style 1 - Accent 6&quot;.</summary>
    LightStyle1Accent6 = 20,

    /// <summary>PowerPoint's style &quot;Light Style 2&quot;.</summary>
    LightStyle2 = 21,

    /// <summary>PowerPoint's style &quot;Light Style 2 - Accent 1&quot;.</summary>
    LightStyle2Accent1 = 22,

    /// <summary>PowerPoint's style &quot;Light Style 2 - Accent 2&quot;.</summary>
    LightStyle2Accent2 = 23,

    /// <summary>PowerPoint's style &quot;Light Style 2 - Accent 3&quot;.</summary>
    LightStyle2Accent3 = 24,

    /// <summary>PowerPoint's style &quot;Light Style 2 - Accent 4&quot;.</summary>
    LightStyle2Accent4 = 25,

    /// <summary>PowerPoint's style &quot;Light Style 2 - Accent 5&quot;.</summary>
    LightStyle2Accent5 = 26,

    /// <summary>PowerPoint's style &quot;Light Style 2 - Accent 6&quot;.</summary>
    LightStyle2Accent6 = 27,

    /// <summary>PowerPoint's style &quot;Light Style 3&quot;.</summary>
    LightStyle3 = 28,

    /// <summary>PowerPoint's style &quot;Light Style 3 - Accent 1&quot;.</summary>
    LightStyle3Accent1 = 29,

    /// <summary>PowerPoint's style &quot;Light Style 3 - Accent 2&quot;.</summary>
    LightStyle3Accent2 = 30,

    /// <summary>PowerPoint's style &quot;Light Style 3 - Accent 3&quot;.</summary>
    LightStyle3Accent3 = 31,

    /// <summary>PowerPoint's style &quot;Light Style 3 - Accent 4&quot;.</summary>
    LightStyle3Accent4 = 32,

    /// <summary>PowerPoint's style &quot;Light Style 3 - Accent 5&quot;.</summary>
    LightStyle3Accent5 = 33,

    /// <summary>PowerPoint's style &quot;Light Style 3 - Accent 6&quot;.</summary>
    LightStyle3Accent6 = 34,

    /// <summary>PowerPoint's style &quot;Medium Style 1&quot;.</summary>
    MediumStyle1 = 35,

    /// <summary>PowerPoint's style &quot;Medium Style 1 - Accent 1&quot;.</summary>
    MediumStyle1Accent1 = 36,

    /// <summary>PowerPoint's style &quot;Medium Style 1 - Accent 2&quot;.</summary>
    MediumStyle1Accent2 = 37,

    /// <summary>PowerPoint's style &quot;Medium Style 1 - Accent 3&quot;.</summary>
    MediumStyle1Accent3 = 38,

    /// <summary>PowerPoint's style &quot;Medium Style 1 - Accent 4&quot;.</summary>
    MediumStyle1Accent4 = 39,

    /// <summary>PowerPoint's style &quot;Medium Style 1 - Accent 5&quot;.</summary>
    MediumStyle1Accent5 = 40,

    /// <summary>PowerPoint's style &quot;Medium Style 1 - Accent 6&quot;.</summary>
    MediumStyle1Accent6 = 41,

    /// <summary>PowerPoint's style &quot;Medium Style 2&quot;.</summary>
    MediumStyle2 = 42,

    /// <summary>PowerPoint's style &quot;Medium Style 2 - Accent 1&quot;.</summary>
    MediumStyle2Accent1 = 43,

    /// <summary>PowerPoint's style &quot;Medium Style 2 - Accent 2&quot;.</summary>
    MediumStyle2Accent2 = 44,

    /// <summary>PowerPoint's style &quot;Medium Style 2 - Accent 3&quot;.</summary>
    MediumStyle2Accent3 = 45,

    /// <summary>PowerPoint's style &quot;Medium Style 2 - Accent 4&quot;.</summary>
    MediumStyle2Accent4 = 46,

    /// <summary>PowerPoint's style &quot;Medium Style 2 - Accent 5&quot;.</summary>
    MediumStyle2Accent5 = 47,

    /// <summary>PowerPoint's style &quot;Medium Style 2 - Accent 6&quot;.</summary>
    MediumStyle2Accent6 = 48,

    /// <summary>PowerPoint's style &quot;Medium Style 3&quot;.</summary>
    MediumStyle3 = 49,

    /// <summary>PowerPoint's style &quot;Medium Style 3 - Accent 1&quot;.</summary>
    MediumStyle3Accent1 = 50,

    /// <summary>PowerPoint's style &quot;Medium Style 3 - Accent 2&quot;.</summary>
    MediumStyle3Accent2 = 51,

    /// <summary>PowerPoint's style &quot;Medium Style 3 - Accent 3&quot;.</summary>
    MediumStyle3Accent3 = 52,

    /// <summary>PowerPoint's style &quot;Medium Style 3 - Accent 4&quot;.</summary>
    MediumStyle3Accent4 = 53,

    /// <summary>PowerPoint's style &quot;Medium Style 3 - Accent 5&quot;.</summary>
    MediumStyle3Accent5 = 54,

    /// <summary>PowerPoint's style &quot;Medium Style 3 - Accent 6&quot;.</summary>
    MediumStyle3Accent6 = 55,

    /// <summary>PowerPoint's style &quot;Medium Style 4&quot;.</summary>
    MediumStyle4 = 56,

    /// <summary>PowerPoint's style &quot;Medium Style 4 - Accent 1&quot;.</summary>
    MediumStyle4Accent1 = 57,

    /// <summary>PowerPoint's style &quot;Medium Style 4 - Accent 2&quot;.</summary>
    MediumStyle4Accent2 = 58,

    /// <summary>PowerPoint's style &quot;Medium Style 4 - Accent 3&quot;.</summary>
    MediumStyle4Accent3 = 59,

    /// <summary>PowerPoint's style &quot;Medium Style 4 - Accent 4&quot;.</summary>
    MediumStyle4Accent4 = 60,

    /// <summary>PowerPoint's style &quot;Medium Style 4 - Accent 5&quot;.</summary>
    MediumStyle4Accent5 = 61,

    /// <summary>PowerPoint's style &quot;Medium Style 4 - Accent 6&quot;.</summary>
    MediumStyle4Accent6 = 62,

    /// <summary>PowerPoint's style &quot;Dark Style 1&quot;.</summary>
    DarkStyle1 = 63,

    /// <summary>PowerPoint's style &quot;Dark Style 1 - Accent 1&quot;.</summary>
    DarkStyle1Accent1 = 64,

    /// <summary>PowerPoint's style &quot;Dark Style 1 - Accent 2&quot;.</summary>
    DarkStyle1Accent2 = 65,

    /// <summary>PowerPoint's style &quot;Dark Style 1 - Accent 3&quot;.</summary>
    DarkStyle1Accent3 = 66,

    /// <summary>PowerPoint's style &quot;Dark Style 1 - Accent 4&quot;.</summary>
    DarkStyle1Accent4 = 67,

    /// <summary>PowerPoint's style &quot;Dark Style 1 - Accent 5&quot;.</summary>
    DarkStyle1Accent5 = 68,

    /// <summary>PowerPoint's style &quot;Dark Style 1 - Accent 6&quot;.</summary>
    DarkStyle1Accent6 = 69,

    /// <summary>PowerPoint's style &quot;Dark Style 2&quot;.</summary>
    DarkStyle2 = 70,

    /// <summary>PowerPoint's style &quot;Dark Style 2 - Accent 1/Accent 2&quot;.</summary>
    DarkStyle2Accent1Accent2 = 71,

    /// <summary>PowerPoint's style &quot;Dark Style 2 - Accent 3/Accent 4&quot;.</summary>
    DarkStyle2Accent3Accent4 = 72,

    /// <summary>PowerPoint's style &quot;Dark Style 2 - Accent 5/Accent 6&quot;.</summary>
    DarkStyle2Accent5Accent6 = 73,
}
