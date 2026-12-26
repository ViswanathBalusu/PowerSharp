// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PowerSharp.Bombs;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Fuzz;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Security;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Robustness;

/// <summary>The inputs of the robustness suite: the valid decks of the corpus, the damaged ones, and decks that are damaged here, the same ones in every run.</summary>
internal static class RobustnessDecks
{
    private static readonly string[] s_formats = ["pptx", "pptm", "ppsx", "ppsm", "potx", "potm", "ppt", "odp"];

    private static readonly Lazy<Dictionary<string, string>> s_passwords = new(ReadPasswords);

    private static readonly Lazy<(string Name, byte[] Data, FuzzInputFormat Format)[]> s_built = new(BuildSeeds);

    /// <summary>Gets the presentations of the corpus that are not made to be damaged, those with a password included.</summary>
    internal static IReadOnlyList<CorpusFile> Valid { get; } =
    [
        .. Corpus.Query("not malformed and not hostile").Where(static file => (s_formats.Contains(file.Format, StringComparer.Ordinal) || s_passwords.Value.ContainsKey(file.Id)) && file.IsCached),
    ];

    /// <summary>Gets the damaged and hostile files that are generated: the damaged archives and the bombs that are small as files.</summary>
    internal static IEnumerable<(string Name, Func<byte[]> Data)> Damaged()
    {
        foreach (DamagedArchive archive in DamagedZipGenerator.Generate())
        {
            yield return (archive.Id, () => archive.Bytes);
        }

        foreach (string id in BombGenerator.Ids)
        {
            yield return (id, () => BombGenerator.Generate(id).Bytes);
        }
    }

    /// <summary>Gets the options that open a deck of the corpus, with its password if it has one.</summary>
    internal static LoadOptions LoadOptionsOf(CorpusFile file)
    {
        var options = new LoadOptions { Fonts = DeterminismFonts.Options };
        return s_passwords.Value.TryGetValue(file.Id, out string? password) ? options with { Password = SecretValue.FromChars(password) } : options;
    }

    /// <summary>Gets the decks that are damaged, for the formats with a reader of their own: a package, a compound file, an OpenDocument package.</summary>
    internal static (string Name, byte[] Data, FuzzInputFormat Format)[] Seeds => s_built.Value;

    /// <summary>Damages a deck: one to three mutations of the fuzzer, chosen by the seed.</summary>
    internal static byte[] Damage(ReadOnlySpan<byte> deck, FuzzInputFormat format, long seed)
    {
        var random = new FuzzRandom(seed);
        var context = new MutationContext(random, Math.Max(1 << 20, deck.Length * 2), []);
        byte[] data = deck.ToArray();
        for (int step = random.Next(3); step >= 0; step--)
        {
            data = Mutate(data, format, context);
        }

        return data;
    }

    private static byte[] Mutate(byte[] data, FuzzInputFormat format, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (random.OneIn(12))
        {
            // A download that broke off.
            return data[..random.Next(data.Length)];
        }

        if (format == FuzzInputFormat.Pptx)
        {
            return new PptxPackageMutator().Mutate(data, context);
        }

        if (format == FuzzInputFormat.Zip)
        {
            return random.OneIn(6) ? new ZipMutator().Mutate(data, context) : MutateXmlPart(data, context);
        }

        if (random.OneIn(3))
        {
            return new CfbMutator().Mutate(data, context);
        }

        if (data.Length > 0)
        {
            // A few bytes of the records: types, lengths and values.
            data = [.. data];
            for (int count = 1 + random.Next(4); count > 0; count--)
            {
                data[random.Next(data.Length)] = random.OneIn(2) ? (byte)0xFF : (byte)random.Next(256);
            }
        }

        return data;
    }

    private static byte[] MutateXmlPart(byte[] data, MutationContext context)
    {
        try
        {
            using var stream = new MemoryStream();
            stream.Write(data);
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
            {
                ZipArchiveEntry[] parts = [.. archive.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal))];
                if (parts.Length == 0)
                {
                    return data;
                }

                using Stream part = parts[context.Random.Next(parts.Length)].Open();
                using var content = new MemoryStream();
                part.CopyTo(content);
                byte[] changed = new XmlMutator().Mutate(content.ToArray(), context);
                part.SetLength(0);
                part.Write(changed);
            }

            return stream.ToArray();
        }
        catch (Exception exception) when (exception is InvalidDataException or ArgumentOutOfRangeException)
        {
            return data;
        }
    }

    // Decks that need no corpus, in the formats of the three readers.
    private static (string Name, byte[] Data, FuzzInputFormat Format)[] BuildSeeds()
    {
        List<(string, byte[], FuzzInputFormat)> seeds = [];
        foreach ((string name, byte[] data) in DeterminismDecks.Built())
        {
            seeds.Add((name + ".pptx", data, FuzzInputFormat.Pptx));
            using var presentation = Presentation.Load(data);
            seeds.Add((name + ".ppt", Saved(presentation, DocumentFormat.Ppt), FuzzInputFormat.Cfb));
            seeds.Add((name + ".odp", Saved(presentation, DocumentFormat.Odp), FuzzInputFormat.Zip));
        }

        return [.. seeds];
    }

    private static byte[] Saved(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    // The test passwords of the encrypted decks, by the identifier of the file.
    private static Dictionary<string, string> ReadPasswords()
    {
        Dictionary<string, string> passwords = new(StringComparer.Ordinal);
        foreach (string folder in (string[])["ooxml-agile", "ppt-rc4"])
        {
            string path = Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "security", folder, "manifest.json");
            Collect(JsonElement.Parse(File.ReadAllText(path, Encoding.UTF8)), passwords);
        }

        return passwords;
    }

    private static void Collect(JsonElement element, Dictionary<string, string> passwords)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("corpusId", out JsonElement id) && element.TryGetProperty("password", out JsonElement password) && password.ValueKind == JsonValueKind.String)
            {
                passwords[id.GetString()!] = password.GetString()!;
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                Collect(property.Value, passwords);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                Collect(item, passwords);
            }
        }
    }
}
