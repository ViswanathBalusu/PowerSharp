// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>What kind of model content uses an image (spec 14 FR-IMG-047).</summary>
public enum ImageUsageKind
{
    /// <summary>The picture of a picture frame (<c>p:pic/p:blipFill</c>); <see cref="ImageUsage.Node"/> is the <see cref="PictureFrame"/>.</summary>
    Picture = 0,

    /// <summary>
    /// The picture fill of a shape's formatting (<c>p:spPr</c> or <c>p:grpSpPr</c> with <c>a:blipFill</c>); <see cref="ImageUsage.Node"/> is the shape, which
    /// for a picture frame is the fill behind its picture. For a table it is the background or the effects of the whole table (<c>a:tblPr</c>), and for the frame of a chart
    /// any picture in the chart: in the formatting or the text of its elements, or in the shapes drawn on it.
    /// </summary>
    ShapeFill = 1,

    /// <summary>The picture fill of a page background (<c>p:bg/p:bgPr</c>); <see cref="ImageUsage.Node"/> is the page.</summary>
    Background = 2,

    /// <summary>
    /// A relationship of preserved content that the model does not understand (for example VML <c>v:imagedata</c>, SR-IMG-043);
    /// <see cref="ImageUsage.Node"/> is the node that keeps the preserved content and <see cref="ImageUsage.RelationshipId"/> names the relationship.
    /// </summary>
    Preserved = 3,

    /// <summary>
    /// The picture of a picture bullet (<c>a:buBlip</c>, spec 11 FR-TXT-063) in paragraph properties: of a paragraph, of a field, or of a level of a list style. <see cref="ImageUsage.Node"/> is the node
    /// that holds the text: the shape, the table cell, or the list style that is not part of a shape (a text style of a master, of a notes master, or of the presentation). A node that holds
    /// several picture bullets has one usage for each.
    /// </summary>
    PictureBullet = 4,

    /// <summary>A picture fill, an effect or an underline fill of text; the node is the one that holds the text: a shape, a table cell, a master or the default text style.</summary>
    TextFill = 5,
}
