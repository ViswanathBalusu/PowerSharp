// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Objects;

/// <content>Replacing the data (FR-MED-114).</content>
public sealed partial class OleObjectFrame
{
    /// <summary>Replaces the embedded file or the link with a file; the frame stays. A file that is no OOXML document becomes a <c>Package</c> object. Neither the old nor the new data is run.</summary>
    /// <param name="request">The file.</param>
    /// <param name="preview">Whether the preview is kept, and then stale, or replaced by an icon, which also shows the object as an icon.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The frame is not part of a presentation.</exception>
    /// <remarks>Maps to <c>p:oleObj/p:embed</c> (ECMA-376 Part 1, PresentationML); a <c>Package</c> object is written as [MS-OLEDS] and [MS-CFB] say.</remarks>
    public void ReplaceData(OleEmbeddingRequest request, OlePreviewPolicy preview = OlePreviewPolicy.Keep)
    {
        ArgumentNullException.ThrowIfNull(request);
        ModelProperty.ThrowIfUndefined(preview, nameof(preview));
        Presentation presentation = Presentation ?? throw new InvalidOperationException("The object is not part of a presentation, so there is no store for the data.");
        OleEmbeddedData data = OleEmbeddingFactory.Create(presentation, request);
        SetSource(new EmbeddedOle(data));
        ProgId = data.ProgId;
        if (preview == OlePreviewPolicy.Replace)
        {
            ModelProperty.Set(this, ref _displayAsIcon, true);
            Preview = OleEmbeddingFactory.Icon(presentation, data.ObjectName!, data.ProgId, DeclaredTransform?.Extent ?? default);
        }
        else
        {
            ModelProperty.Set(this, ref _isPreviewStale, _preview is not null);
        }
    }
}
