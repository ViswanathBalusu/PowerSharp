// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Embedding;

/// <summary>The output a font is embedded in (chapter 12 section 6.18.5).</summary>
public enum EmbeddingTarget
{
    /// <summary>An embedded font of a PPTX presentation (EOT in the package).</summary>
    Pptx = 0,

    /// <summary>A font program of a PDF document.</summary>
    Pdf = 1,

    /// <summary>An obfuscated font of an XPS document.</summary>
    Xps = 2,

    /// <summary>A web font of an SVG document.</summary>
    Svg = 3,

    /// <summary>A web font of an HTML document.</summary>
    Html = 4,
}

/// <summary>What the <c>fsType</c> policy allows for a face (chapter 12 section 6.18.5).</summary>
public enum EmbeddingAction
{
    /// <summary>The face may be embedded as a subset.</summary>
    EmbedSubset = 0,

    /// <summary>The face may be embedded, but only whole: its <c>fsType</c> has the no-subsetting bit.</summary>
    EmbedFull = 1,

    /// <summary>The outlines of the face must not be embedded (PS1205).</summary>
    DoNotEmbed = 2,
}

/// <summary>The decision of <see cref="EmbeddingPolicy.Decide"/> for one set of permissions and one target.</summary>
public sealed class EmbeddingDecision
{
    internal EmbeddingDecision(EmbeddingAction action, FontEmbeddingPermissions usage, bool isBitmapOnly)
    {
        Action = action;
        Usage = usage;
        IsBitmapOnly = isBitmapOnly;
    }

    /// <summary>Gets what may be embedded.</summary>
    public EmbeddingAction Action { get; }

    /// <summary>
    /// Gets the usage permission that applies: the least restrictive of the legacy bits 0 to 3 that are set
    /// (<see cref="FontEmbeddingPermissions.Editable"/>, then <see cref="FontEmbeddingPermissions.PreviewAndPrint"/>, then
    /// <see cref="FontEmbeddingPermissions.Restricted"/>), or <see cref="FontEmbeddingPermissions.Installable"/> when none is.
    /// </summary>
    public FontEmbeddingPermissions Usage { get; }

    /// <summary>Gets a value indicating whether only the bitmaps of the face may be embedded, so an exporter that needs the text may draw it as an image or substitute the font.</summary>
    public bool IsBitmapOnly { get; }

    /// <summary>Gets a value indicating whether the face may be embedded at all.</summary>
    public bool CanEmbed => Action != EmbeddingAction.DoNotEmbed;

    /// <summary>Gets a value indicating whether a document that embeds the face must be opened read-only (preview and print embedding).</summary>
    public bool RequiresReadOnly => CanEmbed && Usage == FontEmbeddingPermissions.PreviewAndPrint;
}

/// <summary>
/// The <c>fsType</c> embedding policy of chapter 12 section 6.18.5 (FR-LYT-362): whether and how a face may be embedded in each target,
/// and the subset to embed.
/// </summary>
/// <remarks>
/// <para>
/// The least restrictive of the legacy usage bits applies (OpenType <c>OS/2</c> <c>fsType</c>): editable, preview and print, and
/// installable embedding allow embedding; restricted license embedding alone does not. The no-subsetting bit makes an allowed embedding
/// embed the whole font, and the bitmap-only bit forbids embedding the outlines. The decision is the same for every target; the
/// targets differ only in what an exporter does with a face it may not embed (a PDF or XPS exporter may draw the text as outlines or as
/// an image where its own policy allows, chapter 27 section 6.9).
/// </para>
/// <para>
/// A face that may not be embedded is reported with PS1205 by <see cref="Embed"/>; there is no option to override the policy (D-011).
/// </para>
/// </remarks>
public static class EmbeddingPolicy
{
    private const FontEmbeddingPermissions UsageBits = FontEmbeddingPermissions.Restricted | FontEmbeddingPermissions.PreviewAndPrint | FontEmbeddingPermissions.Editable;

    /// <summary>Decides what the <c>fsType</c> permissions of a face allow for a target.</summary>
    /// <param name="permissions">The permissions, as <see cref="FontFace.EmbeddingPermissions"/> gives them.</param>
    /// <param name="target">The output.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a defined value.</exception>
    public static EmbeddingDecision Decide(FontEmbeddingPermissions permissions, EmbeddingTarget target)
    {
        if (target is < EmbeddingTarget.Pptx or > EmbeddingTarget.Html)
        {
            throw new ArgumentOutOfRangeException(nameof(target), target, "The embedding target is not a defined value.");
        }

        FontEmbeddingPermissions usage = LeastRestrictive(permissions);
        bool bitmapOnly = (permissions & FontEmbeddingPermissions.BitmapOnly) != 0;
        EmbeddingAction action = usage == FontEmbeddingPermissions.Restricted || bitmapOnly
            ? EmbeddingAction.DoNotEmbed
            : (permissions & FontEmbeddingPermissions.NoSubsetting) != 0 ? EmbeddingAction.EmbedFull : EmbeddingAction.EmbedSubset;
        return new EmbeddingDecision(action, usage, bitmapOnly);
    }

    /// <summary>
    /// Applies the policy to a face and makes what may be embedded: a subset (<see cref="FontSubsetter.Subset"/>), the whole face when
    /// its <c>fsType</c> forbids subsetting, or nothing with PS1205 when it forbids embedding.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="request">What the subset keeps; with <see cref="EmbeddingAction.EmbedFull"/> every glyph is kept and only <see cref="SubsetRequest.CodePoints"/> is used, for <see cref="FontSubset.CharacterMap"/>.</param>
    /// <param name="target">The output.</param>
    /// <param name="reporter">The reporter that receives PS1205, or <see langword="null"/> for the reporter the face was loaded with.</param>
    /// <returns>The font to embed, or <see langword="null"/> when the face may not be embedded.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/>, <paramref name="request"/> or its <see cref="SubsetRequest.CodePoints"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="target"/> is not a defined value.</exception>
    /// <exception cref="NotSupportedException">The face may be subset but has CFF2 or bitmap-only outlines, which <see cref="FontSubsetter"/> does not handle.</exception>
    /// <exception cref="InvalidOperationException">The face has CFF outlines whose <c>CFF </c> table is unusable.</exception>
    public static FontSubset? Embed(FontFace face, SubsetRequest request, EmbeddingTarget target, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.CodePoints, nameof(request));
        EmbeddingDecision decision = Decide(face.EmbeddingPermissions, target);
        switch (decision.Action)
        {
            case EmbeddingAction.DoNotEmbed:
                ReportNotEmbedded(face, decision, target, reporter ?? face.Reporter);
                return null;
            case EmbeddingAction.EmbedFull:
                return Whole(face, request);
            default:
                return FontSubsetter.Subset(face, request);
        }
    }

    private static FontEmbeddingPermissions LeastRestrictive(FontEmbeddingPermissions permissions)
    {
        FontEmbeddingPermissions usage = permissions & UsageBits;
        return (usage & FontEmbeddingPermissions.Editable) != 0 ? FontEmbeddingPermissions.Editable
            : (usage & FontEmbeddingPermissions.PreviewAndPrint) != 0 ? FontEmbeddingPermissions.PreviewAndPrint
            : usage != 0 ? FontEmbeddingPermissions.Restricted
            : FontEmbeddingPermissions.Installable;
    }

    /// <summary>The whole face as a standalone font, with the identity glyph mapping.</summary>
    private static FontSubset Whole(FontFace face, SubsetRequest request)
    {
        int glyphCount = face.GlyphCount;
        ushort[] kept = new ushort[glyphCount];
        int[] identity = new int[glyphCount];
        for (int glyph = 0; glyph < glyphCount; glyph++)
        {
            kept[glyph] = (ushort)glyph;
            identity[glyph] = glyph;
        }

        var characterMap = new SortedDictionary<int, ushort>();
        foreach (int codePoint in request.CodePoints)
        {
            if (face.TryGetGlyph(codePoint, out ushort glyph) && glyph != 0)
            {
                characterMap[codePoint] = glyph;
            }
        }

        return new FontSubset(face.GetFontProgram(), face, kept, identity, (int[])identity.Clone(), retainsGlyphIds: true, characterMap);
    }

    private static void ReportNotEmbedded(FontFace face, EmbeddingDecision decision, EmbeddingTarget target, DiagnosticsReporter reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FontNotEmbeddedBecause;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        string font = MessageText.Sanitize(face.FullName);
        string permission = decision.IsBitmapOnly ? "BitmapOnly" : decision.Usage.ToString();
        string targetName = target.ToString();
        reporter.Report(
            descriptor,
            arguments:
            [
                new("font", font),
                new("fsType", permission),
                new("target", targetName),
            ],
            deduplicationKey: "Font.NotEmbedded@" + targetName + "@" + font);
    }
}
