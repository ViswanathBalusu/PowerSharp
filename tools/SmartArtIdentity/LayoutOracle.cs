#!/usr/bin/env dotnet
// LayoutOracle: records where PowerPoint puts the shapes of the built-in SmartArt layouts, and compares the layouts of PowerSharp with it (T18.12.01,
// T18.12.04, T18.13.03, TR-SMA-005).
//
//   dotnet run tools/SmartArtIdentity/LayoutOracle.cs -- write --base <deck> --out <dir> [--library <dir>] [--oracle <dir>] [--layouts <names>]
//   dotnet run tools/SmartArtIdentity/LayoutOracle.cs -- vary --in <dir> [--library <dir>] [--oracle <dir>] [--layouts <names>]
//   dotnet run tools/SmartArtIdentity/LayoutOracle.cs -- read --in <dir> [--check] [--oracle <dir>] [--layouts <names>]
//
// The cases (nodes, frame, direction, branch style) are in corpus/smartart/oracle/*/<layout>.json; README.md there has the form.
//   1. write makes cases.pptx, with one slide for each case. The files have no layout definition, so PowerPoint uses its own. With --library
//      (src/PowerSharp/SmartArt/Library) they hold the definitions of PowerSharp under another identifier, so that PowerPoint lays ours out.
//   2. Save-Decks.ps1 lets PowerPoint lay "cases" out.
//   3. vary makes variants.pptx from the saved deck: it writes the direction and the branch style of the cases that have one into the presentation points that
//      PowerPoint made, and leaves the drawing out. Save-Decks.ps1 saves "variants".
//   4. read takes the shapes from the two drawings and writes them into the oracle files. --check compares instead: positions and sizes within 2 EMU,
//      everything else exactly. It proves with the decks of --library that ours give the same result.
//
// Exit codes: 0 success, 1 a case differs, 2 usage error.
#:include ProbeDeck.cs
#:include DrawnDeck.cs
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

const int Tolerance = 2;
string[] saved = ["cases-out.pptx", "variants-out.pptx"];
var json = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
Dictionary<string, string> options = [];
for (int i = 1; i < args.Length; i++)
{
    options[args[i]] = args[i] == "--check" ? string.Empty : i + 1 < args.Length ? args[++i] : string.Empty;
}

string oracle = options.GetValueOrDefault("--oracle", Path.Combine("corpus", "smartart", "oracle"));
string? library = options.GetValueOrDefault("--library");
string[]? only = options.GetValueOrDefault("--layouts")?.Split(',');
if (!Directory.Exists(oracle))
{
    Console.Error.WriteLine("There is no directory " + oracle);
    return 2;
}

(string Path, JsonObject Content)[] layouts = [.. Directory.GetFiles(oracle, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
    .Where(path => only is null || only.Contains(Path.GetFileNameWithoutExtension(path))).Select(static path => (path, JsonNode.Parse(File.ReadAllText(path))!.AsObject()))];
switch (args.FirstOrDefault())
{
    case "write" when options.ContainsKey("--base") && options.ContainsKey("--out"):
        File.Copy(options["--base"], Path.Combine(options["--out"], "base.pptx"), overwrite: true);
        ProbeDeck.Write(options["--base"], Path.Combine(options["--out"], "cases.pptx"), [.. Cases().Select(entry => new ProbeSlide(
            entry.Key,
            ProbeDeck.Data([.. entry.Case["nodes"]!.AsArray().Select(Node)], Identifier(entry.Layout), ProbeDeck.QuickStyles + "simple1", ProbeDeck.ColorStyles + "accent1_2"),
            Definition(entry.Layout),
            null,
            null,
            Numbers(entry.Case["frame"]!)))]);
        return 0;
    case "vary" when options.ContainsKey("--in"):
        Vary(options["--in"]);
        return 0;
    case "read" when options.ContainsKey("--in"):
        return Read(options["--in"], options.ContainsKey("--check"));
    default:
        Console.Error.WriteLine("usage: LayoutOracle write --base <deck> --out <dir> | vary --in <dir> | read --in <dir> [--check]; options --library, --oracle, --layouts");
        return 2;
}

void Vary(string directory)
{
    var cases = Cases().ToDictionary(static entry => entry.Key, static entry => (entry.Layout, entry.Case), StringComparer.Ordinal);
    var slides = new List<ProbeSlide>();
    foreach (DrawnSlide slide in DrawnDeck.Read(Path.Combine(directory, "cases-out.pptx")))
    {
        (JsonObject layout, JsonObject test) = cases[slide.Name];
        bool reversed = (bool?)test["reversed"] ?? false;
        var branch = test["branch"] as JsonObject;
        if (!reversed && branch is null)
        {
            continue;
        }

        XElement model = slide.Data.Root!;
        model.Element(DrawnDeck.Dgm + "extLst")?.Remove();
        XElement[] properties = [.. model.Descendants(DrawnDeck.Dgm + "prSet")];
        if (reversed)
        {
            // A layout without the variable, such as the vertical list, has no direction.
            properties.Elements(DrawnDeck.Dgm + "presLayoutVars").Elements(DrawnDeck.Dgm + "dir").FirstOrDefault()?.SetAttributeValue("val", "rev");
        }

        if (branch is not null)
        {
            string node = string.Create(CultureInfo.InvariantCulture, $"{{00000001-0000-4000-8000-{(int)branch["node"]!:X12}}}");
            XElement[] variables = [.. properties.Where(set => string.Equals((string?)set.Attribute("presAssocID"), node, StringComparison.OrdinalIgnoreCase)).Elements(DrawnDeck.Dgm + "presLayoutVars").Elements(DrawnDeck.Dgm + "hierBranch")];
            (variables.Length > 0 ? variables[0] : throw new InvalidDataException(slide.Name + ": no branch style")).SetAttributeValue("val", (string)branch["style"]!);
        }

        slides.Add(new ProbeSlide(slide.Name, slide.Data.ToString(SaveOptions.DisableFormatting), Definition(layout), null, null, Numbers(test["frame"]!)));
    }

    // write left the base there.
    ProbeDeck.Write(Path.Combine(directory, "base.pptx"), Path.Combine(directory, "variants.pptx"), slides);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{slides.Count} variants"));
}

int Read(string directory, bool check)
{
    var drawn = new Dictionary<string, JsonArray>(StringComparer.Ordinal);
    foreach (string deck in saved.Select(name => Path.Combine(directory, name)).Where(File.Exists))
    {
        foreach (DrawnSlide slide in DrawnDeck.Read(deck))
        {
            drawn[slide.Name] = new JsonArray([.. slide.Shapes.Select(static shape => (JsonNode)Describe(shape))]);
        }
    }

    int equal = 0;
    int count = 0;
    foreach ((string key, _, JsonObject test) in Cases().Where(entry => drawn.ContainsKey(entry.Key)))
    {
        count++;
        if (!check)
        {
            test["shapes"] = drawn[key];
            continue;
        }

        string difference = Compare(test["shapes"]!.AsArray(), drawn[key]);
        equal += difference.Length == 0 ? 1 : 0;
        if (difference.Length > 0)
        {
            Console.WriteLine(key + ": " + difference);
        }
    }

    if (check)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{equal} of {count} cases equal"));
        return equal == count ? 0 : 1;
    }

    foreach ((string path, JsonObject content) in layouts)
    {
        // One line for each shape.
        string head = string.Concat(content.Where(static member => member.Key != "cases").Select(member => $"  {JsonSerializer.Serialize(member.Key)}: {member.Value!.ToJsonString(json)},\n"));
        string cases = string.Join(",\n", content["cases"]!.AsArray().Select(test => "    {" + string.Join(", ", test!.AsObject().Where(static member => member.Key != "shapes").Select(member => $"\"{member.Key}\": {member.Value!.ToJsonString(json)}"))
            + ", \"shapes\": [\n      " + string.Join(",\n      ", test["shapes"]!.AsArray().Select(shape => shape!.ToJsonString(json))) + "\n    ]}"));
        File.WriteAllText(path, "{\n" + head + "  \"cases\": [\n" + cases + "\n  ]\n}\n");
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{count} cases"));
    return 0;
}

IEnumerable<(string Key, JsonObject Layout, JsonObject Case)> Cases()
{
    return layouts.SelectMany(static layout => layout.Content["cases"]!.AsArray().Select(test => ((string)layout.Content["layout"]! + "~" + (string)test!["name"]!, layout.Content, test!.AsObject())));
}

string Identifier(JsonObject layout)
{
    return library is null ? (string)layout["uniqueId"]! : "urn:powersharp:check/" + (string)layout["layout"]!;
}

string? Definition(JsonObject layout)
{
    return library is null ? null : File.ReadAllText(Path.Combine(library, "Layouts", (string)layout["layout"]! + ".xml")).Replace($"uniqueId=\"{(string)layout["uniqueId"]!}\"", $"uniqueId=\"{Identifier(layout)}\"", StringComparison.Ordinal);
}

static ProbeNode Node(JsonNode? node)
{
    return node is JsonObject parent ? new ProbeNode((string)parent["text"]!, [.. parent["nodes"]?.AsArray().Select(Node) ?? []], (bool?)parent["assistant"] ?? false) : new ProbeNode((string)node!, []);
}

static int[] Numbers(JsonNode node)
{
    return [.. node.AsArray().Select(static value => (int)value!)];
}

static JsonObject Describe(DrawnShape shape)
{
    XNamespace a = DrawnDeck.A;
    XElement properties = shape.Shape.Element(DrawnDeck.Dsp + "spPr")!;
    XElement? geometry = properties.Element(a + "prstGeom");
    XElement? text = shape.Shape.Element(DrawnDeck.Dsp + "txBody");
    var result = new JsonObject
    {
        ["label"] = shape.Label,
        ["geometry"] = (string?)geometry?.Attribute("prst") ?? "custom",
        ["adjust"] = new JsonArray([.. (geometry?.Descendants(a + "gd") ?? []).Select(static guide => (JsonNode?)(string?)guide.Attribute("fmla"))]),
    };
    if (properties.Element(a + "custGeom") is { } custom)
    {
        // The way of a connector: M moves, L draws; the points are x,y in EMU from the corner of the box.
        result["path"] = string.Join(' ', custom.Descendants(a + "path").Elements().Select(static step => step.Name.LocalName[..1].ToUpperInvariant() + string.Join(' ', step.Elements(DrawnDeck.A + "pt").Select(static point => (string)point.Attribute("x")! + "," + (string)point.Attribute("y")!))));
    }

    AddBox(result, "box", "rotation", properties.Element(a + "xfrm"));
    AddBox(result, "textBox", "textRotation", shape.Shape.Element(DrawnDeck.Dsp + "txXfrm"));
    if (text is not null)
    {
        result["body"] = Attributes(text.Element(a + "bodyPr")!);
        result["paragraphs"] = new JsonArray([.. text.Elements(a + "p").Select(paragraph => (JsonNode)new JsonObject
        {
            ["text"] = string.Concat(paragraph.Descendants(a + "t").Select(static run => run.Value)),
            ["size"] = (int?)paragraph.Elements().Where(static element => element.Name.LocalName is "r" or "endParaRPr").Select(static element => element.Name.LocalName == "r" ? element.Element(DrawnDeck.A + "rPr") : element).FirstOrDefault()?.Attribute("sz"),
            ["properties"] = paragraph.Element(a + "pPr") is { } format ? Attributes(format) : null,
            ["spacing"] = paragraph.Element(a + "pPr") is { } spaced ? string.Join(' ', spaced.Elements().Where(static element => element.Name.LocalName is "lnSpc" or "spcBef" or "spcAft").Select(static element => $"{element.Name.LocalName}={(string?)element.Elements().First().Attribute("val")}")) : null,
            ["bullet"] = paragraph.Element(a + "pPr")?.Elements().FirstOrDefault(static element => element.Name.LocalName is "buNone" or "buChar") is { } bullet ? (string?)bullet.Attribute("char") ?? "none" : null,
        })]);
    }

    return result;
}

static void AddBox(JsonObject target, string name, string rotationName, XElement? transform)
{
    if (transform is null)
    {
        return;
    }

    XElement offset = transform.Element(DrawnDeck.A + "off")!;
    XElement extent = transform.Element(DrawnDeck.A + "ext")!;
    target[name] = new JsonArray((int)offset.Attribute("x")!, (int)offset.Attribute("y")!, (int)extent.Attribute("cx")!, (int)extent.Attribute("cy")!);
    target[rotationName] = (int?)transform.Attribute("rot") ?? 0;
    if ((string?)transform.Attribute("flipH") is { } horizontal)
    {
        target["flipHorizontal"] = horizontal == "1";
    }

    if ((string?)transform.Attribute("flipV") is { } vertical)
    {
        target["flipVertical"] = vertical == "1";
    }
}

static JsonObject Attributes(XElement element)
{
    return new JsonObject(element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => KeyValuePair.Create(attribute.Name.LocalName, (JsonNode?)attribute.Value)));
}

static string Compare(JsonArray expected, JsonArray actual)
{
    if (expected.Count != actual.Count)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{expected.Count} shapes, but {actual.Count} drawn");
    }

    JsonNode[] left = [.. expected.OrderBy(Key, StringComparer.Ordinal).Select(static shape => shape!)];
    JsonNode[] right = [.. actual.OrderBy(Key, StringComparer.Ordinal).Select(static shape => shape!)];
    for (int i = 0; i < left.Length; i++)
    {
        foreach ((string name, JsonNode? value) in left[i].AsObject())
        {
            JsonNode? other = right[i][name];
            bool same = name switch
            {
                "box" or "textBox" => other is not null && Near(Numbers(value!), Numbers(other)),
                "path" => other is not null && Commands((string)value!) == Commands((string)other!) && Near(Points((string)value!), Points((string)other!)),
                _ => JsonNode.DeepEquals(value, other),
            };
            if (!same)
            {
                return $"{name} of {left[i]["label"]}: {value?.ToJsonString()} but {other?.ToJsonString()} drawn";
            }
        }
    }

    return string.Join(' ', expected.Select(Key)) == string.Join(' ', actual.Select(Key)) ? string.Empty : "the shapes are the same but in another order";

    static bool Near(int[] first, int[] second)
    {
        return first.Length == second.Length && first.Zip(second).All(static pair => Math.Abs(pair.First - pair.Second) <= Tolerance);
    }

    static string Commands(string path)
    {
        return string.Concat(path.Where(static character => char.IsAsciiLetter(character)));
    }

    static int[] Points(string path)
    {
        return [.. path.Split(['M', 'L', 'A', 'C', 'Q', ' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(static number => int.Parse(number, CultureInfo.InvariantCulture))];
    }

    // Rounded to 100 EMU: the text and the geometry tell most shapes apart, the position the rest.
    static string Key(JsonNode? shape)
    {
        int[] box = Numbers(shape!["box"]!);
        return string.Create(CultureInfo.InvariantCulture, $"{(string)shape["geometry"]!}|{shape["paragraphs"]?.AsArray().FirstOrDefault()?["text"]}|{(box[0] + 50) / 100:D8}|{(box[1] + 50) / 100:D8}");
    }
}
