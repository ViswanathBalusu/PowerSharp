// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// What is done with the runs of a font that may not be embedded (spec 27 FR-PDF-195): it stands in for <c>PdfFontOptions.Restricted</c> and
/// its enum, which S27.03 makes public, as <see cref="PdfFontEmbedding"/> does for <c>PdfFontOptions.Embedding</c>.
/// </summary>
internal enum RestrictedFontHandling
{
    /// <summary>The glyphs are drawn as filled outline paths in a <c>/Span</c> with ActualText (the default, FR-PDF-197).</summary>
    Outline = 0,

    /// <summary>The glyphs are drawn as a raster island with the text written invisibly in an embeddable fallback font.</summary>
    Raster = 1,

    /// <summary>The export fails with <c>PS2717</c>.</summary>
    Error = 2,
}

/// <summary>
/// The embedding permission of a face, from <c>OS/2.fsType</c> (spec 27 section 6.9). The names follow the <c>embedding</c> values of the
/// export view of the agent interface (<c>installable</c>, <c>editable</c>, <c>previewPrint</c>, <c>restricted</c>, <c>bitmapOnly</c>).
/// </summary>
internal enum PdfFontPermission
{
    /// <summary>No usage bit is set (0x0000): installable embedding.</summary>
    Installable = 0,

    /// <summary>The editable bit 0x0008 is set: editable embedding.</summary>
    Editable = 1,

    /// <summary>The preview-and-print bit 0x0004 is set and the editable bit is not.</summary>
    PreviewAndPrint = 2,

    /// <summary>Only the restricted-license bit 0x0002 of the usage bits is set: the font may not be embedded.</summary>
    Restricted = 3,

    /// <summary>The bitmap-embedding-only bit 0x0200 is set: the outlines may not be embedded, whatever the usage bits say.</summary>
    BitmapOnly = 4,

    /// <summary>The font program cannot be read, so its permission is unknown; its text is drawn as outlines with <c>PS2719</c> (FR-PDF-208).</summary>
    Unreadable = 5,
}

/// <summary>How the runs of a face are written (spec 27 FR-PDF-180, FR-PDF-195).</summary>
internal enum PdfTextRendering
{
    /// <summary>Text operators with an embedded Type 0 font, subset or full as <see cref="FontEmbeddingDecision.Embedding"/> says.</summary>
    TextOperators = 0,

    /// <summary>Filled glyph outlines with ActualText (<see cref="OutlineTextWriter"/>).</summary>
    Outline = 1,

    /// <summary>A raster island with invisible text in <see cref="FontEmbeddingDecision.InvisibleTextFace"/> (<see cref="IRestrictedRunRasterizer"/>).</summary>
    Raster = 2,
}

/// <summary>
/// The settings of the <see cref="EmbeddingPermissionPolicy"/>. They stand in for <c>PdfFontOptions.Embedding</c>, <c>PdfFontOptions.Restricted</c>
/// and the faces that the export may use for invisible text (spec 27 section 3.4), until the options of S27.03 and the font provider of the
/// exporter exist.
/// </summary>
internal sealed record EmbeddingPermissionSettings
{
    /// <summary>Gets the default settings: subsets, <see cref="RestrictedFontHandling.Outline"/> and no fallback face.</summary>
    public static EmbeddingPermissionSettings Default { get; } = new();

    /// <summary>Gets <c>PdfFontOptions.Embedding</c>: subsets or full programs for the faces that may be embedded.</summary>
    public PdfFontEmbedding Embedding { get; init; } = PdfFontEmbedding.Subset;

    /// <summary>Gets <c>PdfFontOptions.Restricted</c>: what is done with the runs of a face that may not be embedded.</summary>
    public RestrictedFontHandling Restricted { get; init; } = RestrictedFontHandling.Outline;

    /// <summary>
    /// Gets the candidates for the invisible text of <see cref="RestrictedFontHandling.Raster"/>, in the order of preference (for example the
    /// body and heading fonts of the theme, then a default face of the font provider); the first one whose program reads and whose
    /// <c>fsType</c> allows embedding is used.
    /// </summary>
    public IReadOnlyList<IFontFaceRef> FallbackFaces { get; init; } = [];

    /// <summary>Gets the reporter that receives <c>PS1205</c>, <c>PS2702</c>, <c>PS2717</c> and <c>PS2719</c>, or <see langword="null"/> to report nothing.</summary>
    public DiagnosticsReporter? Diagnostics { get; init; }
}

/// <summary>The decision of <see cref="EmbeddingPermissionPolicy.Decide(IFontFaceRef)"/> for one face.</summary>
internal sealed class FontEmbeddingDecision
{
    internal FontEmbeddingDecision(PdfFontPermission permission, bool noSubsetting, PdfTextRendering rendering, PdfFontEmbedding embedding, IFontFaceRef? invisibleTextFace, PdfFontEmbedding invisibleTextEmbedding)
    {
        Permission = permission;
        NoSubsetting = noSubsetting;
        Rendering = rendering;
        Embedding = embedding;
        InvisibleTextFace = invisibleTextFace;
        InvisibleTextEmbedding = invisibleTextEmbedding;
    }

    /// <summary>Gets the embedding permission of the face.</summary>
    public PdfFontPermission Permission { get; }

    /// <summary>Gets a value that tells whether the no-subsetting bit 0x0100 of <c>fsType</c> is set.</summary>
    public bool NoSubsetting { get; }

    /// <summary>Gets how the runs of the face are written.</summary>
    public PdfTextRendering Rendering { get; }

    /// <summary>Gets a value that tells whether the face is embedded, which is the case exactly when its runs use text operators.</summary>
    public bool IsEmbedded => Rendering == PdfTextRendering.TextOperators;

    /// <summary>
    /// Gets the embedding mode of the face when <see cref="IsEmbedded"/>: <see cref="PdfFontEmbedding.Full"/> when the option asks for it or
    /// <c>fsType</c> forbids subsetting (FR-PDF-185), <see cref="PdfFontEmbedding.Subset"/> otherwise.
    /// </summary>
    public PdfFontEmbedding Embedding { get; }

    /// <summary>
    /// Gets the face of the invisible text of a <see cref="PdfTextRendering.Raster"/> run: a readable face whose <c>fsType</c> allows embedding.
    /// It is embedded like any other face (in <see cref="InvisibleTextEmbedding"/>), never written as a non-embedded font, so the invisible text
    /// of PDF/A, PDF/UA and WTPDF output has an embedded font (FR-PDF-201). <see langword="null"/> for the other renderings.
    /// </summary>
    public IFontFaceRef? InvisibleTextFace { get; }

    /// <summary>Gets the embedding mode of <see cref="InvisibleTextFace"/>; <see cref="PdfFontEmbedding.Subset"/> when there is none.</summary>
    public PdfFontEmbedding InvisibleTextEmbedding { get; }
}

/// <summary>
/// Decides from <c>OS/2.fsType</c> whether a face is embedded and how the runs of a face that may not be embedded are drawn (spec 27 FR-PDF-195,
/// FR-PDF-196, FR-PDF-201, section 6.9; chapter 12 section 6.18.5).
/// </summary>
/// <remarks>
/// <para>
/// <b>The table.</b> Installable (0x0000), editable (0x0008) and preview-and-print (0x0004) faces are embedded, in full when the no-subsetting
/// bit 0x0100 is set. A face whose only usage bit is the restricted-license bit 0x0002, and every face with the bitmap-only bit 0x0200, is not
/// embedded. When several usage bits are set, as tables before <c>OS/2</c> version 3 allow, the least restrictive applies, so 0x0006 is preview
/// and print; the same rule is applied to later versions, where the bits should be exclusive. Bit 0 and the bits above 9 are reserved and
/// ignored. The classification is <see cref="EmbeddingPolicy.Decide"/> of the font engine, shared by every target.
/// </para>
/// <para>
/// <b>Faces that may not be embedded</b> are reported once with <c>PS1205</c> and drawn per <see cref="EmbeddingPermissionSettings.Restricted"/>:
/// <see cref="RestrictedFontHandling.Outline"/> as outline paths with ActualText (<see cref="OutlineTextWriter"/>);
/// <see cref="RestrictedFontHandling.Raster"/> as a raster island with invisible text in the first embeddable face of
/// <see cref="EmbeddingPermissionSettings.FallbackFaces"/> (when there is none, as outlines with <c>PS2702</c> naming <c>Restricted</c> =
/// <c>Outline</c>); <see cref="RestrictedFontHandling.Error"/> as a failure with <c>PS2717</c>, in every profile, so a file that claims PDF/A,
/// PDF/UA or WTPDF conformance is never written with a font that breaks it (FR-PDF-305).
/// </para>
/// <para>
/// <b>Profiles.</b> Every face that the policy lets the runs show with text operators is embedded, and so is the face of the invisible text, so
/// PDF/A, PDF/UA and WTPDF output embeds every font, rendering mode 3 included (FR-PDF-201); the only fonts that are not embedded are the common
/// fonts of <see cref="CommonFontPolicy"/>, which those profiles switch off.
/// </para>
/// <para>
/// <b>Unreadable programs.</b> A face whose program does not read has no known permission; it is reported with <c>PS2719</c> and drawn as
/// outlines (FR-PDF-208), whatever <see cref="EmbeddingPermissionSettings.Restricted"/> says, because no license forbids it.
/// </para>
/// <para>
/// A decision is made once per face (the font program hash and the face index) and kept for the document. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class EmbeddingPermissionPolicy
{
    private const string RestrictedSetting = "Restricted";

    // fsType bits that the font engine reads: the usage bits 1 to 3, no subsetting (8) and bitmap only (9).
    private const int KnownBits = 0x030E;

    // A subset request with no characters; EmbeddingPolicy.Embed only reports PS1205 for a face that may not be embedded and subsets nothing.
    private static readonly SubsetRequest s_reportOnly = new(new HashSet<int>());

    private readonly EmbeddingPermissionSettings _settings;
    private readonly Dictionary<string, FontEmbeddingDecision?> _decisions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private bool _fallbackChosen;
    private IFontFaceRef? _fallback;
    private PdfFontEmbedding _fallbackEmbedding;

    /// <summary>Creates the policy of a document.</summary>
    /// <param name="settings">The settings; <see langword="null"/> for <see cref="EmbeddingPermissionSettings.Default"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="EmbeddingPermissionSettings.Embedding"/> or <see cref="EmbeddingPermissionSettings.Restricted"/> is not a defined value.</exception>
    /// <exception cref="ArgumentNullException"><see cref="EmbeddingPermissionSettings.FallbackFaces"/> is or has a <see langword="null"/> entry.</exception>
    public EmbeddingPermissionPolicy(EmbeddingPermissionSettings? settings = null)
    {
        settings ??= EmbeddingPermissionSettings.Default;
        if (!Enum.IsDefined(settings.Embedding))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Embedding, "The embedding mode is not defined.");
        }

        if (!Enum.IsDefined(settings.Restricted))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Restricted, "The restricted-font handling is not defined.");
        }

        ArgumentNullException.ThrowIfNull(settings.FallbackFaces, nameof(settings));
        foreach (IFontFaceRef face in settings.FallbackFaces)
        {
            ArgumentNullException.ThrowIfNull(face, nameof(settings));
        }

        _settings = settings;
    }

    /// <summary>Classifies the embedding permission of an <c>fsType</c> value (the table of spec 27 section 6.9).</summary>
    /// <param name="fsType">The value of <c>OS/2.fsType</c>; only its low 16 bits are read.</param>
    /// <param name="noSubsetting">Receives whether the no-subsetting bit 0x0100 is set.</param>
    /// <returns>
    /// <see cref="PdfFontPermission.BitmapOnly"/> when bit 0x0200 is set; otherwise the least restrictive usage bit that is set
    /// (<see cref="PdfFontPermission.Editable"/>, <see cref="PdfFontPermission.PreviewAndPrint"/>, <see cref="PdfFontPermission.Restricted"/>),
    /// or <see cref="PdfFontPermission.Installable"/> when none is.
    /// </returns>
    public static PdfFontPermission Classify(int fsType, out bool noSubsetting)
    {
        var permissions = (FontEmbeddingPermissions)(fsType & KnownBits);
        noSubsetting = (permissions & FontEmbeddingPermissions.NoSubsetting) != 0;
        EmbeddingDecision decision = EmbeddingPolicy.Decide(permissions, EmbeddingTarget.Pdf);
        if (decision.IsBitmapOnly)
        {
            return PdfFontPermission.BitmapOnly;
        }

        return decision.Usage switch
        {
            FontEmbeddingPermissions.Editable => PdfFontPermission.Editable,
            FontEmbeddingPermissions.PreviewAndPrint => PdfFontPermission.PreviewAndPrint,
            FontEmbeddingPermissions.Restricted => PdfFontPermission.Restricted,
            _ => PdfFontPermission.Installable,
        };
    }

    /// <summary>Tells whether a permission lets the face be embedded (FR-PDF-195, FR-PDF-196).</summary>
    /// <param name="permission">The permission.</param>
    /// <returns><see langword="true"/> for installable, editable and preview-and-print faces.</returns>
    public static bool MayEmbed(PdfFontPermission permission)
    {
        return permission is PdfFontPermission.Installable or PdfFontPermission.Editable or PdfFontPermission.PreviewAndPrint;
    }

    /// <summary>Decides how the runs of a glyph run's face are written; see <see cref="Decide(IFontFaceRef)"/>.</summary>
    /// <param name="run">The glyph run.</param>
    /// <returns>The decision, the same object for every run of an equal face.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="PdfExportException">The face may not be embedded and <c>Restricted</c> is <see cref="RestrictedFontHandling.Error"/> (<c>PS2717</c>).</exception>
    public FontEmbeddingDecision Decide(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Decide(run.Face);
    }

    /// <summary>
    /// Decides how the runs of a face are written: with text operators and the embedding mode, as outlines, or as a raster island with the face
    /// of the invisible text. The run writer asks before it chooses text operators for a face, as it asks the embedders' <c>TryOpen</c>.
    /// </summary>
    /// <param name="face">The face of a glyph run.</param>
    /// <returns>The decision, the same object for every face with the same program and face index.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="PdfExportException">The face may not be embedded and <c>Restricted</c> is <see cref="RestrictedFontHandling.Error"/> (<c>PS2717</c>); it is thrown again for every later use of the face.</exception>
    public FontEmbeddingDecision Decide(IFontFaceRef face)
    {
        ArgumentNullException.ThrowIfNull(face);
        string key = Key(face.Identity);
        if (_decisions.TryGetValue(key, out FontEmbeddingDecision? known))
        {
            return known ?? Fail(face);
        }

        FontFace? opened = Open(face);
        if (opened is null)
        {
            // FR-PDF-208: an unreadable program is drawn as outlines, which no license forbids.
            ReportOnce(DiagnosticDescriptors.FontProgramUnreadable, "PS2719|" + key);
            return Remember(key, new FontEmbeddingDecision(PdfFontPermission.Unreadable, false, PdfTextRendering.Outline, PdfFontEmbedding.Subset, null, PdfFontEmbedding.Subset));
        }

        PdfFontPermission permission = Classify((int)opened.EmbeddingPermissions, out bool noSubsetting);
        if (MayEmbed(permission))
        {
            return Remember(key, new FontEmbeddingDecision(permission, noSubsetting, PdfTextRendering.TextOperators, Mode(noSubsetting), null, PdfFontEmbedding.Subset));
        }

        // Chapter 12 section 6.18.5: PS1205 for every target, from the policy of the font engine (which subsets nothing for such a face).
        if (_settings.Diagnostics is { } reporter)
        {
            _ = EmbeddingPolicy.Embed(opened, s_reportOnly, EmbeddingTarget.Pdf, reporter);
            reporter.ThrowIfAborted();
        }

        switch (_settings.Restricted)
        {
            case RestrictedFontHandling.Raster:
                if (ChooseFallback() is { } fallback)
                {
                    return Remember(key, new FontEmbeddingDecision(permission, noSubsetting, PdfTextRendering.Raster, PdfFontEmbedding.Subset, fallback, _fallbackEmbedding));
                }

                // No face can carry the invisible text: the outlines keep the page and the text (through ActualText) instead.
                PdfSecurityHandler.ReportAdjustment(_settings.Diagnostics, RestrictedSetting, nameof(RestrictedFontHandling.Outline));
                return Remember(key, new FontEmbeddingDecision(permission, noSubsetting, PdfTextRendering.Outline, PdfFontEmbedding.Subset, null, PdfFontEmbedding.Subset));
            case RestrictedFontHandling.Error:
                _decisions.Add(key, null);
                return Fail(face);
            default:
                return Remember(key, new FontEmbeddingDecision(permission, noSubsetting, PdfTextRendering.Outline, PdfFontEmbedding.Subset, null, PdfFontEmbedding.Subset));
        }
    }

    // The face as the font engine reads it; null when the program does not read.
    private static FontFace? Open(IFontFaceRef face)
    {
        if (face is FontFace fontFace)
        {
            return fontFace;
        }

        try
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex });
            return faces.Count == 1 ? faces[0] : null;
        }
        catch (Exception e) when (e is CorruptDocumentException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static string Key(FontFaceIdentity identity)
    {
        return Convert.ToHexString(identity.ContentHash) + "#" + identity.FaceIndex.ToString(CultureInfo.InvariantCulture);
    }

    private PdfFontEmbedding Mode(bool noSubsetting)
    {
        return noSubsetting || _settings.Embedding == PdfFontEmbedding.Full ? PdfFontEmbedding.Full : PdfFontEmbedding.Subset;
    }

    private FontEmbeddingDecision Remember(string key, FontEmbeddingDecision decision)
    {
        _decisions.Add(key, decision);
        return decision;
    }

    // The first candidate that reads and may be embedded, chosen once for the document; candidates that do not read are skipped without a report.
    private IFontFaceRef? ChooseFallback()
    {
        if (_fallbackChosen)
        {
            return _fallback;
        }

        _fallbackChosen = true;
        foreach (IFontFaceRef candidate in _settings.FallbackFaces)
        {
            FontFace? opened = Open(candidate);
            if (opened is null)
            {
                continue;
            }

            if (MayEmbed(Classify((int)opened.EmbeddingPermissions, out bool noSubsetting)))
            {
                _fallback = candidate;
                _fallbackEmbedding = Mode(noSubsetting);
                break;
            }
        }

        return _fallback;
    }

    private FontEmbeddingDecision Fail(IFontFaceRef face)
    {
        string family = MessageText.Sanitize(face.Identity.Family);
        PdfExportException.Throw(
            _settings.Diagnostics,
            DiagnosticDescriptors.FontMayNotBeEmbedded,
            "The fsType of the font '" + family + "' forbids embedding its outlines.");
        return null!;
    }

    private void ReportOnce(DiagnosticDescriptor descriptor, string key)
    {
        DiagnosticsReporter? reporter = _settings.Diagnostics;
        if (reporter is null || !_reported.Add(key))
        {
            return;
        }

        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, deduplicationKey: key);
        }

        reporter.ThrowIfAborted();
    }
}
