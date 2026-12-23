// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The effective values of the inheritance-matrix deck against <c>InheritanceMatrix.expected.json</c> (T11.23.03). The expected values follow from the markup of
/// <see cref="InheritanceMatrixDeck"/> and the chain of chapter 11 section 6.1.1, and were read back from PowerPoint through its object model.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TXT-004")]
public sealed class InheritanceMatrixTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    public void EveryCaseOfTheMatrix_HasItsExpectedEffectiveValue()
    {
        byte[] deck = InheritanceMatrixDeck.Build();
        CollectionAssert.AreEqual(deck, InheritanceMatrixDeck.Build(), "The deck must be the same on every build.");

        // The names of the theme fonts, read from the package itself.
        XElement fonts = InheritanceMatrixDeck.Part(deck, "ppt/theme/theme1.xml").Descendants(s_a + "fontScheme").Single();
        string minor = (string)fonts.Element(s_a + "minorFont")!.Element(s_a + "latin")!.Attribute("typeface")!;
        string major = (string)fonts.Element(s_a + "majorFont")!.Element(s_a + "latin")!.Attribute("typeface")!;

        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx });
        Shape[] shapes = [.. presentation.Slides[0].Shapes.Descendants()];

        using var expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "InheritanceMatrix.expected.json")));
        var failures = new List<string>();
        int count = 0;
        foreach (JsonElement item in expected.RootElement.GetProperty("cases").EnumerateArray())
        {
            string name = item.GetProperty("shape").GetString()!;
            int index = item.GetProperty("paragraph").GetInt32();
            string property = item.GetProperty("property").GetString()!;
            string value = item.GetProperty("value").GetString()!;
            value = value == "+mn" ? minor : value == "+mj" ? major : value;
            Shape shape = shapes.Single(candidate => candidate.Name == name);
            string actual = name == "table"
                ? Run(((Run)((Table)shape)[index / 2, index % 2].TextBody!.Paragraphs[0].Items[0]).GetEffective(), property)
                : index < 0 ? Body(((AutoShape)shape).TextBody!.GetEffective(), property) : Paragraph(((AutoShape)shape).TextBody!.Paragraphs[index], property);
            if (actual != value)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"{name}[{index}] {property} ({item.GetProperty("level").GetString()}): expected {value}, was {actual}"));
            }

            count++;
        }

        Assert.IsGreaterThanOrEqualTo(120, count);
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, failures));
    }

    private static string Paragraph(Paragraph paragraph, string property)
    {
        EffectiveParagraphProperties effective = paragraph.GetEffective();
        return property switch
        {
            "align" => effective.Alignment switch { TextAlignment.Left => "l", TextAlignment.Center => "ctr", TextAlignment.Right => "r", TextAlignment.Justify => "just", _ => "?" },
            "marginLeft" => Number(effective.MarginLeft.Emu),
            "indent" => Number(effective.Indent.Emu),
            "lineSpacing" => Number(effective.LineSpacing.Percent.Percent),
            "spaceBefore" => Number(effective.SpaceBefore.Unit == TextSpacingUnit.Points ? effective.SpaceBefore.Points.ToPoints() : 0),
            "spaceAfter" => Number(effective.SpaceAfter.Unit == TextSpacingUnit.Points ? effective.SpaceAfter.Points.ToPoints() : 0),
            "bulletChar" => effective.Bullet.Character ?? string.Empty,
            "bulletColor" => Color(effective.Bullet.Color!),
            "bulletSize" => Number(((BulletSize.Percent)effective.Bullet.Size).Value.Percent),
            _ => Run(((Run)paragraph.Items[0]).GetEffective(), property),
        };
    }

    private static string Run(EffectiveRunProperties run, string property)
    {
        return property switch
        {
            "size" => Number(run.Size.ToPoints()),
            "bold" => run.Bold ? "true" : "false",
            "italic" => run.Italic ? "true" : "false",
            "underline" => run.Underline switch
            {
                TextUnderline.None => "none",
                TextUnderline.Single => "sng",
                TextUnderline.Double => "dbl",
                TextUnderline.Heavy => "heavy",
                TextUnderline.Dotted => "dotted",
                TextUnderline.Dash => "dash",
                TextUnderline.Wavy => "wavy",
                TextUnderline.DotDash => "dotDash",
                _ => run.Underline.ToString(),
            },
            "strike" => run.Strike switch { TextStrike.None => "noStrike", TextStrike.Single => "sngStrike", TextStrike.Double => "dblStrike", _ => "?" },
            "caps" => run.Caps switch { TextCaps.None => "none", TextCaps.Small => "small", TextCaps.All => "all", _ => "?" },
            "spacing" => Number(run.Spacing.ToPoints()),
            "baseline" => Number(run.Baseline.Percent),
            "font" => run.Latin.Typeface,
            "color" => Color(((PowerSharp.Formatting.SolidFill)run.Fill).Color),
            _ => throw new InvalidOperationException(property),
        };
    }

    private static string Body(EffectiveTextBodyProperties body, string property)
    {
        return property switch
        {
            "lIns" => Number(body.InsetLeft.Emu),
            "tIns" => Number(body.InsetTop.Emu),
            "rIns" => Number(body.InsetRight.Emu),
            "bIns" => Number(body.InsetBottom.Emu),
            "anchor" => body.Anchor switch { TextAnchor.Top => "t", TextAnchor.Center => "ctr", TextAnchor.Bottom => "b", _ => "?" },
            "wrap" => body.Wrap == TextWrapping.None ? "none" : "square",
            "autofit" => body.Autofit switch { Autofit.Shape => "shape", Autofit.Normal => "normal", _ => "none" },
            "columns" => Number(body.ColumnCount),
            "rotation" => Number(body.Rotation.Degrees),
            "vert" => body.VerticalType == VerticalTextKind.Horizontal ? "horz" : body.VerticalType.ToString(),
            _ => throw new InvalidOperationException(property),
        };
    }

    private static string Color(ColorSpec color)
    {
        return color.Kind == ColorKind.Scheme
            ? "scheme:" + color.Scheme
            : string.Create(CultureInfo.InvariantCulture, $"{color.Srgb.R:X2}{color.Srgb.G:X2}{color.Srgb.B:X2}");
    }

    private static string Number(double value)
    {
        return Math.Round(value, 3).ToString(CultureInfo.InvariantCulture);
    }
}
