// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

// Sample for FR-PPTX-001 and FR-PPTX-002 (T21.20.02): one presentation is saved to each of the six PPTX-family variants and to flat OPC XML,
// and every file is inspected and loaded again. The files are written into a temporary directory that the sample removes.
DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-variants-");
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(1)), "Saved by PowerSharp");

    // Save(path) chooses the variant from the extension.
    foreach (string extension in new[] { ".pptx", ".pptm", ".ppsx", ".ppsm", ".potx", ".potm", ".xml" })
    {
        string path = Path.Combine(directory.FullName, "deck" + extension);
        presentation.Save(path);

        PresentationInfo info = Presentation.Inspect(path);
        using var reloaded = Presentation.Load(path);
        Console.WriteLine($"{extension}: format {reloaded.SourceFormat}, slides {reloaded.Slides.Count}, inspected slides {info.SlideCount}, macros {info.HasMacros}");
    }

    // The same presentation and the same options give the same bytes.
    Console.WriteLine($"deterministic {Same(Bytes(presentation, null), Bytes(presentation, null))}");

    // A presentation that was loaded and not changed is written from the bytes of the source.
    byte[] first = Bytes(presentation, null);
    using var unchanged = Presentation.Load(first);
    Console.WriteLine($"unchanged save is identical {Same(first, Bytes(unchanged, null))}");

    // Options of the PPTX family are SaveOptions.Pptx.
    var options = new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true, PartNaming = PartNamingPolicy.Normalize } };
    using var rewritten = Presentation.Load(Bytes(unchanged, options));
    Console.WriteLine($"rewritten slides {rewritten.Slides.Count}");
}
finally
{
    directory.Delete(recursive: true);
}

static byte[] Bytes(Presentation presentation, SaveOptions? options)
{
    using var output = new MemoryStream();
    presentation.Save(output, DocumentFormat.Pptx, options);
    return output.ToArray();
}

static bool Same(byte[] left, byte[] right)
{
    return left.AsSpan().SequenceEqual(right);
}
