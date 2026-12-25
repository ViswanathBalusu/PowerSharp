// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using PowerSharp;
using PowerSharp.CorpusGen;

// powersharp-corpusgen [--size XS,S,M] [--format pptx,ppt,odp] [--seed N] [--out <folder>]
// Writes <size>-<seed>.<format> and prints the size and SHA-256 of each. Without --out nothing is written.
string[] sizes = ["XS", "S", "M"];
string[] formats = ["pptx"];
ulong seed = 1;
string? folder = null;
for (int i = 0; i < args.Length; i += 2)
{
    if (i + 1 >= args.Length || args[i] is not ("--size" or "--format" or "--seed" or "--out"))
    {
        Console.Error.WriteLine("usage: powersharp-corpusgen [--size XS,S,M,L,XL] [--format pptx,ppt,odp] [--seed N] [--out <folder>]");
        return 2;
    }

    switch (args[i])
    {
        case "--size":
            sizes = args[i + 1].Split(',');
            break;
        case "--format":
            formats = args[i + 1].Split(',');
            break;
        case "--seed":
            seed = ulong.Parse(args[i + 1], CultureInfo.InvariantCulture);
            break;
        default:
            folder = args[i + 1];
            break;
    }
}

foreach (string size in sizes)
{
    using Presentation presentation = CorpusGenerator.Create(Enum.Parse<SizeClass>(size, ignoreCase: true), seed);
    foreach (string format in formats)
    {
        byte[] deck = CorpusGenerator.Save(presentation, Enum.Parse<DocumentFormat>(format, ignoreCase: true));
        string name = string.Create(CultureInfo.InvariantCulture, $"{size.ToUpperInvariant()}-{seed}.{format.ToLowerInvariant()}");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name} {deck.Length} {Convert.ToHexStringLower(SHA256.HashData(deck))}"));
        if (folder is not null)
        {
            _ = Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name), deck);
        }
    }
}

return 0;
