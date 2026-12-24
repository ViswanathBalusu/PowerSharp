// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>
/// The text content of the <c>text</c> elements of an export equals the text of the slide after normalization (T29.16.04, spec 29 TR-SVG-010), also for the overlay text of
/// outlined runs. The content is read from the XML tree, which is what <c>textContent</c> of a browser gives; the run in the browsers themselves needs the harness of T29.16.01.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SVG-010")]
public sealed class SvgTextExtractionTests
{
    [TestMethod]
    [DataRow("latin", "Office affairs: the first efficient waffle, \u00C5ngstr\u00F6m, \u0141\u00F3d\u017A 1,234.50 \u20AC")]
    [DataRow("greek", "\u039A\u03B1\u03BB\u03B7\u03BC\u03AD\u03C1\u03B1 \u03BA\u03CC\u03C3\u03BC\u03B5")]
    [DataRow("cyrillic", "\u0428\u0438\u0440\u043E\u043A\u0430\u044F \u044D\u043B\u0435\u043A\u0442\u0440\u0438\u0444\u0438\u043A\u0430\u0446\u0438\u044F")]
    [DataRow("cjk", "\u4E2D\u6587\u6587\u672C\u6D4B\u8BD5\u3001\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3002\uD55C\uAD6D\uC5B4")]
    [DataRow("devanagari", "\u0928\u092E\u0938\u094D\u0924\u0947 \u0926\u0941\u0928\u093F\u092F\u093E \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F")]
    [DataRow("hebrew", "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD \u05D8\u05D5\u05D1")]
    [DataRow("hebrew with marks", "\u05E9\u05C1\u05B8\u05DC\u05D5\u05B9\u05DD \u05E2\u05D5\u05B9\u05DC\u05B8\u05DD")]
    [DataRow("arabic", "\u0645\u0631\u062D\u0628\u0627 \u0628\u0627\u0644\u0639\u0627\u0644\u0645 \u0627\u0644\u062C\u062F\u064A\u062F")]
    [DataRow("latin with hebrew", "Say \u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD 12.5 \u05D8\u05D5\u05D1 to them")]
    [DataRow("arabic with latin", "\u0645\u0631\u062D\u0628\u0627 PowerSharp 2026 \u0628\u0627\u0644\u0639\u0627\u0644\u0645")]
    [DataRow("thai", "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01")]
    public void TextContent_EqualsTheTextOfTheSlide(string script, string text)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(900), Length.FromPoints(200)), text);

        foreach (SvgTextMode mode in (SvgTextMode[])[SvgTextMode.Text, SvgTextMode.Outlines])
        {
            SvgExportOptions options = SvgExportOptions.Default;
            options = options with { Text = mode, Rendering = options.Rendering with { Fonts = TestFonts.Options } };
            using var output = new MemoryStream();
            _ = slide.SaveAsSvg(output, options);
            output.Position = 0;
            string content = string.Concat(XDocument.Load(output).Descendants().Where(static e => e.Name.LocalName == "text").Select(static e => e.Value));

            Assert.AreEqual(Normalize(text), Normalize(content), script + " as " + mode);
        }
    }

    // Lines end where the layout ends them, so white space does not count.
    private static string Normalize(string text)
    {
        return string.Concat(text.Normalize(NormalizationForm.FormC).Where(static c => !char.IsWhiteSpace(c)));
    }
}
