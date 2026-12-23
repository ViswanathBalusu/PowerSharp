// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Embeds a workbook as an OLE object, saves the deck and extracts the workbook again (FR-MED-414). Nothing opens or runs the object.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

// Stands for the bytes of a workbook; an OLE object keeps them as they are.
byte[] workbook = [.. Enumerable.Range(0, 1024).Select(static i => (byte)i)];
using var saved = new MemoryStream();

using (var presentation = Presentation.Create())
{
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3));
    _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "budget.xlsx"), bounds);
    presentation.Save(saved, DocumentFormat.Pptx);
}

saved.Position = 0;
using var loaded = Presentation.Load(saved);
OleObjectFrame frame = loaded.Slides[loaded.Slides.Count - 1].Shapes.Shapes.OfType<OleObjectFrame>().Single();
using Stream data = ((EmbeddedOle)frame.Source).Data.OpenNativeData();
using var extracted = new MemoryStream();
data.CopyTo(extracted);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{frame.ProgId}: {extracted.Length} bytes, same: {extracted.ToArray().AsSpan().SequenceEqual(workbook)}"));
