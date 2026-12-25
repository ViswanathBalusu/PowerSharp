#!/usr/bin/env dotnet
// LibreOfficeCheck: opens every round-tripped corpus file in a headless LibreOffice and compares it with the original (T21.16.07, TR-PPTX-013).
//
//   dotnet run tools/LibreOfficeCheck/LibreOfficeCheck.cs -- --out <dir> [--root <dir>] [--soffice <program>]
//
// For every cached corpus file of the PPTX family that is neither hostile nor malformed it writes to --out the input as it is (the baseline), the round
// trip that copies the unchanged parts, the round trip that writes every part again and the Strict output. eng/interop/libreoffice-odf.py opens them all
// without repair, in a LibreOffice with a profile of its own, and says how many slides, shapes and master pages each has. The report report.tsv has
// a line for each file: file, kind, deck, verdict and what LibreOffice said.
//
//   ok               it opens, with the same slides, shapes and master pages as the original
//   new-load-error   it does not open and the original does
//   changed          it opens, and LibreOffice finds other numbers than in the original
//   input-refused    LibreOffice does not open the original either, so this says nothing about the writer
//
// A copy of a deck with a broken slide is added; LibreOffice must find fewer shapes in it or refuse it, which proves that the run can see damage. The files are never committed.
//
// Exit codes: 0 no new load errors, 1 a new load error, a change or a deck that could not be written, 2 usage error or no LibreOffice, 3 no corpus file in
// the cache. File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages, so it is off (spec 02 section 2).
#:project ../../src/PowerSharp/PowerSharp.csproj
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using PowerSharp;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

const string Refused = "FAILED";
const string NoAnswer = "LibreOffice ended while it read the file";
string? output = null;
string? root = null;
string? soffice = Environment.GetEnvironmentVariable("SOFFICE");
bool usage = args.Length % 2 != 0;
for (int i = 0; i + 1 < args.Length; i += 2)
{
    switch (args[i])
    {
        case "--out":
            output = Path.GetFullPath(args[i + 1]);
            break;
        case "--root":
            root = Path.GetFullPath(args[i + 1]);
            break;
        case "--soffice":
            soffice = args[i + 1];
            break;
        default:
            usage = true;
            break;
    }
}

if (usage || output is null)
{
    Console.Error.WriteLine("usage: LibreOfficeCheck --out <dir> [--root <dir>] [--soffice <program>]");
    return 2;
}

root ??= Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
{
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("No PowerSharp.slnx above the current directory; give --root.");
}

string[] places = ["/Applications/LibreOffice.app/Contents/MacOS/soffice", "/usr/bin/soffice", "/usr/bin/libreoffice", @"C:\Program Files\LibreOffice\program\soffice.exe"];
soffice ??= places.FirstOrDefault(File.Exists);
if (soffice is null)
{
    Console.Error.WriteLine("LibreOffice was not found; name it with --soffice or SOFFICE.");
    return 2;
}

string[] family = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];
Directory.CreateDirectory(output);
var files = new List<(string Name, string Kind, string Deck)>();
int missing = 0;
int decks = 0;
bool failed = false;
foreach (string manifest in Directory.EnumerateFiles(Path.Combine(root, "corpus", "manifest"), "*.json").Order(StringComparer.Ordinal))
{
    using var document = JsonDocument.Parse(File.ReadAllBytes(manifest));
    foreach (JsonElement entry in document.RootElement.GetProperty("entries").EnumerateArray())
    {
        string format = entry.GetProperty("format").GetString()!;
        IEnumerable<string?> tags = entry.GetProperty("tags").EnumerateArray().Concat(entry.GetProperty("manualTags").EnumerateArray()).Select(static tag => tag.GetString());
        if (!family.Contains(format, StringComparer.Ordinal) || tags.Any(static tag => tag is "hostile" or "malformed"))
        {
            continue;
        }

        string hash = entry.GetProperty("sha256").GetString()!;
        string cached = Path.Combine(root, "corpus", ".cache", hash[..2], hash);
        if (!File.Exists(cached))
        {
            missing++;
            continue;
        }

        decks++;
        Write(entry.GetProperty("id").GetString()!.Replace('/', '_'), File.ReadAllBytes(cached), format);
    }
}

if (decks == 0)
{
    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"No file of the corpus is in the cache and {missing} are missing; run: dotnet run --project tools/corpus -c Release -- fetch"));
    return 3;
}

(string Name, string Kind, string Deck) sample = files.First(file => file.Kind == "input" && file.Name.EndsWith(".pptx", StringComparison.Ordinal) && HasShapes(Path.Combine(output, file.Name)));
Damage(Path.Combine(output, sample.Name), Path.Combine(output, "negative-control.pptx"));
files.Add(("negative-control.pptx", "negative", sample.Deck));

var answers = new Dictionary<string, string>(StringComparer.Ordinal);
Open([.. files.Select(static file => file.Name)]);

var originals = files.Where(static file => file.Kind == "input").ToDictionary(static file => file.Deck, file => answers[file.Name], StringComparer.Ordinal);
var rows = new List<string> { "file\tkind\tdeck\tverdict\tLibreOffice" };
var verdicts = new SortedDictionary<string, int>(StringComparer.Ordinal);
foreach ((string name, string kind, string deck) in files)
{
    string answer = answers[name];
    string original = originals[deck];
    string verdict = original.StartsWith(Refused, StringComparison.Ordinal) ? "input-refused"
        : answer.StartsWith(Refused, StringComparison.Ordinal) ? "new-load-error"
        : string.Equals(answer, original, StringComparison.Ordinal) ? "ok" : "changed";
    if (kind == "negative")
    {
        bool seen = verdict is "new-load-error" or "changed";
        failed |= !seen;
        verdict = seen ? "damage-seen" : "damage-not-seen";
    }
    else
    {
        failed |= verdict is "new-load-error" or "changed";
    }

    string line = string.Join('\t', name, kind, deck, verdict, answer);
    rows.Add(line);
    verdicts[verdict] = verdicts.GetValueOrDefault(verdict) + 1;
    if (verdict is not ("ok" or "damage-seen"))
    {
        Console.WriteLine(line + (verdict == "changed" ? "\toriginal: " + original : string.Empty));
    }
}

File.WriteAllLines(Path.Combine(output, "report.tsv"), rows);
Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"{decks} decks, {files.Count} files: {string.Join(", ", verdicts.Select(static verdict => verdict.Value.ToString(CultureInfo.InvariantCulture) + " " + verdict.Key))}; {missing} corpus files are not cached. Report: {Path.Combine(output, "report.tsv")}"));
return failed ? 1 : 0;

void Write(string deck, byte[] bytes, string extension)
{
    string input = deck + ".input." + extension;
    File.WriteAllBytes(Path.Combine(output!, input), bytes);
    files.Add((input, "input", deck));
    try
    {
        using var presentation = Presentation.Load(new MemoryStream(bytes, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        foreach ((string kind, PptxSaveOptions options) in new[]
        {
            ("asloaded", new PptxSaveOptions()),
            ("rewritten", new PptxSaveOptions { ForceRewrite = true }),
            ("strict", new PptxSaveOptions { Conformance = OoxmlConformance.Strict }),
        })
        {
            using var buffer = new MemoryStream();
            presentation.Save(buffer, presentation.SourceFormat ?? DocumentFormat.Pptx, new SaveOptions { Pptx = options });
            string name = deck + "." + kind + "." + extension;
            File.WriteAllBytes(Path.Combine(output!, name), buffer.ToArray());
            files.Add((name, kind, deck));
        }
    }
    catch (PowerSharpException exception)
    {
        Console.Error.WriteLine(deck + ": " + exception.Message);
        failed = true;
    }
}

// Opens the files in one LibreOffice. When it ends without an answer, a file made it crash: the halves tell which one.
void Open(string[] names)
{
    var start = new ProcessStartInfo("python3") { WorkingDirectory = output, RedirectStandardOutput = true };
    foreach (string argument in (string[])[Path.Combine(root!, "eng", "interop", "libreoffice-odf.py"), "--soffice", soffice!, "open", .. names])
    {
        start.ArgumentList.Add(argument);
    }

    using Process process = Process.Start(start) ?? throw new InvalidOperationException("python3 did not start.");
    foreach (string line in process.StandardOutput.ReadToEnd().Split('\n'))
    {
        // "ok      <file>: <n> slides, ..." or "FAILED  <file>: <message>"
        string? name = line.Length > 8 ? names.FirstOrDefault(candidate => line.AsSpan(8).StartsWith(candidate + ": ", StringComparison.Ordinal)) : null;
        if (name is not null)
        {
            answers[name] = (line.StartsWith(Refused, StringComparison.Ordinal) ? Refused + " " : string.Empty) + line[(8 + name.Length + 2)..].Trim();
        }
    }

    process.WaitForExit();
    string[] open = [.. names.Where(name => !answers.ContainsKey(name))];
    if (open.Length == 0)
    {
        return;
    }

    if (names.Length == 1)
    {
        answers[names[0]] = Refused + " " + NoAnswer;
        return;
    }

    Open(names[..(names.Length / 2)]);
    Open(names[(names.Length / 2)..]);
}

static ZipArchiveEntry FirstSlide(ZipArchive zip)
{
    return zip.Entries.First(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal));
}

static bool HasShapes(string deck)
{
    using ZipArchive zip = ZipFile.OpenRead(deck);
    using var reader = new StreamReader(FirstSlide(zip).Open());
    return reader.ReadToEnd().Contains("<p:sp>", StringComparison.Ordinal);
}

static void Damage(string source, string target)
{
    File.Copy(source, target, overwrite: true);
    using ZipArchive zip = ZipFile.Open(target, ZipArchiveMode.Update);
    ZipArchiveEntry slide = FirstSlide(zip);
    string name = slide.FullName;
    slide.Delete();
    using var writer = new StreamWriter(zip.CreateEntry(name).Open());
    writer.Write("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>");
}
