// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.Fonts;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Export.Web.Tests;

/// <summary>Small decks for the tests of the HTML export, and what the tests read from its pages.</summary>
internal static partial class HtmlDeck
{
    /// <summary>The only font of <see cref="Hermetic"/>; it has the letters A, B, C, D and F.</summary>
    public const string Family = "Synth";

    /// <summary>Scene options that use no font of the machine.</summary>
    public static RenderOptions Hermetic(int fsType = 0)
    {
        return new RenderOptions
        {
            Fonts = new FontOptions
            {
                Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [SyntheticTrueTypeFont.Build(family: Family, fsType: fsType)] },
                DefaultRegularFont = Family,
            },
        };
    }

    /// <summary>Creates a deck whose slide n has a text box for each of its texts.</summary>
    public static Presentation Create(params string[][] slides)
    {
        var presentation = Presentation.Create();
        foreach (string[] texts in slides)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
            foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
            {
                _ = slide.Shapes.Shapes.Remove(placeholder);
            }

            for (int i = 0; i < texts.Length; i++)
            {
                AutoShape box = slide.Shapes.Shapes.AddTextBox(Box(36, 36 + (60 * i), 400, 50), texts[i]);
                foreach (Run run in box.TextBody!.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
                {
                    run.Properties.Latin = new TextFont(Family);
                }
            }
        }

        return presentation;
    }

    public static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    public static AutoShape Shape(Presentation presentation, int slide, int index)
    {
        return (AutoShape)presentation.Slides[slide].Shapes.Shapes[index];
    }

    /// <summary>Adds a table whose cells hold the texts. The library has no public way to create one yet.</summary>
    public static Table AddTable(Slide slide, string[][] cells)
    {
        Length[] widths = [.. cells[0].Select(static _ => Length.FromPoints(72))];
        Length[] heights = [.. cells.Select(static _ => Length.FromPoints(30))];
        var table = (Table)Activator.CreateInstance(typeof(Table), BindingFlags.Instance | BindingFlags.NonPublic, binder: null, [widths, heights], culture: null)!;
        slide.Shapes.Shapes.Add(table);
        for (int row = 0; row < cells.Length; row++)
        {
            for (int column = 0; column < cells[row].Length; column++)
            {
                table.Rows[row].Cells[column].EnsureTextBody().SetText(cells[row][column]);
            }
        }

        return table;
    }

    /// <summary>Makes a PNG file with one color.</summary>
    public static byte[] Png(int width, int height, byte red = 200)
    {
        using var image = RasterImage.Create(width, height, PixelFormat.Rgba32);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                row[4 * x] = red;
                row[(4 * x) + 3] = 255;
            }
        }

        using var file = new MemoryStream();
        image.Encode(file, new PngEncoderOptions());
        return file.ToArray();
    }

    public static ImageReference AddImage(Presentation presentation, byte[] file)
    {
        return presentation.Images.Add(file).Reference;
    }

    public static int CountOf(WebExportResult result, string code)
    {
        return result.Summary.Diagnostics.Count(item => item.Code.ToString() == code);
    }

    public static string Export(Presentation presentation, HtmlExportOptions? options = null)
    {
        return Export(presentation, options, out _);
    }

    public static string Export(Presentation presentation, HtmlExportOptions? options, out WebExportResult result)
    {
        using var page = new MemoryStream();
        options ??= new HtmlExportOptions();
        if (options.Rendering.Fonts == FontOptions.Default)
        {
            options = options with { Rendering = Hermetic() };
        }

        result = presentation.SaveAsHtml(page, options);
        return Encoding.UTF8.GetString(page.ToArray());
    }

    public static (Dictionary<string, string> Files, WebExportResult Result) ExportFiles(Presentation presentation, HtmlExportOptions options)
    {
        var output = new MemoryExportOutput();
        WebExportResult result = presentation.SaveAsHtml(output, options with { Rendering = Hermetic() });
        return (result.Files.ToDictionary(static file => file, file => Encoding.UTF8.GetString(output.Files[file].Span)), result);
    }

    /// <summary>Gets the page without its pictures and style sheets.</summary>
    public static string Markup(string page)
    {
        return StylePattern().Replace(PicturePattern().Replace(page, "[svg]"), "[style]");
    }

    /// <summary>Gets the texts of a slide.</summary>
    public static string Text(string page)
    {
        string markup = Markup(page);
        int start = markup.IndexOf("<div class=\"ps-text", StringComparison.Ordinal);
        return start < 0 ? string.Empty : markup[(markup.IndexOf('\n', start) + 1)..markup.IndexOf("</div>\n</section>", start, StringComparison.Ordinal)];
    }

    /// <summary>Checks that everything that the page runs or styles is in the policy, from the definition of CSP Level 3.</summary>
    public static void AssertAllowed(string page, string policy)
    {
        IEnumerable<string> contents = StylePattern().Matches(page).Concat(ScriptPattern().Matches(page)).Concat(StyleAttributePattern().Matches(page))
            .Select(static match => match.Groups[1].Value.Replace("&quot;", "\"", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal));
        foreach (string content in contents)
        {
            Assert.Contains("'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(content))) + "'", policy, content);
        }
    }

    [GeneratedRegex("<svg .*?</svg>", RegexOptions.Singleline)]
    private static partial Regex PicturePattern();

    [GeneratedRegex("<style>(.*?)</style>", RegexOptions.Singleline)]
    private static partial Regex StylePattern();

    [GeneratedRegex("<script>(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex ScriptPattern();

    [GeneratedRegex(" style=\"([^\"]*)\"")]
    private static partial Regex StyleAttributePattern();
}
