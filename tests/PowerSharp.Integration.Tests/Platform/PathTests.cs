// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Platform;

/// <summary>
/// The file APIs accept Unicode and long paths and assume nothing about the case sensitivity of the file system (T35.14.05,
/// NFR-NFR-236).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-236")]
public sealed class PathTests
{
    // CJK, a combining accent, an emoji with a zero-width joiner, right-to-left letters, the Turkish dotted I and a space.
    private const string Unicode = "\u65E5\u672C e\u0301 \U0001F469\u200D\U0001F4BB \u05E9\u05DC\u05D5\u05DD \u0130";

    [TestMethod]
    public void UnicodePaths_SaveLoadAndInspect()
    {
        InDirectory(root =>
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, Unicode)).FullName;

            RoundTrip(Path.Combine(folder, Unicode + ".pptx"), "unicode");
        });
    }

    [TestMethod]
    public void PathsBeyond260Characters_SaveLoadAndInspect()
    {
        InDirectory(root =>
        {
            string folder = root;
            while (folder.Length < 400)
            {
                folder = Path.Combine(folder, new string('p', 100));
            }

            _ = Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Unicode + ".pptx");
            Assert.IsTrue(path.Length > 400, path);

            RoundTrip(path, "long");
        });
    }

    [TestMethod]
    public void NamesThatDifferOnlyInCase_FollowTheFileSystem()
    {
        InDirectory(root =>
        {
            string lower = Path.Combine(root, "deck.pptx");
            string upper = Path.Combine(root, "DECK.PPTX");

            // The format is taken from the extension in any case.
            RoundTrip(lower, "lower");
            RoundTrip(upper, "upper");

            bool caseSensitive = Directory.GetFiles(root).Length == 2;
            Assert.AreEqual(caseSensitive ? "lower" : "upper", TextOf(lower));
            Assert.AreEqual("upper", TextOf(upper));
        });
    }

    private static void InDirectory(Action<string> test)
    {
        DirectoryInfo root = Directory.CreateTempSubdirectory("powersharp-paths-");
        try
        {
            test(root.FullName);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static void RoundTrip(string path, string text)
    {
        using (var presentation = Presentation.Create())
        {
            Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[0]);
            AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(new Length(0), new Length(0), new Length(914_400), new Length(457_200)), text);
            box.Name = "Marker";
            presentation.Save(path);

            // Saving again replaces the file.
            presentation.Save(path);
        }

        Assert.AreEqual(DocumentFormat.Pptx, Presentation.Inspect(path).Format);
        Assert.AreEqual(text, TextOf(path));
    }

    private static string TextOf(string path)
    {
        using var presentation = Presentation.Load(path);
        AutoShape box = presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Name == "Marker");
        return box.TextBody!.Paragraphs[0].Text;
    }
}
