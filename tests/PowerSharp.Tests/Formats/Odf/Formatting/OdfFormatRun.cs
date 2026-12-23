// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>Reads one shape whose automatic style has the graphic properties under test, for the tests of the mappers of spec 23 section 4.7.</summary>
internal static class OdfFormatRun
{
    /// <summary>A rectangle of 4 cm by 2 cm.</summary>
    public const string Rect = "<draw:rect draw:style-name=\"gr1\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"2cm\"/>";

    /// <summary>A square of 2 cm.</summary>
    public const string Square = "<draw:rect draw:style-name=\"gr1\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"2cm\" svg:height=\"2cm\"/>";

    public static string Style(string properties)
    {
        return "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties " + properties + "/></style:style>";
    }

    /// <summary>Reads the shape. The resources are in the common styles, as producers write them.</summary>
    public static AutoShape Read(OdfReadRun run, string properties, string resources = "", string shape = Rect)
    {
        Slide slide = run.ReadShapes(shape, Style(properties), resources);
        return (AutoShape)slide.Shapes.Shapes[0];
    }

    /// <summary>Adds a picture of 40 by 20 pixels at 96 dpi (381,000 by 190,500 EMU), which every reference names.</summary>
    public static void AddPicture(OdfReadRun run)
    {
        PresentationImage image = run.Presentation.Images.Add(TestPng.Create(40, 20));
        run.Document.ImageLookup = _ => image.Reference;
    }
}
