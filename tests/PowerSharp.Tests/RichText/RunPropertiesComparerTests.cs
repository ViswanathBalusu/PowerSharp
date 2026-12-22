// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>Structural equality of run properties (T11.13.01, spec 11 section 6.7, FR-TXT-271, FR-TXT-273).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-271")]
[Requirement("FR-TXT-273")]
public sealed class RunPropertiesComparerTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly Action<RunProperties>[] s_changes =
    [
        static p => p.Size = Length.FromPoints(12),
        static p => p.Bold = false,
        static p => p.Italic = true,
        static p => p.Underline = TextUnderline.Single,
        static p => p.Strike = TextStrike.Single,
        static p => p.Caps = TextCaps.All,
        static p => p.Spacing = Length.FromPoints(1),
        static p => p.KerningMinSize = Length.FromPoints(8),
        static p => p.Baseline = Ratio.FromPercent(30),
        static p => p.Language = "de-DE",
        static p => p.AlternateLanguage = "en-US",
        static p => p.Kumimoji = true,
        static p => p.NormalizeHeight = true,
        static p => p.NoProof = true,
        static p => p.Bookmark = "b",
        static p => p.Latin = new TextFont("Arial"),
        static p => p.EastAsian = new TextFont("Arial"),
        static p => p.ComplexScript = new TextFont("Arial"),
        static p => p.Symbol = new TextFont("Arial"),
        static p => p.Highlight = ColorSpec.FromSrgb(1, 2, 3),
        static p => p.ClickHyperlink = Hyperlink.ToUrl("https://example.com/a"),
        static p => p.HoverHyperlink = Hyperlink.ToUrl("https://example.com/a"),
        static p => p.RightToLeft = true,
    ];

    [TestMethod]
    public void Equals_EachMember_Counts()
    {
        for (int i = 0; i < s_changes.Length; i++)
        {
            var one = new RunProperties();
            var two = new RunProperties();
            s_changes[i](one);

            Assert.IsFalse(RunPropertiesComparer.Default.Equals(one, two), "change " + i);
            s_changes[i](two);
            Assert.IsTrue(RunPropertiesComparer.Default.Equals(one, two), "change " + i);
        }
    }

    [TestMethod]
    public void Equals_ByDefault_IgnoresProofingAndSmartTagMarks()
    {
        var one = new RunProperties { Dirty = true, SpellingError = true, SmartTagClean = false, SmartTagId = 3 };

        Assert.IsTrue(RunPropertiesComparer.Default.Equals(one, new RunProperties()));
        Assert.IsFalse(RunPropertiesComparer.Ignoring([]).Equals(one, new RunProperties()));
        Assert.IsTrue(RunPropertiesComparer.Ignoring(["Bold"]).Equals(new RunProperties { Bold = true }, new RunProperties()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => RunPropertiesComparer.Ignoring(["bmk"]));
    }

    [TestMethod]
    public void Equals_PreservedContent_ByCanonicalXml()
    {
        RunProperties one = With("<a:ln xmlns:a=\"" + A + "\" w=\"1\" cap=\"rnd\"><a:noFill/></a:ln>", "ln");
        RunProperties same = With("<d:ln xmlns:d='" + A + "' cap='rnd' w='1'><d:noFill></d:noFill></d:ln>", "ln");
        RunProperties other = With("<a:ln xmlns:a=\"" + A + "\" w=\"2\" cap=\"rnd\"><a:noFill/></a:ln>", "ln");

        Assert.IsTrue(RunPropertiesComparer.Default.Equals(one, same));
        Assert.IsFalse(RunPropertiesComparer.Default.Equals(one, other));
        Assert.IsFalse(RunPropertiesComparer.Default.Equals(one, new RunProperties()));
    }

    [TestMethod]
    public void Equals_DifferentExtensions_AreNotEqual()
    {
        const string Ext = "<a:extLst xmlns:a=\"" + A + "\"><a:ext uri=\"{1}\"/></a:extLst>";

        Assert.IsTrue(RunPropertiesComparer.Default.Equals(With(Ext, "extLst"), With(Ext, "extLst")));
        Assert.IsFalse(RunPropertiesComparer.Default.Equals(With(Ext, "extLst"), With(Ext.Replace("{1}", "{2}", StringComparison.Ordinal), "extLst")));
    }

    private static RunProperties With(string xml, string name)
    {
        var properties = new RunProperties();
        properties.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), A, name, xml, "a"));
        return properties;
    }
}
