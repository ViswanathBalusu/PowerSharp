// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Fonts;

/// <summary>Decides from <c>fsType</c> which faces may be embedded, and picks the fallback font of the invisible text of the others (spec 28 FR-XPS-071).</summary>
internal sealed class XpsEmbeddingPolicy(RestrictedFontHandling restricted, DiagnosticsReporter reporter)
{
    private readonly Dictionary<IFontFaceRef, (bool Restricted, FontFace? Face)> _faces = new(ReferenceEqualityComparer.Instance);
    private (IFontFaceRef Source, FontFace Face)? _fallback;

    public RestrictedFontHandling Handling => restricted;

    /// <summary>Tells whether the program of a face may not be put into the package: a restricted licence only, or bitmap outlines only.</summary>
    public bool IsRestricted(IFontFaceRef face)
    {
        return Read(face).Restricted;
    }

    /// <summary>Fails the export for a restricted face when the options say so.</summary>
    public void Refuse(IFontFaceRef face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (restricted == RestrictedFontHandling.Error)
        {
            XpsDiagnostics.ThrowFontMayNotBeEmbedded(reporter);
        }
    }

    /// <summary>Gets the fallback font: the first face that may be embedded among those seen, else the first of the page.</summary>
    public bool TryGetFallback(DisplayList page, [NotNullWhen(true)] out IFontFaceRef? source, [NotNullWhen(true)] out FontFace? face)
    {
        if (_fallback is null)
        {
            for (int i = 0; i < page.Resources.GlyphRunCount; i++)
            {
                if (page.Resources[new PowerSharp.Graphics.Resources.GlyphRunId(i)] is GlyphRun run && Read(run.Face) is { Restricted: false } && _fallback is not null)
                {
                    break;
                }
            }
        }

        (source, face) = _fallback is { } found ? found : (null, null);
        return source is not null && face is not null;
    }

    private (bool Restricted, FontFace? Face) Read(IFontFaceRef source)
    {
        if (_faces.TryGetValue(source, out (bool Restricted, FontFace? Face) known))
        {
            return known;
        }

        var face = source as FontFace;
        if (face is null)
        {
            try
            {
                IReadOnlyList<FontFace> faces = FontFace.Load(source.Program.Bytes, new FontLoadOptions { FaceIndex = source.Identity.FaceIndex });
                face = faces.Count == 1 ? faces[0] : null;
            }
            catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException or CorruptDocumentException or OverflowException or IndexOutOfRangeException)
            {
                face = null;
            }
        }

        bool refused = false;
        if (face is not null)
        {
            EmbeddingDecision decision = EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Xps);
            refused = decision.IsBitmapOnly || decision.Usage == FontEmbeddingPermissions.Restricted;
            if (!refused && _fallback is null && face.TryGetGlyph(' ', out ushort space) && space != 0 && face.TryGetGlyph('A', out ushort letter) && letter != 0)
            {
                _fallback = (source, face);
            }
        }

        _faces.Add(source, (refused, face));
        return (refused, face);
    }
}
