// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Web.Tests.Gif;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Export;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Xaml;

/// <summary>T30.24.01: the pages of the XAML export.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-280")]
[Requirement("FR-WEB-281")]
[Requirement("FR-WEB-284")]
[Requirement("TR-WEB-012")]
public sealed partial class XamlPageWriterTests
{
    private const string Wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private const string Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private const string Hostile = "{Binding X}\"/><Button Click=\"Run\" xmlns=\"clr-namespace:System\"/>";

    private static readonly string[] s_elements =
    [
        "Canvas", "Path", "Glyphs", "ResourceDictionary", "ImageBrush", "VisualBrush", "LinearGradientBrush", "RadialGradientBrush", "GradientStop", "SolidColorBrush",
        "Canvas.Resources", "Canvas.OpacityMask", "Path.Fill", "Path.Stroke", "Path.OpacityMask", "Glyphs.Fill", "VisualBrush.Visual", "LinearGradientBrush.GradientStops", "RadialGradientBrush.GradientStops",
    ];

    public static XamlExportOptions Options { get; } = new() { Rendering = HtmlDeck.Hermetic() };

    public static Dictionary<string, byte[]> Export(Presentation deck, XamlExportOptions options, out WebExportResult result)
    {
        var output = new MemoryExportOutput();
        result = deck.SaveAsXaml(output, options);
        CollectionAssert.AreEquivalent(result.Files.ToArray(), output.Files.Keys.ToArray());
        Assert.AreEqual(output.Files.Sum(static file => (long)file.Value.Length), result.Summary.BytesWritten);
        return output.Files.ToDictionary(static file => file.Key, static file => file.Value.ToArray());
    }

    [TestMethod]
    public void ASlide_IsACanvasInPoints_ScaledToUnits()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        deck.Properties.Core.Language = "de-DE";
        AutoShape shape = deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, HtmlDeck.Box(72, 36, 144, 90));
        shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(10, 20, 30));
        shape.Format.Line = new LineProperties { Fill = Fill.None };

        string page = Encoding.UTF8.GetString(Export(deck, Options, out WebExportResult result)["slide-1.xaml"]);

        // The place of the shape is in a canvas or in the data; what is around it is fixed.
        const string Begin = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Canvas xmlns=\"" + Wpf + "\" xmlns:x=\"" + Xaml
            + "\" Width=\"1280\" Height=\"720\" ClipToBounds=\"True\" xml:lang=\"de-DE\"><Canvas RenderTransform=\"1.33333,0,0,1.33333,0,0\">"
            + "<Path Data=\"F1 M 0,0 L 960,0 L 960,540 L 0,540 Z\" Fill=\"#FFFFFF\"/>";
        Assert.StartsWith(Begin, page.Replace(" />", "/>", StringComparison.Ordinal));
        Assert.EndsWith("</Canvas></Canvas>", page);
        Assert.Contains("Fill=\"#0A141E\"", page);
        Assert.AreEqual(("xaml", 1, string.Empty), (result.Summary.Format, result.Summary.PageCount, result.ContentSecurityPolicy));
        Assert.IsEmpty(result.Summary.Diagnostics);
        _ = Check(page);
    }

    [TestMethod]
    public void EveryPage_HasOnlyElementsOfWpf_AndNothingOfTheDeckIsMarkup()
    {
        using Presentation deck = GifShow.Create();
        deck.Properties.Core.Language = "x\" y";
        deck.Properties.Core.Title = Hostile;
        for (int i = 0; i < 2; i++)
        {
            AutoShape box = deck.Slides[0].Shapes.Shapes.AddTextBox(HtmlDeck.Box(20, 200 + (150 * i), 400, 100), Hostile + "ABCD");
            box.Name = Hostile;
            box.AltText = Hostile;
            box.Format.Fill = GifShow.Gradient();
        }

        _ = deck.Slides[0].Shapes.Shapes.AddPicture(HtmlDeck.AddImage(deck, HtmlDeck.Png(4, 4)), HtmlDeck.Box(500, 200, 72, 72));

        Dictionary<string, byte[]> files = Export(deck, Options, out _);

        foreach ((string name, byte[] content) in files.Where(static file => file.Key.EndsWith(".xaml", StringComparison.Ordinal)))
        {
            XDocument page = Check(Encoding.UTF8.GetString(content));
            Assert.IsNull(page.Root!.Attribute(XNamespace.Xml + "lang"), name);
        }

        string text = string.Concat(Check(Encoding.UTF8.GetString(files["slide-1.xaml"])).Descendants().Attributes("UnicodeString").Select(static value => value.Value));
        Assert.Contains("Binding", text);
    }

    [TestMethod]
    public void ABrushThatIsUsedTwice_IsAResourceOfThePage()
    {
        using Presentation deck = HtmlDeck.Create([[]]);
        for (int i = 0; i < 2; i++)
        {
            deck.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, HtmlDeck.Box(0, 0, 144, 90)).Format.Fill = GifShow.Gradient();
        }

        XDocument page = Check(Encoding.UTF8.GetString(Export(deck, Options, out _)["slide-1.xaml"]));

        XElement resources = page.Root!.Elements().First();
        Assert.AreEqual("Canvas.Resources", resources.Name.LocalName);
        XAttribute key = resources.Descendants().Attributes(XName.Get("Key", Xaml)).Single();
        Assert.AreEqual(2, page.Descendants().Attributes("Fill").Count(fill => fill.Value == "{StaticResource " + key.Value + "}"));
    }

    [TestMethod]
    public void Links_AreLeftOut_AndReportedOnceForEachPage()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"], ["C"], ["D"]);
        deck.Slides[0].Shapes.Shapes[0].ClickAction = Hyperlink.ToUrl("https://example.org/");
        deck.Slides[0].Shapes.Shapes[1].ClickAction = Hyperlink.NextSlide;
        deck.Slides[2].Shapes.Shapes[0].ClickAction = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true);
        var sink = new CollectingDiagnosticsSink();

        Dictionary<string, byte[]> files = Export(deck, Options with { Runtime = new ExportRuntimeOptions { Diagnostics = sink } }, out WebExportResult result);

        Assert.AreEqual(2, result.Summary.Diagnostics.Count(static item => item.Code.ToString() == "PS3018" && item.Severity == DiagnosticSeverity.Info));
        Assert.AreEqual(2, sink.Diagnostics.Count(static item => item.Code.ToString() == "PS3018"));
        foreach (byte[] file in files.Where(static file => file.Key.EndsWith(".xaml", StringComparison.Ordinal)).Select(static file => file.Value))
        {
            string page = Encoding.UTF8.GetString(file);
            _ = Check(page);
            Assert.DoesNotContain("example.org", page);
            Assert.DoesNotContain("script:", page);
        }
    }

    [TestMethod]
    public void HiddenSlidesSelectionAndNames_FollowTheOptions()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"], ["C"]);
        deck.Slides[1].Hidden = true;

        Assert.AreEqual("slide-1.xaml slide-3.xaml", Pages(Options));
        Assert.AreEqual("slide-1.xaml slide-2.xaml slide-3.xaml", Pages(Options with { IncludeHiddenSlides = true }));
        Assert.AreEqual("a/3/p.xaml", Pages(Options with { FileNamePattern = "a/{0}/p.xaml", Pages = ExportPageSelection.Parse("3") }));

        foreach (string? pattern in (string?[])[null, "", "slide.xaml", "{0", "{0}{1}", "{0}{", "{0,9}{0}", "../{0}.xaml", "/{0}.xaml", "c:{0}.xaml", "{0}/"])
        {
            Assert.AreEqual("FileNamePattern", Assert.ThrowsExactly<ArgumentException>(() => (Options with { FileNamePattern = pattern! }).Validate()).ParamName, pattern);
        }

        Assert.AreEqual("Text", Assert.ThrowsExactly<ArgumentException>(static () => (Options with { Text = (XamlTextMode)5 }).Validate()).ParamName);

        string Pages(XamlExportOptions options)
        {
            _ = Export(deck, options, out WebExportResult result);
            return string.Join(' ', result.Files.Where(static file => file.EndsWith(".xaml", StringComparison.Ordinal)));
        }
    }

    [TestMethod]
    public void AnExportThatFails_WritesNothing()
    {
        using Presentation deck = HtmlDeck.Create(["A"], ["B"]);
        var output = new MemoryExportOutput();

        XamlExportOptions changing = Options with { Runtime = new ExportRuntimeOptions { Progress = new Changes(() => deck.Slides[1].Hidden = true), MaxDegreeOfParallelism = 1 } };
        Assert.AreEqual("PS3001", Assert.ThrowsExactly<WebExportException>(() => _ = deck.SaveAsXaml(output, changing)).Code.ToString());
        deck.Slides[0].Hidden = true;
        Assert.AreEqual("PS3021", Assert.ThrowsExactly<WebExportException>(() => _ = deck.SaveAsXaml(output, Options)).Code.ToString());
        using var source = new CancellationTokenSource();
        source.Cancel();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => _ = deck.SaveAsXaml(output, Options with { IncludeHiddenSlides = true }, source.Token));
        Assert.IsEmpty(output.Files);
    }

    [TestMethod]
    [Requirement("TR-WEB-010")]
    public void TheFiles_DoNotDependOnTheCultureOrTheNumberOfThreads()
    {
        using Presentation deck = GifShow.Create();
        _ = deck.Slides[0].Shapes.Shapes.AddTextBox(HtmlDeck.Box(20.5, 200.25, 400, 100), "ABCD");
        CultureInfo culture = CultureInfo.CurrentCulture;
        Dictionary<string, byte[]> expected = Export(deck, Options, out _);
        try
        {
            var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            (other.NumberFormat.NumberDecimalSeparator, other.NumberFormat.NegativeSign) = (",", "~");
            CultureInfo.CurrentCulture = other;
            Dictionary<string, byte[]> actual = Export(deck, Options with { Runtime = new ExportRuntimeOptions { MaxDegreeOfParallelism = 1 } }, out _);
            CollectionAssert.AreEqual(expected.Keys.ToArray(), actual.Keys.ToArray());
            foreach ((string name, byte[] content) in expected)
            {
                Assert.AreSequenceEqual(content, actual[name], name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Checks that a page is well-formed and has nothing that is not in WPF.</summary>
    public static XDocument Check(string page)
    {
        var document = XDocument.Parse(page);
        foreach (XElement element in document.Descendants())
        {
            Assert.AreEqual(Wpf, element.Name.NamespaceName);
            Assert.Contains(element.Name.LocalName, s_elements);
            foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
            {
                Assert.IsTrue(
                    attribute.Name.Namespace == XNamespace.None ? !attribute.Name.LocalName.Contains('.', StringComparison.Ordinal) : attribute.Name == XNamespace.Xml + "lang" || attribute.Name == XName.Get("Key", Xaml),
                    attribute.Name.ToString());

                // A value in braces is a markup extension, unless it begins with an empty pair.
                Assert.IsTrue(!attribute.Value.StartsWith('{') || attribute.Value.StartsWith("{}", StringComparison.Ordinal) || ReferencePattern().IsMatch(attribute.Value), attribute.Value);
            }
        }

        Assert.DoesNotContain("FixedPage", page);
        Assert.DoesNotContain("=\"~", page);
        Assert.IsFalse(document.Descendants().Attributes().Any(static attribute => attribute.IsNamespaceDeclaration && attribute.Value is not (Wpf or Xaml)));
        return document;
    }

    [GeneratedRegex("^\\{StaticResource [A-Z][0-9]+\\}$")]
    private static partial Regex ReferencePattern();

    private sealed class Changes(Action change) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value)
        {
            change();
        }
    }
}
