// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>
/// A clip: the intersection of paths in page space (ISO 32000-2 section 8.5.4, spec 31 FR-IMP-127). The chain is immutable, so the marks of a page share it.
/// </summary>
internal sealed class ClipChain
{
    private ClipChain(ClipChain? parent, PdfPath path, PdfFillRule rule)
    {
        Parent = parent;
        Path = path;
        Rule = rule;
        Bounds = parent is null ? path.Bounds : parent.Bounds.Intersect(path.Bounds);
        Count = (parent?.Count ?? 0) + 1;
    }

    /// <summary>Gets the clip that this one is a part of, or <see langword="null"/>.</summary>
    public ClipChain? Parent { get; }

    /// <summary>Gets the path that was added last. An empty path clips everything.</summary>
    public PdfPath Path { get; }

    /// <summary>Gets the rule that says what is inside of <see cref="Path"/>.</summary>
    public PdfFillRule Rule { get; }

    /// <summary>Gets a rectangle that contains the clip. It may be larger, because it is the intersection of the bounds of the paths and of their control points.</summary>
    public PdfRectangle Bounds { get; }

    /// <summary>Gets the number of paths.</summary>
    public int Count { get; }

    /// <summary>Gets a value that tells whether surely nothing is inside.</summary>
    public bool IsEmpty => Bounds.IsEmpty;

    /// <summary>Adds a path to a clip.</summary>
    /// <param name="clip">The clip, or <see langword="null"/>.</param>
    /// <param name="path">The path in page space.</param>
    /// <param name="rule">The rule that says what is inside of the path.</param>
    /// <returns>The new clip.</returns>
    public static ClipChain Intersect(ClipChain? clip, PdfPath path, PdfFillRule rule)
    {
        ArgumentNullException.ThrowIfNull(path);
        return new ClipChain(clip, path, rule);
    }
}
