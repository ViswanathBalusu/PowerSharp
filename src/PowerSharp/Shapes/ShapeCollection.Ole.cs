// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Shapes;

/// <content>The factories of OLE objects (spec 15 FR-MED-094 to FR-MED-096, IR-MED-003).</content>
public sealed partial class ShapeCollection
{
#pragma warning disable RS0026

    /// <summary>
    /// Embeds a file in front of the other shapes: an OOXML document as a package part with its programmatic identifier, every other file as a <c>Package</c> object. The object shows as an icon.
    /// The file is not opened or run.
    /// </summary>
    /// <param name="request">The file.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="preview">The preview, or <see langword="null"/> for an icon.</param>
    /// <returns>The object.</returns>
    /// <exception cref="InvalidOperationException">The collection is not part of a presentation.</exception>
    public OleObjectFrame AddOleObject(OleEmbeddingRequest request, Rect2D bounds, PictureFill? preview = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        DeclaredTransform transform = CreateFrame(bounds, null, null, nameof(bounds));
        var extent = new Size2D(bounds.Width, bounds.Height);
        Presentation presentation = FindPresentation() ?? throw new InvalidOperationException("The collection is not part of a presentation, so there is no store for the data.");
        OleEmbeddedData data = OleEmbeddingFactory.Create(presentation, request);
        var frame = new OleObjectFrame(new EmbeddedOle(data))
        {
            ProgId = data.ProgId,
            ObjectName = data.ObjectName,
            DisplayAsIcon = true,
            ImageSize = extent,
            Preview = preview ?? OleEmbeddingFactory.Icon(presentation, data.ObjectName!, data.ProgId, extent),
            DeclaredTransform = transform,
        };
        return InsertNew(Count, frame, "Object");
    }

    /// <summary>Adds a linked object in front of the other shapes. The target is stored as given and is not opened.</summary>
    /// <param name="link">The target.</param>
    /// <param name="progId">The programmatic identifier.</param>
    /// <param name="bounds">The frame, in the coordinates of this collection.</param>
    /// <param name="updateAutomatically">Whether the consumer updates the object when it opens the presentation.</param>
    /// <param name="preview">The preview, or <see langword="null"/> for an icon.</param>
    /// <returns>The object.</returns>
    /// <exception cref="InvalidOperationException">The collection is not part of a presentation.</exception>
    public OleObjectFrame AddOleObject(Uri link, string progId, Rect2D bounds, bool updateAutomatically = false, PictureFill? preview = null)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentException.ThrowIfNullOrEmpty(progId);
        DeclaredTransform transform = CreateFrame(bounds, null, null, nameof(bounds));
        var extent = new Size2D(bounds.Width, bounds.Height);
        Presentation presentation = FindPresentation() ?? throw new InvalidOperationException("The collection is not part of a presentation, so there is no store for the preview.");
        var frame = new OleObjectFrame(new LinkedOle(link, updateAutomatically))
        {
            ProgId = progId,
            DisplayAsIcon = preview is null,
            ImageSize = extent,
            Preview = preview ?? OleEmbeddingFactory.Icon(presentation, progId, progId, extent),
            DeclaredTransform = transform,
        };
        return InsertNew(Count, frame, "Object");
    }

#pragma warning restore RS0026
}
