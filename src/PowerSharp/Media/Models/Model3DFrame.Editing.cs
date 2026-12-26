// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Objects;

/// <content>Replacing the model, and the state of the poster (spec 15 section 4.13, FR-MED-204, FR-MED-205).</content>
public sealed partial class Model3DFrame
{
    private bool _isPosterStale;
    private bool _isModelReplaced;

    // A model that was read keeps its part unless it was replaced.
    internal bool IsModelReplaced => _isModelReplaced;

    /// <summary>
    /// Gets whether the view or the model changed since <see cref="Poster"/> was set, so that the poster no longer shows what the frame shows. Setting a poster clears it. The state is not saved.
    /// </summary>
    /// <remarks>Maps to <c>am3d:raster</c> ([MS-ODRAWXML]).</remarks>
    public bool IsPosterStale => _isPosterStale;

    /// <summary>Gets or sets a value that tells whether <see cref="Poster"/> is the drawing of a cube that a model without a poster gets.</summary>
    internal bool HasPlaceholder { get; set; }

    /// <summary>Gets a value that tells whether a renderer would show the frame better than its poster does.</summary>
    internal bool NeedsPoster => _isPosterStale || HasPlaceholder;

    /// <summary>
    /// Puts another model into the frame (FR-MED-205). The view, the lights and the poster stay; the poster is marked stale (PS1510). Animations of the model in the timing of the slide are kept as they are.
    /// </summary>
    /// <param name="glb">A binary glTF 2.0 file.</param>
    /// <exception cref="ArgumentException">The data is not a binary glTF 2.0 file.</exception>
    /// <exception cref="InvalidOperationException">The frame is not in a presentation.</exception>
    public void ReplaceModel(Stream glb)
    {
        ArgumentNullException.ThrowIfNull(glb);
        Presentation presentation = Presentation ?? throw new InvalidOperationException("The frame is not in a presentation, so there is no store for the model.");
        BlobId model = StoreModel(presentation, glb, nameof(glb));
        ModelProperty.Set(this, ref _model, () => model);
        ModelProperty.Set(this, ref _isModelReplaced, true);
        _info = null;
        MarkPosterStale();
    }

    /// <summary>Stores a model after checking its container.</summary>
    /// <param name="presentation">The presentation whose store gets the bytes.</param>
    /// <param name="glb">The model.</param>
    /// <param name="paramName">The parameter that an exception names.</param>
    /// <returns>The blob.</returns>
    internal static BlobId StoreModel(Presentation presentation, Stream glb, string paramName)
    {
        BlobId model = presentation.Blobs.Add(glb);
        using Stream content = presentation.Blobs.Get(model).OpenRead();
        GlbValidationResult result = GlbValidator.Validate(content);
        return result.IsValid ? model : throw new ArgumentException("The data is not a binary glTF 2.0 model. " + result.Reason, paramName);
    }

    private void MarkPosterStale()
    {
        if (Presentation is { } presentation)
        {
            ModelProperty.Set(this, ref _isPosterStale, true);
            presentation.EditDiagnostics?.Report(DiagnosticDescriptors.ThreeDModelInvalidOrPosterStale, elementRef: HyperlinkQuery.FormatRef(this));
        }
    }
}
