// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Export.Svg.Navigation;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Navigation;

[TestClass]
public sealed class SvgDeckLinkResolverTests
{
    private static readonly string[] s_files = ["slide-1.svg", "slide-2.svg", "slide-3.svg"];

    [TestMethod]
    [Requirement("FR-SVG-082")]
    public void InADeck_SlidesAndJumpsAreFileNames()
    {
        var resolver = new SvgDeckLinkResolver(s_files);

        Assert.AreEqual("slide-3.svg", resolver.ResolvePage(2, 0));
        Assert.AreEqual("slide-3.svg", resolver.ResolveJump(NamedAction.NextPage, 1));
        Assert.AreEqual("slide-1.svg", resolver.ResolveJump(NamedAction.PreviousPage, 1));
        Assert.AreEqual("slide-1.svg", resolver.ResolveJump(NamedAction.FirstPage, 2));
        Assert.AreEqual("slide-3.svg", resolver.ResolveJump(NamedAction.LastPage, 0));
        Assert.IsNull(resolver.ResolveJump(NamedAction.NextPage, 2));
        Assert.IsNull(resolver.ResolveJump(NamedAction.PreviousPage, 0));
        Assert.IsNull(resolver.ResolveJump(NamedAction.EndShow, 0));
        Assert.IsNull(resolver.ResolvePage(3, 0));
    }

    [TestMethod]
    [Requirement("FR-SVG-082")]
    public void Names_AreRelativeAndEncoded()
    {
        var resolver = new SvgDeckLinkResolver(["a/x/1.svg", "a/y/s #2?.svg", "3:c.svg"]);

        Assert.AreEqual("../y/s%20%232%3F.svg", resolver.ResolvePage(1, 0));
        Assert.AreEqual("../../3%3Ac.svg", resolver.ResolvePage(2, 0));
        Assert.AreEqual("a/x/1.svg", resolver.ResolvePage(0, 2));
    }

    [TestMethod]
    [Requirement("FR-SVG-082")]
    public void InASingleSlide_TheyAreDroppedAndReported()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var resolver = new SvgDeckLinkResolver(null, reporter);

        Assert.IsNull(resolver.ResolvePage(0, 0, "slide:256/shape:2"));
        foreach (NamedAction jump in new[] { NamedAction.NextPage, NamedAction.PreviousPage, NamedAction.FirstPage, NamedAction.LastPage, NamedAction.EndShow })
        {
            Assert.IsNull(resolver.ResolveJump(jump, 0, "slide:256/shape:3"));
        }

        _ = reporter.Complete();
        Assert.HasCount(2, sink.Diagnostics.Where(static d => d.Code.ToString() == "PS2908").ToList());
    }
}
