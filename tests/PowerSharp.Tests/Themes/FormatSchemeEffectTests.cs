// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>The effect style list with effect lists, effect graphs and 3D (T08.04.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-062")]
public sealed class FormatSchemeEffectTests
{
    private const string Empty = "<a:effectStyle><a:effectLst/></a:effectStyle>";
    private const string Shadow = "<a:effectStyle><a:effectLst><a:outerShdw blurRad=\"57150\" dist=\"19050\" dir=\"5400000\"><a:schemeClr val=\"phClr\"/></a:outerShdw></a:effectLst></a:effectStyle>";
    private const string Glow = "<a:effectStyle><a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"102030\"/></a:glow></a:effectLst></a:effectStyle>";
    private const string Dag = "<a:effectStyle><a:effectDag><a:blur rad=\"12700\"/></a:effectDag></a:effectStyle>";
    private const string ThreeD = "<a:effectStyle u=\"2\"><a:effectLst/><a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>"
        + "<a:sp3d><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d></a:effectStyle>";

    [TestMethod]
    public void EmptyShadowGlowGraphAndThreeDStyles_AreReadAndWrittenBack()
    {
        Theme theme = FormatSchemeRoundTrip.Lists(effects: Empty + Shadow + Glow + Dag + ThreeD);

        IReadOnlyList<EffectStyle> styles = theme.Formats.EffectStyles;

        Assert.AreEqual(new EffectStyle(EffectList.Empty, null, null), styles[0]);
        Assert.AreEqual(new Length(57150), ((EffectList)styles[1].Effects!).OuterShadow!.BlurRadius);
        Assert.AreEqual(new Length(63500), ((EffectList)styles[2].Effects!).Glow!.Radius);
        Assert.IsInstanceOfType<EffectDag>(styles[3].Effects);
        Assert.AreEqual(new Length(63500), styles[4].Shape3D!.Top!.Width);
        Assert.AreEqual(PresetCamera.OrthographicFront, styles[4].Scene!.Camera.Preset);

        var copy = new Theme();
        foreach (EffectStyle style in styles)
        {
            copy.Formats.AddEffectStyle(style);
        }

        CollectionAssert.AreEqual(styles.ToArray(), FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(copy)).Formats.EffectStyles.Skip(3).ToArray());
    }

    [TestMethod]
    public void AnEditedStyle_KeepsItsUnknownAttribute()
    {
        Theme theme = FormatSchemeRoundTrip.Lists(effects: ThreeD);
        EffectStyle style = theme.Formats.EffectStyles[0];

        theme.Formats.SetEffectStyle(0, style with { Scene = null });

        XElement written = FormatSchemeRoundTrip.Entries(FormatSchemeRoundTrip.Write(theme), "effectStyleLst")[0];
        Assert.AreEqual("2", (string?)written.Attribute("u"));
        Assert.AreEqual("effectLst sp3d", string.Join(' ', written.Elements().Select(static e => e.Name.LocalName)));
    }
}
