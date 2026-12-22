#!/usr/bin/env dotnet
// EngineObservations: lets PowerPoint repeat the observations of corpus/smartart/units and corpus/smartart/engine (T18.18.01, T18.18.04 to T18.19.06).
//
//   dotnet run tools/SmartArtIdentity/EngineObservations.cs -- write --base <deck> --out <dir> [--in <file>,...]
//   dotnet run tools/SmartArtIdentity/EngineObservations.cs -- vary --out <dir> [--in <file>,...]
//   dotnet run tools/SmartArtIdentity/EngineObservations.cs -- check --out <dir> [--in <file>,...]
//
// The files are named from corpus/smartart, such as units/placement; without --in all of them are used.
//   1. write makes a deck for each file, such as units-placement.pptx, with a slide for each case. <deck> has one blank slide.
//   2. Save-Decks.ps1 lets PowerPoint lay the decks out: units-placement-out.pptx.
//   3. vary makes a deck such as units-placement-custom.pptx from a saved deck whose cases have custom placements: it writes them into the presentation points
//      that PowerPoint made. Save-Decks.ps1 saves it as units-placement-custom-out.pptx.
//   4. check compares the drawings with the files: geometries, places within 2 EMU and rotations.
//
// Exit codes: 0 success, 1 a case differs, 2 usage error.
#:include ProbeDeck.cs
#:include DrawnDeck.cs
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

const string Start = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n";
const string Black = "<a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/>";
const string Sample = "<ptLst><pt modelId=\"0\" type=\"doc\"/><pt modelId=\"1\"><prSet phldr=\"1\"/></pt></ptLst><cxnLst><cxn modelId=\"2\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/></cxnLst><bg/><whole/>";
const string Scene = "<dgm:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></dgm:scene3d>";
const string Style = "urn:powersharp:style/plain";
const string Colors = "urn:powersharp:colors/one";
string root = Path.Combine("corpus", "smartart");
Dictionary<string, string> options = [];
for (int i = 1; i + 1 < args.Length; i += 2)
{
    options[args[i]] = args[i + 1];
}

if (args.Length == 0 || !options.TryGetValue("--out", out string? directory) || !Directory.Exists(root))
{
    Console.Error.WriteLine("usage: EngineObservations write --base <deck> --out <dir> | vary --out <dir> | check --out <dir>; option --in <file>,...; run it in the root of the repository");
    return 2;
}

string[] files = options.TryGetValue("--in", out string? names) ? names.Split(',')
    : [.. ((string[])["engine", "units"]).SelectMany(folder => Directory.GetFiles(Path.Combine(root, folder), "*.json").Order(StringComparer.Ordinal).Select(file => folder + "/" + Path.GetFileNameWithoutExtension(file)))];
int different = 0;
foreach (string file in files)
{
    string deck = Path.Combine(directory, file.Replace('/', '-'));
    using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, file + ".json")));
    JsonElement[] cases = [.. document.RootElement.GetProperty("cases").EnumerateArray()];
    switch (args[0])
    {
        case "write" when options.TryGetValue("--base", out string? template):
            File.Copy(template, Path.Combine(directory, "base.pptx"), overwrite: true);
            ProbeDeck.Write(template, deck + ".pptx", [.. cases.Select(static test => Slide(test, ProbeDeck.Data([.. test.GetProperty("nodes").EnumerateArray().Select(Node)], Identifier(test), Style, Colors)))]);
            break;
        case "vary":
            if (cases.Any(static test => test.TryGetProperty("custom", out _)))
            {
                var data = DrawnDeck.Read(deck + "-out.pptx").ToDictionary(static slide => slide.Name, static slide => slide.Data, StringComparer.Ordinal);
                ProbeDeck.Write(Path.Combine(directory, "base.pptx"), deck + "-custom.pptx", [.. cases.Select(test => Slide(test, Customize(data[Name(test)], test)))]);
            }

            break;
        case "check":
            string saved = File.Exists(deck + "-custom-out.pptx") ? deck + "-custom-out.pptx" : deck + "-out.pptx";
            var drawn = DrawnDeck.Read(saved).ToDictionary(static slide => slide.Name, static slide => slide.Shapes, StringComparer.Ordinal);
            string[] wrong = [.. cases.Where(test => !Equal(test, drawn[Name(test)])).Select(Name)];
            different += wrong.Length;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{file}: {cases.Length - wrong.Length} of {cases.Length} cases equal {string.Join(' ', wrong)}"));
            break;
        default:
            Console.Error.WriteLine("Unknown command, or --base is missing");
            return 2;
    }
}

return different == 0 ? 0 : 1;

static string Name(JsonElement test)
{
    return test.GetProperty("name").GetString()!;
}

static string Identifier(JsonElement test)
{
    return "urn:powersharp:layout/" + Name(test);
}

static ProbeSlide Slide(JsonElement test, string data)
{
    string layout = $"{Start}<layoutDef xmlns=\"{DrawnDeck.Dgm}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" uniqueId=\"{Identifier(test)}\"><title val=\"\"/><desc val=\"\"/><catLst><cat type=\"list\" pri=\"1\"/></catLst>"
        + $"<sampData><dataModel>{Sample}</dataModel></sampData><styleData><dataModel>{Sample}</dataModel></styleData><clrData><dataModel>{Sample}</dataModel></clrData>{test.GetProperty("layout").GetString()}</layoutDef>";
    string style = $"{Start}<dgm:styleDef {ProbeDeck.Namespaces} uniqueId=\"{Style}\"><dgm:title val=\"\"/><dgm:desc val=\"\"/><dgm:catLst><dgm:cat type=\"simple\" pri=\"1\"/></dgm:catLst>{Scene}<dgm:styleLbl name=\"node1\">{Scene}<dgm:sp3d/><dgm:txPr/>"
        + $"<dgm:style><a:lnRef idx=\"2\">{Black}</a:lnRef><a:fillRef idx=\"1\">{Black}</a:fillRef><a:effectRef idx=\"0\">{Black}</a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></dgm:style></dgm:styleLbl></dgm:styleDef>";
    string colors = $"{Start}<dgm:colorsDef {ProbeDeck.Namespaces} uniqueId=\"{Colors}\"><dgm:title val=\"\"/><dgm:desc val=\"\"/><dgm:catLst><dgm:cat type=\"accent1\" pri=\"1\"/></dgm:catLst><dgm:styleLbl name=\"node1\"><dgm:fillClrLst meth=\"repeat\"><a:schemeClr val=\"accent1\"/></dgm:fillClrLst>"
        + "<dgm:linClrLst meth=\"repeat\"><a:schemeClr val=\"lt1\"/></dgm:linClrLst><dgm:effectClrLst/><dgm:txLinClrLst/><dgm:txFillClrLst/><dgm:txEffectClrLst/></dgm:styleLbl></dgm:colorsDef>";
    int[] size = [.. test.GetProperty("size").EnumerateArray().Select(static value => value.GetInt32())];
    return new ProbeSlide(Name(test), data, layout, style, colors, [1524000, 1397000, size[0], size[1]]);
}

static ProbeNode Node(JsonElement node)
{
    return node.ValueKind == JsonValueKind.String
        ? new ProbeNode(node.GetString()!, [])
        : new ProbeNode(
            node.GetProperty("text").GetString()!,
            node.TryGetProperty("nodes", out JsonElement children) ? [.. children.EnumerateArray().Select(Node)] : [],
            node.TryGetProperty("assistant", out JsonElement assistant) && assistant.GetBoolean(),
            node.TryGetProperty("font", out JsonElement font) ? font.GetString() : null,
            node.TryGetProperty("size", out JsonElement size) ? size.GetDouble() : null,
            node.TryGetProperty("rightToLeft", out JsonElement direction) && direction.GetBoolean());
}

static string Customize(XDocument data, JsonElement test)
{
    data.Root!.Element(DrawnDeck.Dgm + "extLst")?.Remove();
    if (test.TryGetProperty("custom", out JsonElement edits))
    {
        foreach (JsonElement edit in edits.EnumerateArray())
        {
            XElement point = data.Descendants(DrawnDeck.Dgm + "prSet").Where(set => (string?)set.Attribute("presName") == edit.GetProperty("item").GetString()).ElementAt(edit.GetProperty("index").GetInt32());
            foreach (JsonProperty value in edit.EnumerateObject().Where(static value => value.Name.StartsWith("cust", StringComparison.Ordinal)))
            {
                point.SetAttributeValue(value.Name, value.Value.GetString());
            }
        }
    }

    return data.ToString(SaveOptions.DisableFormatting);
}

static bool Equal(JsonElement test, IReadOnlyList<DrawnShape> drawn)
{
    JsonElement[] expected = [.. test.GetProperty("shapes").EnumerateArray()];
    if (expected.Length != drawn.Count)
    {
        return false;
    }

    for (int i = 0; i < expected.Length; i++)
    {
        XElement properties = drawn[i].Shape.Element(DrawnDeck.Dsp + "spPr")!;
        XElement transform = properties.Element(DrawnDeck.A + "xfrm")!;
        long[] box = [Number(transform, "off", "x"), Number(transform, "off", "y"), Number(transform, "ext", "cx"), Number(transform, "ext", "cy")];
        double rotation = ((double?)transform.Attribute("rot") ?? 0) / 60000;
        if (expected[i].GetProperty("geometry").GetString() != (string?)properties.Element(DrawnDeck.A + "prstGeom")?.Attribute("prst")
            || expected[i].GetProperty("box").EnumerateArray().Zip(box).Any(static pair => Math.Abs(pair.First.GetInt64() - pair.Second) > 2)
            || Math.Abs((expected[i].TryGetProperty("rotation", out JsonElement turn) ? turn.GetDouble() : 0) - rotation) > 0.001)
        {
            return false;
        }
    }

    return true;

    static long Number(XElement transform, string element, string attribute)
    {
        return (long)transform.Element(DrawnDeck.A + element)!.Attribute(attribute)!;
    }
}