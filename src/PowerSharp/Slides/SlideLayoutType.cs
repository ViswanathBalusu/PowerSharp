// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The type of a slide layout (<c>p:sldLayout@type</c>, <c>ST_SlideLayoutType</c> of ECMA-376 part 1 section 19.7, spec 07
/// section 4.3, FR-DOM-041, SR-DOM-021). The 36 members map one to one to the tokens of the schema; a token that is not in the
/// schema is <see cref="Unknown"/>, and <see cref="SlideLayout.LayoutTypeToken"/> keeps its spelling for round trips.
/// </summary>
/// <remarks>
/// The type is a classification hint that PowerPoint uses to match layouts when it changes the master or the layout of a
/// slide; it does not decide the placeholders a layout has. The values are stable: they appear in diagnostics, in the JSON of
/// agent views and in test expectations. The default of a layout is <see cref="Custom"/>.
/// </remarks>
public enum SlideLayoutType
{
    /// <summary>Title slide (<c>title</c>).</summary>
    Title = 0,

    /// <summary>Title and text (<c>tx</c>).</summary>
    Text = 1,

    /// <summary>Title and two-column text (<c>twoColTx</c>).</summary>
    TwoColumnText = 2,

    /// <summary>Title and table (<c>tbl</c>).</summary>
    Table = 3,

    /// <summary>Title, text on the left and chart on the right (<c>txAndChart</c>).</summary>
    TextAndChart = 4,

    /// <summary>Title, chart on the left and text on the right (<c>chartAndTx</c>).</summary>
    ChartAndText = 5,

    /// <summary>Title and diagram (<c>dgm</c>).</summary>
    Diagram = 6,

    /// <summary>Title and chart (<c>chart</c>).</summary>
    Chart = 7,

    /// <summary>Title, text on the left and clip art on the right (<c>txAndClipArt</c>).</summary>
    TextAndClipArt = 8,

    /// <summary>Title, clip art on the left and text on the right (<c>clipArtAndTx</c>).</summary>
    ClipArtAndText = 9,

    /// <summary>Title only (<c>titleOnly</c>).</summary>
    TitleOnly = 10,

    /// <summary>Blank (<c>blank</c>).</summary>
    Blank = 11,

    /// <summary>Title, text on the left and object on the right (<c>txAndObj</c>).</summary>
    TextAndObject = 12,

    /// <summary>Title, object on the left and text on the right (<c>objAndTx</c>).</summary>
    ObjectAndText = 13,

    /// <summary>Object only (<c>objOnly</c>).</summary>
    ObjectOnly = 14,

    /// <summary>Title and object (<c>obj</c>).</summary>
    SingleObject = 15,

    /// <summary>Title, text on the left and media on the right (<c>txAndMedia</c>).</summary>
    TextAndMedia = 16,

    /// <summary>Title, media on the left and text on the right (<c>mediaAndTx</c>).</summary>
    MediaAndText = 17,

    /// <summary>Title, object above text (<c>objOverTx</c>).</summary>
    ObjectOverText = 18,

    /// <summary>Title, text above object (<c>txOverObj</c>).</summary>
    TextOverObject = 19,

    /// <summary>Title, text on the left and two objects on the right (<c>txAndTwoObj</c>).</summary>
    TextAndTwoObjects = 20,

    /// <summary>Title, two objects on the left and text on the right (<c>twoObjAndTx</c>).</summary>
    TwoObjectsAndText = 21,

    /// <summary>Title, two objects above text (<c>twoObjOverTx</c>).</summary>
    TwoObjectsOverText = 22,

    /// <summary>Title and four objects (<c>fourObj</c>).</summary>
    FourObjects = 23,

    /// <summary>Title and vertical text (<c>vertTx</c>).</summary>
    VerticalText = 24,

    /// <summary>Title, clip art on the left and vertical text on the right (<c>clipArtAndVertTx</c>).</summary>
    ClipArtAndVerticalText = 25,

    /// <summary>Vertical title and text (<c>vertTitleAndTx</c>).</summary>
    VerticalTitleAndText = 26,

    /// <summary>Vertical title and text above a chart (<c>vertTitleAndTxOverChart</c>).</summary>
    VerticalTitleAndTextOverChart = 27,

    /// <summary>Title and two objects (<c>twoObj</c>).</summary>
    TwoObjects = 28,

    /// <summary>Title, object on the left and two objects on the right (<c>objAndTwoObj</c>).</summary>
    ObjectAndTwoObjects = 29,

    /// <summary>Title, two objects on the left and object on the right (<c>twoObjAndObj</c>).</summary>
    TwoObjectsAndObject = 30,

    /// <summary>A custom layout (<c>cust</c>), the schema default.</summary>
    Custom = 31,

    /// <summary>Section header (<c>secHead</c>).</summary>
    SectionHeader = 32,

    /// <summary>Comparison: two text blocks, each with an object (<c>twoTxTwoObj</c>).</summary>
    TwoTextAndTwoObjects = 33,

    /// <summary>Title, object and caption text (<c>objTx</c>).</summary>
    ObjectWithCaption = 34,

    /// <summary>Picture with caption (<c>picTx</c>).</summary>
    PictureWithCaption = 35,

    /// <summary>A token that is not in <c>ST_SlideLayoutType</c>; <see cref="SlideLayout.LayoutTypeToken"/> keeps its spelling.</summary>
    Unknown = 36,
}
