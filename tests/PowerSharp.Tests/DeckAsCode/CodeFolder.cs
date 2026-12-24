// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.DeckMerge;

namespace PowerSharp.Tests.DeckAsCode;

/// <summary>A deck with what a deck as code has to keep, and a folder that is deleted at the end.</summary>
internal sealed class CodeFolder : IDisposable
{
    public CodeFolder()
    {
        Path = Directory.CreateTempSubdirectory("powersharp-code-").FullName;
    }

    public string Path { get; }

    /// <summary>The files with their content, by their paths with "/".</summary>
    public SortedDictionary<string, byte[]> Files()
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
            files.Add(System.IO.Path.GetRelativePath(Path, file).Replace('\\', '/'), File.ReadAllBytes(file));
        }

        return files;
    }

    public string FileOf(string path)
    {
        return System.IO.Path.Combine(Path, path.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    public void Replace(string path, string old, string with)
    {
        string text = File.ReadAllText(FileOf(path));
        Assert.Contains(old, text);
        File.WriteAllText(FileOf(path), text.Replace(old, with, StringComparison.Ordinal));
    }

    public void Dispose()
    {
        Directory.Delete(Path, recursive: true);
    }

    /// <summary>The deck of the merge tests with notes, a comment, a group, a picture on two slides, a link between slides and formatted text.</summary>
    public static Presentation NewDeck()
    {
        return MergeDecks.Start(static deck =>
        {
            Slide first = deck.Slides[0];
            first.Name = "Opening";
            first.EnsureNotes().Text = "Say \"hello\" & <smile>";
            _ = first.Comments.Add(deck.CommentAuthors.Add("Reviewer", "R"), "Really?");
            ImageReference image = deck.Images.Add(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==")).Reference;
            _ = first.Shapes.Shapes.AddPicture(image, MergeDecks.Box(500, 50, 50, 50));
            _ = deck.Slides[2].Shapes.Shapes.AddPicture(image, MergeDecks.Box(500, 50, 50, 50));
            deck.Slides[2].Hidden = true;
            PowerSharp.RichText.Paragraph paragraph = MergeDecks.TextOf(deck, "Text").Paragraphs[1];
            paragraph.Level = 1;
            PowerSharp.RichText.Run run = paragraph.Runs.First();
            run.Properties.Bold = true;
            run.Properties.Size = PowerSharp.Primitives.Length.FromPoints(24);
            MergeDecks.Fill(deck, "Box", 200, 100, 50);
            MergeDecks.Find(deck, "Box").AltText = "A box";
        });
    }
}
