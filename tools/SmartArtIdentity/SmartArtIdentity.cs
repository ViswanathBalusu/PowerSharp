#!/usr/bin/env dotnet
// SmartArtIdentity: compiles the identity table of the built-in SmartArt layouts (T18.11.02, FR-SMA-092, spec 18 section 3.8).
//
//   dotnet run tools/SmartArtIdentity/SmartArtIdentity.cs -- probe --base <deck> --candidates <text file> --out <deck>
//   dotnet run tools/SmartArtIdentity/SmartArtIdentity.cs -- compile [--check] [--root <dir>]
//
// probe writes a deck with one diagram for each candidate identifier (one per line, the part after urn:microsoft.com/office/officeart/), without definition
// parts. Read-Identity.ps1 then reads what PowerPoint makes of them. The base is a deck with one blank slide that PowerPoint made.
// compile reads corpus/smartart/identity/observations.json and writes src/PowerSharp/SmartArt/Library/layouts.json. It keeps the definition, status and
// textCapacity of the entries that the table has already. --check only compares.
//
// Exit codes: 0 success, 1 the table is out of date or the observations are incomplete, 2 usage error.
#:include ProbeDeck.cs
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

// The 1.0 subset of spec 18 section 3.8. Everything else is P2.
string[] p0 = ["BasicBlockList", "VerticalBulletList", "BasicProcess", "BasicChevronProcess", "BasicCycle", "OrganizationChart", "Hierarchy", "BasicVenn", "BasicPyramid", "BasicMatrix"];
string[] p1 =
[
    "HorizontalBulletList", "StackedList", "VerticalBoxList", "LinedList", "TableList", "AccentProcess", "ContinuousBlockProcess", "StepUpProcess", "BasicBendingProcess", "VerticalProcess", "BasicTimeline",
    "TextCycle", "BasicRadial", "NameAndTitleOrganizationChart", "HorizontalHierarchy", "HierarchyList", "LinearVenn", "BasicTarget", "TitledMatrix", "InvertedPyramid", "PictureCaptionList", "CaptionedPictures",
];
Dictionary<string, string> options = [];
for (int i = 1; i < args.Length; i++)
{
    options[args[i]] = args[i] == "--check" ? string.Empty : i + 1 < args.Length ? args[++i] : string.Empty;
}

switch (args.FirstOrDefault())
{
    case "probe" when options.ContainsKey("--base") && options.ContainsKey("--candidates") && options.ContainsKey("--out"):
        ProbeNode[] nodes = [new("Alpha", []), new("Beta", []), new("Gamma", [])];
        ProbeDeck.Write(options["--base"], options["--out"], [.. File.ReadLines(options["--candidates"]).Where(static line => line.Length > 0).Select(id =>
            new ProbeSlide(id, ProbeDeck.Data(nodes, ProbeDeck.Layouts + id, ProbeDeck.QuickStyles + "simple1", ProbeDeck.ColorStyles + "accent1_2"), null, null, null, ProbeDeck.StandardFrame))]);
        return 0;
    case "compile":
        return Compile(options.GetValueOrDefault("--root", Directory.GetCurrentDirectory()), options.ContainsKey("--check"));
    default:
        Console.Error.WriteLine("usage: SmartArtIdentity probe --base <deck> --candidates <file> --out <deck> | compile [--check] [--root <dir>]");
        return 2;
}

int Compile(string root, bool check)
{
    string source = Path.Combine(root, "corpus", "smartart", "identity", "observations.json");
    string target = Path.Combine(root, "src", "PowerSharp", "SmartArt", "Library", "layouts.json");
    Dictionary<string, JsonObject> existing = File.Exists(target) ? JsonNode.Parse(File.ReadAllText(target))!["layouts"]!.AsArray().ToDictionary(static row => (string)row!["member"]!, static row => row!.AsObject()) : [];
    var rows = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
    foreach (JsonNode? node in JsonNode.Parse(File.ReadAllText(source))!["layouts"]!.AsArray())
    {
        JsonObject observed = node!.AsObject();
        if (observed["inIdentityTable"] is { } listed && !(bool)listed)
        {
            continue;
        }

        string title = (string)observed["title"]!;
        string member = Member(title);
        JsonObject? old = existing.GetValueOrDefault(member);
        int depth = (int)observed["shownLevels"]!;
        bool assistants = (bool)observed["defaultHasAssistant"]!;
        int defaultDepth = (int)observed["defaultLevels"]!;

        // The probe tree has 5 levels: a layout that shows all of them shows every level as far as we can tell.
        int displayedDepth = depth >= 5 ? 0 : depth;
        string primary = assistants ? "organization" : defaultDepth <= 1 ? "flat" : defaultDepth == 2 ? "twoLevel" : "deep";
        string[] shown = [.. new[] { ("flat", 1), ("twoLevel", 2), ("deep", 3) }.Where(entry => displayedDepth == 0 || entry.Item2 <= displayedDepth).Select(static entry => entry.Item1), .. assistants ? ["organization"] : Array.Empty<string>()];
        rows.Add(member, new JsonObject
        {
            ["member"] = member,
            ["uniqueId"] = (string)observed["uniqueId"]!,
            ["title"] = title,
            ["categories"] = new JsonArray(new JsonObject { ["type"] = (string)observed["category"]!, ["pri"] = null }),
            ["priority"] = p0.Contains(member) ? "P0" : p1.Contains(member) ? "P1" : "P2",
            ["defaultNodeCount"] = (int)observed["defaultTopLevelNodes"]!,
            ["recommendedMaxNodes"] = RecommendedMaximum(observed),
            ["displayedDepth"] = displayedDepth,
            ["supportsAssistants"] = assistants,
            ["pictureShapes"] = (int)observed["pictureShapesPerNode"]!,
            ["textCapacity"] = old?["textCapacity"]?.DeepClone(),
            ["primaryClass"] = primary,
            ["supportedClasses"] = new JsonArray([.. shown.Where(value => value != primary).Select(static value => (JsonNode)value)]),
            ["definition"] = old?["definition"]?.DeepClone(),
            ["source"] = "corpus/smartart/identity/observations.json",
            ["status"] = old?["status"]?.DeepClone() ?? "identified",
        });
    }

    string[] missing = [.. p0.Concat(p1).Where(name => !rows.ContainsKey(name))];
    if (rows.Count != 135 || missing.Length > 0)
    {
        Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{rows.Count} layouts instead of 135; missing of the 1.0 subset: {string.Join(", ", missing)}"));
        return 1;
    }

    // One line for each layout, so that a change of one shows as one line.
    var line = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    string text = "{\n  \"$comment\": \"Written by tools/SmartArtIdentity/SmartArtIdentity.cs from corpus/smartart/identity/observations.json; definition, status and textCapacity are edited here. MIT license.\",\n  \"layouts\": [\n    "
        + string.Join(",\n    ", rows.Values.Select(row => row.ToJsonString(line))) + "\n  ]\n}\n";
    if (check)
    {
        bool same = File.Exists(target) && File.ReadAllText(target).ReplaceLineEndings("\n") == text;
        Console.WriteLine(same ? "layouts.json is up to date." : "layouts.json is out of date: run compile.");
        return same ? 0 : 1;
    }

    File.WriteAllText(target, text);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{rows.Count} layouts"));
    return 0;
}

// The largest number of nodes up to 12 whose texts of five letters all show at 12 pt or more in a frame of 480 by 320 pt; the default count, limited to what shows, when no count does.
static int RecommendedMaximum(JsonObject observed)
{
    int best = 0;
    int mostShown = 0;
    foreach ((string count, JsonNode? value) in observed["textFit"]!.AsObject())
    {
        int nodes = int.Parse(count, CultureInfo.InvariantCulture);
        int shown = (int)value!["shown"]!;
        mostShown = Math.Max(mostShown, shown);
        if (shown == nodes && (int)value["fontSize"]! >= 1200)
        {
            best = Math.Max(best, nodes);
        }
    }

    return best > 0 ? best : Math.Max(1, Math.Min(mostShown, (int)observed["defaultTopLevelNodes"]!));
}

// The title in PascalCase: "Bending Picture Semi-Transparent Text" is BendingPictureSemiTransparentText.
static string Member(string title)
{
    var name = new StringBuilder();
    foreach (string word in title.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries))
    {
        _ = name.Append(char.ToUpperInvariant(word[0])).Append(word.AsSpan(1));
    }

    return name.ToString();
}
