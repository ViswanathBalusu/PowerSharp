// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Changes the layout, the colors and the style of every diagram of a presentation.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-smartart-").FullName;
_ = Directory.CreateDirectory(folder);
var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(80), Length.FromPoints(640), Length.FromPoints(380));
var save = new SaveOptions { Layout = RenderingLayoutServices.Default };

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var options = new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Red"), new SmartArtNodeSpec("Green"), new SmartArtNodeSpec("Blue")] };
_ = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList, options);

int restyled = 0;
foreach (SmartArtFrame frame in presentation.Slides.SelectMany(page => page.Shapes.Descendants().OfType<SmartArtFrame>()))
{
    frame.Diagram.SetLayout(SmartArtLayout.BasicChevronProcess);
    frame.Diagram.SetColorStyle(SmartArtColorStyle.ColorfulAccentColors);
    frame.Diagram.SetQuickStyle(SmartArtQuickStyle.ModerateEffect);
    restyled++;
}

using (FileStream output = File.Create(Path.Combine(folder, "restyled.pptx")))
{
    presentation.Save(output, DocumentFormat.Pptx, save);
}

Console.WriteLine($"diagrams restyled: {restyled}");
Console.WriteLine("presentation written");
