// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Imaging.Tests.Codecs.Png;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;
using ImageInterpolation = PowerSharp.Graphics.Images.ImageInterpolation;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of <c>use</c>, <c>symbol</c>, <c>switch</c> and <c>image</c> (T14.06.08): the instantiation of <c>use</c> with the use element as
/// inheritance parent, the viewport of <c>symbol</c> and <c>svg</c> targets, reference cycles and the expansion limit (a <c>use</c> bomb),
/// the evaluation of <c>switch</c> and its conditional attributes, and the pictures of <c>image</c> elements: data URIs, the resolver,
/// nesting limits and the raster fallback (FR-IMG-502, FR-IMG-518, FR-IMG-519, FR-IMG-522, RR-IMG-012, RR-IMG-013, RR-IMG-042,
/// TR-IMG-013). Expected values are worked out by hand from the formulas of spec 14 section 6.9.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-502")]
[Requirement("FR-IMG-518")]
[Requirement("FR-IMG-519")]
[Requirement("FR-IMG-522")]
[Requirement("RR-IMG-012")]
[Requirement("RR-IMG-013")]
[Requirement("RR-IMG-042")]
[Requirement("TR-IMG-013")]
public sealed class SvgUseImageTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private const string Xlink = "http://www.w3.org/1999/xlink";

    private const float Tolerance = 1e-4f;

    private static readonly SvgLengthContext s_context = new(16.0, 200.0, 100.0);

    private static (SvgDocument Document, Cascade Cascade) Load(string body, string rootAttributes = "")
    {
        string xml = $"<svg xmlns=\"{Ns}\" xmlns:xlink=\"{Xlink}\" {rootAttributes}>{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        return (document, Cascade.Create(document, null, new CancellationCheckpoint(CancellationToken.None)));
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, string message, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink), message);
    }

    private static void AssertMatrix((float A, float B, float C, float D, float E, float F) expected, Matrix3x2 actual, string message)
    {
        Assert.AreEqual(expected.A, actual.M11, Tolerance, message + " a");
        Assert.AreEqual(expected.B, actual.M12, Tolerance, message + " b");
        Assert.AreEqual(expected.C, actual.M21, Tolerance, message + " c");
        Assert.AreEqual(expected.D, actual.M22, Tolerance, message + " d");
        Assert.AreEqual(expected.E, actual.M31, Tolerance, message + " e");
        Assert.AreEqual(expected.F, actual.M32, Tolerance, message + " f");
    }

    // ---- use: instantiation (FR-IMG-522) ----

    private static SvgUseInstance Enter(string body, string useId, out SvgUseExpander expander, out Cascade cascade, CollectingDiagnosticsSink? sink = null, ImageLimits? limits = null)
    {
        (SvgDocument document, Cascade c) = Load(body);
        cascade = c;
        expander = new SvgUseExpander(document, c, limits ?? ImageLimits.Default, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
        SvgElement use = document.GetElementById(useId)!;
        return expander.Enter(use, c.GetStyle(use), s_context);
    }

    [TestMethod]
    public void Enter_UseOfAShape_TranslatesByXAndYAndInstantiatesTheTarget()
    {
        SvgUseInstance instance = Enter("<rect id=\"r\" width=\"1\" height=\"1\"/><use id=\"u\" href=\"#r\" x=\"12\" y=\"-3.5\"/>", "u", out SvgUseExpander expander, out _);

        Assert.AreEqual(SvgUseStatus.Instantiated, instance.Status);
        Assert.AreEqual("r", instance.Target!.Id);
        Assert.IsFalse(instance.HasViewport);
        Assert.IsFalse(instance.Clips);
        AssertMatrix((1f, 0f, 0f, 1f, 12f, -3.5f), instance.Translation, "translation");
        AssertMatrix((1f, 0f, 0f, 1f, 12f, -3.5f), instance.ContentTransform, "content");
        Assert.AreEqual(200.0, instance.ContentViewportWidth);
        Assert.AreEqual(100.0, instance.ContentViewportHeight);
        Assert.AreEqual(1, expander.ExpansionCount);
        Assert.AreEqual(1, expander.Depth);
    }

    [TestMethod]
    public void Enter_XAndYWithUnitsAndPercentages_ResolveAgainstTheLengthContext()
    {
        // 25% of the width 200 is 50; 1in is 96 user units.
        SvgUseInstance instance = Enter("<rect id=\"r\"/><use id=\"u\" href=\"#r\" x=\"25%\" y=\"1in\"/>", "u", out _, out _);

        AssertMatrix((1f, 0f, 0f, 1f, 50f, 96f), instance.Translation, "translation");
    }

    [TestMethod]
    public void Enter_XlinkHrefAndPercentEncodedIdentifier_FindTheTarget()
    {
        SvgUseInstance viaXlink = Enter("<rect id=\"r\"/><use id=\"u\" xlink:href=\"#r\"/>", "u", out _, out _);
        SvgUseInstance viaEscape = Enter("<rect id=\"a b\"/><use id=\"u\" href=\"#a%20b\"/>", "u", out _, out _);

        Assert.AreEqual("r", viaXlink.Target!.Id);
        Assert.AreEqual("a b", viaEscape.Target!.Id);
    }

    [TestMethod]
    public void Enter_TargetInheritsFromTheUseElementAndNotFromItsOwnParent()
    {
        const string Body = "<g fill=\"blue\" stroke-width=\"7\"><rect id=\"r\" width=\"1\" height=\"1\"/><rect id=\"own\" fill=\"green\"/></g>"
            + "<use id=\"u\" href=\"#r\" fill=\"red\"/><use id=\"u2\" href=\"#own\" fill=\"red\"/>";
        (SvgDocument document, Cascade cascade) = Load(Body);
        var expander = new SvgUseExpander(document, cascade, ImageLimits.Default, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        SvgElement use = document.GetElementById("u")!;
        SvgStyle useStyle = cascade.GetStyle(use);

        SvgUseInstance inherited = expander.Enter(use, useStyle, s_context);
        expander.Leave(inherited);
        SvgElement second = document.GetElementById("u2")!;
        SvgUseInstance declared = expander.Enter(second, cascade.GetStyle(second), s_context);

        // The tree style of the target takes 'blue' from its parent; the instance takes the value of the use element.
        Assert.AreNotEqual(useStyle.GetValue(CssProperty.Fill), cascade.GetStyle(inherited.Target!).GetValue(CssProperty.Fill));
        Assert.AreEqual(useStyle.GetValue(CssProperty.Fill), inherited.TargetStyle!.GetValue(CssProperty.Fill));
        Assert.AreSame(useStyle, inherited.TargetStyle.Parent);
        Assert.AreEqual(CssProperties.GetInitialValue(CssProperty.StrokeWidth), inherited.TargetStyle.GetValue(CssProperty.StrokeWidth));
        Assert.AreEqual(cascade.GetStyle(declared.Target!).GetValue(CssProperty.Fill), declared.TargetStyle!.GetValue(CssProperty.Fill));
        Assert.AreNotEqual(useStyle.GetValue(CssProperty.Fill), declared.TargetStyle.GetValue(CssProperty.Fill));
    }

    [TestMethod]
    public void Enter_BrokenOrUnrenderedReferences_ReturnNoTargetWithoutDiagnostics()
    {
        var sink = new CollectingDiagnosticsSink();
        string[] bodies =
        [
            "<use id=\"u\"/>",
            "<use id=\"u\" href=\"\"/>",
            "<use id=\"u\" href=\"#\"/>",
            "<use id=\"u\" href=\"#missing\"/>",
            "<defs id=\"d\"/><use id=\"u\" href=\"#d\"/>",
            "<linearGradient id=\"d\"/><use id=\"u\" href=\"#d\"/>",
            "<clipPath id=\"d\"/><use id=\"u\" href=\"#d\"/>",
        ];

        foreach (string body in bodies)
        {
            SvgUseInstance instance = Enter(body, "u", out SvgUseExpander expander, out _, sink);

            Assert.AreEqual(SvgUseStatus.NoTarget, instance.Status, body);
            Assert.IsNull(instance.Target, body);
            Assert.AreEqual(0, expander.ExpansionCount, body);
        }

        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Enter_ReferenceToAnotherDocument_IsBlockedWithPs1412()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgUseInstance instance = Enter("<use id=\"u\" href=\"other.svg#icon\"/>", "u", out SvgUseExpander expander, out _, sink);

        Assert.AreEqual(SvgUseStatus.External, instance.Status);
        AssertCodes(sink, string.Empty, "PS1412");
        Assert.AreEqual(0, expander.ExpansionCount);
    }

    // ---- use: symbol and svg targets (FR-IMG-502, FR-IMG-522, RR-IMG-042) ----

    [TestMethod]
    public void Enter_SymbolWithViewBox_FitsItIntoTheUseSizeAndTranslates()
    {
        // viewBox 10x20 into 100x100: scale min(10, 5) = 5; xMidYMid puts (100 - 50) / 2 = 25 on the left; then translate(5, 7).
        SvgUseInstance instance = Enter(
            "<symbol id=\"s\" viewBox=\"0 0 10 20\"><rect width=\"10\" height=\"20\"/></symbol><use id=\"u\" href=\"#s\" x=\"5\" y=\"7\" width=\"100\" height=\"100\"/>",
            "u",
            out _,
            out _);

        Assert.AreEqual(SvgUseStatus.Instantiated, instance.Status);
        Assert.IsTrue(instance.HasViewport);
        AssertMatrix((5f, 0f, 0f, 5f, 30f, 7f), instance.ContentTransform, "content");
        AssertMatrix((1f, 0f, 0f, 1f, 5f, 7f), instance.ClipTransform, "clip transform");
        Assert.IsTrue(instance.Clips);
        Assert.AreEqual(new PowerSharp.Primitives.Geometry.RectangleF(0f, 0f, 100f, 100f), instance.ClipBounds);
        Assert.AreEqual(10.0, instance.ContentViewportWidth);
        Assert.AreEqual(20.0, instance.ContentViewportHeight);
    }

    [TestMethod]
    public void Enter_SymbolWithoutUseSize_FillsTheViewportThatTheUseLiesIn()
    {
        // 100% of 200x100, viewBox 50x50: scale min(4, 2) = 2, centred: (200 - 100) / 2 = 50.
        SvgUseInstance instance = Enter("<symbol id=\"s\" viewBox=\"0 0 50 50\"/><use id=\"u\" href=\"#s\"/>", "u", out _, out _);

        AssertMatrix((2f, 0f, 0f, 2f, 50f, 0f), instance.ContentTransform, "content");
        Assert.AreEqual(new PowerSharp.Primitives.Geometry.RectangleF(0f, 0f, 200f, 100f), instance.ClipBounds);
    }

    [TestMethod]
    public void Enter_SymbolSizeAttributesAndUseSizePercentages_FollowTheOrderOfPrecedence()
    {
        // The use width wins over the symbol width (SVG 2); a percentage refers to the viewport width 200.
        SvgUseInstance instance = Enter(
            "<symbol id=\"s\" width=\"80\" height=\"60\"/><use id=\"u\" href=\"#s\" width=\"50%\"/>",
            "u",
            out _,
            out _);

        Assert.AreEqual(new PowerSharp.Primitives.Geometry.RectangleF(0f, 0f, 100f, 60f), instance.ClipBounds);
        Assert.AreEqual(100.0, instance.ContentViewportWidth);
        Assert.AreEqual(60.0, instance.ContentViewportHeight);
    }

    [TestMethod]
    public void Enter_NestedSvgTarget_KeepsItsPositionAndTakesTheUseWidth()
    {
        // The svg is at (10, 20), 30 wide and 40 high; the use gives it the width 60 and moves everything by (3, 0).
        SvgUseInstance instance = Enter(
            "<svg id=\"n\" x=\"10\" y=\"20\" width=\"30\" height=\"40\"/><use id=\"u\" href=\"#n\" x=\"3\" width=\"60\"/>",
            "u",
            out _,
            out _);

        Assert.AreEqual(SvgUseStatus.Instantiated, instance.Status);
        AssertMatrix((1f, 0f, 0f, 1f, 13f, 20f), instance.ContentTransform, "content");
        Assert.AreEqual(new PowerSharp.Primitives.Geometry.RectangleF(10f, 20f, 60f, 40f), instance.ClipBounds);
        Assert.IsTrue(instance.Clips);
        Assert.AreEqual(60.0, instance.ContentViewportWidth);
    }

    [TestMethod]
    public void Enter_OverflowVisibleOnTheTarget_DoesNotClip()
    {
        SvgUseInstance auto = Enter("<symbol id=\"s\" overflow=\"auto\"/><use id=\"u\" href=\"#s\"/>", "u", out _, out _);
        SvgUseInstance visible = Enter("<symbol id=\"s\" style=\"overflow: visible\"/><use id=\"u\" href=\"#s\"/>", "u", out _, out _);

        Assert.IsTrue(auto.HasViewport);
        Assert.IsFalse(auto.Clips);
        Assert.IsFalse(visible.Clips);
    }

    [TestMethod]
    public void Enter_SymbolOrSvgWithADisablingSize_IsNotRenderable()
    {
        string[] bodies =
        [
            "<symbol id=\"s\" viewBox=\"0 0 1 1\"/><use id=\"u\" href=\"#s\" width=\"0\"/>",
            "<symbol id=\"s\" viewBox=\"0 0 1 1\"/><use id=\"u\" href=\"#s\" height=\"-4\"/>",
            "<symbol id=\"s\" viewBox=\"0 0 0 5\"/><use id=\"u\" href=\"#s\"/>",
            "<svg id=\"s\" width=\"0\"/><use id=\"u\" href=\"#s\"/>",
        ];

        foreach (string body in bodies)
        {
            SvgUseInstance instance = Enter(body, "u", out SvgUseExpander expander, out _);

            Assert.AreEqual(SvgUseStatus.NotRenderable, instance.Status, body);
            Assert.AreEqual(0, expander.Depth, body);
        }
    }

    // ---- use: cycles (FR-IMG-522) ----

    [TestMethod]
    public void Enter_SelfReferencesAndAncestorTargets_AreCyclesWithPs1411()
    {
        string[] bodies =
        [
            "<use id=\"u\" href=\"#u\"/>",
            "<g id=\"g\"><use id=\"u\" href=\"#g\"/></g>",
            "<g id=\"g\"><g><g><use id=\"u\" href=\"#g\"/></g></g></g>",
        ];

        foreach (string body in bodies)
        {
            var sink = new CollectingDiagnosticsSink();

            SvgUseInstance instance = Enter(body, "u", out SvgUseExpander expander, out _, sink);

            Assert.AreEqual(SvgUseStatus.Cycle, instance.Status, body);
            AssertCodes(sink, body, "PS1411");
            Assert.AreEqual(0, expander.ExpansionCount, body);
        }
    }

    [TestMethod]
    public void Enter_MutualCycle_RefusesTheReferenceThatClosesItAndRecoversAfterLeaving()
    {
        var sink = new CollectingDiagnosticsSink();
        (SvgDocument document, Cascade cascade) = Load(
            "<g id=\"g1\"><use id=\"u1\" href=\"#g2\"/></g><g id=\"g2\"><use id=\"u2\" href=\"#g1\"/></g><use id=\"top\" href=\"#g1\"/>");
        var expander = new SvgUseExpander(document, cascade, ImageLimits.Default, new DiagnosticsReporter(sink));
        SvgUseInstance Enter(string id)
        {
            SvgElement use = document.GetElementById(id)!;
            return expander.Enter(use, cascade.GetStyle(use), s_context);
        }

        SvgUseInstance top = Enter("top");
        SvgUseInstance first = Enter("u1");
        SvgUseInstance closing = Enter("u2");

        Assert.AreEqual(SvgUseStatus.Instantiated, top.Status);
        Assert.AreEqual(SvgUseStatus.Instantiated, first.Status);
        Assert.AreEqual(SvgUseStatus.Cycle, closing.Status);
        Assert.AreEqual(2, expander.Depth);
        AssertCodes(sink, string.Empty, "PS1411");

        expander.Leave(first);
        expander.Leave(top);

        Assert.AreEqual(0, expander.Depth);
        Assert.AreEqual(SvgUseStatus.Instantiated, Enter("u1").Status);
        Assert.AreEqual(3, expander.ExpansionCount);
    }

    [TestMethod]
    public void Enter_TheSameTargetTwiceInSequence_IsNotACycle()
    {
        (SvgDocument document, Cascade cascade) = Load("<g id=\"g\"><rect/></g><use id=\"a\" href=\"#g\"/><use id=\"b\" href=\"#g\"/>");
        var expander = new SvgUseExpander(document, cascade, ImageLimits.Default, new DiagnosticsReporter(new CollectingDiagnosticsSink()));

        foreach (string id in (ReadOnlySpan<string>)["a", "b"])
        {
            SvgElement use = document.GetElementById(id)!;
            SvgUseInstance instance = expander.Enter(use, cascade.GetStyle(use), s_context);

            Assert.AreEqual(SvgUseStatus.Instantiated, instance.Status, id);
            expander.Leave(instance);
        }

        Assert.AreEqual(2, expander.ExpansionCount);
        Assert.AreEqual(0, expander.Depth);
    }

    // ---- use: limits (TR-IMG-013) ----

    // A small interpreter: renders the rect elements it meets and instantiates every use, as the painter of T14.06.05 will.
    private sealed class Walker(SvgUseExpander expander, Cascade cascade)
    {
        internal int Leaves { get; private set; }

        internal bool Render(SvgElement element)
        {
            switch (element.Name)
            {
                case "rect":
                    Leaves++;
                    return true;
                case "use":
                    SvgUseInstance instance = expander.Enter(element, cascade.GetStyle(element), s_context);
                    if (!instance.IsInstantiated)
                    {
                        return !expander.IsExhausted;
                    }

                    bool completed = Render(instance.Target!);
                    expander.Leave(instance);
                    return completed;
                case "defs" or "symbol":
                    return true;
                default:
                    foreach (SvgElement child in element.ChildElements)
                    {
                        if (!Render(child))
                        {
                            return false;
                        }
                    }

                    return true;
            }
        }
    }

    private static string BombBody(int levels)
    {
        var builder = new StringBuilder("<defs><g id=\"g0\"><rect/></g>");
        for (int level = 1; level <= levels; level++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<g id=\"g{level}\"><use href=\"#g{level - 1}\"/><use href=\"#g{level - 1}\"/></g>");
        }

        builder.Append("</defs>").Append(CultureInfo.InvariantCulture, $"<use id=\"top\" href=\"#g{levels}\"/>");
        return builder.ToString();
    }

    // The leaves that a depth-first walk of the bomb renders before the budget of instantiations is spent: computed with plain recursion.
    private static void Simulate(int level, ref int budget, ref int leaves, ref bool stopped)
    {
        if (level == 0)
        {
            leaves++;
            return;
        }

        for (int i = 0; i < 2 && !stopped; i++)
        {
            if (budget == 0)
            {
                stopped = true;
                return;
            }

            budget--;
            Simulate(level - 1, ref budget, ref leaves, ref stopped);
        }
    }

    [TestMethod]
    public void UseBomb_StopsAtTheExpansionLimitWithOnePs1416AndKeepsWhatWasProduced()
    {
        // Thirty levels that instantiate the next one twice: 2^30 leaves unbounded; the limit allows 1,000 instantiations.
        var sink = new CollectingDiagnosticsSink();
        (SvgDocument document, Cascade cascade) = Load(BombBody(30));
        var expander = new SvgUseExpander(document, cascade, new ImageLimits { MaxSvgUseExpansions = 1000 }, new DiagnosticsReporter(sink));
        var walker = new Walker(expander, cascade);

        bool completed = walker.Render(document.Root);

        int budget = 1000 - 1;
        int expected = 0;
        bool stopped = false;
        Simulate(30, ref budget, ref expected, ref stopped);
        Assert.IsFalse(completed);
        Assert.IsTrue(expander.IsExhausted);
        Assert.AreEqual(1000, expander.ExpansionCount);
        Assert.IsGreaterThan(0, walker.Leaves);
        Assert.AreEqual(expected, walker.Leaves);
        AssertCodes(sink, string.Empty, "PS1416");
        Assert.AreEqual(0, expander.Depth);
    }

    [TestMethod]
    public void UseBomb_WhenExhausted_RefusesEveryLaterUseWithoutReportingAgain()
    {
        var sink = new CollectingDiagnosticsSink();
        (SvgDocument document, Cascade cascade) = Load("<rect id=\"r\"/><use id=\"a\" href=\"#r\"/><use id=\"b\" href=\"#r\"/><use id=\"c\" href=\"#r\"/>");
        var expander = new SvgUseExpander(document, cascade, new ImageLimits { MaxSvgUseExpansions = 2 }, new DiagnosticsReporter(sink));
        var statuses = new List<SvgUseStatus>();

        foreach (string id in (ReadOnlySpan<string>)["a", "b", "c", "a"])
        {
            SvgElement use = document.GetElementById(id)!;
            SvgUseInstance instance = expander.Enter(use, cascade.GetStyle(use), s_context);
            statuses.Add(instance.Status);
            expander.Leave(instance);
        }

        CollectionAssert.AreEqual(
            new[] { SvgUseStatus.Instantiated, SvgUseStatus.Instantiated, SvgUseStatus.LimitReached, SvgUseStatus.LimitReached },
            statuses);
        Assert.AreEqual(2, expander.ExpansionCount);
        AssertCodes(sink, string.Empty, "PS1416");
    }

    [TestMethod]
    public void UseBomb_WithStrictLimits_ThrowsNamingTheLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        (SvgDocument document, Cascade cascade) = Load(BombBody(10));
        var expander = new SvgUseExpander(document, cascade, new ImageLimits { MaxSvgUseExpansions = 50, Action = LimitAction.Fail }, new DiagnosticsReporter(sink));
        var walker = new Walker(expander, cascade);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => walker.Render(document.Root));

        Assert.AreEqual("MaxSvgUseExpansions", exception.LimitId.Name);
        Assert.AreEqual(50L, exception.ConfiguredValue);
        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    [TestMethod]
    public void Enter_ChainOfDistinctUses_IsBoundedByTheDepthLimitWithoutExhaustingTheExpansions()
    {
        var sink = new CollectingDiagnosticsSink();
        var builder = new StringBuilder("<defs><g id=\"g0\"><rect/></g>");
        for (int level = 1; level <= 10; level++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"<g id=\"g{level}\"><use href=\"#g{level - 1}\"/></g>");
        }

        builder.Append("</defs><use id=\"top\" href=\"#g10\"/>");
        (SvgDocument document, Cascade cascade) = Load(builder.ToString());
        var expander = new SvgUseExpander(document, cascade, new ImageLimits { MaxSvgDepth = 5 }, new DiagnosticsReporter(sink));
        var walker = new Walker(expander, cascade);

        walker.Render(document.Root);

        Assert.AreEqual(5, expander.ExpansionCount);
        Assert.IsFalse(expander.IsExhausted);
        Assert.AreEqual(0, walker.Leaves);
        Assert.AreEqual(0, expander.Depth);
        AssertCodes(sink, string.Empty, "PS1416");
    }

    // ---- switch (FR-IMG-519) ----

    private static SvgElement? Select(string switchBody, params string[] languages)
    {
        (SvgDocument document, _) = Load($"<switch id=\"sw\">{switchBody}</switch>");
        return SvgSwitch.SelectChild(document.GetElementById("sw")!, languages);
    }

    [TestMethod]
    public void SelectChild_PicksTheFirstChildWhoseLanguageMatches()
    {
        const string Body = "<g id=\"a\" systemLanguage=\"de\"/><g id=\"b\" systemLanguage=\"en-US\"/><g id=\"c\"/>";

        Assert.AreEqual("b", Select(Body, "en")!.Id);
        Assert.AreEqual("a", Select(Body, "de")!.Id);
        Assert.AreEqual("a", Select(Body, "fr", "de")!.Id);
        Assert.AreEqual("c", Select(Body, "fr")!.Id);
    }

    [TestMethod]
    public void SelectChild_ConditionalAttributes_FollowTheRules()
    {
        // requiredFeatures is always true; requiredExtensions is true only when empty; an empty systemLanguage names no language.
        Assert.AreEqual("a", Select("<g id=\"a\" requiredFeatures=\"http://www.w3.org/TR/SVG11/feature#Shape\"/><g id=\"b\"/>", "en")!.Id);
        Assert.AreEqual("a", Select("<g id=\"a\" requiredFeatures=\"\"/><g id=\"b\"/>", "en")!.Id);
        Assert.AreEqual("b", Select("<g id=\"a\" requiredExtensions=\"http://example.test/ext\"/><g id=\"b\"/>", "en")!.Id);
        Assert.AreEqual("a", Select("<g id=\"a\" requiredExtensions=\"\"/><g id=\"b\"/>", "en")!.Id);
        Assert.AreEqual("b", Select("<g id=\"a\" systemLanguage=\"\"/><g id=\"b\"/>", "en")!.Id);
        Assert.AreEqual("b", Select("<g id=\"a\" systemLanguage=\"en\" requiredExtensions=\"x\"/><g id=\"b\"/>", "en")!.Id);
    }

    [TestMethod]
    [DataRow("en", "en", true)]
    [DataRow("EN", "en", true)]
    [DataRow("en-US", "en", true)]
    [DataRow("en", "en-US", true)]
    [DataRow("en-US", "en-us", true)]
    [DataRow("fr, de-CH , en", "en", true)]
    [DataRow("fr,de", "en", false)]
    [DataRow("english", "en", false)]
    [DataRow("e", "en", false)]
    [DataRow("en-GB", "en-US", false)]
    [DataRow(" , ", "en", false)]
    public void MatchesLanguage_TagsAgainstTheSystemLanguage(string value, string language, bool expected)
    {
        Assert.AreEqual(expected, SvgSwitch.MatchesLanguage(value, [language]), value + " vs " + language);
    }

    [TestMethod]
    public void SelectChild_SkipsNonRenderingChildrenAndReturnsNullWithoutAMatch()
    {
        Assert.AreEqual("a", Select("<title>t</title><desc>d</desc><metadata/><linearGradient id=\"l\"/><g id=\"a\"/>", "en")!.Id);
        Assert.IsNull(Select("<title>t</title><g systemLanguage=\"de\"/><rect systemLanguage=\"fr\"/>", "en"));
        Assert.IsNull(Select(string.Empty, "en"));
    }

    [TestMethod]
    public void SelectChild_ForeignObjectIsDroppedByTheLoaderSoTheFallbackRenders()
    {
        // The pattern of diagrams exported by editors: a foreignObject first, the SVG text as the fallback.
        SvgElement? selected = Select(
            "<foreignObject requiredFeatures=\"http://www.w3.org/TR/SVG11/feature#Extensibility\"><p>x</p></foreignObject><text id=\"fb\">fallback</text>",
            "en");

        Assert.AreEqual("fb", selected!.Id);
    }

    [TestMethod]
    public void SelectChild_NestedSwitchIsACandidateAndIsEvaluatedByTheCaller()
    {
        SvgElement? selected = Select("<switch id=\"inner\" systemLanguage=\"fr\"/><switch id=\"inner2\"><g id=\"x\"/></switch>", "en");

        Assert.AreEqual("inner2", selected!.Id);
    }

    [TestMethod]
    public void IsConditionTrue_AppliesToAnyElement()
    {
        (SvgDocument document, _) = Load("<rect id=\"a\" systemLanguage=\"de\"/><rect id=\"b\" systemLanguage=\"en\"/><rect id=\"c\"/>");

        Assert.IsFalse(SvgSwitch.IsConditionTrue(document.GetElementById("a")!, ["en"]));
        Assert.IsTrue(SvgSwitch.IsConditionTrue(document.GetElementById("b")!, ["en"]));
        Assert.IsTrue(SvgSwitch.IsConditionTrue(document.GetElementById("c")!, []));
    }

    [TestMethod]
    [DataRow("de-DE", "de-DE,de,en")]
    [DataRow("en-US", "en-US,en")]
    [DataRow("fr", "fr,en")]
    [DataRow("en", "en")]
    [DataRow("", "en")]
    public void CreateDefaultLanguages_UsesTheRenderCultureAndEnglish(string cultureName, string expected)
    {
        IReadOnlyList<string> languages = SvgSwitch.CreateDefaultLanguages(cultureName);

        CollectionAssert.AreEqual(expected.Split(','), languages.ToArray());
        Assert.AreEqual("en", Assert.ContainsSingle(SvgSwitch.CreateDefaultLanguages((string?)null)));
    }

    // ---- image: data URIs (FR-IMG-518, RR-IMG-012) ----

    // A PNG of the given size, RGB 8 bit, built chunk by chunk with a CRC computed from the definition.
    private static byte[] Png(int width, int height)
    {
        byte[] raw = new byte[(1 + (width * 3)) * height];
        for (int i = 0; i < raw.Length; i++)
        {
            raw[i] = i % (1 + (width * 3)) == 0 ? (byte)0 : (byte)(i * 7);
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        return PngBytes.File(PngBytes.Ihdr((uint)width, (uint)height, 8, 2), PngBytes.Chunk("IDAT", compressed.ToArray()), PngBytes.Iend());
    }

    private static string Base64Uri(string mediaType, byte[] bytes)
    {
        return "data:" + mediaType + ";base64," + Convert.ToBase64String(bytes);
    }

    private static string PercentUri(string mediaType, byte[] bytes)
    {
        StringBuilder builder = new StringBuilder("data:").Append(mediaType).Append(',');
        foreach (byte value in bytes)
        {
            builder.Append('%').Append(Convert.ToHexString([value]));
        }

        return builder.ToString();
    }

    private static string SvgText(string attributes = "", string body = "")
    {
        return $"<svg xmlns=\"{Ns}\" xmlns:xlink=\"{Xlink}\" {attributes}>{body}</svg>";
    }

    private static string ImageDocument(string href, string attributes = "")
    {
        return $"<image id=\"i\" href=\"{href}\" {attributes}/>";
    }

    private static SvgImageSource Source(
        CollectingDiagnosticsSink? sink = null,
        IResourceResolver? resolver = null,
        ImageLimits? limits = null,
        Uri? baseUri = null,
        TimeSpan? timeout = null)
    {
        return new SvgImageSource(new SvgImageOptions
        {
            Resolver = resolver,
            BaseUri = baseUri,
            Limits = limits ?? ImageLimits.Default,
            Diagnostics = sink,
            ResolverTimeout = timeout ?? TimeSpan.FromSeconds(30),
        });
    }

    private static SvgElement Image(string xml, string id = "i")
    {
        (SvgDocument document, _) = Load(xml);
        return document.GetElementById(id)!;
    }

    [TestMethod]
    public void Load_Base64AndPercentEncodedPngDataUris_DecodeToRasterContent()
    {
        byte[] png = Png(3, 2);
        using SvgImageSource source = Source();

        SvgImageContent? base64 = source.Load(Image(ImageDocument(Base64Uri("image/png", png))), 0, CancellationToken.None);
        SvgImageContent? percent = source.Load(Image(ImageDocument(PercentUri("image/png", png))), 0, CancellationToken.None);

        foreach (SvgImageContent? content in (ReadOnlySpan<SvgImageContent?>)[base64, percent])
        {
            Assert.IsNotNull(content);
            Assert.AreEqual(SvgImageKind.Raster, content.Kind);
            Assert.AreEqual(3, content.Raster!.Width);
            Assert.AreEqual(2, content.Raster.Height);
            Assert.AreEqual(3.0, content.Width);
            Assert.AreEqual(2.0, content.Height);
            Assert.IsNull(content.Document);
        }
    }

    [TestMethod]
    public void Load_TheFormatComesFromTheBytesNotFromTheMediaType()
    {
        using SvgImageSource source = Source();

        SvgImageContent? content = source.Load(Image(ImageDocument(Base64Uri("image/jpeg", Png(4, 4)))), 0, CancellationToken.None);

        Assert.AreEqual(SvgImageKind.Raster, content!.Kind);
        Assert.AreEqual(4, content.Raster!.Width);
    }

    [TestMethod]
    public void Load_SvgDataUris_AreLoadedWithTheirIntrinsicSize()
    {
        // 20mm x 10mm at 96 px per inch: 20 * 96 / 25.4 and 10 * 96 / 25.4.
        byte[] svg = Encoding.UTF8.GetBytes(SvgText("width=\"20mm\" height=\"10mm\"", "<rect width=\"1\" height=\"1\"/>"));
        using SvgImageSource source = Source();

        SvgImageContent? base64 = source.Load(Image(ImageDocument(Base64Uri("image/svg+xml", svg))), 0, CancellationToken.None);
        SvgImageContent? utf8 = source.Load(Image(ImageDocument(PercentUri("image/svg+xml;utf8", svg))), 0, CancellationToken.None);

        foreach (SvgImageContent? content in (ReadOnlySpan<SvgImageContent?>)[base64, utf8])
        {
            Assert.IsNotNull(content);
            Assert.AreEqual(SvgImageKind.Svg, content.Kind);
            Assert.AreEqual("svg", content.Document!.Root.Name);
            Assert.AreEqual(20.0 * 96.0 / 25.4, content.Width, 1e-9);
            Assert.AreEqual(10.0 * 96.0 / 25.4, content.Height, 1e-9);
            Assert.AreEqual(1, content.NestingLevel);
            Assert.IsFalse(content.AllowsExternalResources);
        }

        Assert.AreEqual(2, source.LoadedDocumentCount);
    }

    [TestMethod]
    [DataRow("", "viewBox=\"0 0 40 30\"", 40.0, 30.0)]
    [DataRow("width=\"80\" height=\"60\"", "viewBox=\"0 0 40 30\"", 80.0, 60.0)]
    [DataRow("width=\"80\"", "viewBox=\"0 0 40 30\"", 80.0, 60.0)]
    [DataRow("height=\"15pt\"", "viewBox=\"0 0 40 30\"", 26.666666666666668, 20.0)]
    [DataRow("width=\"2in\"", "", 192.0, 150.0)]
    [DataRow("", "", 300.0, 150.0)]
    [DataRow("width=\"50%\" height=\"3em\"", "viewBox=\"0 0 10 20\"", 10.0, 20.0)]
    [DataRow("width=\"0\"", "viewBox=\"0 0 0 20\"", 300.0, 150.0)]
    public void GetIntrinsicSize_FollowsSection619(string sizeAttributes, string viewBox, double expectedWidth, double expectedHeight)
    {
        (SvgDocument document, _) = Load(string.Empty, sizeAttributes + " " + viewBox);

        (double width, double height) = SvgImageElement.GetIntrinsicSize(document);

        Assert.AreEqual(expectedWidth, width, 1e-9);
        Assert.AreEqual(expectedHeight, height, 1e-9);
    }

    [TestMethod]
    public void Load_ReferencesWithoutContent_GiveNoPictureAndTheRightDiagnostic()
    {
        (string Href, string? Code)[] cases =
        [
            (string.Empty, null),
            ("   ", null),
            ("#other", "PS1410"),
            ("data:image/png;base64,@@@@", "PS1402"),
            ("data:not a data uri", "PS1402"),
            (Base64Uri("image/png", [1, 2, 3, 4, 5, 6, 7, 8]), "PS1404"),
            (Base64Uri("image/png", Png(3, 2)[..40]), "PS1402"),
        ];

        foreach ((string href, string? code) in cases)
        {
            var sink = new CollectingDiagnosticsSink();
            using SvgImageSource source = Source(sink);

            SvgImageContent? content = source.Load(Image(ImageDocument(href)), 0, CancellationToken.None);

            Assert.IsNull(content, href);
            if (code is null)
            {
                Assert.AreEqual(0, sink.Count, href);
            }
            else
            {
                CollectionAssert.Contains(Codes(sink), code, href);
            }
        }
    }

    [TestMethod]
    public void Load_MissingHref_GivesNoPicture()
    {
        using SvgImageSource source = Source();

        Assert.IsNull(source.Load(Image("<image id=\"i\"/>"), 0, CancellationToken.None));
    }

    [TestMethod]
    public void Load_SameImageElementManyTimes_DecodesOnce()
    {
        // What a use that instantiates one image a hundred times asks of the source.
        byte[] svg = Encoding.UTF8.GetBytes(SvgText("width=\"5\" height=\"5\""));
        using SvgImageSource source = Source();
        SvgElement image = Image(ImageDocument(Base64Uri("image/svg+xml", svg)));

        SvgImageContent? first = source.Load(image, 0, CancellationToken.None);
        for (int i = 0; i < 100; i++)
        {
            Assert.AreSame(first, source.Load(image, 0, CancellationToken.None));
        }

        Assert.AreEqual(1, source.LoadedDocumentCount);
    }

    [TestMethod]
    public void Dispose_ReturnsTheRasterImages()
    {
        SvgImageSource source = Source();
        SvgImageContent content = source.Load(Image(ImageDocument(Base64Uri("image/png", Png(2, 2)))), 0, CancellationToken.None)!;
        RasterImage raster = content.Raster!;

        source.Dispose();
        source.Dispose();

        Assert.IsTrue(raster.IsDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(() => source.Load(Image(ImageDocument("x.png")), 0, CancellationToken.None));
    }

    [TestMethod]
    public void Load_CancelledToken_Throws()
    {
        using SvgImageSource source = Source();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => source.Load(Image(ImageDocument(Base64Uri("image/png", Png(2, 2)))), 0, cancelled.Token));
    }

    // ---- image: the resolver (FR-IMG-518, FR-DIA-230) ----

    private static IResourceResolver Callback(Func<ResourceRequest, ResourceResolution> answer, List<ResourceRequest>? seen = null)
    {
        return ResourceResolvers.Callback((request, _) =>
        {
            seen?.Add(request);
            return new ValueTask<ResourceResolution>(answer(request));
        });
    }

    [TestMethod]
    public void Load_ExternalReferenceWithoutAResolver_IsBlockedWithPs1412()
    {
        var sink = new CollectingDiagnosticsSink();
        using SvgImageSource source = Source(sink);

        SvgImageContent? content = source.Load(Image(ImageDocument("https://example.test/a.png")), 0, CancellationToken.None);

        Assert.IsNull(content);
        AssertCodes(sink, string.Empty, "PS1412");
    }

    [TestMethod]
    public void Load_ExternalReferenceThroughTheResolver_BuildsTheRequestAndDecodesTheContent()
    {
        var seen = new List<ResourceRequest>();
        byte[] png = Png(5, 4);
        IResourceResolver resolver = Callback(_ => new ResourceResolution.Provided(ResourceContent.FromBytes(png, "image/png")), seen);
        using SvgImageSource source = Source(resolver: resolver, baseUri: new Uri("https://example.test/dir/doc.svg"));

        SvgImageContent? content = source.Load(Image(ImageDocument("pics/a.png")), 0, CancellationToken.None);

        Assert.AreEqual(5, content!.Raster!.Width);
        ResourceRequest request = Assert.ContainsSingle(seen);
        Assert.AreEqual(ResourceKind.Image, request.Kind);
        Assert.AreEqual(ResourcePurpose.Render, request.Purpose);
        Assert.AreEqual("pics/a.png", request.Target);
        Assert.AreEqual(new Uri("https://example.test/dir/pics/a.png"), request.ResolvedUri);
        Assert.AreEqual(new Uri("https://example.test/dir/doc.svg"), request.BaseUri);
        Assert.IsNotEmpty(request.AcceptedMediaTypes);
    }

    [TestMethod]
    public void Load_ExternalSvgReference_AsksForAnSvgImageAndLoadsTheDocument()
    {
        var seen = new List<ResourceRequest>();
        byte[] svg = Encoding.UTF8.GetBytes(SvgText("width=\"7\" height=\"9\""));
        IResourceResolver resolver = Callback(_ => new ResourceResolution.Provided(ResourceContent.FromBytes(svg, "image/svg+xml")), seen);
        using SvgImageSource source = Source(resolver: resolver);

        SvgImageContent? content = source.Load(Image(ImageDocument("https://example.test/icon.svgz?x=1#y")), 0, CancellationToken.None);

        Assert.AreEqual(SvgImageKind.Svg, content!.Kind);
        Assert.AreEqual(7.0, content.Width);
        Assert.AreEqual(ResourceKind.SvgImage, Assert.ContainsSingle(seen).Kind);
    }

    [TestMethod]
    public void Load_ResolverRefusals_AreReportedAsTheyAre()
    {
        (ResourceResolution Answer, string? Code)[] cases =
        [
            (new ResourceResolution.Denied("policy"), "PS1412"),
            (new ResourceResolution.UseDefault(), "PS1412"),
            (new ResourceResolution.NotFound(), "PS1405"),
            (new ResourceResolution.Skip(), null),
            (new ResourceResolution.Provided(ResourceContent.FromBytes(ReadOnlyMemory<byte>.Empty, "image/png")), "PS1405"),
        ];

        foreach ((ResourceResolution answer, string? code) in cases)
        {
            var sink = new CollectingDiagnosticsSink();
            using SvgImageSource source = Source(sink, Callback(_ => answer));

            SvgImageContent? content = source.Load(Image(ImageDocument("https://example.test/a.png")), 0, CancellationToken.None);

            Assert.IsNull(content, answer.ToString());
            AssertCodes(sink, answer.ToString(), code is null ? [] : [code]);
        }
    }

    [TestMethod]
    public void Load_ResolverThatThrowsOrContentThatCannotBeRead_CountsAsNotFound()
    {
        var content = new ResourceContent(_ => throw new IOException("boom"), 10, "image/png");
        IResourceResolver[] resolvers =
        [
            ResourceResolvers.Callback((_, _) => throw new InvalidOperationException("boom")),
            Callback(_ => new ResourceResolution.Provided(content)),
        ];

        foreach (IResourceResolver resolver in resolvers)
        {
            var sink = new CollectingDiagnosticsSink();
            using SvgImageSource source = Source(sink, resolver);

            Assert.IsNull(source.Load(Image(ImageDocument("https://example.test/a.png")), 0, CancellationToken.None));
            AssertCodes(sink, string.Empty, "PS1405");
        }
    }

    [TestMethod]
    public void Load_ResolverThatNeverAnswers_TimesOutAsNotFound()
    {
        var sink = new CollectingDiagnosticsSink();
        IResourceResolver resolver = ResourceResolvers.Callback(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new ResourceResolution.Skip();
        });
        using SvgImageSource source = Source(sink, resolver, timeout: TimeSpan.FromMilliseconds(50));

        Assert.IsNull(source.Load(Image(ImageDocument("https://example.test/a.png")), 0, CancellationToken.None));
        AssertCodes(sink, string.Empty, "PS1405");
    }

    [TestMethod]
    public void Load_CallersCancellationWhileWaitingForTheResolver_Propagates()
    {
        IResourceResolver resolver = ResourceResolvers.Callback(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new ResourceResolution.Skip();
        });
        using SvgImageSource source = Source(resolver: resolver);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        Assert.Throws<OperationCanceledException>(() => source.Load(Image(ImageDocument("https://example.test/a.png")), 0, cts.Token));
    }

    [TestMethod]
    public void Load_ContentDeclaredLargerThanTheLimit_IsRefusedWithPs1416WithoutReadingIt()
    {
        var sink = new CollectingDiagnosticsSink();
        var content = new ResourceContent(_ => throw new InvalidOperationException("must not be opened"), 300L * 1024 * 1024, "image/png");
        using SvgImageSource source = Source(sink, Callback(_ => new ResourceResolution.Provided(content)));

        Assert.IsNull(source.Load(Image(ImageDocument("https://example.test/a.png")), 0, CancellationToken.None));
        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    [TestMethod]
    public void Load_Redirects_AreFollowedAndBounded()
    {
        var seen = new List<ResourceRequest>();
        byte[] png = Png(2, 2);
        IResourceResolver once = Callback(
            request => request.Target == "a.png"
                ? new ResourceResolution.Redirect(new Uri("b.png", UriKind.Relative))
                : new ResourceResolution.Provided(ResourceContent.FromBytes(png, "image/png")),
            seen);
        using SvgImageSource followed = Source(resolver: once, baseUri: new Uri("https://example.test/dir/"));

        Assert.IsNotNull(followed.Load(Image(ImageDocument("a.png")), 0, CancellationToken.None));
        Assert.AreEqual(2, seen.Count);
        Assert.AreEqual("b.png", seen[1].Target);
        Assert.AreEqual(new Uri("https://example.test/dir/b.png"), seen[1].ResolvedUri);

        var sink = new CollectingDiagnosticsSink();
        int calls = 0;
        IResourceResolver forever = Callback(_ =>
        {
            calls++;
            return new ResourceResolution.Redirect(new Uri("https://example.test/again.png"));
        });
        using SvgImageSource bounded = Source(sink, forever);

        Assert.IsNull(bounded.Load(Image(ImageDocument("https://example.test/a.png")), 0, CancellationToken.None));
        Assert.AreEqual(6, calls);
        AssertCodes(sink, string.Empty, "PS1412");
    }

    [TestMethod]
    public void Load_SameExternalReferenceFromManyElements_AsksTheResolverOnce()
    {
        int calls = 0;
        byte[] png = Png(2, 2);
        IResourceResolver resolver = Callback(_ =>
        {
            calls++;
            return new ResourceResolution.Provided(ResourceContent.FromBytes(png, "image/png"));
        });
        (SvgDocument document, _) = Load("<image id=\"a\" href=\"x.png\"/><image id=\"b\" href=\"x.png\"/><image id=\"c\" href=\"y.png\"/>");
        using SvgImageSource source = Source(resolver: resolver);

        SvgImageContent? a = source.Load(document.GetElementById("a")!, 0, CancellationToken.None);
        SvgImageContent? b = source.Load(document.GetElementById("b")!, 0, CancellationToken.None);
        source.Load(document.GetElementById("c")!, 0, CancellationToken.None);

        Assert.AreSame(a, b);
        Assert.AreEqual(2, calls);
    }

    // ---- image: nested SVG (TR-IMG-013) ----

    [TestMethod]
    public void Load_NestedSvg_MayNotReachExternalResourcesButMayUseDataUris()
    {
        int calls = 0;
        IResourceResolver resolver = Callback(_ =>
        {
            calls++;
            return new ResourceResolution.Provided(ResourceContent.FromBytes(Png(2, 2), "image/png"));
        });
        var sink = new CollectingDiagnosticsSink();
        byte[] inner = Encoding.UTF8.GetBytes(SvgText(
            "width=\"10\" height=\"10\"",
            "<image id=\"ext\" href=\"https://example.test/a.png\"/><image id=\"data\" href=\"" + Base64Uri("image/png", Png(3, 3)) + "\"/>"));
        using SvgImageSource source = Source(sink, resolver);
        SvgImageContent nested = source.Load(Image(ImageDocument(Base64Uri("image/svg+xml", inner))), 0, CancellationToken.None)!;

        SvgImageContent? external = source.Load(nested.Document!.GetElementById("ext")!, nested.NestingLevel, CancellationToken.None);
        SvgImageContent? data = source.Load(nested.Document.GetElementById("data")!, nested.NestingLevel, CancellationToken.None);

        Assert.IsNull(external);
        Assert.AreEqual(0, calls);
        AssertCodes(sink, string.Empty, "PS1412");
        Assert.AreEqual(3, data!.Raster!.Width);
    }

    // The SVG at the given nesting: level 0 is a plain document, every further level is an image with the previous one as a data URI.
    private static byte[] Nested(int levels)
    {
        byte[] current = Encoding.UTF8.GetBytes(SvgText("width=\"10\" height=\"10\"", "<rect width=\"1\" height=\"1\"/>"));
        for (int level = 1; level <= levels; level++)
        {
            current = Encoding.UTF8.GetBytes(SvgText("width=\"10\" height=\"10\"", "<image id=\"i\" href=\"" + Base64Uri("image/svg+xml", current) + "\"/>"));
        }

        return current;
    }

    [TestMethod]
    public void Load_SvgImagesInsideEachOther_StopAtMaxNestedImagesWithPs1416()
    {
        var sink = new CollectingDiagnosticsSink();
        var root = SvgDocument.Load(Nested(4), new SvgLoadOptions());
        using SvgImageSource source = Source(sink, limits: new ImageLimits { MaxNestedImages = 2 });
        SvgElement image = root.GetElementById("i")!;
        var levels = new List<SvgImageContent?>();

        int depth = 0;
        while (true)
        {
            SvgImageContent? content = source.Load(image, depth, CancellationToken.None);
            levels.Add(content);
            if (content is null || content.Document!.GetElementById("i") is not { } next)
            {
                break;
            }

            image = next;
            depth = content.NestingLevel;
        }

        Assert.AreEqual(3, levels.Count);
        Assert.AreEqual(1, levels[0]!.NestingLevel);
        Assert.AreEqual(2, levels[1]!.NestingLevel);
        Assert.IsNull(levels[2]);
        AssertCodes(sink, string.Empty, "PS1416");
    }

    [TestMethod]
    public void Load_SvgImagesInsideEachOtherWithStrictLimits_Throws()
    {
        var root = SvgDocument.Load(Nested(3), new SvgLoadOptions());
        using SvgImageSource source = Source(limits: new ImageLimits { MaxNestedImages = 1, Action = LimitAction.Fail });
        SvgImageContent first = source.Load(root.GetElementById("i")!, 0, CancellationToken.None)!;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => source.Load(first.Document!.GetElementById("i")!, first.NestingLevel, CancellationToken.None));

        Assert.AreEqual("MaxMetafileNesting", exception.LimitId.Name);
    }

    [TestMethod]
    public void Load_ManyNestedDocuments_AreBoundedByTheExpansionLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        var builder = new StringBuilder();
        for (int i = 0; i < 4; i++)
        {
            // Each document differs, so the cache does not help.
            string svg = SvgText($"width=\"{i + 1}\" height=\"1\"");
            builder.Append(CultureInfo.InvariantCulture, $"<image id=\"i{i}\" href=\"{Base64Uri("image/svg+xml", Encoding.UTF8.GetBytes(svg))}\"/>");
        }

        (SvgDocument document, _) = Load(builder.ToString());
        using SvgImageSource source = Source(sink, limits: new ImageLimits { MaxSvgUseExpansions = 3 });

        SvgImageContent?[] contents = [.. Enumerable.Range(0, 4).Select(i => source.Load(document.GetElementById($"i{i}")!, 0, CancellationToken.None))];

        Assert.AreEqual(3, contents.Count(static content => content is not null));
        Assert.IsNull(contents[3]);
        Assert.AreEqual(3, source.LoadedDocumentCount);
        AssertCodes(sink, string.Empty, "PS1416");
    }

    [TestMethod]
    public void Load_NestedSvgThatCannotBeRead_GivesNoPictureWithPs1402()
    {
        var sink = new CollectingDiagnosticsSink();
        using SvgImageSource source = Source(sink);
        byte[] broken = Encoding.UTF8.GetBytes("<svg xmlns=\"" + Ns + "\"");

        // The bytes sniff as SVG only when the root start tag is complete enough; a cut-off tag is not an image at all.
        SvgImageContent? content = source.Load(Image(ImageDocument(Base64Uri("image/svg+xml", broken))), 0, CancellationToken.None);

        Assert.IsNull(content);
        Assert.IsNotEmpty(Codes(sink));
    }

    // ---- image: placement (FR-IMG-518, RR-IMG-012, RR-IMG-042) ----

    private static SvgImagePlacement Place(string attributes, double naturalWidth = 3.0, double naturalHeight = 2.0, string rootAttributes = "")
    {
        (SvgDocument document, Cascade cascade) = Load($"<image id=\"i\" href=\"x.png\" {attributes}/>", rootAttributes);
        SvgElement image = document.GetElementById("i")!;
        return SvgImageElement.Place(image, cascade.GetStyle(image), s_context, naturalWidth, naturalHeight);
    }

    [TestMethod]
    public void Place_DefaultAlignmentMeet_CentresTheScaledPicture()
    {
        // 3x2 into (10, 20, 100, 50): scale min(33.33, 25) = 25, a 75x50 picture, centred: 10 + (100 - 75) / 2 = 22.5.
        SvgImagePlacement placement = Place("x=\"10\" y=\"20\" width=\"100\" height=\"50\"");

        Assert.IsTrue(placement.IsRenderable);
        AssertMatrix((25f, 0f, 0f, 25f, 22.5f, 20f), placement.Viewport.Transform, "transform");
        Assert.AreEqual(new PowerSharp.Primitives.Geometry.RectangleF(10f, 20f, 100f, 50f), placement.Viewport.Bounds);
        Assert.IsTrue(placement.Viewport.Clips);
        Assert.AreEqual(ImageInterpolation.Bilinear, placement.Interpolation);
    }

    [TestMethod]
    [DataRow("xMinYMin meet", 25f, 25f, 10f, 20f)]
    [DataRow("xMaxYMax meet", 25f, 25f, 35f, 20f)]
    [DataRow("xMidYMid slice", 33.333332f, 33.333332f, 10f, 11.666668f)]
    [DataRow("xMinYMin slice", 33.333332f, 33.333332f, 10f, 20f)]
    [DataRow("none", 33.333332f, 25f, 10f, 20f)]
    public void Place_PreserveAspectRatio_ProducesTheFormulaOfSection694(string preserveAspectRatio, float scaleX, float scaleY, float translateX, float translateY)
    {
        SvgImagePlacement placement = Place($"x=\"10\" y=\"20\" width=\"100\" height=\"50\" preserveAspectRatio=\"{preserveAspectRatio}\"");

        AssertMatrix((scaleX, 0f, 0f, scaleY, translateX, translateY), placement.Viewport.Transform, preserveAspectRatio);
    }

    [TestMethod]
    public void Place_AutoSizes_FollowTheNaturalSize()
    {
        // Neither side: the natural size, so the scale is 1. One side: the other follows from the natural aspect ratio 3:2.
        AssertMatrix((1f, 0f, 0f, 1f, 4f, 5f), Place("x=\"4\" y=\"5\"").Viewport.Transform, "none");
        AssertMatrix((2f, 0f, 0f, 2f, 0f, 0f), Place("width=\"6\"").Viewport.Transform, "width only");
        AssertMatrix((4f, 0f, 0f, 4f, 0f, 0f), Place("height=\"8\" width=\"auto\"").Viewport.Transform, "height only");
        AssertMatrix((1f, 0f, 0f, 1f, 0f, 0f), Place("width=\"nonsense\"").Viewport.Transform, "invalid width");
    }

    [TestMethod]
    public void Place_PercentagesAndUnits_ResolveAgainstTheViewport()
    {
        // 50% of the width 200 is 100; 25% of the height 100 is 25: scale min(100/3, 25/2) = 12.5, width 37.5 centred: (100 - 37.5) / 2.
        SvgImagePlacement placement = Place("width=\"50%\" height=\"25%\"");

        AssertMatrix((12.5f, 0f, 0f, 12.5f, 31.25f, 0f), placement.Viewport.Transform, "transform");
    }

    [TestMethod]
    public void Place_ZeroOrNegativeSize_DisablesTheElement()
    {
        Assert.IsFalse(Place("width=\"0\" height=\"10\"").IsRenderable);
        Assert.IsFalse(Place("width=\"10\" height=\"-1\"").IsRenderable);
        Assert.IsFalse(Place("width=\"10\"", 0.0, 5.0).IsRenderable);
    }

    [TestMethod]
    public void Place_OverflowVisible_DoesNotClip()
    {
        Assert.IsFalse(Place("width=\"10\" height=\"10\" overflow=\"visible\"").Viewport.Clips);
        Assert.IsTrue(Place("width=\"10\" height=\"10\"").Viewport.Clips);
    }

    [TestMethod]
    [DataRow("auto", ImageInterpolation.Bilinear)]
    [DataRow("smooth", ImageInterpolation.Bilinear)]
    [DataRow("optimizeSpeed", ImageInterpolation.Nearest)]
    [DataRow("pixelated", ImageInterpolation.Nearest)]
    [DataRow("crisp-edges", ImageInterpolation.Nearest)]
    [DataRow("optimizeQuality", ImageInterpolation.Bicubic)]
    [DataRow("high-quality", ImageInterpolation.HighQuality)]
    [DataRow("unknown", ImageInterpolation.Bilinear)]
    public void GetInterpolation_MapsImageRendering(string value, ImageInterpolation expected)
    {
        Assert.AreEqual(expected, SvgImageElement.GetInterpolation(value));
    }

    [TestMethod]
    public void Place_ImageRenderingProperty_SelectsTheInterpolationAndInheritsFromTheAncestors()
    {
        Assert.AreEqual(ImageInterpolation.Nearest, Place("style=\"image-rendering: pixelated\"").Interpolation);
        Assert.AreEqual(ImageInterpolation.Nearest, Place(string.Empty, rootAttributes: "image-rendering=\"crisp-edges\"").Interpolation);
    }

    // ---- the raster fallback (RR-IMG-013, FR-IMG-096) ----

    [TestMethod]
    public void RootFallback_FatalErrorBeforeContent_UsesTheRasterFallback()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] fallback = Png(6, 4);

        using SvgImageContent? content = SvgRootFallback.Load("this is not xml"u8, fallback, ImageLimits.Default, sink, preferSvg: true, CancellationToken.None);

        Assert.AreEqual(SvgImageKind.Raster, content!.Kind);
        Assert.AreEqual(6, content.Raster!.Width);
        Assert.AreEqual(4, content.Raster.Height);
        Assert.AreEqual(0, content.NestingLevel);
    }

    [TestMethod]
    public void RootFallback_SvgThatLoads_IsPreferredUnlessTheCallerAsksForTheFallback()
    {
        byte[] svg = Encoding.UTF8.GetBytes(SvgText("width=\"30\" height=\"20\""));
        byte[] fallback = Png(6, 4);

        using SvgImageContent? preferred = SvgRootFallback.Load(svg, fallback, ImageLimits.Default, null, preferSvg: true, CancellationToken.None);
        using SvgImageContent? declined = SvgRootFallback.Load(svg, fallback, ImageLimits.Default, null, preferSvg: false, CancellationToken.None);
        using SvgImageContent? only = SvgRootFallback.Load(svg, default, ImageLimits.Default, null, preferSvg: false, CancellationToken.None);

        Assert.AreEqual(SvgImageKind.Svg, preferred!.Kind);
        Assert.AreEqual(30.0, preferred.Width);
        Assert.AreEqual(20.0, preferred.Height);
        Assert.AreEqual(SvgImageKind.Raster, declined!.Kind);
        Assert.AreEqual(SvgImageKind.Svg, only!.Kind);
    }

    [TestMethod]
    public void RootFallback_NoUsableSvgAndNoUsableFallback_GivesNothing()
    {
        Assert.IsNull(SvgRootFallback.Load("broken"u8, default, ImageLimits.Default, null, preferSvg: true, CancellationToken.None));
        Assert.IsNull(SvgRootFallback.Load("broken"u8, [1, 2, 3, 4, 5, 6, 7, 8], ImageLimits.Default, null, preferSvg: true, CancellationToken.None));
    }
}
