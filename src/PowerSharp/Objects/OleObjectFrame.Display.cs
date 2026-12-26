// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <content>Display as an icon (FR-MED-093).</content>
public sealed partial class OleObjectFrame
{
    private bool _displayAsIcon;
    private bool _isPreviewStale;

    /// <summary>
    /// Gets or sets whether the object shows as an icon (<c>p:oleObj@showAsIcon</c>). The object is not run, so a change keeps the preview and makes it stale, unless
    /// <see cref="PowerSharp.Presentation.OleIconRenderer"/> draws an icon.
    /// </summary>
    public bool DisplayAsIcon
    {
        get => _displayAsIcon;
        set => SetDisplayAsIcon(value);
    }

    /// <summary>Gets whether the preview shows the object in the other form, because <see cref="DisplayAsIcon"/> changed and no new preview was given. It is not saved.</summary>
    /// <remarks>Maps to <c>p:oleObj/p:pic</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public bool IsPreviewStale => _isPreviewStale;

    /// <summary>Sets whether the object shows as an icon, with the preview for it.</summary>
    /// <param name="displayAsIcon">Whether the object shows as an icon.</param>
    /// <param name="preview">The preview of that form, or <see langword="null"/> to draw an icon with the registered renderer, or else to keep the preview that is there.</param>
    /// <remarks>Maps to <c>p:oleObj@showAsIcon</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public void SetDisplayAsIcon(bool displayAsIcon, PictureFill? preview = null)
    {
        bool isChanged = displayAsIcon != _displayAsIcon;
        preview ??= isChanged && displayAsIcon ? RenderIcon() : null;
        ModelProperty.Set(this, ref _displayAsIcon, displayAsIcon);
        if (preview is not null)
        {
            Preview = preview;
        }
        else if (isChanged)
        {
            // Back in the form that the preview shows, it is right again.
            ModelProperty.Set(this, ref _isPreviewStale, _preview is not null && !_isPreviewStale);
        }
    }

    private PictureFill? RenderIcon()
    {
        if (Presentation is not { OleIconRenderer: { } renderer } presentation)
        {
            return null;
        }

        string label = _objectName is { Length: > 0 } name ? name : _progId is { Length: > 0 } progId ? progId : Name;
        ReadOnlyMemory<byte> icon = renderer.RenderIcon(new OleIconRequest(label, _progId, DeclaredTransform?.Extent));
        return icon.IsEmpty ? null : new PictureFill(new Blip(presentation.Images.Add(icon).Reference), null, new StretchMode(null));
    }
}
