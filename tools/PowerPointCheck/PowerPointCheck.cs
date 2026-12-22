#!/usr/bin/env dotnet
// PowerPointCheck: prepares the files of a PowerPoint acceptance run (T21.16.03, TR-PPTX-003, TR-PPTX-009; spec 21 section 9).
//
//   dotnet run tools/PowerPointCheck/PowerPointCheck.cs -- --out <dir> [--root <dir>] [--input <deck>]...
//
// For every cached corpus file of the PPTX family that is neither hostile nor malformed, and for every --input deck, it writes to --out the input as it
// is (the baseline), the round trip that copies the unchanged parts, the round trip that writes every part again, the Strict output, the flat XML
// output and, when the deck embeds fonts, the deck without its first embedded font. It adds a damaged deck that PowerPoint must refuse, which
// proves that the run can detect a repair, and writes files.tsv (file, kind, deck, slide count). Check-PowerPoint.ps1 then opens the files in
// PowerPoint; docs/testing/manual/powerpoint-acceptance.md is the procedure. The files are never committed.
//
// Exit codes: 0 success, 1 a deck could not be written, 2 usage error. File-based apps publish with NativeAOT by default, which would restore the
// ILCompiler packages, so it is off (spec 02 section 2).
#:project ../../src/PowerSharp/PowerSharp.csproj
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using PowerSharp;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;

string? output = null;
string? root = null;
var inputs = new List<(string Deck, string Path, string Extension)>();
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
        case "--input":
            inputs.Add((Path.GetFileNameWithoutExtension(args[i + 1]), Path.GetFullPath(args[i + 1]), Path.GetExtension(args[i + 1]).TrimStart('.')));
            break;
        default:
            output = null;
            i = args.Length;
            break;
    }
}

if (output is null || args.Length % 2 != 0)
{
    Console.Error.WriteLine("usage: PowerPointCheck --out <dir> [--root <dir>] [--input <deck>]...");
    return 2;
}

root ??= Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "PowerSharp.slnx")))
{
    root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("No PowerSharp.slnx above the current directory; give --root.");
}

string[] family = ["pptx", "pptm", "potx", "potm", "ppsx", "ppsm"];
int missing = 0;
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
        if (File.Exists(cached))
        {
            inputs.Add((entry.GetProperty("id").GetString()!.Replace('/', '_'), cached, format));
        }
        else
        {
            missing++;
        }
    }
}

Directory.CreateDirectory(output);
var rows = new List<string>();
bool failed = false;
string? damagedFrom = null;
foreach ((string deck, string path, string extension) in inputs)
{
    try
    {
        byte[] bytes = File.ReadAllBytes(path);
        using var presentation = Presentation.Load(new MemoryStream(bytes, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        DocumentFormat format = presentation.SourceFormat ?? DocumentFormat.Pptx;
        int slides = presentation.Slides.Count;
        Add(deck, "input", deck + ".input." + extension, slides, file => File.WriteAllBytes(file, bytes));
        Add(deck, "asloaded", deck + ".asloaded." + extension, slides, file => Save(presentation, file, format, new PptxSaveOptions()));
        Add(deck, "rewritten", deck + ".rewritten." + extension, slides, file => Save(presentation, file, format, new PptxSaveOptions { ForceRewrite = true }));
        Add(deck, "strict", deck + ".strict." + extension, slides, file => Save(presentation, file, format, new PptxSaveOptions { Conformance = OoxmlConformance.Strict }));
        Add(deck, "flat", deck + ".flat.xml", slides, file => Save(presentation, file, DocumentFormat.PptxFlatXml, new PptxSaveOptions()));
        damagedFrom ??= slides > 0 && format == DocumentFormat.Pptx ? Path.Combine(output, deck + ".rewritten." + extension) : null;
        if (presentation.Fonts.EmbeddedFonts.Count > 0 && presentation.Fonts.RemoveEmbeddedFont(presentation.Fonts.EmbeddedFonts[0].Typeface))
        {
            Add(deck, "fontremoved", deck + ".fontremoved." + extension, slides, file => Save(presentation, file, format, new PptxSaveOptions()));
        }
    }
    catch (Exception exception) when (exception is PowerSharpException or IOException)
    {
        Console.Error.WriteLine(deck + ": " + exception.Message);
        failed = true;
    }
}

// The negative control: the first slide is no longer well-formed.
if (damagedFrom is not null && File.Exists(damagedFrom))
{
    string damaged = Path.Combine(output, "negative-control.damaged.pptx");
    File.Copy(damagedFrom, damaged, overwrite: true);
    using (ZipArchive zip = ZipFile.Open(damaged, ZipArchiveMode.Update))
    {
        ZipArchiveEntry slide = zip.Entries.First(static entry => entry.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal));
        string name = slide.FullName;
        slide.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write("<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>");
    }

    rows.Add("negative-control.damaged.pptx\tnegative\tnegative-control\t0");
}

File.WriteAllLines(Path.Combine(output, "files.tsv"), rows);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{inputs.Count} decks, {rows.Count} files in {output}; {missing} corpus files are not cached."));
return failed ? 1 : 0;

static void Save(Presentation presentation, string path, DocumentFormat format, PptxSaveOptions pptx)
{
    using var buffer = new MemoryStream();
    presentation.Save(buffer, format, new SaveOptions { Pptx = pptx });
    File.WriteAllBytes(path, buffer.ToArray());
}

void Add(string deck, string kind, string name, int slides, Action<string> write)
{
    try
    {
        write(Path.Combine(output!, name));
        rows.Add(string.Join('\t', name, kind, deck, slides.ToString(CultureInfo.InvariantCulture)));
    }
    catch (PowerSharpException exception)
    {
        Console.Error.WriteLine(deck + " (" + kind + "): " + exception.Message);
        failed = true;
    }
}