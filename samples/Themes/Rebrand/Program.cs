// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A deck gets the theme of a team: its own colors and fonts, and its "Dark" color variant. The slides and shapes stay; what refers to the theme follows it (FR-THM-162).
// The first argument is the folder of the files; without it a temporary folder is used and removed.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-rebrand-").FullName : args[0];
string deckPath = Path.Combine(folder, "deck.pptx");
string themePath = Path.Combine(folder, "team.thmx");
string rebrandedPath = Path.Combine(folder, "rebranded.pptx");
try
{
    // The deck to rebrand: one shape that takes its color from the theme.
    using (var presentation = Presentation.Create())
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(2)));
        box.Name = "Box";
        box.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));
        presentation.Save(deckPath);
    }

    // The theme of the team, usually made once and kept as a .thmx file.
    Theme team = BuiltInThemes.Default;
    team.Name = "Team";
    team.Colors.Name = "Team";
    team.Colors.Accent1 = ColorSpec.FromSrgb(0, 102, 153);
    team.Fonts.Name = "Team";
    team.Fonts.Major.Latin = team.Fonts.Major.Latin with { Typeface = "Georgia" };
    ColorScheme dark = team.Colors.Clone();
    dark.Name = "Dark";
    dark.Accent1 = ColorSpec.FromSrgb(255, 170, 0);
    _ = team.ExtraColorSchemes.Add(dark);
    using (FileStream file = File.Create(themePath))
    {
        team.Save(file);
    }

    using (var presentation = Presentation.Load(deckPath))
    {
        Console.WriteLine($"before: {Describe(presentation)}");
        using (FileStream file = File.OpenRead(themePath))
        {
            presentation.ApplyTheme(Theme.Load(file), options: new ApplyThemeOptions { Variant = "Dark" });
        }

        presentation.Save(rebrandedPath);
    }

    using var rebranded = Presentation.Load(rebrandedPath);
    Console.WriteLine($"after: {Describe(rebranded)}");
    Console.WriteLine($"repairs when loading: {rebranded.LoadReport.Repairs.Count}");
}
finally
{
    if (temporary)
    {
        Directory.Delete(folder, recursive: true);
    }
}

static string Describe(Presentation presentation)
{
    Theme theme = presentation.Masters[0].Theme;
    var box = (AutoShape)presentation.Slides[0].Shapes.Shapes[^1];
    var fill = (SolidFill)box.GetEffectiveFormat().Fill.Value;
    return $"theme {theme.Name}, fill of the box {fill.Color} = {theme.Colors.Accent1}, heading font {theme.Fonts.Major.Latin.Typeface}";
}
