// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A deck that brings the characters it uses of its font along, and what a computer without that font does with it.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Samples.Fonts;
using PowerSharp.Text.Fonts;

const string Family = "Sample Sans";
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
TextBody body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "Quarterly results").EnsureTextBody();
foreach (Run run in body.Paragraphs[0].Items.OfType<Run>())
{
    run.Properties.Latin = new TextFont(Family);
}

// Without the font, another one stands in for it.
byte[] plain = Save(presentation);
Console.WriteLine($"without embedding, substituted: {IsSubstituted(plain)}");

// Only the characters of the deck are embedded, when it is saved. A font whose license does not permit embedding is refused.
EmbeddedFont font = presentation.Fonts.AddEmbeddedFont(SampleFont.Create(Family), FontEmbeddingScope.UsedCharacters);
Console.WriteLine($"embedded: {font.Typeface}");
byte[] complete = Save(presentation);
Console.WriteLine($"with embedding, substituted: {IsSubstituted(complete)}");

using var reloaded = Presentation.Load(new MemoryStream(complete));
EmbeddedFont stored = reloaded.Fonts.EmbeddedFonts.Single();
Console.WriteLine($"in the file: {stored.Typeface}, format {stored.Format}, only used characters {stored.IsSubset}");

static byte[] Save(Presentation presentation)
{
    using var output = new MemoryStream();
    presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });
    return output.ToArray();
}

// Draws the deck as a computer does that has one other font, and looks for the report that this font was substituted.
static bool IsSubstituted(byte[] deck)
{
    bool isSubstituted = false;
    IDiagnosticsSink sink = DiagnosticsSinks.Callback(diagnostic =>
    {
        isSubstituted |= diagnostic.Code.ToString() == "PS1203" && diagnostic.Arguments.Any(static argument => argument is { Key: "requested", Value: Family });
        return DiagnosticAction.Continue;
    });
    var fonts = new FontOptions { Sources = new FontSources { MemoryFonts = [SampleFont.Create("Other Sans")], IncludeSystemFonts = false }, DefaultRegularFont = "Other Sans" };
    using var presentation = Presentation.Load(new MemoryStream(deck), new LoadOptions { Fonts = fonts });
    using RenderedImage image = presentation.Slides[0].RenderToImage(render: new RenderOptions { Fonts = fonts, Diagnostics = sink });
    return isSubstituted;
}
