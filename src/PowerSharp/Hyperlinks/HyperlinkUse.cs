// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// One place where a presentation uses a hyperlink: the node that holds it, the trigger it is held for and the link itself
/// (spec 07 section 4.12, FR-DOM-224). <see cref="HyperlinkQuery"/> yields them.
/// </summary>
/// <param name="Container">
/// The node whose hyperlink slot holds the link: a <see cref="PowerSharp.Shapes.Shape"/> for its click and hover action, a
/// <see cref="PowerSharp.RichText.Run"/>, <see cref="PowerSharp.RichText.TextField"/> or <see cref="PowerSharp.RichText.LineBreak"/>
/// for the link of its character properties, or a <see cref="PowerSharp.RichText.Paragraph"/> for the link of its end-of-paragraph
/// properties.
/// </param>
/// <param name="Trigger">The trigger the link is held for.</param>
/// <param name="Value">
/// The link as stored, never <see langword="null"/>. <see cref="Hyperlink.None"/> is a stored link that does nothing and is a use
/// like any other; a slot that holds no link is not a use.
/// </param>
public readonly record struct HyperlinkUse(ModelNode Container, HyperlinkTrigger Trigger, Hyperlink Value)
{
    /// <summary>
    /// Gets the canonical element reference of <see cref="Container"/> (spec 38 section 4.1): <c>slide:257/shape:4</c> for a shape and
    /// <c>slide:257/shape:4/text/para:1/run:2</c> for an item of a paragraph, whose last step counts every kind of inline item.
    /// The reference of the end properties of a paragraph ends at <c>para:1</c>. It is <see langword="null"/> when the container has
    /// no address yet: a page without a file ID, a notes slide until it is linked to its slide, or a text body that is not the body
    /// of a shape, such as a table cell.
    /// </summary>
    public string? ContainerRef => HyperlinkQuery.FormatRef(Container);
}
