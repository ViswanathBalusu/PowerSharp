#!/usr/bin/env dotnet
// ColorObservations: records what PowerPoint draws for the built-in SmartArt color styles and quick styles (T18.11.04, T18.11.05, FR-SMA-098, FR-SMA-099).
//
//   dotnet run tools/SmartArtIdentity/ColorObservations.cs -- write --base <deck> --out <dir> [--library <dir>]
//   dotnet run tools/SmartArtIdentity/ColorObservations.cs -- read --in <dir> [--observations <dir>] [--check]
//
// write makes colors-1, colors-2 and quickstyles.pptx: for every style a diagram of our own layout whose shapes carry each of the 49 style labels, for 1, 2, 3,
// 4 and 7 nodes. The files name the style and have no definition of it, so PowerPoint uses its own. With --library (src/PowerSharp/SmartArt/Library) they hold
// the definitions of PowerSharp under another identifier, so that PowerPoint draws ours. The base is a deck with one blank slide that PowerPoint made.
// Save-Decks.ps1 lets PowerPoint draw them. read then takes the colors, theme references and 3D settings from the drawings alone and writes colors.json and
// quickstyles.json to --observations (corpus/smartart/observations); it keeps the "text" member of colors.json, which README.md there explains. --check only
// compares, which with the decks of --library proves that ours look the same.
//
// Exit codes: 0 success, 1 the observations differ, 2 usage error.
#:include ProbeDeck.cs
#:include DrawnDeck.cs
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const string Probe = "urn:powersharp:probe/labels";
int[] counts = [1, 2, 3, 4, 7];
string[] labels =
[
    "node0", "node1", "node2", "node3", "node4", "asst0", "asst1", "asst2", "asst3", "asst4", "lnNode1", "vennNode1", "alignNode1", "fgImgPlace1", "alignImgPlace1", "bgImgPlace1", "sibTrans2D1", "fgSibTrans2D1",
    "bgSibTrans2D1", "sibTrans1D1", "parChTrans1D1", "parChTrans1D2", "parChTrans1D3", "parChTrans1D4", "parChTrans2D1", "parChTrans2D2", "parChTrans2D3", "parChTrans2D4", "fgAcc0", "fgAcc1", "fgAcc2", "fgAcc3",
    "fgAcc4", "conFgAcc1", "alignAcc1", "trAlignAcc1", "bgAcc1", "solidFgAcc1", "solidAlignAcc1", "solidBgAcc1", "fgAccFollowNode1", "alignAccFollowNode1", "bgAccFollowNode1", "callout", "bgShp", "dkBgShp",
    "trBgShp", "fgShp", "revTx",
];
string[] colorStyles = ["accent0_1", "accent0_2", "accent0_3", "colorful1", "colorful2", "colorful3", "colorful4", "colorful5", .. Enumerable.Range(1, 30).Select(static i => string.Create(CultureInfo.InvariantCulture, $"accent{((i - 1) / 5) + 1}_{((i - 1) % 5) + 1}"))];

// 3d8 is not here: PowerPoint 16.0 build 20625 does not know it and draws simple1.
string[] quickStyles = ["simple1", "simple2", "simple3", "simple4", "simple5", "3d1", "3d2", "3d3", "3d4", "3d5", "3d6", "3d7", "3d9"];
Dictionary<string, string> options = [];
for (int i = 1; i < args.Length; i++)
{
    options[args[i]] = args[i] == "--check" ? string.Empty : i + 1 < args.Length ? args[++i] : string.Empty;
}

switch (args.FirstOrDefault())
{
    case "write" when options.ContainsKey("--base") && options.ContainsKey("--out"):
        Write(options["--base"], options["--out"], options.GetValueOrDefault("--library"));
        return 0;
    case "read" when options.ContainsKey("--in"):
        return Read(options["--in"], options.GetValueOrDefault("--observations", Path.Combine("corpus", "smartart", "observations")), options.ContainsKey("--check"));
    default:
        Console.Error.WriteLine("usage: ColorObservations write --base <deck> --out <dir> [--library <dir>] | read --in <dir> [--observations <dir>] [--check]");
        return 2;
}

void Write(string baseDeck, string directory, string? library)
{
    Dictionary<string, string> colors = Load(library, "Colors", ProbeDeck.ColorStyles);
    Dictionary<string, string> styles = Load(library, "QuickStyles", ProbeDeck.QuickStyles);
    string layout = Definition("layoutDef", Probe, "<dgm:catLst/><dgm:layoutNode name=\"probe\"><dgm:alg type=\"lin\"/><dgm:shape/><dgm:presOf/><dgm:constrLst/><dgm:ruleLst/><dgm:forEach axis=\"ch\" ptType=\"node\">"
        + string.Concat(labels.Select(static label => $"<dgm:layoutNode name=\"s_{label}\" styleLbl=\"{label}\"><dgm:alg type=\"tx\"/><dgm:shape type=\"rect\"><dgm:adjLst/></dgm:shape><dgm:presOf axis=\"self\"/><dgm:constrLst><dgm:constr type=\"primFontSz\" val=\"10\"/></dgm:constrLst><dgm:ruleLst/></dgm:layoutNode>"))
        + "</dgm:forEach></dgm:layoutNode>");

    // A quick style whose every label draws a fill and a line, so that all colors show.
    const string scene = "<dgm:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></dgm:scene3d>";
    const string black = "<a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/>";
    string show = Definition("styleDef", "urn:powersharp:probe/show", "<dgm:catLst/>" + scene
        + string.Concat(labels.Select(static label => $"<dgm:styleLbl name=\"{label}\">{scene}<dgm:sp3d/><dgm:txPr/><dgm:style><a:lnRef idx=\"1\">{black}</a:lnRef><a:fillRef idx=\"1\">{black}</a:fillRef><a:effectRef idx=\"0\">{black}</a:effectRef><a:fontRef idx=\"minor\"/></dgm:style></dgm:styleLbl>")));
    for (int part = 0; part < 2; part++)
    {
        ProbeDeck.Write(baseDeck, Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"colors-{part + 1}.pptx")), [.. colorStyles.Skip(19 * part).Take(19).SelectMany(name => counts.Select(count =>
            new ProbeSlide(string.Create(CultureInfo.InvariantCulture, $"{name}~{count}"), ProbeDeck.Data(Nodes(count), Probe, "urn:powersharp:probe/show", Identifier(library, name, ProbeDeck.ColorStyles)), layout, show, colors.GetValueOrDefault(name), ProbeDeck.StandardFrame)))]);
    }

    ProbeDeck.Write(baseDeck, Path.Combine(directory, "quickstyles.pptx"), [.. quickStyles.Select(name =>
        new ProbeSlide(name + "~2", ProbeDeck.Data(Nodes(2), Probe, Identifier(library, name, ProbeDeck.QuickStyles), ProbeDeck.ColorStyles + "accent1_2"), layout, styles.GetValueOrDefault(name), null, ProbeDeck.StandardFrame))]);
}

int Read(string directory, string observations, bool check)
{
    var styles = new Dictionary<string, Dictionary<string, (Dictionary<int, string?[]> Fill, Dictionary<int, string?[]> Line)>>(StringComparer.Ordinal);
    foreach (DrawnSlide slide in DrawnDeck.Read(Path.Combine(directory, "colors-1-out.pptx")).Concat(DrawnDeck.Read(Path.Combine(directory, "colors-2-out.pptx"))))
    {
        string[] name = slide.Name.Split('~');
        int count = int.Parse(name[1], CultureInfo.InvariantCulture);
        Dictionary<string, (Dictionary<int, string?[]> Fill, Dictionary<int, string?[]> Line)> style = styles.TryGetValue(name[0], out Dictionary<string, (Dictionary<int, string?[]>, Dictionary<int, string?[]>)>? known) ? known : styles[name[0]] = new(StringComparer.Ordinal);
        foreach (DrawnShape shape in slide.Shapes)
        {
            (Dictionary<int, string?[]> fill, Dictionary<int, string?[]> line) = style.TryGetValue(shape.Label, out (Dictionary<int, string?[]>, Dictionary<int, string?[]>) lists) ? lists : style[shape.Label] = ([], []);
            XElement properties = shape.Shape.Element(DrawnDeck.Dsp + "spPr")!;
            (fill.TryGetValue(count, out string?[]? fills) ? fills : fill[count] = new string?[count])[shape.Index] = DrawnDeck.Color(properties);
            (line.TryGetValue(count, out string?[]? lines) ? lines : line[count] = new string?[count])[shape.Index] = DrawnDeck.Color(properties.Element(DrawnDeck.A + "ln"));
        }
    }

    string colorsFile = Path.Combine(observations, "colors.json");
    string styleFile = Path.Combine(observations, "quickstyles.json");
    JsonNode? text = File.Exists(colorsFile) ? JsonNode.Parse(File.ReadAllText(colorsFile))!["text"]?.DeepClone() : null;
    var colorRows = new JsonObject();
    foreach (string name in colorStyles)
    {
        colorRows[name] = new JsonObject(labels.Select(label => KeyValuePair.Create(label, (JsonNode?)new JsonObject { ["fill"] = Shorten(styles[name][label].Fill), ["line"] = Shorten(styles[name][label].Line) })));
    }

    var styleRows = new JsonObject();
    foreach (DrawnSlide slide in DrawnDeck.Read(Path.Combine(directory, "quickstyles-out.pptx")))
    {
        var row = new JsonObject();
        foreach (DrawnShape shape in slide.Shapes.Where(static shape => shape.Index == 0))
        {
            XElement properties = shape.Shape.Element(DrawnDeck.Dsp + "spPr")!;
            XElement style = shape.Shape.Element(DrawnDeck.Dsp + "style")!;
            XElement font = style.Element(DrawnDeck.A + "fontRef")!;
            XElement? body = shape.Shape.Element(DrawnDeck.Dsp + "txBody")?.Element(DrawnDeck.A + "bodyPr");
            row[shape.Label] = new JsonObject
            {
                ["line"] = (int)style.Element(DrawnDeck.A + "lnRef")!.Attribute("idx")!,
                ["fill"] = (int)style.Element(DrawnDeck.A + "fillRef")!.Attribute("idx")!,
                ["effect"] = (int)style.Element(DrawnDeck.A + "effectRef")!.Attribute("idx")!,
                ["font"] = (string)font.Attribute("idx")! + (font.Elements().FirstOrDefault() is { } color ? " " + DrawnDeck.ColorValue(color) : string.Empty),
                ["scene3d"] = Compact(properties.Element(DrawnDeck.A + "scene3d")),
                ["sp3d"] = Compact(properties.Element(DrawnDeck.A + "sp3d")),
                ["text3d"] = Compact(body?.Element(DrawnDeck.A + "sp3d") ?? body?.Element(DrawnDeck.A + "flatTx")),
            };
        }

        styleRows[slide.Name.Split('~')[0]] = row;
    }

    // The offsets of a gradient depend on the theme that the deck has.
    var theme = new JsonObject();
    using (ZipArchive zip = ZipFile.OpenRead(Path.Combine(directory, "colors-1.pptx")))
    using (Stream stream = zip.GetEntry("ppt/theme/theme1.xml")!.Open())
    {
        foreach (XElement slot in XDocument.Load(stream).Descendants(DrawnDeck.A + "clrScheme").Single().Elements())
        {
            XElement value = slot.Elements().Single();
            theme[slot.Name.LocalName] = (string?)value.Attribute("lastClr") ?? (string?)value.Attribute("val");
        }
    }

    var head = new JsonObject { ["$comment"] = "Written by tools/SmartArtIdentity/ColorObservations.cs from what PowerPoint drew; README.md has the form. MIT license.", ["application"] = "PowerPoint 16.0 build 20625, English", ["date"] = "2026-12-22" };
    var colorsHead = (JsonObject)head.DeepClone();
    colorsHead["theme"] = theme;
    colorsHead["counts"] = new JsonArray([.. counts.Select(static count => (JsonNode)count)]);
    return Save(colorsFile, colorsHead, colorRows, text, check) & Save(styleFile, head, styleRows, null, check) ? 0 : 1;
}

// One line for each label.
static bool Save(string path, JsonObject head, JsonObject styles, JsonNode? text, bool check)
{
    var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    string content = "{\n" + string.Concat(head.Select(member => $"  \"{member.Key}\": {member.Value!.ToJsonString(options)},\n")) + "  \"styles\": {\n"
        + string.Join(",\n", styles.Select(style => $"    \"{style.Key}\": {{\n" + string.Join(",\n", style.Value!.AsObject().Select(label => $"      \"{label.Key}\": {label.Value!.ToJsonString(options)}")) + "\n    }")) + "\n  }"
        + (text is null ? string.Empty : ",\n  \"text\": {\n" + string.Join(",\n", text.AsObject().Select(style => $"    \"{style.Key}\": {style.Value!.ToJsonString(options)}")) + "\n  }") + "\n}\n";
    if (!check)
    {
        File.WriteAllText(path, content);
        Console.WriteLine("Wrote " + path);
        return true;
    }

    string[] expected = File.ReadAllText(path).ReplaceLineEndings("\n").Split('\n');
    string[] actual = content.Split('\n');
    int different = Enumerable.Range(0, Math.Max(expected.Length, actual.Length)).Count(i => expected.ElementAtOrDefault(i) != actual.ElementAtOrDefault(i));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}: {different} of {expected.Length} lines differ"));
    return different == 0;
}

// The single value when every shape has it, otherwise the values by number of nodes.
static JsonNode? Shorten(Dictionary<int, string?[]> values)
{
    string?[] all = [.. values.Values.SelectMany(static list => list).Distinct()];
    return all.Length == 1 ? all[0] : new JsonObject(values.OrderBy(static pair => pair.Key).Select(static pair => KeyValuePair.Create(pair.Key.ToString(CultureInfo.InvariantCulture), (JsonNode?)new JsonArray([.. pair.Value.Select(static value => (JsonNode?)value)]))));
}

static string? Compact(XElement? element)
{
    return element is null ? null : DrawnDeck.Compact(element);
}

static ProbeNode[] Nodes(int count)
{
    return [.. Enumerable.Range(0, count).Select(static i => new ProbeNode(((char)('A' + i)).ToString(), []))];
}

static string Identifier(string? library, string name, string prefix)
{
    return library is null ? prefix + name : "urn:powersharp:check/" + name;
}

static string Definition(string element, string uniqueId, string content)
{
    return $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<dgm:{element} {ProbeDeck.Namespaces} uniqueId=\"{uniqueId}\"><dgm:title val=\"\"/><dgm:desc val=\"\"/>{content}</dgm:{element}>";
}

// The definitions of the library by the last part of their identifier, under the identifier of a check.
static Dictionary<string, string> Load(string? library, string directory, string prefix)
{
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    foreach (string file in library is null ? [] : Directory.GetFiles(Path.Combine(library, directory), "*.xml"))
    {
        string text = File.ReadAllText(file);
        string name = Regex.Match(text, "uniqueId=\"" + Regex.Escape(prefix) + "([^\"]*)\"").Groups[1].Value;
        result[name] = text.Replace(prefix + name + "\"", "urn:powersharp:check/" + name + "\"", StringComparison.Ordinal);
    }

    return result;
}
