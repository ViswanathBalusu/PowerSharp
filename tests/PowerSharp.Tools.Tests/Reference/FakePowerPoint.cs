// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.ReferenceRenderTool;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Tools.Tests.Reference;

/// <summary>
/// A session without PowerPoint. The text of a "deck" says how it behaves: <c>slides=2</c>, <c>refuse</c>, <c>hang</c>, <c>hang-export</c>, <c>foreign</c>, <c>wide</c> (another
/// width) or <c>lost</c> (a page less than slides).
/// </summary>
internal sealed class FakePowerPoint(string platform = ReferenceProvenance.Windows) : IPowerPointSession
{
    private string? _open;

    public string Build { get; init; } = "100";

    /// <summary>Gets the brightness of the pictures, by which two builds differ.</summary>
    public byte Shade { get; init; } = 100;

    public PowerPointFailure? StartFailure { get; init; }

    public List<string> Calls { get; } = [];

    public string Platform => platform;

    public bool AsksBeforeRepair => platform == ReferenceProvenance.MacOS;

    public IReadOnlyList<string> Formats => ["pptx", "ppt"];

    public PowerPointInfo Start(TimeSpan timeout)
    {
        Calls.Add("start");
        return StartFailure is { } failure ? throw new PowerPointException(failure, "It does not start.") : new PowerPointInfo("16.0", Build, "1.2.3");
    }

    public OpenedFile Open(string path, TimeSpan timeout)
    {
        Assert.IsNull(_open, "A second file is opened before the first is closed.");
        Assert.IsTrue(File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly), "The copy is not write-protected.");
        string text = File.ReadAllText(path);
        Calls.Add("open " + text);
        _open = text;
        return text switch
        {
            "refuse" => throw new PowerPointException(PowerPointFailure.Refused, "PowerPoint cannot read " + path),
            "hang" => throw new PowerPointException(PowerPointFailure.NoAnswer, "PowerPoint did not answer."),
            "foreign" => throw new PowerPointException(PowerPointFailure.ForeignPresentation, "Another presentation is open."),
            _ => new OpenedFile(Slides(text), 960, true),
        };
    }

    public void Export(string pageKind, string folder, int width, TimeSpan timeout)
    {
        Calls.Add("export " + pageKind);
        if (pageKind == "handout")
        {
            throw new PowerPointException(PowerPointFailure.Unsupported, "No handouts.");
        }

        if (_open!.StartsWith("hang-export", StringComparison.Ordinal))
        {
            throw new PowerPointException(PowerPointFailure.NoAnswer, "PowerPoint did not answer.");
        }

        int pages = Slides(_open) - (_open.EndsWith("lost", StringComparison.Ordinal) ? 1 : 0);
        for (int page = 1; page <= pages; page++)
        {
            RgbaImage image = new(_open.EndsWith("wide", StringComparison.Ordinal) ? width + 1 : width, 20);
            for (int i = 0; i < image.Pixels.Length; i += 4)
            {
                (image.Pixels[i], image.Pixels[i + 1], image.Pixels[i + 2], image.Pixels[i + 3]) = (Shade, (byte)page, (byte)(i / 4 % 200), 255);
            }

            File.WriteAllBytes(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"Folie{page}.PNG")), TestPng.Write(image));
        }
    }

    public void Close(TimeSpan timeout)
    {
        Calls.Add("close");
        _open = null;
    }

    public bool Restart(TimeSpan timeout)
    {
        Calls.Add("restart");
        _open = null;
        return platform == ReferenceProvenance.Windows;
    }

    public void Dispose()
    {
        Calls.Add("end");
    }

    private static int Slides(string text)
    {
        return int.Parse(text.Split('=')[1].Split(' ')[0], CultureInfo.InvariantCulture);
    }
}

/// <summary>A repository with a corpus of "decks" for <see cref="FakePowerPoint"/>.</summary>
internal sealed class ReferenceFixture : IDisposable
{
    private readonly TestTempDirectory _root = new();
    private readonly List<object> _entries = [];

    public ReferenceFixture()
    {
        _ = _root.WriteAllText("PowerSharp.slnx", "<Solution />");
        _ = _root.WriteAllText("corpus/fonts/test-font-set.json", """{ "scripts": [], "fonts": [] }""");
    }

    public string Root => _root.Path;

    public string Output => Path.Combine(Root, "artifacts", "reference", ReferenceProvenance.Windows);

    /// <summary>Adds a file, and writes it to the cache.</summary>
    public ReferenceFixture With(string name, string text, string license = "MIT", string format = "pptx", string[]? tags = null, bool opens = true, bool cached = true)
    {
        byte[] content = Encoding.UTF8.GetBytes(text);
        string sha256 = Convert.ToHexStringLower(SHA256.HashData(content));
        _entries.Add(new
        {
            id = "team/" + name,
            sha256,
            size = content.Length,
            format,
            source = "https://example.com/" + name,
            license,
            attribution = "somebody",
            tags = tags ?? [],
            manualTags = Array.Empty<string>(),
            expectations = new { opensWithoutRepair = opens, schemaValid = true },
            status = "active",
        });
        _ = _root.WriteAllText("corpus/manifest/team.json", JsonSerializer.Serialize(new { group = "team", entries = _entries }));
        if (cached)
        {
            _ = _root.WriteAllBytes($"corpus/.cache/{sha256[..2]}/{sha256}", content);
        }

        return this;
    }

    public (int Code, string Output, string Error) Tool(FakePowerPoint session, params string[] args)
    {
        using StringWriter output = new() { NewLine = "\n" };
        using StringWriter error = new() { NewLine = "\n" };
        FontInventory fonts = new("system/a.ttf\t1\tx\n", []);
        int code = new Cli(output, error, Root, new TestClock(), () => session, (_, _) => fonts).Run(args);
        return (code, output.ToString(), error.ToString());
    }

    public void Dispose()
    {
        // A run on macOS that ends early leaves its write-protected copy, because PowerPoint may still have it open. Windows deletes no write-protected file.
        foreach (string file in Directory.EnumerateFiles(_root.Path, "powersharp-*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        _root.Dispose();
    }
}
