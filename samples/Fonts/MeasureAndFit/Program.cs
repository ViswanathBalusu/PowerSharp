// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// How many lines a text has, whether it fits, and which size makes it fit, without drawing it.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Samples.Fonts;
using PowerSharp.Text.Fonts;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const string Family = "Sample Sans";
using var fonts = FontProvider.Create(new FontOptions
{
    Sources = new FontSources { MemoryFonts = [SampleFont.Create(Family)], IncludeSystemFonts = false },
    DefaultRegularFont = Family,
});
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var place = new Rect2D(Length.FromPoints(100), Length.FromPoints(100), Length.FromPoints(300), Length.FromPoints(80));
TextBody body = slide.Shapes.Shapes.AddTextBox(place, "The text of this box is too long for the size that it has now").EnsureTextBody();
foreach (Run run in body.Paragraphs[0].Items.OfType<Run>())
{
    run.Properties.Latin = new TextFont(Family);
    run.Properties.Size = Length.FromPoints(24);
}

var options = new MeasureOptions { Fonts = fonts };
TextMeasurement before = body.MeasureText(options);
Console.WriteLine($"at 24 pt: {before.Paragraphs[0].LineCount} lines, fits {before.Overflow.Fits}, {before.Overflow.ExcessHeightPt:0.0} pt too high");

// The largest size at which everything fits. The text stays as it is.
Length size = body.FindMaxFontSize(new FitOptions { Fonts = fonts, MinFontSize = Length.FromPoints(8), MaxFontSize = Length.FromPoints(40) });
Console.WriteLine($"largest size that fits: {size.ToPoints():0.0} pt");
foreach (Run run in body.Paragraphs[0].Items.OfType<Run>())
{
    run.Properties.Size = size;
}

TextMeasurement after = body.MeasureText(options);
Console.WriteLine($"at that size: {after.Paragraphs[0].LineCount} lines, fits {after.Overflow.Fits}");

TextCapacity capacity = body.EstimateCapacity("The text of this box ", options);
Console.WriteLine($"room for {capacity.Characters} characters in {capacity.Lines} lines");
