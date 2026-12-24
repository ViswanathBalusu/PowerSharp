// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Tests.Effects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Export.Svg.Tests.Text;

/// <summary>
/// The text content of the <c>text</c> elements of an export equals the text of the slide after normalization (T29.16.04, spec 29 TR-SVG-010), also for the overlay text of
/// outlined runs: once from the XML tree and once from <c>textContent</c> in a browser.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SVG-010")]
public sealed class SvgTextExtractionTests
{
    private static readonly (string Script, string Text)[] s_texts =
    [
        ("latin", "Office affairs: the first efficient waffle, \u00C5ngstr\u00F6m, \u0141\u00F3d\u017A 1,234.50 \u20AC"),
        ("greek", "\u039A\u03B1\u03BB\u03B7\u03BC\u03AD\u03C1\u03B1 \u03BA\u03CC\u03C3\u03BC\u03B5"),
        ("cyrillic", "\u0428\u0438\u0440\u043E\u043A\u0430\u044F \u044D\u043B\u0435\u043A\u0442\u0440\u0438\u0444\u0438\u043A\u0430\u0446\u0438\u044F"),
        ("cjk", "\u4E2D\u6587\u6587\u672C\u6D4B\u8BD5\u3001\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3002\uD55C\uAD6D\uC5B4"),
        ("devanagari", "\u0928\u092E\u0938\u094D\u0924\u0947 \u0926\u0941\u0928\u093F\u092F\u093E \u0915\u094D\u0937\u0924\u094D\u0930\u093F\u092F"),
        ("hebrew", "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD \u05D8\u05D5\u05D1"),
        ("hebrew with marks", "\u05E9\u05C1\u05B8\u05DC\u05D5\u05B9\u05DD \u05E2\u05D5\u05B9\u05DC\u05B8\u05DD"),
        ("arabic", "\u0645\u0631\u062D\u0628\u0627 \u0628\u0627\u0644\u0639\u0627\u0644\u0645 \u0627\u0644\u062C\u062F\u064A\u062F"),
        ("latin with hebrew", "Say \u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD 12.5 \u05D8\u05D5\u05D1 to them"),
        ("arabic with latin", "\u0645\u0631\u062D\u0628\u0627 PowerSharp 2026 \u0628\u0627\u0644\u0639\u0627\u0644\u0645"),
        ("thai", "\u0E2A\u0E27\u0E31\u0E2A\u0E14\u0E35\u0E0A\u0E32\u0E27\u0E42\u0E25\u0E01"),
    ];

    public required TestContext TestContext { get; set; }

    public static IEnumerable<(string Script, string Text)> Texts()
    {
        return s_texts;
    }

    [TestMethod]
    [DynamicData(nameof(Texts))]
    public void TextContent_EqualsTheTextOfTheSlide(string script, string text)
    {
        foreach (SvgTextMode mode in (SvgTextMode[])[SvgTextMode.Text, SvgTextMode.Outlines])
        {
            using var document = new MemoryStream(Export(text, mode));
            string content = string.Concat(XDocument.Load(document).Descendants().Where(static e => e.Name.LocalName == "text").Select(static e => e.Value));

            Assert.AreEqual(Normalize(text), Normalize(content), script + " as " + mode);
        }
    }

    // The parser and the DOM of a browser: a script reads every export as a document and writes the text into the page, which the browser prints.
    [TestMethod]
    [Timeout(180_000, CooperativeCancellation = true)]
    public void TextContent_InABrowser_EqualsTheTextOfTheSlide()
    {
        string? browser = SvgEffectTuningTests.Browsers().Where(static b => !b.Name.Contains("firefox", StringComparison.OrdinalIgnoreCase)).Select(static b => b.Program).FirstOrDefault(File.Exists);
        if (browser is null)
        {
            Assert.Inconclusive("No browser that prints its document is installed. Set POWERSHARP_BROWSER to a Chromium program.");
        }

        (string Name, string Text, byte[] Svg)[] cases =
        [
            .. s_texts.SelectMany(static item => ((SvgTextMode[])[SvgTextMode.Text, SvgTextMode.Outlines]).Select(mode => (item.Script + " as " + mode, item.Text, Export(item.Text, mode)))),
        ];
        string folder = Directory.CreateTempSubdirectory("powersharp-svg-text-").FullName;
        try
        {
            string page = Path.Combine(folder, "text.html");
            File.WriteAllText(
                page,
                "<!DOCTYPE html><meta charset=\"utf-8\"><body><script>const files = [" + string.Join(',', cases.Select(static item => "\"" + Convert.ToBase64String(item.Svg) + "\"")) + "];\n"
                + """
                const texts = files.map(file => {
                  const markup = new TextDecoder().decode(Uint8Array.from(atob(file), c => c.charCodeAt(0)));
                  const parsed = new DOMParser().parseFromString(markup, "image/svg+xml");
                  return [...parsed.getElementsByTagNameNS("http://www.w3.org/2000/svg", "text")].map(e => e.textContent).join("");
                });
                document.body.textContent = "[" + texts.map(encodeURIComponent).join("|") + "]";
                </script>
                """);
            string printed = Print(browser, page, Directory.CreateDirectory(Path.Combine(folder, "profile")).FullName);
            int start = printed.IndexOf("<body>[", StringComparison.Ordinal);
            int end = printed.IndexOf("]</body>", StringComparison.Ordinal);
            Assert.IsTrue(start >= 0 && end > start, "The page did not run: " + printed[..Math.Min(500, printed.Length)]);
            string[] texts = printed[(start + "<body>[".Length)..end].Split('|');

            Assert.HasCount(cases.Length, texts);
            for (int i = 0; i < cases.Length; i++)
            {
                Assert.AreEqual(Normalize(cases[i].Text), Normalize(Uri.UnescapeDataString(texts[i])), cases[i].Name);
            }
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A process of the browser still holds its profile; the folder is in the temporary directory.
            }
        }
    }

    private string Print(string browser, string page, string profile)
    {
        var start = new ProcessStartInfo(browser) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
        foreach (string argument in (string[])["--headless", "--disable-gpu", "--no-first-run", "--user-data-dir=" + profile, "--dump-dom", new Uri(page).AbsoluteUri])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        process.ErrorDataReceived += static (_, _) => { };
        process.BeginErrorReadLine();
        using CancellationTokenRegistration stop = TestContext.CancellationToken.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // It has ended.
            }
        });

        // The document is one print; the browser may stay after it, so the end of the document counts and not the end of the process.
        var printed = new StringBuilder();
        while (process.StandardOutput.ReadLine() is { } line)
        {
            _ = printed.AppendLine(line);
            if (line.Contains("</html>", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }

        if (!process.WaitForExit(5_000))
        {
            process.Kill(entireProcessTree: true);
        }

        return printed.ToString();
    }

    private static byte[] Export(string text, SvgTextMode mode)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(900), Length.FromPoints(200)), text);
        SvgExportOptions options = SvgExportOptions.Default;
        options = options with { Text = mode, Rendering = options.Rendering with { Fonts = TestFonts.Options } };
        using var output = new MemoryStream();
        _ = slide.SaveAsSvg(output, options);
        return output.ToArray();
    }

    // Lines end where the layout ends them, so white space does not count.
    private static string Normalize(string text)
    {
        return string.Concat(text.Normalize(NormalizationForm.FormC).Where(static c => !char.IsWhiteSpace(c)));
    }
}
