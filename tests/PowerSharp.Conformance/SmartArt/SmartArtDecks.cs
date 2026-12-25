// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Conformance.SmartArt;

/// <summary>Decks with one diagram that are made through the API, and changes to their XML.</summary>
internal static class SmartArtDecks
{
    /// <summary>Makes a deck whose diagram has all five parts.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="edit">What is done with the frame before the save.</param>
    /// <returns>The package.</returns>
    public static byte[] Build(SmartArtLayout layout = SmartArtLayout.BasicBlockList, Action<SmartArtFrame>? edit = null)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(
            new Rect2D(Length.FromPoints(100), Length.FromPoints(80), Length.FromPoints(480), Length.FromPoints(320)),
            layout,
            new SmartArtCreateOptions { Nodes = [new("Alpha"), new("Beta", [new("Beta one"), new("Beta two")]), new("Gamma")] });
        edit?.Invoke(frame);
        return FixtureRoundTrip.Save(presentation, new SaveOptions { Layout = RenderingLayoutServices.Default });
    }

    /// <summary>Gets the frames of the slides, also those in groups.</summary>
    public static SmartArtFrame[] Frames(Presentation presentation)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<SmartArtFrame>()];
    }

    /// <summary>Changes the XML of one part of a package.</summary>
    /// <param name="package">The package, which stays as it is.</param>
    /// <param name="part">The ZIP item name of the part.</param>
    /// <param name="edit">Changes the root element.</param>
    /// <returns>The changed package.</returns>
    public static byte[] Change(byte[] package, string part, Action<XElement> edit)
    {
        using var copy = new MemoryStream();
        copy.Write(package);
        using (var zip = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry(part) ?? throw new ArgumentException("The package has no " + part + ".", nameof(part));
            XDocument document;
            using (Stream content = entry.Open())
            {
                document = XDocument.Load(content, System.Xml.Linq.LoadOptions.PreserveWhitespace);
            }

            edit(document.Root!);
            entry.Delete();
            using Stream output = zip.CreateEntry(part).Open();
            document.Save(output, System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        return copy.ToArray();
    }

    /// <summary>Reads the root element of one part.</summary>
    public static XElement Read(byte[] package, string part)
    {
        return XElement.Parse(FixtureRoundTrip.Part(package, part), System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }
}
