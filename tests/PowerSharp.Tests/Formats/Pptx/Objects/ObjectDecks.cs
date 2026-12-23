// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>Decks with markup of embedded objects, controls and zooms put into a saved package, and the parts of what is saved again.</summary>
internal static class ObjectDecks
{
    public const string Slide1 = "ppt/slides/slide1.xml";
    public const string Slide1Relationships = "ppt/slides/_rels/slide1.xml.rels";
    public const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";

    /// <summary>The namespaces that the root of a slide declares.</summary>
    public const string Declarations =
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

    /// <summary>A PNG of one pixel.</summary>
    public static byte[] Png { get; } = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    public static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    public static Presentation Load(byte[] package, IDiagnosticsSink? sink = null)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Diagnostics = sink is null ? DiagnosticsOptions.Default : new DiagnosticsOptions { Sink = sink } });
    }

    /// <summary>A deck of three slides in two sections.</summary>
    public static byte[] Plain(out Guid section, out uint slideId)
    {
        var presentation = Presentation.Create();
        Slide first = presentation.Slides.Add(presentation.Layouts[^1]);
        Slide second = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = presentation.Sections.Add("One", first);
        section = presentation.Sections.Add("Two", second).Id;
        slideId = second.Id;
        return Save(presentation);
    }

    /// <summary>Puts shapes on the first slide, with parts and relationships.</summary>
    public static byte[] WithShapes(byte[] package, string shapes, string relationships = "", params (string Name, string ContentType, byte[] Content)[] parts)
    {
        return Edit(
            package,
            slide => slide.Replace("</p:spTree>", shapes + "</p:spTree>", StringComparison.Ordinal),
            relationships,
            parts);
    }

    public static byte[] Edit(byte[] package, Func<string, string> slide, string relationships = "", params (string Name, string ContentType, byte[] Content)[] parts)
    {
        var buffer = new MemoryStream();
        buffer.Write(package);
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            Replace(zip, Slide1, slide);
            Replace(zip, Slide1Relationships, text => text.Replace("</Relationships>", relationships + "</Relationships>", StringComparison.Ordinal));
            Replace(zip, "[Content_Types].xml", text => text.Replace(
                "</Types>",
                string.Concat(parts.Where(static part => part.ContentType.Length > 0).Select(static part => $"<Override PartName=\"/{part.Name}\" ContentType=\"{part.ContentType}\"/>")) + "</Types>",
                StringComparison.Ordinal));
            foreach ((string name, _, byte[] content) in parts)
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return buffer.ToArray();
    }

    public static string Relationship(string id, string type, string target, bool isExternal = false)
    {
        return $"<Relationship Id=\"{id}\" Type=\"{type}\" Target=\"{target}\"{(isExternal ? " TargetMode=\"External\"" : string.Empty)}/>";
    }

    public static byte[] Part(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using Stream entry = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        entry.CopyTo(copy);
        return copy.ToArray();
    }

    public static string[] PartNames(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName).Order(StringComparer.Ordinal)];
    }

    public static string Text(byte[] package, string name)
    {
        return Encoding.UTF8.GetString(Part(package, name));
    }

    public static XElement Xml(byte[] package, string name)
    {
        return XElement.Load(new MemoryStream(Part(package, name)));
    }

    /// <summary>The first element of a name without namespace declarations, whose places the writers choose.</summary>
    public static string Canonical(byte[] package, string part, XName name)
    {
        return Describe(Xml(package, part).Descendants(name).First());
    }

    /// <summary>A whole part without namespace declarations.</summary>
    public static string Canonical(byte[] package, string part)
    {
        return Describe(Xml(package, part));
    }

    private static string Describe(XElement element)
    {
        IEnumerable<string> attributes = element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => $" {attribute.Name}={attribute.Value}").Order(StringComparer.Ordinal);
        IEnumerable<string> content = element.Nodes().Select(static node => node is XElement child ? Describe(child) : node.ToString());
        return $"<{element.Name}{string.Concat(attributes)}>{string.Concat(content)}</>";
    }

    /// <summary>A team-authored deck of the corpus store. The test is inconclusive when it was not fetched.</summary>
    public static byte[] Fixture(string name)
    {
        CorpusFile? deck = Corpus.Query("format:pptx and not malformed").FirstOrDefault(file => file.Id == "team-authored/" + name);
        if (deck is not { IsCached: true })
        {
            Assert.Inconclusive("team-authored/" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return deck.ReadAllBytes();
    }

    private static void Replace(ZipArchive zip, string name, Func<string, string> edit)
    {
        ZipArchiveEntry entry = zip.GetEntry(name)!;
        string text;
        using (var reader = new StreamReader(entry.Open()))
        {
            text = reader.ReadToEnd();
        }

        entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(edit(text));
    }
}
