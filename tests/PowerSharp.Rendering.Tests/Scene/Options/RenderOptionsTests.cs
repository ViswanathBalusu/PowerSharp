// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Primitives.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Options;

[TestClass]
public sealed class RenderOptionsTests
{
    [TestMethod]
    public void Defaults()
    {
        var options = new RenderOptions();

        Assert.AreSame(FontOptions.Default, options.Fonts);
        Assert.IsFalse(options.DisableLigatures);
        Assert.IsTrue(options.PreferSvg);
        Assert.IsFalse(options.ApplyImageOrientation);
        Assert.IsNull(options.Resources);
        Assert.AreSame(TimeProvider.System, options.Time);
        Assert.AreEqual(StructureMode.None, options.Structure);
        Assert.AreEqual(ReadingOrderMode.Document, options.ReadingOrder);
        Assert.AreEqual(1, options.TitleHeadingLevel);
        Assert.IsTrue(options.EmitLinks);
        Assert.IsFalse(options.AllowScriptLinks);
        Assert.IsNull(options.MaxDegreeOfParallelism);
        Assert.IsNull(options.Progress);
    }

    [TestMethod]
    public void InvalidValues_ThrowNamingTheProperty()
    {
        var options = new RenderOptions();

        Throws("TitleHeadingLevel", () => _ = options with { TitleHeadingLevel = 0 });
        Throws("TitleHeadingLevel", () => _ = options with { TitleHeadingLevel = 7 });
        Throws("MaxDegreeOfParallelism", () => _ = options with { MaxDegreeOfParallelism = 0 });
        Throws("MaxGroupDepth", () => _ = SceneLimits.Default with { MaxGroupDepth = 0 });
        Throws("MaxShapesPerPage", () => _ = SceneLimits.Default with { MaxShapesPerPage = 0 });
        Throws("MaxCommandsPerPage", () => _ = new SceneLimits(MaxCommandsPerPage: 0));
        Throws("MaxZoomDepth", () => _ = new SceneLimits(MaxZoomDepth: -1));
        Throws("Structure", () => _ = options with { Structure = (StructureMode)2 });
        Throws("ReadingOrder", () => _ = options with { ReadingOrder = (ReadingOrderMode)3 });
        Throws("Fonts", () => _ = options with { Fonts = null! });
        Throws("Time", () => _ = options with { Time = null! });
        Throws("Contributors", () => _ = options with { Contributors = null! });
        Assert.AreEqual(6, (options with { TitleHeadingLevel = 6 }).TitleHeadingLevel);
        Assert.AreEqual(1, (options with { MaxDegreeOfParallelism = 1 }).MaxDegreeOfParallelism);
    }

    // API review: every member means the same for every backend (FR-SCN-363). A new member has to be looked at and added here.
    [TestMethod]
    public void Surface_HoldsNoBackendSetting()
    {
        string[] names = [.. typeof(RenderOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Order(StringComparer.Ordinal)];

        Assert.AreEqual(
            "AllowScriptLinks AnimationState ApplyImageOrientation Cache ChartLimits Charts ColorGlyphs ColorMode Contributors Diagnostics DisableLigatures DisableLineEndCropping DisableText3D ElementMarkers EmitLinks Fields Fonts IncludeHiddenSlides Ink Limits "
                + "MaxDegreeOfParallelism Overlay Overrides PageLayout PreferSvg Progress ReadingOrder RenderEmptyPlaceholders RenderHiddenShapes RenderZoomTargetsLive Resources ShowPlaceholderPrompts SlideShowSemantics SmartArtTagging Structure Time "
                + "TitleHeadingLevel",
            string.Join(' ', names));
    }

    private static void Throws(string parameter, Action action)
    {
        ArgumentException exception = Assert.Throws<ArgumentException>(action);
        Assert.AreEqual(parameter, exception.ParamName);
    }
}
