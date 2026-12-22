// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the embedding permissions of restricted fonts (T27.09.06, spec 27 FR-PDF-195, FR-PDF-196, FR-PDF-201, section 6.9): the
/// <c>fsType</c> table including multi-bit legacy values, the embedding mode, the three branches of <c>Restricted</c>, the face of the invisible
/// text and the diagnostics <c>PS1205</c>, <c>PS2702</c>, <c>PS2717</c> and <c>PS2719</c>.
/// </summary>
/// <remarks>
/// The expected permissions are read off the table of section 6.9 and the OpenType rule for legacy values (the least restrictive usage bit
/// applies; bit 0x0200 forbids the outlines whatever the usage bits say); the faces are written by <see cref="SyntheticTrueTypeFont"/> with
/// the <c>fsType</c> under test.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddingPermissionPolicyTests
{
    // A face whose program is not a font, so its permission cannot be read.
    private sealed class UnreadableFace : IFontFaceRef
    {
        public UnreadableFace(string family = "Broken")
        {
            Program = FontProgram.Create(FontProgramFormat.TrueType, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            Identity = FontFaceIdentity.ForProgram(family, 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, Program);
        }

        public FontFaceIdentity Identity { get; }

        public int UnitsPerEm => 1000;

        public int GlyphCount => 4;

        public FontFaceMetrics Metrics { get; } = new(0.8f, -0.2f, 0.1f);

        public FontProgram Program { get; }

        public Path GetOutline(uint glyphId)
        {
            return Path.Empty;
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return 0.5f;
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return 1f;
        }
    }

    private static FontFace Face(int fsType, string family = "Synth")
    {
        return FontFace.Load(SyntheticTrueTypeFont.Build(postScriptName: family + "-Regular", family: family, fsType: fsType)).Single();
    }

    private static EmbeddingPermissionPolicy Policy(
        RecordingDiagnosticsSink sink,
        RestrictedFontHandling restricted = RestrictedFontHandling.Outline,
        PdfFontEmbedding embedding = PdfFontEmbedding.Subset,
        params IFontFaceRef[] fallbacks)
    {
        return new EmbeddingPermissionPolicy(new EmbeddingPermissionSettings
        {
            Embedding = embedding,
            Restricted = restricted,
            FallbackFaces = fallbacks,
            Diagnostics = new DiagnosticsReporter(sink),
        });
    }

    // The fsType table ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-196")]
    [DataRow(0x0000, (int)PdfFontPermission.Installable, false, DisplayName = "0x0000 installable")]
    [DataRow(0x0008, (int)PdfFontPermission.Editable, false, DisplayName = "0x0008 editable")]
    [DataRow(0x0004, (int)PdfFontPermission.PreviewAndPrint, false, DisplayName = "0x0004 preview and print")]
    [DataRow(0x0002, (int)PdfFontPermission.Restricted, false, DisplayName = "0x0002 restricted license")]
    [DataRow(0x0100, (int)PdfFontPermission.Installable, true, DisplayName = "0x0100 installable, no subsetting")]
    [DataRow(0x0200, (int)PdfFontPermission.BitmapOnly, false, DisplayName = "0x0200 bitmap only")]
    [DataRow(0x0006, (int)PdfFontPermission.PreviewAndPrint, false, DisplayName = "0x0006 legacy restricted + preview: least restrictive")]
    [DataRow(0x000A, (int)PdfFontPermission.Editable, false, DisplayName = "0x000A legacy restricted + editable")]
    [DataRow(0x000C, (int)PdfFontPermission.Editable, false, DisplayName = "0x000C legacy preview + editable")]
    [DataRow(0x000E, (int)PdfFontPermission.Editable, false, DisplayName = "0x000E legacy all usage bits")]
    [DataRow(0x0003, (int)PdfFontPermission.Restricted, false, DisplayName = "0x0003 reserved bit 0 + restricted")]
    [DataRow(0x0001, (int)PdfFontPermission.Installable, false, DisplayName = "0x0001 reserved bit 0 only")]
    [DataRow(0x0102, (int)PdfFontPermission.Restricted, true, DisplayName = "0x0102 restricted, no subsetting")]
    [DataRow(0x0104, (int)PdfFontPermission.PreviewAndPrint, true, DisplayName = "0x0104 preview, no subsetting")]
    [DataRow(0x0108, (int)PdfFontPermission.Editable, true, DisplayName = "0x0108 editable, no subsetting")]
    [DataRow(0x0202, (int)PdfFontPermission.BitmapOnly, false, DisplayName = "0x0202 bitmap only + restricted")]
    [DataRow(0x0208, (int)PdfFontPermission.BitmapOnly, false, DisplayName = "0x0208 bitmap only + editable")]
    [DataRow(0x0304, (int)PdfFontPermission.BitmapOnly, true, DisplayName = "0x0304 bitmap only + no subsetting + preview")]
    [DataRow(0x0400, (int)PdfFontPermission.Installable, false, DisplayName = "0x0400 reserved bit 10")]
    [DataRow(0xFC00, (int)PdfFontPermission.Installable, false, DisplayName = "0xFC00 reserved bits 10 to 15")]
    [DataRow(0xFFFF, (int)PdfFontPermission.BitmapOnly, true, DisplayName = "0xFFFF every bit")]
    public void Classify_FollowsTheTableOfSection69(int fsType, int expected, bool expectedNoSubsetting)
    {
        PdfFontPermission permission = EmbeddingPermissionPolicy.Classify(fsType, out bool noSubsetting);

        Assert.AreEqual((PdfFontPermission)expected, permission);
        Assert.AreEqual(expectedNoSubsetting, noSubsetting);
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-196")]
    [DataRow((int)PdfFontPermission.Installable, true)]
    [DataRow((int)PdfFontPermission.Editable, true)]
    [DataRow((int)PdfFontPermission.PreviewAndPrint, true)]
    [DataRow((int)PdfFontPermission.Restricted, false)]
    [DataRow((int)PdfFontPermission.BitmapOnly, false)]
    [DataRow((int)PdfFontPermission.Unreadable, false)]
    public void MayEmbed_OnlyInstallableEditableAndPreviewFaces(int permission, bool expected)
    {
        Assert.AreEqual(expected, EmbeddingPermissionPolicy.MayEmbed((PdfFontPermission)permission));
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-196")]
    [DataRow(0x0000, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0008, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0004, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0006, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x000A, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0100, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Full)]
    [DataRow(0x0104, (int)PdfTextRendering.TextOperators, (int)PdfFontEmbedding.Full)]
    [DataRow(0x0002, (int)PdfTextRendering.Outline, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0102, (int)PdfTextRendering.Outline, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0200, (int)PdfTextRendering.Outline, (int)PdfFontEmbedding.Subset)]
    [DataRow(0x0208, (int)PdfTextRendering.Outline, (int)PdfFontEmbedding.Subset)]
    public void Decide_ReadsFsTypeFromTheFace(int fsType, int rendering, int embedding)
    {
        RecordingDiagnosticsSink sink = new();

        FontEmbeddingDecision decision = Policy(sink).Decide(Face(fsType));

        Assert.AreEqual((PdfTextRendering)rendering, decision.Rendering);
        Assert.AreEqual((PdfTextRendering)rendering == PdfTextRendering.TextOperators, decision.IsEmbedded);
        Assert.AreEqual((PdfFontEmbedding)embedding, decision.Embedding);
        Assert.IsNull(decision.InvisibleTextFace);
    }

    [TestMethod]
    [Requirement("FR-PDF-185")]
    [Requirement("FR-PDF-196")]
    public void Decide_FullOption_EmbedsEveryEmbeddableFaceInFull()
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink, embedding: PdfFontEmbedding.Full);

        Assert.AreEqual(PdfFontEmbedding.Full, policy.Decide(Face(0x0000)).Embedding);
        Assert.AreEqual(PdfFontEmbedding.Full, policy.Decide(Face(0x0004)).Embedding);
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    public void Decide_IsMadeOncePerFace_AndPS1205IsReportedOnce()
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink);
        byte[] program = SyntheticTrueTypeFont.Build(fsType: 0x0002);

        // Two face objects over the same program are one face.
        FontEmbeddingDecision first = policy.Decide(FontFace.Load(program).Single());
        FontEmbeddingDecision second = policy.Decide(FontFace.Load(program).Single());

        Assert.AreSame(first, second);
        Assert.AreEqual(PdfFontPermission.Restricted, first.Permission);
        Assert.AreEqual(PdfTextRendering.Outline, first.Rendering);
        sink.AssertCodes("PS1205");
        sink.AssertArgument("PS1205", "target", "Pdf");
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    public void Decide_OfARun_IsTheDecisionOfItsFace()
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink);
        FontFace face = Face(0x0200);
        var run = GlyphRun.Create(face, 12f, [1u], GlyphPositions.FromAdvances([7.2f]), new PointF(0f, 10f), GlyphOrientation.Horizontal, 0, null, "A", [new GlyphCluster(0, 1)]);

        Assert.AreSame(policy.Decide(face), policy.Decide(run));
        Assert.AreEqual(PdfFontPermission.BitmapOnly, policy.Decide(run).Permission);
    }

    // Restricted = Raster -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-201")]
    public void Raster_UsesTheFirstEmbeddableFallback_WhichIsItselfEmbedded()
    {
        RecordingDiagnosticsSink sink = new();
        FontFace restrictedFallback = Face(0x0002, "NoEmbed");
        FontFace fullOnlyFallback = Face(0x0104, "FullOnly");
        FontFace later = Face(0x0000, "Later");
        EmbeddingPermissionPolicy policy = Policy(sink, RestrictedFontHandling.Raster, PdfFontEmbedding.Subset, restrictedFallback, new UnreadableFace(), fullOnlyFallback, later);

        FontEmbeddingDecision decision = policy.Decide(Face(0x0002));

        Assert.AreEqual(PdfTextRendering.Raster, decision.Rendering);
        Assert.IsFalse(decision.IsEmbedded);
        Assert.AreSame(fullOnlyFallback, decision.InvisibleTextFace);

        // FR-PDF-185: the fallback forbids subsetting, so the invisible text embeds it whole.
        Assert.AreEqual(PdfFontEmbedding.Full, decision.InvisibleTextEmbedding);

        // FR-PDF-201: the face of the invisible text (rendering mode 3) is an embedded font like any other.
        FontEmbeddingDecision invisible = policy.Decide(decision.InvisibleTextFace!);
        Assert.IsTrue(invisible.IsEmbedded);
        Assert.AreEqual(PdfFontEmbedding.Full, invisible.Embedding);

        // Candidates are only probed: neither the unreadable nor the restricted one is reported.
        sink.AssertCodes("PS1205");
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    public void Raster_ChoosesTheFallbackOnceForTheDocument()
    {
        RecordingDiagnosticsSink sink = new();
        FontFace fallback = Face(0x0008, "Fallback");
        EmbeddingPermissionPolicy policy = Policy(sink, RestrictedFontHandling.Raster, PdfFontEmbedding.Subset, fallback);

        FontEmbeddingDecision restricted = policy.Decide(Face(0x0002, "One"));
        FontEmbeddingDecision bitmapOnly = policy.Decide(Face(0x0200, "Two"));

        Assert.AreSame(fallback, restricted.InvisibleTextFace);
        Assert.AreSame(fallback, bitmapOnly.InvisibleTextFace);
        Assert.AreEqual(PdfFontEmbedding.Subset, restricted.InvisibleTextEmbedding);
        Assert.AreEqual(PdfTextRendering.Raster, bitmapOnly.Rendering);
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    public void Raster_WithoutAnEmbeddableFallback_DrawsOutlinesWithPS2702()
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink, RestrictedFontHandling.Raster, PdfFontEmbedding.Subset, Face(0x0200, "Bitmap"), new UnreadableFace());

        FontEmbeddingDecision decision = policy.Decide(Face(0x0002));

        Assert.AreEqual(PdfTextRendering.Outline, decision.Rendering);
        Assert.IsNull(decision.InvisibleTextFace);
        sink.AssertCodes("PS1205", "PS2702");
        sink.AssertArgument("PS2702", "setting", "Restricted");
        sink.AssertArgument("PS2702", "value", "Outline");
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    public void Raster_DoesNotChangeEmbeddableFaces()
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink, RestrictedFontHandling.Raster, PdfFontEmbedding.Subset, Face(0x0000, "Fallback"));

        FontEmbeddingDecision decision = policy.Decide(Face(0x0004));

        Assert.AreEqual(PdfTextRendering.TextOperators, decision.Rendering);
        Assert.IsNull(decision.InvisibleTextFace);
        sink.AssertNone();
    }

    // Restricted = Error --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-305")]
    [DataRow(0x0002)]
    [DataRow(0x0200)]
    [DataRow(0x0208)]
    public void Error_FailsWithPS2717_EveryTimeTheFaceIsUsed(int fsType)
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink, RestrictedFontHandling.Error);
        FontFace face = Face(fsType, "Licensed");

        PdfExportException first = Assert.ThrowsExactly<PdfExportException>(() => policy.Decide(face));
        PdfExportException second = Assert.ThrowsExactly<PdfExportException>(() => policy.Decide(face));

        Assert.AreEqual("PS2717", first.Code.ToString());
        Assert.AreEqual("PS2717", second.Code.ToString());
        StringAssert.Contains(first.Message, "Licensed", StringComparison.Ordinal);
        Assert.AreEqual(DiagnosticSeverity.Error, sink.With("PS2717")[0].Severity);
        Assert.AreEqual(1, sink.With("PS1205").Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-195")]
    [Requirement("FR-PDF-196")]
    public void Error_LetsEmbeddableFacesThrough()
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink, RestrictedFontHandling.Error);

        Assert.IsTrue(policy.Decide(Face(0x0006)).IsEmbedded);
        sink.AssertNone();
    }

    // Unreadable programs -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-208")]
    [DataRow((int)RestrictedFontHandling.Outline)]
    [DataRow((int)RestrictedFontHandling.Raster)]
    [DataRow((int)RestrictedFontHandling.Error)]
    public void UnreadableProgram_IsDrawnAsOutlinesWithPS2719Once(int restricted)
    {
        RecordingDiagnosticsSink sink = new();
        EmbeddingPermissionPolicy policy = Policy(sink, (RestrictedFontHandling)restricted);
        UnreadableFace face = new();

        FontEmbeddingDecision decision = policy.Decide(face);
        _ = policy.Decide(new UnreadableFace());

        Assert.AreEqual(PdfFontPermission.Unreadable, decision.Permission);
        Assert.AreEqual(PdfTextRendering.Outline, decision.Rendering);
        sink.AssertCodes("PS2719");
    }

    // Arguments -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Constructor_RejectsUndefinedSettings()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EmbeddingPermissionPolicy(new EmbeddingPermissionSettings { Restricted = (RestrictedFontHandling)7 }));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new EmbeddingPermissionPolicy(new EmbeddingPermissionSettings { Embedding = (PdfFontEmbedding)7 }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new EmbeddingPermissionPolicy(new EmbeddingPermissionSettings { FallbackFaces = [null!] }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new EmbeddingPermissionPolicy().Decide((IFontFaceRef)null!));
    }

    [TestMethod]
    public void Decide_WithoutAReporter_ReportsNothingAndStillDecides()
    {
        EmbeddingPermissionPolicy policy = new();

        Assert.AreEqual(PdfTextRendering.Outline, policy.Decide(Face(0x0002)).Rendering);
        Assert.AreEqual(PdfTextRendering.Outline, policy.Decide(new UnreadableFace()).Rendering);
        PdfExportException error = Assert.ThrowsExactly<PdfExportException>(
            () => new EmbeddingPermissionPolicy(new EmbeddingPermissionSettings { Restricted = RestrictedFontHandling.Error }).Decide(Face(0x0002)));
        Assert.AreEqual("PS2717", error.Code.ToString());
    }
}
