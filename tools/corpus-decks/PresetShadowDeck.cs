// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
// The deck of tools/corpus-decks/GeneratePresetShadowDeck.cs (T10.03.07). This file is compiled into the file-based app with #:include and into
// tests/PowerSharp.Tests, which regenerates the deck in process, checks it against the manifest and compares its expansions with the library's table.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Testing.Builders;

namespace PowerSharp.CorpusDecks;

/// <summary>The deck that shows each preset shadow beside the outer shadows it expands to.</summary>
internal static class PresetShadowDeck
{
    /// <summary>The path of the manifest below the repository root.</summary>
    public const string ManifestPath = "corpus/visual/formatting/manifest.json";

    /// <summary>The file name of the deck.</summary>
    public const string FileName = "preset-shadows.pptx";

    /// <summary>The number of presets, and of slides.</summary>
    public const int PresetCount = 20;

    /// <summary>The distance in points between a shape with a preset and its twin with the derived shadows: half the slide width.</summary>
    public const int TwinOffset = 480;

    private const int EmuPerPoint = 12_700;
    private const string Namespaces =
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";

    private const string NoLine = "<a:ln><a:noFill/></a:ln>";

    // Adds 102 to each 8-bit sRGB component: the offsets work in linear light between the two gamma transforms.
    private const string Lighten = "<a:gamma/><a:redOff val=\"40000\"/><a:greenOff val=\"40000\"/><a:blueOff val=\"40000\"/><a:invGamma/>";

    // The shapes are asymmetric (the "corner" geometry), so a mirrored or turned shadow is visible as such.
    private static readonly Case[] s_cases =
    [
        new("offset", 80, 50, 100, 60, 24, 45, "srgbClr", "C04030", ""),
        new("turned", 300, 50, 100, 60, 20, 0, "srgbClr", "C04030", "", Attributes: " rot=\"1800000\""),
        new("flipped, theme color", 80, 220, 100, 60, 16, 200, "schemeClr", "accent2", "<a:lumMod val=\"50000\"/>", Attributes: " flipH=\"1\""),
        new("tall, half alpha", 300, 220, 60, 70, 30, 270, "srgbClr", "C04030", "<a:alpha val=\"50000\"/>"),
        new("no attributes", 80, 390, 100, 60, null, null, "srgbClr", "C04030", ""),
        new("outlined", 300, 390, 100, 60, 18, 120, "srgbClr", "204060", "", Line: "<a:ln w=\"76200\"><a:solidFill><a:srgbClr val=\"F0C020\"/></a:solidFill><a:miter lim=\"800000\"/></a:ln>"),
    ];

    /// <summary>Generates the deck.</summary>
    /// <returns>The bytes of the PPTX package.</returns>
    public static byte[] Generate()
    {
        OpcBuilder source = MinimalPptx.CreateBuilder();
        OpcBuilder builder = new();
        foreach (OpcRelationship relationship in source.PackageRelationships)
        {
            builder.AddPackageRelationship(relationship.Type, relationship.Target, id: relationship.Id);
        }

        foreach (OpcPart part in source.Parts)
        {
            if (part.PartName == MinimalPptx.SlidePartName)
            {
                continue;
            }

            OpcPart copy = new(part.PartName, part.ContentType, Edit(part.PartName, part.Xml!));
            foreach (OpcRelationship relationship in part.Relationships)
            {
                if (part.PartName != MinimalPptx.PresentationPartName || relationship.Target != "slides/slide1.xml")
                {
                    copy.AddRelationship(relationship.Type, relationship.Target, id: relationship.Id);
                }
            }

            if (part.PartName == MinimalPptx.PresentationPartName)
            {
                for (int preset = 1; preset <= PresetCount; preset++)
                {
                    copy.AddRelationship(
                        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide",
                        string.Create(CultureInfo.InvariantCulture, $"slides/slide{preset}.xml"),
                        id: string.Create(CultureInfo.InvariantCulture, $"rId{100 + preset}"));
                }
            }

            builder.AddPart(copy);
        }

        for (int preset = 1; preset <= PresetCount; preset++)
        {
            OpcPart slide = new(
                string.Create(CultureInfo.InvariantCulture, $"/ppt/slides/slide{preset}.xml"),
                "application/vnd.openxmlformats-officedocument.presentationml.slide+xml",
                Slide(preset));
            slide.AddRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
            builder.AddPart(slide);
        }

        return builder.Build();
    }

    /// <summary>Builds the manifest of a deck.</summary>
    /// <param name="deck">The bytes of the deck.</param>
    /// <returns>The JSON text, with LF line ends.</returns>
    public static string BuildManifest(byte[] deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return "{\n"
            + "  \"schema\": 1,\n"
            + "  \"generator\": \"tools/corpus-decks/GeneratePresetShadowDeck.cs\",\n"
            + "  \"description\": \"Decks of spec 10 that are made by the generator and not committed (FR-TST-040). Regenerate with: dotnet run tools/corpus-decks/GeneratePresetShadowDeck.cs -- --out <dir>.\",\n"
            + "  \"files\": [\n"
            + "    {\n"
            + "      \"name\": \"" + FileName + "\",\n"
            + "      \"format\": \"pptx\",\n"
            + "      \"size\": " + deck.Length.ToString(CultureInfo.InvariantCulture) + ",\n"
            + "      \"sha256\": \"" + Convert.ToHexStringLower(SHA256.HashData(deck)) + "\",\n"
            + "      \"author\": \"PowerSharp team\",\n"
            + "      \"license\": \"MIT\",\n"
            + "      \"purpose\": \"Each of the 20 a:prstShdw presets beside the a:outerShdw elements it expands to (T10.03.07, FR-FMT-123)\",\n"
            + "      \"renderedWith\": \"PowerPoint 16.0 build 20625, 32-bit, Office Home & Business 2019\"\n"
            + "    }\n"
            + "  ]\n"
            + "}\n";
    }

    /// <summary>The command line of <c>tools/corpus-decks/GeneratePresetShadowDeck.cs</c>.</summary>
    /// <param name="args">The arguments: <c>--check</c>, <c>--root &lt;dir&gt;</c>, <c>--out &lt;dir&gt;</c>.</param>
    /// <param name="output">The standard output.</param>
    /// <param name="error">The standard error.</param>
    /// <returns>0 on success, 1 when <c>--check</c> finds a difference, 2 for a usage error.</returns>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        bool check = false;
        string? root = null;
        string? outDirectory = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "--out" when i + 1 < args.Length:
                    outDirectory = args[++i];
                    break;
                default:
                    error.WriteLine("Usage: GeneratePresetShadowDeck.cs [--check] [--root <dir>] [--out <dir>]");
                    return 2;
            }
        }

        root ??= FindRoot();
        if (root is null)
        {
            error.WriteLine("The repository root (PowerSharp.slnx) was not found; pass --root.");
            return 2;
        }

        byte[] deck = Generate();
        if (outDirectory is not null)
        {
            Directory.CreateDirectory(outDirectory);
            File.WriteAllBytes(Path.Combine(outDirectory, FileName), deck);
            output.WriteLine("Wrote " + FileName + " to " + outDirectory);
        }

        string manifest = BuildManifest(deck);
        string manifestFile = Path.Combine(root, ManifestPath);
        string current = File.Exists(manifestFile) ? File.ReadAllText(manifestFile).Replace("\r\n", "\n", StringComparison.Ordinal) : string.Empty;
        if (string.Equals(current, manifest, StringComparison.Ordinal))
        {
            output.WriteLine(manifestFile + " is up to date.");
            return 0;
        }

        if (check)
        {
            error.WriteLine(manifestFile + " differs from a regeneration; run the generator without --check and commit the result.");
            return 1;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(manifestFile)!);
        File.WriteAllText(manifestFile, manifest, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine("Wrote " + manifestFile);
        return 0;
    }

    private static string? FindRoot()
    {
        for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    private static string Edit(string partName, string xml)
    {
        return partName switch
        {
            MinimalPptx.PresentationPartName => Replace(
                xml,
                "<p:sldId id=\"256\" r:id=\"rId2\"/>",
                string.Concat(Enumerable.Range(1, PresetCount).Select(static i => string.Create(CultureInfo.InvariantCulture, $"<p:sldId id=\"{255 + i}\" r:id=\"rId{100 + i}\"/>")))),
            MinimalPptx.CorePropertiesPartName => Replace(
                Replace(xml, "PowerSharp tests", "PowerSharp team"),
                "Minimal presentation",
                "Preset shadows beside their expansion"),
            MinimalPptx.ExtendedPropertiesPartName => Replace(xml, "<Slides>1</Slides>", "<Slides>20</Slides>"),
            _ => xml,
        };
    }

    private static string Replace(string text, string oldValue, string newValue)
    {
        return text.Contains(oldValue, StringComparison.Ordinal)
            ? text.Replace(oldValue, newValue, StringComparison.Ordinal)
            : throw new InvalidOperationException("The template no longer contains: " + oldValue);
    }

    private static string Slide(int preset)
    {
        StringBuilder xml = new();
        xml.Append(CultureInfo.InvariantCulture, $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld {Namespaces}><p:cSld name=\"shdw{preset}\"><p:spTree>");
        xml.Append("<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>\n");
        int id = 2;
        foreach (Case c in s_cases)
        {
            string distance = c.Distance is { } dist ? string.Create(CultureInfo.InvariantCulture, $" dist=\"{dist * EmuPerPoint}\"") : "";
            string direction = c.Direction is { } dir ? string.Create(CultureInfo.InvariantCulture, $" dir=\"{dir * 60_000}\"") : "";
            AppendShape(xml, id++, c, 0, "preset", $"<a:prstShdw prst=\"shdw{preset.ToString(CultureInfo.InvariantCulture)}\"{distance}{direction}>{Color(c, "")}</a:prstShdw>");

            // a:effectLst holds one outer shadow, so a preset with two has two shapes on top of each other, the rear shadow below.
            foreach (string shadow in Expansion(preset, c))
            {
                AppendShape(xml, id++, c, TwinOffset, "expansion", shadow);
            }
        }

        xml.Append("</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>\n");
        return xml.ToString();
    }

    private static void AppendShape(StringBuilder xml, int id, Case c, int offset, string role, string shadow)
    {
        xml.Append(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{c.Name}: {role}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>");
        xml.Append(CultureInfo.InvariantCulture, $"<a:xfrm{c.Attributes}><a:off x=\"{(c.X + offset) * EmuPerPoint}\" y=\"{c.Y * EmuPerPoint}\"/><a:ext cx=\"{c.Width * EmuPerPoint}\" cy=\"{c.Height * EmuPerPoint}\"/></a:xfrm>");
        xml.Append(CultureInfo.InvariantCulture, $"<a:prstGeom prst=\"corner\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"3060C0\"/></a:solidFill>{c.Line}<a:effectLst>{shadow}</a:effectLst></p:spPr></p:sp>\n");
    }

    // The expansion as measured, rear shadow first. Written out here on its own, not read from the library, so that the tests can compare the two.
    private static string[] Expansion(int preset, Case c)
    {
        const string Anchored = " algn=\"b\"";
        const string Skewed = " sy=\"50000\" kx=\"2453604\"";
        return preset switch
        {
            1 or 2 or 5 or 6 or 14 => [Outer(c, 1, Anchored)],
            3 or 11 => [Outer(c, 1, Skewed + Anchored)],
            4 or 12 => [Outer(c, 1, " sy=\"50000\" kx=\"-2453604\"" + Anchored)],
            7 or 15 => [Outer(c, 1, " sy=\"-50000\" kx=\"2453604\"" + Anchored)],
            8 or 16 => [Outer(c, 1, " sy=\"-50000\" kx=\"-2453604\"" + Anchored)],
            9 => [Outer(c, 1, " sx=\"75000\" sy=\"75000\" algn=\"tl\"")],
            10 => [Outer(c, 1, " sx=\"125000\" sy=\"125000\" algn=\"br\"")],
            13 => [Outer(c, 2, Anchored, Lighten), Outer(c, 1, Anchored)],
            17 or 18 => [Outer(c, -1, Anchored, Lighten), Outer(c, 1, Anchored)],
            19 => [Outer(c, 1, " sy=\"50000\"" + Anchored)],
            20 => [Outer(c, 1, " sy=\"-100000\"" + Anchored)],
            _ => throw new ArgumentOutOfRangeException(nameof(preset)),
        };
    }

    private static string Outer(Case c, int factor, string attributes, string lighten = "")
    {
        int distance = (c.Distance ?? 0) * Math.Abs(factor) * EmuPerPoint;
        int direction = ((c.Direction ?? 0) + (factor < 0 ? 180 : 0)) % 360 * 60_000;
        return string.Create(CultureInfo.InvariantCulture, $"<a:outerShdw dist=\"{distance}\" dir=\"{direction}\"{attributes} rotWithShape=\"0\">{Color(c, lighten)}</a:outerShdw>");
    }

    private static string Color(Case c, string extra)
    {
        return $"<a:{c.ColorElement} val=\"{c.ColorValue}\">{c.ColorTransforms}{extra}</a:{c.ColorElement}>";
    }

    // Positions and sizes in points, directions in degrees.
    private sealed record Case(
        string Name,
        int X,
        int Y,
        int Width,
        int Height,
        int? Distance,
        int? Direction,
        string ColorElement,
        string ColorValue,
        string ColorTransforms,
        string Attributes = "",
        string Line = NoLine);
}
