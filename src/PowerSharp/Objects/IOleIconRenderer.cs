// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects
{
    /// <summary>What an icon of an OLE object shows.</summary>
    /// <param name="Label">The text under the icon: the object name, else the programmatic identifier, else the name of the frame.</param>
    /// <param name="ProgId">The programmatic identifier, or <see langword="null"/>.</param>
    /// <param name="Size">The size of the frame, or <see langword="null"/> when it has none of its own.</param>
    public sealed record OleIconRequest(string Label, string? ProgId, Size2D? Size);

    /// <summary>Draws the icon of an OLE object that is switched to display as an icon (FR-MED-093). Register it with <see cref="PowerSharp.Presentation.OleIconRenderer"/>.</summary>
    /// <remarks>Maps to <c>p:oleObj/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public interface IOleIconRenderer
    {
        /// <summary>Draws an icon with its label. The method must not open or run the object.</summary>
        /// <param name="request">What to show.</param>
        /// <returns>An image file in a format that <c>Presentation.Images</c> takes, or no bytes when the icon cannot be drawn.</returns>
        /// <remarks>Maps to <c>p:oleObj/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
        ReadOnlyMemory<byte> RenderIcon(OleIconRequest request);
    }
}

namespace PowerSharp
{
    /// <content>The renderer of OLE icons (spec 15 section 4.7).</content>
    public sealed partial class Presentation
    {
        /// <summary>Gets or sets what draws the icons of OLE objects that are switched to display as icons, or <see langword="null"/> to keep their pictures. It is not saved.</summary>
        public IOleIconRenderer? OleIconRenderer { get; set; }
    }
}
