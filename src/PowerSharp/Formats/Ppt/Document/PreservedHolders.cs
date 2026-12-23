// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// Registers the nodes that carry preserved records of a .ppt file, so that <see cref="Presentation.PreservedContent"/> lists them and a save to another format
/// reports what it drops (FR-ARC-021, FR-PPT-256). The readers fill the nodes before these belong to the presentation, so one pass at the end of the load does it.
/// </summary>
internal static class PreservedHolders
{
    /// <summary>Registers the nodes in document order.</summary>
    /// <param name="presentation">The presentation that was read.</param>
    internal static void Register(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        Register(presentation, presentation.Settings);
        foreach (SlideBase page in presentation.GetPages())
        {
            Register(presentation, page);
            Register(presentation, page.Shapes);
            foreach (Shape shape in page.Shapes.Descendants())
            {
                Register(presentation, shape);
                if (shape is ITextBodyOwner { TextBody: { } body })
                {
                    PageShapeReaders.RegisterHolders(presentation, body);
                }
            }
        }
    }

    private static void Register(Presentation presentation, ModelNode node)
    {
        if (node.HasPreserved)
        {
            presentation.RegisterPreservedHolder(node);
        }
    }
}
