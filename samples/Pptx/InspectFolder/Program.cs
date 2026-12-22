// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Primitives.Diagnostics;

// Sample for FR-PPTX-001 and FR-PPTX-260 (T21.20.02): every deck of a folder is inspected, which reads no slide. With a folder as the argument it
// inspects that folder; with no argument it first writes a few decks of its own into a temporary folder, so that the transcript does not depend on
// the machine.
DirectoryInfo? own = null;
try
{
    string folder;
    if (args.Length > 0)
    {
        folder = args[0];
    }
    else
    {
        own = Directory.CreateTempSubdirectory("powersharp-inspect-folder-");
        folder = own.FullName;
        WriteDecks(folder);
    }

    string[] extensions = [".pptx", ".pptm", ".ppsx", ".ppsm", ".potx", ".potm", ".xml"];
    foreach (string path in Directory.EnumerateFiles(folder)
        .Where(path => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        .Order(StringComparer.Ordinal))
    {
        Report(path);
    }
}
finally
{
    own?.Delete(recursive: true);
}

// A file that cannot be inspected is reported by its diagnostic code, and the other files are still inspected.
static void Report(string path)
{
    string name = Path.GetFileName(path);
    try
    {
        PresentationInfo info = Presentation.Inspect(path);
        Console.WriteLine($"{name}: {info.Format}, {info.Conformance}, slides {info.SlideCount}, macros {info.HasMacros}, signed {info.HasDigitalSignatures}, encrypted {info.IsEncrypted}");
    }
    catch (PowerSharpException exception)
    {
        Console.WriteLine($"{name}: failed {exception.Code}");
    }
}

static void WriteDecks(string folder)
{
    using var presentation = Presentation.Create();
    presentation.Save(Path.Combine(folder, "empty.potx"));
    _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    presentation.Save(Path.Combine(folder, "report.pptx"));
    presentation.Save(Path.Combine(folder, "show.ppsm"));
    File.WriteAllBytes(Path.Combine(folder, "damaged.pptx"), [(byte)'P', (byte)'K', 3, 4, 0, 0, 0, 0]);
}
