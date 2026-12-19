// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Shapes;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The readers of the shapes of one page part, as the loader registers them with the shape-tree read (spec 09 section 5.1, spec 21 section 6.2): one instance for each part, because the readers
/// look relationships up in the part and keep what they cannot map for its save.
/// </summary>
/// <remarks>
/// <b>Registration.</b> The table below has one line for each mapper. The non-visual properties come first: the name, the identifier and the placeholder of a shape are the base that the links
/// between pages, the comments and the other mappers build on. The area mappers (geometry, pictures, tables, text and the others) are added by T21.22.03; until then the elements they own are
/// preserved as they were read.
/// </remarks>
internal sealed class PageShapeReaders
{
    private static readonly Action<PageShapeReaders>[] s_registrations =
    [
        static readers => readers.NonVisual.Register(readers.Seams),
    ];

    /// <summary>Creates the readers of one page part.</summary>
    /// <param name="blips">What resolves the image relationships of the part.</param>
    /// <param name="hyperlinks">What resolves the hyperlink relationships of the part.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PageShapeReaders(IBlipReadHost blips, IHyperlinkReadHost hyperlinks)
    {
        ArgumentNullException.ThrowIfNull(blips);
        ArgumentNullException.ThrowIfNull(hyperlinks);
        Blips = blips;
        NonVisual = new NonVisualPropertiesReader(hyperlinks);
        State = new ShapeReadState { NonVisual = NonVisual };
        foreach (Action<PageShapeReaders> register in s_registrations)
        {
            register(this);
        }
    }

    /// <summary>Gets what resolves the image relationships of the part.</summary>
    public IBlipReadHost Blips { get; }

    /// <summary>Gets the reader of the non-visual properties.</summary>
    public NonVisualPropertiesReader NonVisual { get; }

    /// <summary>Gets the seams of the shape-tree read with every reader of the table registered.</summary>
    public ShapeTreeSeams Seams { get; } = new();

    /// <summary>Gets what the readers keep for the save of the page.</summary>
    public ShapeReadState State { get; }
}
