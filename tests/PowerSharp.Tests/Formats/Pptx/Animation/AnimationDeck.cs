// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Decks whose slides hold given transition and timing markup, and the markup of a saved deck (T20.01, T20.02).</summary>
internal static class AnimationDeck
{
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    public const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    public const string P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    public const string P159 = "http://schemas.microsoft.com/office/powerpoint/2015/09/main";
    public const string Audio = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";
    public const string Sound1 = "/ppt/media/audio1.wav";

    /// <summary>The bytes of the sound that rId20 of both slides leads to.</summary>
    public static byte[] Wave { get; } = CreateWave(1);

    /// <summary>Builds a deck with markup behind the <c>p:cSld</c> of its slides, its first layout and its first master.</summary>
    public static byte[] Build(string slide1, string slide2 = "", string layout1 = "", string master1 = "", string shapes = "")
    {
        return CreateBuilder(slide1, slide2, layout1, master1, shapes).Build();
    }

    /// <summary>Makes the builder of <see cref="Build"/>.</summary>
    public static OpcBuilder CreateBuilder(string slide1, string slide2 = "", string layout1 = "", string master1 = "", string shapes = "")
    {
        var deck = new RepairDeck { Slide1HasNotes = false };
        _ = deck.With(RepairDeck.Slide1, Page("sld", shapes, slide1)).With(RepairDeck.Slide2, Page("sld", shapes, slide2)).With(RepairDeck.Layout1, Page("sldLayout", string.Empty, layout1));
        if (master1.Length > 0)
        {
            _ = deck.With(
                RepairDeck.Master1,
                Page(
                    "sldMaster",
                    string.Empty,
                    "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
                    + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>" + master1));
        }

        OpcBuilder builder = deck.Build();
        foreach (string name in new[] { RepairDeck.Slide1, RepairDeck.Slide2 })
        {
            BuilderPart part = builder.Parts.Single(candidate => candidate.PartName == name);
            _ = part.AddRelationship(Audio, "../media/audio1.wav", id: "rId20");
        }

        _ = builder.AddPart(Sound1, "audio/x-wav", Wave);
        return builder;
    }

    /// <summary>Loads a deck and collects what the load reports.</summary>
    public static Presentation Load(byte[] package, List<string>? codes = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var presentation = Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        codes?.AddRange(sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()));
        return presentation;
    }

    /// <summary>Creates a presentation with slides of its first layout.</summary>
    public static Presentation Create(int slides = 1)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        }

        return presentation;
    }

    /// <summary>Saves a presentation.</summary>
    public static byte[] Save(Presentation presentation, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, options);
        return output.ToArray();
    }

    /// <summary>Gets the text of a part.</summary>
    public static string Text(byte[] package, string part)
    {
        return Encoding.UTF8.GetString(Bytes(package, part));
    }

    /// <summary>Gets the bytes of a part.</summary>
    public static byte[] Bytes(byte[] package, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        using Stream content = zip.GetEntry(part.TrimStart('/'))!.Open();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>Gets the names of the parts.</summary>
    public static string[] Names(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return [.. zip.Entries.Select(static entry => "/" + entry.FullName)];
    }

    /// <summary>Gets what follows the <c>p:cSld</c>, and the color map of a slide, up to the end of the page.</summary>
    public static string Tail(byte[] package, string part)
    {
        // A kept payload declares its prefixes again, which changes nothing.
        string text = Text(package, part).Replace(" />", "/>", StringComparison.Ordinal);
        int start = text.IndexOf("</p:cSld>", StringComparison.Ordinal) + "</p:cSld>".Length;
        string tail = text[start..text.LastIndexOf("</p:", StringComparison.Ordinal)].Replace(" xmlns:p=\"" + RepairDeck.P + "\"", string.Empty, StringComparison.Ordinal).Replace(" xmlns:r=\"" + RepairDeck.R + "\"", string.Empty, StringComparison.Ordinal).Replace(" xmlns:a=\"" + RepairDeck.A + "\"", string.Empty, StringComparison.Ordinal);
        int map = tail.IndexOf("</p:clrMapOvr>", StringComparison.Ordinal);
        return map < 0 ? tail : tail[(map + "</p:clrMapOvr>".Length)..];
    }

    /// <summary>The form of PowerPoint for a transition that ECMA-376 does not know.</summary>
    public static string Alternate(string requires, string attributes, string effect, string fallbackAttributes, string fallbackEffect)
    {
        var declarations = new StringBuilder();
        foreach (string prefix in requires.Split(' '))
        {
            _ = declarations.Append(" xmlns:").Append(prefix).Append("=\"").Append(prefix switch { "p14" => P14, "p15" => P15, _ => P159 }).Append('"');
        }

        return "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice" + declarations + " Requires=\"" + requires + "\"><p:transition" + attributes + ">" + effect + "</p:transition></mc:Choice>"
            + "<mc:Fallback><p:transition" + fallbackAttributes + ">" + fallbackEffect + "</p:transition></mc:Fallback></mc:AlternateContent>";
    }

    /// <summary>Makes a WAVE file of eight samples.</summary>
    public static byte[] CreateWave(byte seed)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(44);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(8000);
        writer.Write((short)1);
        writer.Write((short)8);
        writer.Write("data"u8);
        writer.Write(8);
        writer.Write(new byte[] { seed, 1, 2, 3, 4, 5, 6, 7 });
        writer.Flush();
        return stream.ToArray();
    }

    private static string Page(string root, string shapes, string tail)
    {
        return "<p:" + root + " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree></p:cSld>" + tail + "</p:" + root + ">";
    }
}
