// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The selection of the math font of a run (T19.12.02, FR-MTH-181): the run's typeface when it has a <c>MATH</c> table, the first
/// available font of the fallback list with PS1905, the degraded mode otherwise. The providers are fixtures that map family names to
/// faces of <see cref="MathTestFont"/> (with and without a <c>MATH</c> table) and record the families that they were asked for.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathFontSelectorTests
{
    // The built-in list of chapter 19 section 6.7, written out here so that the test does not compare the code with itself.
    private static readonly string[] s_builtIn =
    [
        "Cambria Math", "STIX Two Math", "Latin Modern Math", "XITS Math", "Libertinus Math",
        "TeX Gyre Termes Math", "TeX Gyre Pagella Math", "Fira Math", "Noto Sans Math", "Asana Math",
    ];

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void BuiltInFallbackFonts_AreTheListOfChapter19()
    {
        CollectionAssert.AreEqual(s_builtIn, MathFontSelector.BuiltInFallbackFonts.ToArray());
        CollectionAssert.AreEqual(s_builtIn, new MathFontSelector(new FixtureProvider()).FallbackFonts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_ConfiguredFonts_ReplaceTheBuiltInList()
    {
        var options = new FontOptions { MathFallbackFonts = ["My Math", "Other Math"] };

        Assert.AreEqual(2, new MathFontSelector(new FixtureProvider(), options).FallbackFonts.Count);
        CollectionAssert.AreEqual(options.MathFallbackFonts.ToArray(), new MathFontSelector(new FixtureProvider(), options).FallbackFonts.ToArray());
        Assert.AreEqual("Other Math", new MathFontSelector(new FixtureProvider(), options).FallbackFonts[1]);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_RunTypefaceWithMathTable_IsTheMathFont()
    {
        FontFace math = Load(withMath: true);
        FixtureProvider provider = new FixtureProvider().Add("Cambria Math", math).Add("STIX Two Math", Load(withMath: true));
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, reporter: new DiagnosticsReporter(sink));

        MathFontSelection selection = selector.Select(new FontRequest("cambria math"));

        Assert.AreEqual(MathFontSource.RunFont, selection.Source);
        Assert.IsFalse(selection.IsDegraded);
        Assert.IsNotNull(selection.Math);
        Assert.AreSame(math, selection.Math.Face);
        Assert.AreSame(math, selection.TextFace);
        Assert.AreEqual(0, sink.Count);
        AssertRequested(provider, "cambria math");
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_ResolvedFaceWithMathTable_IsTheMathFontWithoutALookup()
    {
        FontFace math = Load(withMath: true);
        var provider = new FixtureProvider();
        var selector = new MathFontSelector(provider);

        MathFontSelection selection = selector.Select(math, new FontRequest("Whatever"));

        Assert.AreEqual(MathFontSource.RunFont, selection.Source);
        Assert.AreSame(math, selection.Math!.Face);
        Assert.AreEqual(0, provider.Requested.Length);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_RunTypefaceWithoutMathTable_UsesTheFirstAvailableBuiltInFont_AndReportsPS1905()
    {
        FontFace text = Load(withMath: false);
        FontFace stix = Load(withMath: true);
        FontFace latinModern = Load(withMath: true);
        FixtureProvider provider = new FixtureProvider()
            .Add("Calibri", text)
            .Add("STIX Two Math", stix)
            .Add("Latin Modern Math", latinModern);
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, reporter: new DiagnosticsReporter(sink));

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));

        Assert.AreEqual(MathFontSource.FallbackFont, selection.Source);
        Assert.IsFalse(selection.IsDegraded);
        Assert.AreSame(stix, selection.Math!.Face, "Cambria Math is not available, STIX Two Math is the next of the list.");
        Assert.AreSame(text, selection.TextFace);
        AssertRequested(provider, "Calibri", "Cambria Math", "STIX Two Math");
        sink.AssertCount("PS1905", 1);
        Assert.AreEqual(1, sink.Count);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("Requested math font not found; a fallback math font was used.", diagnostic.Message);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_ConfiguredList_IsUsedInsteadOfTheBuiltInOne()
    {
        FontFace other = Load(withMath: true);
        FixtureProvider provider = new FixtureProvider()
            .Add("Calibri", Load(withMath: false))
            .Add("Cambria Math", Load(withMath: true))
            .Add("Other Math", other);
        var sink = new RecordingDiagnosticsSink();
        var options = new FontOptions { MathFallbackFonts = ["My Math", "Other Math", "Third Math"] };
        var selector = new MathFontSelector(provider, options, new DiagnosticsReporter(sink));

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));

        Assert.AreEqual(MathFontSource.FallbackFont, selection.Source);
        Assert.AreSame(other, selection.Math!.Face);
        AssertRequested(provider, "Calibri", "My Math", "Other Math");
        sink.AssertCount("PS1905", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_FallbackFamilyWithoutMathTable_IsSkipped()
    {
        FontFace real = Load(withMath: true);
        FixtureProvider provider = new FixtureProvider()
            .Add("Calibri", Load(withMath: false))
            .Add("Cambria Math", Load(withMath: false))
            .Add("STIX Two Math", real);
        var selector = new MathFontSelector(provider);

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));

        Assert.AreEqual(MathFontSource.FallbackFont, selection.Source);
        Assert.AreSame(real, selection.Math!.Face);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_RunTypefaceNotFound_StillUsesAFallbackMathFont_AndReportsPS1905()
    {
        FontFace math = Load(withMath: true);
        FixtureProvider provider = new FixtureProvider().Add("Asana Math", math);
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, reporter: new DiagnosticsReporter(sink));

        MathFontSelection selection = selector.Select(new FontRequest("Missing Font"));

        Assert.AreEqual(MathFontSource.FallbackFont, selection.Source);
        Assert.AreSame(math, selection.Math!.Face);
        Assert.IsNull(selection.TextFace);
        Assert.AreEqual("Asana Math", provider.Requested[^1]);
        Assert.AreEqual(1 + s_builtIn.Length, provider.Requested.Length, "Asana Math is the last of the built-in list.");
        sink.AssertCount("PS1905", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_NoFontWithMathTable_IsDegraded_WithTheTextFace()
    {
        FontFace text = Load(withMath: false);
        FixtureProvider provider = new FixtureProvider().Add("Calibri", text).Add("Fira Math", Load(withMath: false));
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, reporter: new DiagnosticsReporter(sink));

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));

        Assert.AreEqual(MathFontSource.Degraded, selection.Source);
        Assert.IsTrue(selection.IsDegraded);
        Assert.IsNull(selection.Math);
        Assert.AreSame(text, selection.TextFace);
        AssertRequested(provider, ["Calibri", .. s_builtIn]);
        Assert.AreEqual(0, sink.Count, "PS1905 only reports a fallback that was used; PS1906 belongs to the degraded layout.");
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_NothingAtAll_IsDegradedWithoutAFace()
    {
        var selector = new MathFontSelector(new FixtureProvider());

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));

        Assert.AreEqual(MathFontSource.Degraded, selection.Source);
        Assert.IsNull(selection.Math);
        Assert.IsNull(selection.TextFace);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_RepeatedRequests_ReportOnceAndSearchOnce()
    {
        FixtureProvider provider = new FixtureProvider().Add("Calibri", Load(withMath: false)).Add("XITS Math", Load(withMath: true));
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, reporter: new DiagnosticsReporter(sink));

        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(MathFontSource.FallbackFont, selector.Select(new FontRequest("Calibri")).Source);
        }

        sink.AssertCount("PS1905", 1);
        Assert.AreEqual(3 + 4, provider.Requested.Length, "Three lookups of the run and one search of four families of the list.");
        Assert.AreEqual(1, provider.Requested.Count(f => f == "XITS Math"));
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_ProviderThatChanged_IsSearchedAgain()
    {
        FontFace math = Load(withMath: true);
        FixtureProvider provider = new FixtureProvider().Add("Calibri", Load(withMath: false));
        var selector = new MathFontSelector(provider);

        Assert.AreEqual(MathFontSource.Degraded, selector.Select(new FontRequest("Calibri")).Source);

        provider.Add("Noto Sans Math", math);
        provider.Version++;

        MathFontSelection selection = selector.Select(new FontRequest("Calibri"));
        Assert.AreEqual(MathFontSource.FallbackFont, selection.Source);
        Assert.AreSame(math, selection.Math!.Face);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_DifferentRequestedFamilies_AreReportedEach()
    {
        FixtureProvider provider = new FixtureProvider()
            .Add("Calibri", Load(withMath: false))
            .Add("Arial", Load(withMath: false))
            .Add("Cambria Math", Load(withMath: true));
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, reporter: new DiagnosticsReporter(sink));

        _ = selector.Select(new FontRequest("Calibri"));
        _ = selector.Select(new FontRequest("Arial"));
        _ = selector.Select(new FontRequest("calibri"));

        sink.AssertCount("PS1905", 2);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_WithoutAReporter_StillSelects()
    {
        FixtureProvider provider = new FixtureProvider().Add("Calibri", Load(withMath: false)).Add("Cambria Math", Load(withMath: true));
        var selector = new MathFontSelector(provider);

        Assert.AreEqual(MathFontSource.FallbackFont, selector.Select(new FontRequest("Calibri")).Source);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_InvalidArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new MathFontSelector(null!));
        var selector = new MathFontSelector(new FixtureProvider());
        Assert.ThrowsExactly<ArgumentException>(() => selector.Select(new FontRequest(string.Empty)));
        Assert.ThrowsExactly<ArgumentException>(() => selector.Select(new FontRequest("  ")));
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_WithTheTestFontProvider_UsesADocumentMathFont()
    {
        FontFace math = Load(withMath: true);
        IFontProvider provider = TestFonts.WithDocumentFonts([math]);
        FontOptions options = TestFonts.Options with { MathFallbackFonts = ["Math Test"] };
        var sink = new RecordingDiagnosticsSink();
        var selector = new MathFontSelector(provider, options, new DiagnosticsReporter(sink));

        MathFontSelection own = selector.Select(new FontRequest("Math Test"));
        Assert.AreEqual(MathFontSource.RunFont, own.Source);
        Assert.AreEqual(0, sink.Count);

        MathFontSelection text = selector.Select(new FontRequest(TestFonts.DefaultRegularFamily));
        Assert.AreEqual(MathFontSource.FallbackFont, text.Source);
        Assert.IsNotNull(text.TextFace);
        Assert.AreEqual(TestFonts.DefaultRegularFamily, text.TextFace.FamilyName);
        Assert.AreEqual("Math Test", text.Math!.Face.FamilyName);
        sink.AssertCount("PS1905", 1);
    }

    [TestMethod]
    [Requirement("FR-MTH-181")]
    public void Select_WithTheTestFontProviderAndNoMathFont_IsDegradedInTheTextFont()
    {
        var selector = new MathFontSelector(TestFonts.Provider, TestFonts.Options);

        MathFontSelection selection = selector.Select(new FontRequest(TestFonts.DefaultRegularFamily));

        Assert.AreEqual(MathFontSource.Degraded, selection.Source);
        Assert.IsNull(selection.Math);
        Assert.IsNotNull(selection.TextFace);
        Assert.AreEqual(TestFonts.DefaultRegularFamily, selection.TextFace.FamilyName);
    }

    private static void AssertRequested(FixtureProvider provider, params ReadOnlySpan<string> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), provider.Requested, "The families that the provider was asked for, in order.");
    }

    private static FontFace Load(bool withMath)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(MathTestFont.Create(withMath ? MathTestFont.Table() : null), new FontLoadOptions());
        return Assert.ContainsSingle(faces);
    }

    /// <summary>A provider with fixed families: a lookup ignores case and the style, and is recorded in the order that it was asked.</summary>
    private sealed class FixtureProvider : IFontProvider
    {
        private readonly Dictionary<string, FontFace> _faces = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentQueue<string> _requested = new();

        public long Version { get; set; } = 1;

        public string[] Requested => _requested.ToArray();

        public FixtureProvider Add(string family, FontFace face)
        {
            _faces[family] = face;
            return this;
        }

        public FontResolution Resolve(in FontRequest request)
        {
            _requested.Enqueue(request.Family);
            return new FontResolution(_faces.GetValueOrDefault(request.Family), request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return null;
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return [];
        }
    }
}
