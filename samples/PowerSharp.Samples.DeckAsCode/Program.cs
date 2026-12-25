// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Writes a deck as text files, changes one text, and reads the files back. The files go to the folder of the first argument, or to a temporary one that is removed again.

using System.Globalization;
using PowerSharp;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.DeckAsCode;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

string folder = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "powersharp-deck-as-code-" + Path.GetRandomFileName());
_ = Directory.CreateDirectory(folder);
try
{
    using var deck = Presentation.Create();
    var box = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1));
    foreach (string title in (string[])["Goals", "Plan"])
    {
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        _ = slide.Shapes.Shapes.AddTextBox(box, title);
    }

    string before = Path.Combine(folder, "before");
    DeckAsCodeExporter.ToFolder(deck, before);

    ((AutoShape)deck.Slides[1].Shapes.Shapes[^1]).TextBody!.SetText("Plan for spring");
    string after = Path.Combine(folder, "after");
    DeckAsCodeExporter.ToFolder(deck, after);

    // Of the slide files only the changed one is different. deck.json is different too: it holds the word count.
    string[] changed =
    [
        .. Directory.EnumerateFiles(after, "*", SearchOption.AllDirectories)
            .Where(file => !File.ReadAllBytes(file).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(before, Path.GetRelativePath(after, file)))))
            .Select(file => Path.GetRelativePath(after, file).Replace('\\', '/')),
    ];
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Changed files: {string.Join(", ", changed)}"));

    using Presentation fromFolder = DeckAsCodeImporter.FromFolder(after);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"From the folder: {fromFolder.Slides.Count} slides, \"{((AutoShape)fromFolder.Slides[1].Shapes.Shapes[^1]).TextBody!.GetPlainText()}\""));

    // One JSON text for the whole deck, to send through an API or to give to a model.
    SingleFileDeck single = DeckAsCodeExporter.ToSingleFile(deck);
    using Presentation fromText = DeckAsCodeImporter.FromSingleFile(single.Json);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"From one JSON text: {fromText.Slides.Count} slides"));

    // The same two steps as an agent takes them. The new deck goes to the caller, which keeps it under a name.
    ExportDeckAsCodeResult exported = ExportDeckAsCodeTool.Run(deck);
    var kept = new List<Presentation>();
    NewDeckResult imported = ImportDeckAsCodeOperation.Run(exported.Deck!.Json, made =>
    {
        kept.Add(made);
        return "copy";
    });
    Console.WriteLine($"Operation: new deck \"{imported.Deck}\", error {imported.ErrorCode ?? "none"}");
    kept.ForEach(static made => made.Dispose());
}
finally
{
    if (args.Length == 0)
    {
        Directory.Delete(folder, recursive: true);
    }
}
