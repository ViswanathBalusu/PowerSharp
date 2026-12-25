// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A slide as a dual EMF file: EMF+ records for programs that draw them, and classic GDI records for all others (IR-SVG-001).
// The first argument is the file to write; without it the metafile stays in memory.

using System;
using System.Buffers.Binary;
using System.IO;
using PowerSharp;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

using var presentation = Presentation.Create();
foreach (string name in new[] { "Overview", "Details" })
{
    Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
    AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(1)), name);
    box.Name = "Heading";
}

using var file = new MemoryStream();
EmfExportResult result = presentation.Slides[0].SaveAsEmf(file, EmfExportOptions.Default with { Mode = EmfMode.Dual });
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

// An EMF file starts with a header record of type 1 that holds the signature " EMF" and the size of the whole file.
ReadOnlySpan<byte> bytes = file.ToArray();
bool header = BinaryPrimitives.ReadUInt32LittleEndian(bytes) == 1 && bytes.Slice(40, 4).SequenceEqual(" EMF"u8);
bool size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[48..]) == bytes.Length;
Console.WriteLine($"EMF header {header}, size in the header matches {size}");
Console.WriteLine($"EMF+ records {result.EmfPlusRecords > 0}, GDI records {result.GdiRecords > 0}");
