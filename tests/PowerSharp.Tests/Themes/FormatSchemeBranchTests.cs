// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Replacing a format scheme entry whose old markup held unused branches reports their loss.</summary>
[TestClass]
public sealed class FormatSchemeBranchTests
{
    [TestMethod]
    public void ReplacingAnEntryWithUnusedBranches_ReportsPs2112()
    {
        const string A = FormatSchemeRoundTrip.A;
        const string Old = "<a:solidFill xmlns:a=\"" + A + "\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:AlternateContent>"
            + "<mc:Choice xmlns:x=\"urn:example:unknown\" Requires=\"x\"><x:color/></mc:Choice>"
            + "<mc:Fallback><a:srgbClr val=\"000000\"/></mc:Fallback></mc:AlternateContent></a:solidFill>";
        var deck = new ShapeDeck();
        FormatScheme formats = deck.Master.Theme.Formats;
        formats.SetEntry(
            FormatStyleList.Fill,
            0,
            PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.PartLevel, A, "solidFill", Old, "a"));
        Assert.IsFalse(deck.Sink.Diagnostics.Any(d => d.Code.ToString() == "PS2112"));

        formats.SetFillStyle(0, PowerSharp.Formatting.Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)));

        Assert.IsTrue(deck.Sink.Diagnostics.Any(d => d.Code.ToString() == "PS2112"));
    }
}
