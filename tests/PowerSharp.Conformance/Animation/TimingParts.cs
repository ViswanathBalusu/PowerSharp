// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.Conformance.Animation;

/// <summary>The timing markup in the parts of a package.</summary>
internal static class TimingParts
{
    public static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private const string Declarations =
        " xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    /// <summary>Makes a deck with one slide that has the given timing.</summary>
    public static byte[] Deck(string timing)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string text;
            using (var reader = new StreamReader(entry.Open()))
            {
                text = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(text.Replace("</p:sld>", timing.Insert("<p:timing".Length, Declarations) + "</p:sld>", StringComparison.Ordinal));
        }

        return stream.ToArray();
    }

    /// <summary>Loads a deck.</summary>
    public static Presentation Load(byte[] package)
    {
        return Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx });
    }

    /// <summary>Saves a deck.</summary>
    public static byte[] Save(Presentation presentation, bool rewrite = false)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = rewrite } });
        return output.ToArray();
    }

    /// <summary>Gets every timing that the pages have, by part.</summary>
    public static IEnumerable<SlideTiming> TimingsOf(Presentation presentation)
    {
        return presentation.Slides.Select(static slide => slide.Timing)
            .Concat(presentation.Masters.Select(static master => master.Timing))
            .Concat(presentation.Masters.SelectMany(static master => master.Layouts).Select(static layout => layout.Timing))
            .OfType<SlideTiming>();
    }

    /// <summary>Gets the first <c>p:timing</c> of every page part, by part name; in alternate content that is the one of the first choice.</summary>
    public static SortedDictionary<string, XElement> Read(byte[] package)
    {
        var timings = new SortedDictionary<string, XElement>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slide", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            if (XDocument.Load(stream).Descendants(P + "timing").FirstOrDefault() is { } timing)
            {
                timings.Add(entry.FullName, Normalize(timing));
            }
        }

        return timings;
    }

    /// <summary>Copies an element without declarations and with the attributes in one order, so that equal markup has equal text.</summary>
    public static XElement Normalize(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal),
            element.HasElements ? element.Elements().Select(Normalize) : element.Value.Length > 0 ? element.Value : null);
    }
}
