// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Fuzz;

/// <summary>
/// Replays damaged variants of the theme seeds (TR-THM-009): theme XML, theme packages and the theme override part of a deck. The reader may refuse an input with a
/// <see cref="PowerSharpException"/>, and nothing else may escape. The nightly fuzzing of the same seeds is the <c>theme-load</c> target of <c>fuzz/PowerSharp.Fuzz</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-THM-009")]
public sealed class ThemeFuzzReplayTests
{
    private const int Variants = 400;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DamagedThemeXml_IsReadOrRefused()
    {
        Replay(XmlSeed(), static bytes => Theme.Load(new MemoryStream(bytes)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DamagedThemePackage_IsReadOrRefused()
    {
        Replay(PackageSeed(), static bytes => Theme.Load(new MemoryStream(bytes)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DamagedThemeOverridePart_LeavesADeckThatLoadsOrIsRefused()
    {
        byte[] deck = DeckWithOverride(out string part, out byte[] seed);

        Replay(seed, bytes =>
        {
            using var presentation = Presentation.Load(new MemoryStream(ReplaceEntry(deck, part, bytes)));
            _ = presentation.Slides[0].GetEffectiveTheme().Colors;
        });
    }

    // Truncations, byte changes, repeated blocks and deep nesting, the same on every run.
    private static void Replay(byte[] seed, Action<byte[]> read)
    {
        var random = new Random(seed.Length);
        read(seed);
        for (int i = 0; i < Variants; i++)
        {
            var data = new List<byte>(seed);
            int at = random.Next(data.Count);
            switch (i % 4)
            {
                case 0:
                    data.RemoveRange(at, data.Count - at);
                    break;
                case 1:
                    data[at] = (byte)random.Next(256);
                    break;
                case 2:
                    data.InsertRange(at, data.GetRange(at, Math.Min(64, data.Count - at)));
                    break;
                default:
                    data.InsertRange(at, Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("<a:x>", 1 + random.Next(2_000)))));
                    break;
            }

            try
            {
                read([.. data]);
            }
            catch (PowerSharpException)
            {
                // A refusal is a good answer.
            }
        }
    }

    private static byte[] XmlSeed()
    {
        return Encoding.UTF8.GetBytes(
            "<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"x\"><a:themeElements><a:clrScheme name=\"c\"><a:dk1><a:srgbClr val=\"000000\"/></a:dk1></a:clrScheme></a:themeElements></a:theme>");
    }

    private static byte[] PackageSeed()
    {
        var theme = new Theme { Name = "Seed" };
        theme.CustomColors.Add(new CustomColor("c", ColorSpec.FromSrgb(1, 2, 3)));
        using var package = new MemoryStream();
        theme.Save(package);
        return package.ToArray();
    }

    private static byte[] DeckWithOverride(out string part, out byte[] content)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.ThemeOverride = new ThemeOverride { Colors = new ColorScheme { Accent1 = ColorSpec.FromSrgb(255, 0, 0) } };
        using var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        byte[] deck = saved.ToArray();
        using var zip = new ZipArchive(new MemoryStream(deck), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.Entries.Single(static item => item.FullName.Contains("themeOverride", StringComparison.Ordinal));
        using var data = new MemoryStream();
        using (Stream stream = entry.Open())
        {
            stream.CopyTo(data);
        }

        part = entry.FullName;
        content = data.ToArray();
        return deck;
    }

    private static byte[] ReplaceEntry(byte[] deck, string part, byte[] content)
    {
        using var output = new MemoryStream();
        output.Write(deck);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(part)!.Delete();
            using Stream stream = zip.CreateEntry(part).Open();
            stream.Write(content);
        }

        return output.ToArray();
    }
}
