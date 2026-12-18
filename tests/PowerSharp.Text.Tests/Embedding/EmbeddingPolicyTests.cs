// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The <c>fsType</c> embedding policy (T12.06.08, FR-LYT-362): the table of chapter 12 section 6.18.5 for every target, the least
/// restrictive of the legacy usage bits, PS1205 for faces that may not be embedded and the whole font for faces that may not be subset.
/// </summary>
/// <remarks>
/// The expected decisions are the rows of the table of section 6.18.5 and the OpenType rule for several usage bits (the least
/// restrictive applies), written out for each <c>fsType</c> value. The faces are small CFF fonts whose <c>OS/2</c> <c>fsType</c> the
/// test sets.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EmbeddingPolicyTests
{
    private static readonly EmbeddingTarget[] s_targets = [EmbeddingTarget.Pptx, EmbeddingTarget.Pdf, EmbeddingTarget.Xps, EmbeddingTarget.Svg, EmbeddingTarget.Html];

    [TestMethod]
    [Requirement("FR-LYT-362")]
    [DataRow(0x0000, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.Installable, false, DisplayName = "Installable")]
    [DataRow(0x0008, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.Editable, false, DisplayName = "Editable")]
    [DataRow(0x0004, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.PreviewAndPrint, false, DisplayName = "Preview and print")]
    [DataRow(0x0002, EmbeddingAction.DoNotEmbed, FontEmbeddingPermissions.Restricted, false, DisplayName = "Restricted only")]
    [DataRow(0x0006, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.PreviewAndPrint, false, DisplayName = "Restricted and preview: the less restrictive")]
    [DataRow(0x000A, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.Editable, false, DisplayName = "Restricted and editable")]
    [DataRow(0x000C, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.Editable, false, DisplayName = "Preview and editable")]
    [DataRow(0x000E, EmbeddingAction.EmbedSubset, FontEmbeddingPermissions.Editable, false, DisplayName = "Every usage bit")]
    [DataRow(0x0100, EmbeddingAction.EmbedFull, FontEmbeddingPermissions.Installable, false, DisplayName = "No subsetting")]
    [DataRow(0x0104, EmbeddingAction.EmbedFull, FontEmbeddingPermissions.PreviewAndPrint, false, DisplayName = "No subsetting, preview and print")]
    [DataRow(0x0102, EmbeddingAction.DoNotEmbed, FontEmbeddingPermissions.Restricted, false, DisplayName = "No subsetting, restricted")]
    [DataRow(0x0200, EmbeddingAction.DoNotEmbed, FontEmbeddingPermissions.Installable, true, DisplayName = "Bitmap only")]
    [DataRow(0x0308, EmbeddingAction.DoNotEmbed, FontEmbeddingPermissions.Editable, true, DisplayName = "Bitmap only, no subsetting, editable")]
    public void Decide_FollowsTheTableForEveryTarget(int fsType, EmbeddingAction action, FontEmbeddingPermissions usage, bool bitmapOnly)
    {
        foreach (EmbeddingTarget target in s_targets)
        {
            EmbeddingDecision decision = EmbeddingPolicy.Decide((FontEmbeddingPermissions)fsType, target);

            Assert.AreEqual(action, decision.Action, target.ToString());
            Assert.AreEqual(usage, decision.Usage, target.ToString());
            Assert.AreEqual(bitmapOnly, decision.IsBitmapOnly, target.ToString());
            Assert.AreEqual(action != EmbeddingAction.DoNotEmbed, decision.CanEmbed, target.ToString());
            Assert.AreEqual(action != EmbeddingAction.DoNotEmbed && usage == FontEmbeddingPermissions.PreviewAndPrint, decision.RequiresReadOnly, target.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void Decide_RejectsAnUndefinedTarget()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EmbeddingPolicy.Decide(FontEmbeddingPermissions.Installable, (EmbeddingTarget)5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EmbeddingPolicy.Decide(FontEmbeddingPermissions.Installable, (EmbeddingTarget)(-1)));
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void Embed_RestrictedFace_IsNotEmbedded_WithPs1205ForEachTarget()
    {
        FontFace face = Face(0x0002);
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        foreach (EmbeddingTarget target in s_targets)
        {
            Assert.IsNull(EmbeddingPolicy.Embed(face, Request(), target, reporter));
            Assert.IsNull(EmbeddingPolicy.Embed(face, Request(), target, reporter), "Asked twice, reported once.");
        }

        IReadOnlyList<Diagnostic> reported = SfntTestFonts.Of(sink, "PS1205");
        Assert.HasCount(s_targets.Length, reported);
        for (int i = 0; i < s_targets.Length; i++)
        {
            Assert.AreEqual(DiagnosticSeverity.Warning, reported[i].Severity);
            Assert.AreEqual(s_targets[i].ToString(), Argument(reported[i], "target"));
            Assert.AreEqual("Restricted", Argument(reported[i], "fsType"));
            Assert.AreEqual(face.FullName, Argument(reported[i], "font"));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void Embed_BitmapOnlyFace_IsNotEmbedded_ReportedToTheReporterOfTheFace()
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = Face(0x0200, sink);

        Assert.IsNull(EmbeddingPolicy.Embed(face, Request(), EmbeddingTarget.Pdf));

        Diagnostic reported = SfntTestFonts.Of(sink, "PS1205").Single();
        Assert.AreEqual("BitmapOnly", Argument(reported, "fsType"));
        Assert.AreEqual("Pdf", Argument(reported, "target"));
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void Embed_NoSubsetting_EmbedsTheWholeFont()
    {
        var sink = new CollectingDiagnosticsSink();
        FontFace face = Face(0x0104, sink);

        FontSubset whole = EmbeddingPolicy.Embed(face, Request(), EmbeddingTarget.Pptx, new DiagnosticsReporter(sink))!;

        CollectionAssert.AreEqual(face.GetFontProgram().ToArray(), whole.FontProgram.ToArray());
        Assert.AreSame(face, whole.Face);
        Assert.AreEqual(face.GlyphCount, whole.GlyphCount);
        Assert.IsTrue(whole.RetainsGlyphIds);
        CollectionAssert.AreEqual(Enumerable.Range(0, face.GlyphCount).Select(static g => (ushort)g).ToArray(), whole.KeptGlyphs.ToArray());
        Assert.IsTrue(whole.TryGetSubsetGlyphId(2, out ushort mapped));
        Assert.AreEqual(2, mapped);
        Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1205"));
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void Embed_EmbeddableFace_IsSubset()
    {
        foreach (int fsType in new[] { 0x0000, 0x0004, 0x0008 })
        {
            var sink = new CollectingDiagnosticsSink();
            FontFace face = Face(fsType, sink);

            FontSubset subset = EmbeddingPolicy.Embed(face, Request(), EmbeddingTarget.Html)!;

            CollectionAssert.AreEqual(FontSubsetter.Subset(face, Request()).FontProgram.ToArray(), subset.FontProgram.ToArray());
            Assert.AreEqual(2, subset.GlyphCount, ".notdef and glyph 1");
            Assert.IsEmpty(SfntTestFonts.Of(sink, "PS1205"));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-362")]
    public void Embed_RejectsNullArguments()
    {
        FontFace face = Face(0);

        Assert.ThrowsExactly<ArgumentNullException>(() => EmbeddingPolicy.Embed(null!, Request(), EmbeddingTarget.Pdf));
        Assert.ThrowsExactly<ArgumentNullException>(() => EmbeddingPolicy.Embed(face, null!, EmbeddingTarget.Pdf));
        Assert.ThrowsExactly<ArgumentNullException>(() => EmbeddingPolicy.Embed(face, new SubsetRequest(null!), EmbeddingTarget.Pdf));
    }

    private static SubsetRequest Request()
    {
        return new SubsetRequest(new HashSet<int>(), new HashSet<ushort> { 1 });
    }

    private static string? Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.FirstOrDefault(a => a.Key == name).Value;
    }

    /// <summary>A CFF font of three glyphs whose <c>OS/2</c> table has the <c>fsType</c>.</summary>
    private static FontFace Face(int fsType, CollectingDiagnosticsSink? sink = null)
    {
        CffFontBuilder builder = CffTestFonts.WithGlyph(Cs.Build(0, 0, "rmoveto", 100, 0, "rlineto", 0, 100, "rlineto", "endchar"));
        builder.Glyphs.Add(Cs.Build(0, 0, "rmoveto", 50, 0, "rlineto", "endchar"));
        byte[] program = FontFace.LoadCff(builder.Build()).GetFontProgram().ToArray();
        List<(string Tag, byte[] Data)> tables = Woff2TestEncoder.ReadTables(program);
        int os2 = tables.FindIndex(static t => t.Tag == "OS/2");
        byte[] data = tables[os2].Data;
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(8), (ushort)fsType);
        FontFace face = FontFace.Load(SfntTestFonts.Font(SfntTestFonts.OpenTypeCff, tables), new FontLoadOptions { Diagnostics = sink ?? new CollectingDiagnosticsSink() })[0];
        Assert.AreEqual((FontEmbeddingPermissions)fsType, face.EmbeddingPermissions);
        return face;
    }
}
