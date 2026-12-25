// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Bench;
using PowerSharp.CorpusGen;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>
/// An input of a benchmark: its ID, size class and bytes. The bytes are built on first use, so that listing the benchmarks builds nothing. The
/// hash of the descriptor is the registered one of <c>corpus/perf/manifest.json</c> until the bytes exist, and theirs afterwards.
/// </summary>
internal sealed class Input
{
    private static readonly Lazy<InputCatalog?> s_catalog = new(LoadCatalog);
    private static readonly Dictionary<string, Input> s_generated = new(StringComparer.Ordinal);

    private readonly Lazy<byte[]> _bytes;
    private string? _hash;

    private Input(string id, string sizeClass, Func<byte[]> create)
    {
        Id = id;
        SizeClass = sizeClass;
        _bytes = new Lazy<byte[]>(() =>
        {
            byte[] bytes = create();
            _hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            return bytes;
        });
    }

    public string Id { get; }

    public string SizeClass { get; }

    public byte[] Bytes => _bytes.Value;

    public string Sha256 => _hash ?? s_catalog.Value?.Find(Id)?.Sha256 ?? "not-built";

    /// <summary>A generated deck of spec 35 section 3.3 with seed 1.</summary>
    public static Input Deck(CorpusGen.SizeClass size, DocumentFormat format = DocumentFormat.Pptx)
    {
        string id = DeckId(size, format);
        lock (s_generated)
        {
            if (!s_generated.TryGetValue(id, out Input? input))
            {
                input = new Input(id, size.ToString(), () => CorpusGenerator.Generate(size, format));
                s_generated.Add(id, input);
            }

            return input;
        }
    }

    /// <summary>Another input built in code; the hash shows when the builder changes (FR-NFR-052).</summary>
    public static Input Built(string id, string sizeClass, Func<byte[]> create)
    {
        return new Input(id, sizeClass, create);
    }

    public BenchmarkDescriptor Describe(string id, string category, params string[] budgets)
    {
        return new BenchmarkDescriptor(id, category, SizeClass, Id, Sha256, budgets);
    }

    /// <summary>A new presentation with one empty slide, for the decks that benchmarks build themselves.</summary>
    public static (Presentation Presentation, Slide Slide) OneSlide()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return (presentation, slide);
    }

    /// <summary>
    /// Changes something that every slide depends on. Checks of a deck remember what they read of a slide until it changes; with this before each operation a benchmark
    /// measures the check of the whole deck and not the second one of an unchanged deck.
    /// </summary>
    public static void ChangeSharedContent(Presentation presentation)
    {
        SlideMaster master = presentation.Masters[0];
        master.Name = master.Name == "A" ? "B" : "A";
    }

    public static string DeckId(CorpusGen.SizeClass size, DocumentFormat format)
    {
        return string.Create(CultureInfo.InvariantCulture, $"corpusgen/{size.ToString().ToLowerInvariant()}-1.{format.ToString().ToLowerInvariant()}");
    }

    // The manifest of the repository that holds the working directory; a run from elsewhere reports "not-built" until an input exists.
    private static InputCatalog? LoadCatalog()
    {
        for (DirectoryInfo? directory = new(Environment.CurrentDirectory); directory is not null; directory = directory.Parent)
        {
            string manifest = Path.Combine(directory.FullName, "corpus", "perf", "manifest.json");
            if (File.Exists(manifest))
            {
                return InputCatalog.Load(manifest);
            }
        }

        return null;
    }
}
