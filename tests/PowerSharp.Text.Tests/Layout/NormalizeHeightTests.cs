// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Equal character height and style keys (T12.12.05, FR-LYT-298, FR-LYT-299). Every glyph of the test font reaches from the baseline to
/// 100 units of an em of 1000, and the font's cap height is 1400 units. PowerPoint 16.0 build 20625 stretched every glyph of 72 pt
/// Arial, full stop and descender included, from the baseline to the ascent of the line, 70 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NormalizeHeightTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("a", 500), (" ", 250));

    [TestMethod]
    [Requirement("FR-LYT-298")]
    [DataRow(false, 9f)]
    [DataRow(true, 14f)]
    public void TheGlyphIsStretched(bool specification, float scale)
    {
        using FontProvider provider = Provider(s_font);
        FontFace face = Itemizer(provider).Itemize(Paragraph(null, ("a", Style("Latin")))).Items[0].Face!;

        // 10 pt: the glyph is 1 pt high, the line ascent 9 pt and the cap height 14 pt.
        GlyphHeightTransform result = NormalizeHeight.Get(face, 1, 10, 9, specification ? TextLayoutRules.Specification : TextLayoutRules.PowerPoint);

        Assert.AreEqual(scale, result.ScaleY, 1e-3f);
        Assert.AreEqual(0f, result.RisePt, 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-299")]
    public void LayoutTypesNameNoPaint()
    {
        string[] offenders = [.. typeof(LayoutRunStyle).Assembly.GetTypes()
            .Where(static t => t.Namespace == "PowerSharp.Text.Layout")
            .SelectMany(static t => t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(static f => f.FieldType.Name is string name && (name.Contains("Paint", StringComparison.Ordinal) || name.Contains("Brush", StringComparison.Ordinal) || name.Contains("Color", StringComparison.Ordinal)))
                .Select(f => t.Name + "." + f.Name))];

        Assert.IsEmpty(offenders, string.Join(", ", offenders));
    }
}
