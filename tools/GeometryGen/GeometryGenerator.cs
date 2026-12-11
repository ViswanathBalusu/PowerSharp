// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PowerSharp.GeometryGen;

/// <summary>The command line of tools/GeometryGen/GeometryGen.cs: verify, fetch and generate (T09.03.01).</summary>
internal static class GeometryGenerator
{
    /// <summary>The folder of the generated files, relative to the repository root.</summary>
    public const string OutputDirectory = "src/PowerSharp/Shapes/Geometry/Generated";

    public const string ShapeFileName = "PresetShapeTable.g.cs";

    public const string WarpFileName = "PresetTextWarpTable.g.cs";

    /// <summary>The folder of the pinned attachments and their manifest, relative to the repository root.</summary>
    public const string DataDirectory = "eng/ecma376";

    public const string ShapeInputName = "presetShapeDefinitions.xml";

    public const string WarpInputName = "presetTextWarpDefinitions.xml";

    private const string Usage =
        "Usage: GeometryGen <presetShapeDefinitions.xml> <presetTextWarpDefinitions.xml> [--check] [--partial] [--out <dir>] [--root <dir>]\n" +
        "       GeometryGen generate [--check] [--root <dir>]\n" +
        "       GeometryGen verify [--root <dir>]\n" +
        "       GeometryGen fetch [--root <dir>]";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        var positional = new List<string>();
        bool check = false;
        bool partial = false;
        string? outDirectory = null;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--partial":
                    partial = true;
                    break;
                case "--out" when i + 1 < args.Length:
                    outDirectory = args[++i];
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                default:
                    if (args[i].StartsWith("--", StringComparison.Ordinal))
                    {
                        error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                        error.WriteLine(Usage);
                        return 2;
                    }

                    positional.Add(args[i]);
                    break;
            }
        }

        string? command = positional.Count == 1 ? positional[0] : positional.Count == 2 ? "files" : null;
        if (command is null)
        {
            error.WriteLine(Usage);
            return 2;
        }

        root ??= FindRoot(Directory.GetCurrentDirectory());
        try
        {
            switch (command)
            {
                case "files":
                    string output1 = outDirectory ?? (root is null ? throw new InvalidDataException("Cannot find the repository root (a directory that holds PowerSharp.slnx); pass --root or --out.") : Path.Combine(root, OutputDirectory));
                    return Generate(positional[0], positional[1], output1, check, partial, output, error);
                case "generate":
                case "verify":
                case "fetch":
                    if (root is null)
                    {
                        error.WriteLine("Cannot find the repository root (a directory that holds PowerSharp.slnx); pass --root.");
                        return 2;
                    }

                    if (command == "fetch")
                    {
                        return Fetch(root, output, error);
                    }

                    int verified = Verify(root, command == "verify" ? output : TextWriter.Null, error);
                    if (verified != 0 || command == "verify")
                    {
                        return verified;
                    }

                    var manifest = DataManifest.Read(root);
                    return Generate(manifest.FilePath(root, ShapeInputName), manifest.FilePath(root, WarpInputName), outDirectory ?? Path.Combine(root, OutputDirectory), check, partial: false, output, error);
                default:
                    error.WriteLine($"Unknown command: {command}");
                    error.WriteLine(Usage);
                    return 2;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or HttpRequestException or KeyNotFoundException or UnauthorizedAccessException)
        {
            error.WriteLine(e.Message);
            return 2;
        }
    }

    /// <summary>Reads both definition files, checks them and writes (or with <paramref name="check"/> compares) the two C# files.</summary>
    public static int Generate(string shapePath, string warpPath, string outDirectory, bool check, bool partial, TextWriter output, TextWriter error)
    {
        var files = new List<(string Name, string Source, int Defined, int Count)>();
        foreach ((DefinitionKind kind, string path) in (ReadOnlySpan<(DefinitionKind, string)>)[(DefinitionKind.Shape, shapePath), (DefinitionKind.TextWarp, warpPath)])
        {
            byte[] bytes = File.ReadAllBytes(path);
            var usedErrata = new HashSet<(string Token, string Guide)>();
            List<GeometryDefinition> definitions = DefinitionParser.Parse(new MemoryStream(bytes, writable: false), Path.GetFileName(path), usedErrata);
            var spec = TableSpec.For(kind);

            // Team-authored definitions fill tokens that the input does not define (GeometryVocabulary.Supplement).
            var supplemented = new List<string>();
            List<GeometryDefinition> supplement = DefinitionParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(GeometryVocabulary.Supplement), writable: false), "GeometryVocabulary.Supplement");
            foreach (GeometryDefinition definition in supplement)
            {
                if (spec.Tokens.Contains(definition.Token) && !definitions.Any(d => d.Token == definition.Token))
                {
                    definitions.Add(definition);
                    supplemented.Add(definition.Token);
                    usedErrata.Add((definition.Token, "supplement"));
                }
            }

            GeometryDefinition?[] ordered = Order(spec, definitions, Path.GetFileName(path), partial);
            string[] stale =
            [
                .. GeometryVocabulary.Errata.Concat(GeometryVocabulary.NameErrata).Concat(GeometryVocabulary.DuplicateErrata)
                    .Concat(supplement.Select(d => (d.Token, Guide: "supplement", Formula: "team-authored definition")))
                    .Where(e => spec.Tokens.Contains(e.Token) && !usedErrata.Contains((e.Token, e.Guide)))
                    .Select(e => $"{e.Token} {e.Guide} \"{e.Formula}\""),
            ];
            if (stale.Length > 0 && !partial)
            {
                throw new InvalidDataException($"{Path.GetFileName(path)}: the input no longer needs the errata {string.Join(", ", stale)}; review GeometryVocabulary.");
            }

            string source = TableEmitter.Emit(spec, ordered, Path.GetFileName(path), Sha256(bytes), supplemented);
            files.Add((spec.FileName, source, ordered.Count(d => d is not null), ordered.Length));
        }

        int differences = 0;
        foreach ((string name, string source, int defined, int count) in files)
        {
            string target = Path.Combine(outDirectory, name);
            string? committed = File.Exists(target) ? File.ReadAllText(target) : null;
            bool same = committed == source;
            if (check)
            {
                // A checkout with CRLF line ends (core.autocrlf) holds the same text.
                if (committed?.ReplaceLineEndings("\n") != source)
                {
                    error.WriteLine($"{name} differs from a regeneration; run `dotnet run tools/GeometryGen/GeometryGen.cs -- generate`.");
                    differences++;
                }

                continue;
            }

            if (!same)
            {
                Directory.CreateDirectory(outDirectory);
                File.WriteAllText(target, source, new UTF8Encoding(false));
            }

            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"generate: {name}: {defined} of {count} definitions, {source.Length} characters{(same ? ", unchanged" : string.Empty)}."));
        }

        if (check && differences == 0)
        {
            output.WriteLine("generate --check: the committed files match.");
        }

        return differences == 0 ? 0 : 1;
    }

    /// <summary>Puts the definitions in token order; every definition must have a token of the simple type, and every token a definition unless <paramref name="partial"/>.</summary>
    private static GeometryDefinition?[] Order(TableSpec spec, List<GeometryDefinition> definitions, string source, bool partial)
    {
        var byToken = definitions.ToDictionary(d => d.Token, StringComparer.Ordinal);
        foreach (GeometryDefinition definition in definitions)
        {
            if (Array.IndexOf(spec.Tokens, definition.Token) < 0)
            {
                throw new InvalidDataException($"{source}: {definition.Token}: not a token of {spec.SimpleType}.");
            }
        }

        string[] missing = [.. spec.Tokens.Where(t => !byToken.ContainsKey(t))];
        if (missing.Length > 0 && !partial)
        {
            throw new InvalidDataException($"{source}: no definition for {missing.Length} token(s) of {spec.SimpleType}: {string.Join(", ", missing)} (pass --partial for a sample).");
        }

        return [.. spec.Tokens.Select(t => byToken.GetValueOrDefault(t))];
    }

    public static string Sha256(byte[] bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private static int Verify(string root, TextWriter output, TextWriter error)
    {
        var manifest = DataManifest.Read(root);
        int failures = 0;
        foreach ((string name, string hash) in manifest.Files)
        {
            string path = manifest.FilePath(root, name);
            if (!File.Exists(path))
            {
                error.WriteLine($"{name}: missing; run fetch.");
                failures++;
            }
            else if (Sha256(File.ReadAllBytes(path)) != hash)
            {
                error.WriteLine($"{name}: SHA-256 differs from {DataDirectory}/versions.json.");
                failures++;
            }
        }

        if (failures == 0)
        {
            output.WriteLine($"verify: {manifest.Files.Count} files match {DataDirectory}/versions.json ({manifest.Edition}).");
        }

        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Downloads the ECMA-376 Part 1 archive from Ecma International (the only source this tool uses), checks the SHA-256 of the
    /// archive, of the attachment archive inside it and of both definition files, and writes the files the manifest lists. The
    /// archives are read as data; nothing in them is run.
    /// </summary>
    private static int Fetch(string root, TextWriter output, TextWriter error)
    {
        var manifest = DataManifest.Read(root);
        if (!manifest.ArchiveUrl.StartsWith("https://ecma-international.org/", StringComparison.Ordinal))
        {
            error.WriteLine($"The archive URL {manifest.ArchiveUrl} is not on ecma-international.org.");
            return 2;
        }

        byte[] archive;
        using (var client = new HttpClient())
        {
            archive = client.GetByteArrayAsync(new Uri(manifest.ArchiveUrl)).GetAwaiter().GetResult();
        }

        if (Sha256(archive) != manifest.ArchiveSha256)
        {
            error.WriteLine($"The download has SHA-256 {Sha256(archive)}, the manifest pins {manifest.ArchiveSha256}; nothing is written.");
            return 1;
        }

        byte[] attachment = ReadEntry(archive, manifest.AttachmentName);
        if (Sha256(attachment) != manifest.AttachmentSha256)
        {
            error.WriteLine($"{manifest.AttachmentName} has SHA-256 {Sha256(attachment)}, the manifest pins {manifest.AttachmentSha256}; nothing is written.");
            return 1;
        }

        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach ((string name, string hash) in manifest.Files)
        {
            byte[] bytes = ReadEntry(attachment, name);
            if (Sha256(bytes) != hash)
            {
                error.WriteLine($"{name} has SHA-256 {Sha256(bytes)}, the manifest pins {hash}; nothing is written.");
                return 1;
            }

            contents.Add(name, bytes);
        }

        foreach ((string name, byte[] bytes) in contents)
        {
            string path = manifest.FilePath(root, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, bytes);
        }

        output.WriteLine($"fetch: {contents.Count} files written ({manifest.Edition}).");
        return 0;
    }

    private static byte[] ReadEntry(byte[] zip, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new InvalidDataException($"The archive has no entry {name}.");
        using Stream stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string? FindRoot(string start)
    {
        for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}

/// <summary>The manifest eng/ecma376/versions.json: where the attachments come from and the SHA-256 of every file.</summary>
internal sealed record DataManifest(string Edition, string Directory, string ArchiveUrl, string ArchiveSha256, string AttachmentName, string AttachmentSha256, IReadOnlyList<(string Name, string Sha256)> Files)
{
    public static DataManifest Read(string root)
    {
        string path = Path.Combine(root, GeometryGenerator.DataDirectory, "versions.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement r = document.RootElement;
        JsonElement archive = r.GetProperty("archive");
        JsonElement attachment = r.GetProperty("attachment");
        var files = new List<(string, string)>();
        foreach (JsonElement file in r.GetProperty("files").EnumerateArray())
        {
            files.Add((file.GetProperty("name").GetString()!, file.GetProperty("sha256").GetString()!));
        }

        return new DataManifest(
            r.GetProperty("edition").GetString()!,
            r.GetProperty("directory").GetString()!,
            archive.GetProperty("url").GetString()!,
            archive.GetProperty("sha256").GetString()!,
            attachment.GetProperty("name").GetString()!,
            attachment.GetProperty("sha256").GetString()!,
            files);
    }

    public string FilePath(string root, string name)
    {
        return Path.Combine(root, GeometryGenerator.DataDirectory, Directory, name);
    }
}

/// <summary>What differs between the shape table and the text-warp table: the simple type, its tokens and the C# names.</summary>
internal sealed record TableSpec(DefinitionKind Kind, string SimpleType, string Section, string[] Tokens, string EnumName, string TokensClass, string TableClass, string FileName, string InputName)
{
    public static TableSpec For(DefinitionKind kind)
    {
        return kind == DefinitionKind.Shape
            ? new TableSpec(kind, "ST_ShapeType", "20.1.10.56", SimpleTypes.ShapeTypes, "PresetShape", "PresetShapeTokens", "PresetShapeTable", GeometryGenerator.ShapeFileName, GeometryGenerator.ShapeInputName)
            : new TableSpec(kind, "ST_TextShapeType", "20.1.10.76", SimpleTypes.TextShapeTypes, "PresetTextWarp", "PresetTextWarpTokens", "PresetTextWarpTable", GeometryGenerator.WarpFileName, GeometryGenerator.WarpInputName);
    }

    /// <summary>
    /// The C# member name of a token (team-authored rule): a text-warp token loses its <c>text</c> prefix; the camel-case words of a
    /// shape token are capitalized, with the abbreviations of <see cref="SimpleTypes.Words"/> written out (<c>rtTriangle</c> is
    /// <c>RightTriangle</c>, <c>roundRect</c> is <c>RoundRectangle</c>).
    /// </summary>
    public string MemberName(string token)
    {
        string name = token;
        if (Kind == DefinitionKind.TextWarp)
        {
            if (!name.StartsWith("text", StringComparison.Ordinal) || name.Length < 5 || !char.IsAsciiLetterUpper(name[4]))
            {
                throw new InvalidDataException($"The {SimpleType} token '{token}' does not start with 'text'.");
            }

            return name[4..];
        }

        var builder = new StringBuilder();
        int start = 0;
        for (int i = 1; i <= name.Length; i++)
        {
            if (i == name.Length || char.IsAsciiLetterUpper(name[i]))
            {
                string word = name[start..i];
                word = SimpleTypes.Words.GetValueOrDefault(word) ?? word;
                builder.Append(char.ToUpperInvariant(word[0])).Append(word.AsSpan(1));
                start = i;
            }
        }

        return builder.ToString();
    }
}

/// <summary>
/// The enumerations of <c>ST_ShapeType</c> (ECMA-376 Part 1 section 20.1.10.56) and <c>ST_TextShapeType</c> (section 20.1.10.76),
/// in schema order, as the schema <c>dml-main.xsd</c> of the 5th edition lists them. The enumerations follow this order (spec 09
/// section 3.5); the generator checks every definition against it.
/// </summary>
internal static class SimpleTypes
{
    public static readonly string[] ShapeTypes =
    [
        "line", "lineInv", "triangle", "rtTriangle", "rect", "diamond", "parallelogram", "trapezoid", "nonIsoscelesTrapezoid", "pentagon",
        "hexagon", "heptagon", "octagon", "decagon", "dodecagon", "star4", "star5", "star6", "star7", "star8",
        "star10", "star12", "star16", "star24", "star32", "roundRect", "round1Rect", "round2SameRect", "round2DiagRect", "snipRoundRect",
        "snip1Rect", "snip2SameRect", "snip2DiagRect", "plaque", "ellipse", "teardrop", "homePlate", "chevron", "pieWedge", "pie",
        "blockArc", "donut", "noSmoking", "rightArrow", "leftArrow", "upArrow", "downArrow", "stripedRightArrow", "notchedRightArrow", "bentUpArrow",
        "leftRightArrow", "upDownArrow", "leftUpArrow", "leftRightUpArrow", "quadArrow", "leftArrowCallout", "rightArrowCallout", "upArrowCallout", "downArrowCallout", "leftRightArrowCallout",
        "upDownArrowCallout", "quadArrowCallout", "bentArrow", "uturnArrow", "circularArrow", "leftCircularArrow", "leftRightCircularArrow", "curvedRightArrow", "curvedLeftArrow", "curvedUpArrow",
        "curvedDownArrow", "swooshArrow", "cube", "can", "lightningBolt", "heart", "sun", "moon", "smileyFace", "irregularSeal1",
        "irregularSeal2", "foldedCorner", "bevel", "frame", "halfFrame", "corner", "diagStripe", "chord", "arc", "leftBracket",
        "rightBracket", "leftBrace", "rightBrace", "bracketPair", "bracePair", "straightConnector1", "bentConnector2", "bentConnector3", "bentConnector4", "bentConnector5",
        "curvedConnector2", "curvedConnector3", "curvedConnector4", "curvedConnector5", "callout1", "callout2", "callout3", "accentCallout1", "accentCallout2", "accentCallout3",
        "borderCallout1", "borderCallout2", "borderCallout3", "accentBorderCallout1", "accentBorderCallout2", "accentBorderCallout3", "wedgeRectCallout", "wedgeRoundRectCallout", "wedgeEllipseCallout", "cloudCallout",
        "cloud", "ribbon", "ribbon2", "ellipseRibbon", "ellipseRibbon2", "leftRightRibbon", "verticalScroll", "horizontalScroll", "wave", "doubleWave",
        "plus", "flowChartProcess", "flowChartDecision", "flowChartInputOutput", "flowChartPredefinedProcess", "flowChartInternalStorage", "flowChartDocument", "flowChartMultidocument", "flowChartTerminator", "flowChartPreparation",
        "flowChartManualInput", "flowChartManualOperation", "flowChartConnector", "flowChartPunchedCard", "flowChartPunchedTape", "flowChartSummingJunction", "flowChartOr", "flowChartCollate", "flowChartSort", "flowChartExtract",
        "flowChartMerge", "flowChartOfflineStorage", "flowChartOnlineStorage", "flowChartMagneticTape", "flowChartMagneticDisk", "flowChartMagneticDrum", "flowChartDisplay", "flowChartDelay", "flowChartAlternateProcess", "flowChartOffpageConnector",
        "actionButtonBlank", "actionButtonHome", "actionButtonHelp", "actionButtonInformation", "actionButtonForwardNext", "actionButtonBackPrevious", "actionButtonEnd", "actionButtonBeginning", "actionButtonReturn", "actionButtonDocument",
        "actionButtonSound", "actionButtonMovie", "gear6", "gear9", "funnel", "mathPlus", "mathMinus", "mathMultiply", "mathDivide", "mathEqual",
        "mathNotEqual", "cornerTabs", "squareTabs", "plaqueTabs", "chartX", "chartStar", "chartPlus",
    ];

    public static readonly string[] TextShapeTypes =
    [
        "textNoShape", "textPlain", "textStop", "textTriangle", "textTriangleInverted", "textChevron", "textChevronInverted", "textRingInside", "textRingOutside", "textArchUp",
        "textArchDown", "textCircle", "textButton", "textArchUpPour", "textArchDownPour", "textCirclePour", "textButtonPour", "textCurveUp", "textCurveDown", "textCanUp",
        "textCanDown", "textWave1", "textWave2", "textDoubleWave1", "textWave4", "textInflate", "textDeflate", "textInflateBottom", "textDeflateBottom", "textInflateTop",
        "textDeflateTop", "textDeflateInflate", "textDeflateInflateDeflate", "textFadeRight", "textFadeLeft", "textFadeUp", "textFadeDown", "textSlantUp", "textSlantDown", "textCascadeUp",
        "textCascadeDown",
    ];

    /// <summary>The abbreviations of shape tokens that member names write out (team-authored).</summary>
    public static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["Inv"] = "Inverse",
        ["rt"] = "Right",
        ["rect"] = "Rectangle",
        ["Rect"] = "Rectangle",
        ["diag"] = "Diagonal",
        ["Diag"] = "Diagonal",
        ["uturn"] = "UTurn",
    };
}

/// <summary>Writes one generated C# file: the enumeration, the token data and the definition table.</summary>
internal static class TableEmitter
{
    public static string Emit(TableSpec spec, GeometryDefinition?[] definitions, string inputName, string sha256, IReadOnlyCollection<string> supplemented)
    {
        string[] members = [.. spec.Tokens.Select(spec.MemberName)];
        if (members.Distinct(StringComparer.Ordinal).Count() != members.Length || members.Contains("Unknown"))
        {
            throw new InvalidDataException($"The member names of {spec.EnumName} are not unique.");
        }

        if (spec.Tokens.Length > 255)
        {
            throw new InvalidDataException($"{spec.SimpleType} has more than 255 tokens; the sorted index is one byte per token.");
        }

        (byte[] data, int[] starts, string[] names) = DefinitionCodec.Encode(definitions);
        for (int i = 0; i < definitions.Length; i++)
        {
            // The tables must read back as what was parsed.
            if (definitions[i] is GeometryDefinition definition
                && DefinitionText.Describe([definition]) != DefinitionText.Describe([DefinitionCodec.Decode(definition.Token, data.AsSpan(starts[i], starts[i + 1] - starts[i]), names)]))
            {
                throw new InvalidDataException($"{definition.Token}: the compiled definition does not read back as the parsed one.");
            }
        }

        int[] nameStarts = new int[names.Length + 1];
        var nameBytes = new StringBuilder();
        for (int i = 0; i < names.Length; i++)
        {
            nameStarts[i] = nameBytes.Length;
            nameBytes.Append(names[i]);
        }

        nameStarts[names.Length] = nameBytes.Length;
        if (nameBytes.Length > ushort.MaxValue)
        {
            throw new InvalidDataException("The name pool is larger than 65,535 bytes.");
        }

        int[] sorted = [.. Enumerable.Range(0, spec.Tokens.Length).OrderBy(i => spec.Tokens[i], StringComparer.Ordinal)];
        bool shape = spec.Kind == DefinitionKind.Shape;
        string noun = shape ? "preset shape" : "preset text warp";

        var b = new StringBuilder();
        b.Append("// <auto-generated/>\n");
        b.Append("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n");
        b.Append("// Generated by tools/GeometryGen/GeometryGen.cs from ").Append(inputName).Append(", an electronic attachment of ECMA-376 Part 1.\n");
        b.Append("// Input SHA-256: ").Append(sha256).Append('\n');
        b.Append("// The definitions are Copyright (c) Ecma International; see THIRD-PARTY-NOTICES.md (spec 09 FR-SHP-091).\n");
        foreach (string token in supplemented.Order(StringComparer.Ordinal))
        {
            b.Append("// ").Append(token).Append(": not defined by the attachment; team-authored in tools/GeometryGen (GeometryVocabulary.Supplement).\n");
        }

        b.Append("// Do not edit: run `dotnet run tools/GeometryGen/GeometryGen.cs -- generate` (T09.03.01, FR-SHP-081, IR-SHP-004).\n");
        b.Append("#nullable enable\n\n");
        b.Append("using System;\n\n");
        b.Append("namespace PowerSharp.Shapes.Geometry;\n\n");

        // The enumeration.
        b.Append("/// <summary>\n");
        if (shape)
        {
            b.Append("/// A preset shape: one member per <c>ST_ShapeType</c> token of ECMA-376 Part 1 section 20.1.10.56, in schema order, and\n");
            b.Append("/// <see cref=\"Unknown\"/> for a token that is not in the schema (spec 09 IR-SHP-004). <c>a:prstGeom@prst</c> holds the token;\n");
            b.Append("/// <see cref=\"PresetShapeTokens\"/> maps members and tokens.\n");
        }
        else
        {
            b.Append("/// A preset text warp: one member per <c>ST_TextShapeType</c> token of ECMA-376 Part 1 section 20.1.10.76, in schema order, and\n");
            b.Append("/// <see cref=\"Unknown\"/> for a token that is not in the schema (spec 09 FR-SHP-153). <c>a:prstTxWarp@prst</c> holds the token;\n");
            b.Append("/// <see cref=\"PresetTextWarpTokens\"/> maps members and tokens.\n");
        }

        b.Append("/// </summary>\n");
        b.Append("/// <remarks>\n");
        b.Append("/// The member names write out the abbreviations of the tokens");
        b.Append(shape ? " (<c>rtTriangle</c> is <see cref=\"RightTriangle\"/>, <c>roundRect</c> is\n/// <see cref=\"RoundRectangle\"/>)" : " and drop their <c>text</c> prefix (<c>textArchUp</c> is <see cref=\"ArchUp\"/>)");
        b.Append(". The values are stable: they are the position of the token in the schema.\n");
        b.Append("/// </remarks>\n");
        b.Append("public enum ").Append(spec.EnumName).Append("\n{\n");
        for (int i = 0; i < members.Length; i++)
        {
            b.Append("    /// <summary>The ").Append(noun).Append(" <c>").Append(spec.Tokens[i]).Append("</c>");
            b.Append(supplemented.Contains(spec.Tokens[i]) ? " (its definition is team-authored: the attachment has none)" : string.Empty).Append(".</summary>\n");
            b.Append("    ").Append(members[i]).Append(" = ").Append(i.ToString(CultureInfo.InvariantCulture)).Append(",\n\n");
        }

        b.Append("    /// <summary>\n");
        b.Append(shape
            ? "    /// A token that is not in <c>ST_ShapeType</c>. It comes only from a file; the geometry keeps the token and evaluates as\n    /// <see cref=\"Rectangle\"/> (spec 09 FR-SHP-087).\n"
            : "    /// A token that is not in <c>ST_TextShapeType</c>. It comes only from a file; the text body keeps the token and the warp\n    /// is treated as <see cref=\"NoShape\"/> (spec 09 FR-SHP-153).\n");
        b.Append("    /// </summary>\n");
        b.Append("    Unknown = ").Append(members.Length.ToString(CultureInfo.InvariantCulture)).Append(",\n}\n\n");

        // The token data.
        b.Append("public static partial class ").Append(spec.TokensClass).Append("\n{\n");
        b.Append("    /// <summary>Gets the number of <c>").Append(spec.SimpleType).Append("</c> tokens: the members of <see cref=\"").Append(spec.EnumName).Append("\"/> except <see cref=\"").Append(spec.EnumName).Append(".Unknown\"/>.</summary>\n");
        b.Append("    public const int Count = ").Append(members.Length.ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
        b.Append("    // The length of the longest token; a longer span cannot be a token.\n");
        b.Append("    private const int MaxTokenLength = ").Append(spec.Tokens.Max(t => t.Length).ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
        b.Append("    // Tokens in member order.\n");
        b.Append("    private static readonly string[] s_tokens =\n    [\n");
        foreach (string token in spec.Tokens)
        {
            b.Append("        \"").Append(token).Append("\",\n");
        }

        b.Append("    ];\n\n");
        b.Append("    // Members in ordinal token order, for the binary search of TryParse.\n");
        b.Append("    private static ReadOnlySpan<byte> SortedMembers =>\n    [\n");
        AppendNumbers(b, sorted.Select(i => (long)i), 20);
        b.Append("    ];\n}\n\n");

        // The definition table.
        b.Append("/// <summary>\n");
        b.Append("/// The compiled definitions of <c>").Append(inputName).Append("</c> (spec 09 FR-SHP-081): per ").Append(noun).Append(" one byte string in the\n");
        b.Append("/// format of tools/GeometryGen/GeometryDefinitions.cs (<c>DefinitionCodec</c>), version <see cref=\"FormatVersion\"/>, and the pool\n");
        b.Append("/// of adjust value and guide names that it refers to. Built-in guides are numbered as in <see cref=\"PresetGeometryBuiltIns\"/>.\n");
        b.Append("/// </summary>\n");
        b.Append("internal static class ").Append(spec.TableClass).Append("\n{\n");
        b.Append("    /// <summary>The version of the byte format.</summary>\n");
        b.Append("    internal const int FormatVersion = ").Append(DefinitionCodec.FormatVersion.ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
        b.Append("    /// <summary>The SHA-256 of the definition file the table is compiled from.</summary>\n");
        b.Append("    internal const string SourceSha256 = \"").Append(sha256).Append("\";\n\n");
        b.Append("    /// <summary>The number of names in the pool.</summary>\n");
        b.Append("    internal const int NameCount = ").Append(names.Length.ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
        b.Append("    /// <summary>Gets the compiled definition of a ").Append(noun).Append(", or an empty span for <see cref=\"").Append(spec.EnumName).Append(".Unknown\"/>.</summary>\n");
        b.Append("    internal static ReadOnlySpan<byte> GetDefinition(").Append(spec.EnumName).Append(" preset)\n    {\n");
        b.Append("        if ((uint)preset >= ").Append(spec.TokensClass).Append(".Count)\n        {\n            return default;\n        }\n\n");
        b.Append("        ReadOnlySpan<int> starts = Starts;\n");
        b.Append("        return Data[starts[(int)preset]..starts[(int)preset + 1]];\n    }\n\n");
        b.Append("    /// <summary>Gets a name of the pool as ASCII bytes.</summary>\n");
        b.Append("    internal static ReadOnlySpan<byte> GetNameUtf8(int index)\n    {\n");
        b.Append("        ReadOnlySpan<ushort> starts = NameStarts;\n");
        b.Append("        return NameBytes[starts[index]..starts[index + 1]];\n    }\n\n");
        b.Append("    // Start of each definition in Data, and the end of the last one.\n");
        b.Append("    private static ReadOnlySpan<int> Starts =>\n    [\n");
        AppendNumbers(b, starts.Select(s => (long)s), 12);
        b.Append("    ];\n\n");
        b.Append("    // Start of each name in NameBytes, and the end of the last one.\n");
        b.Append("    private static ReadOnlySpan<ushort> NameStarts =>\n    [\n");
        AppendNumbers(b, nameStarts.Select(s => (long)s), 16);
        b.Append("    ];\n\n");
        b.Append("    // The names, sorted ordinally, without separators.\n");
        b.Append("    private static ReadOnlySpan<byte> NameBytes =>\n");
        AppendUtf8Literal(b, nameBytes.ToString());
        b.Append("    // The definitions in member order (").Append(data.Length.ToString(CultureInfo.InvariantCulture)).Append(" bytes).\n");
        b.Append("    private static ReadOnlySpan<byte> Data =>\n    [\n");
        AppendNumbers(b, data.Select(v => (long)v), 32);
        b.Append("    ];\n}\n");

        if (shape)
        {
            b.Append("\n/// <summary>The built-in guides of spec 09 section 6.6, numbered as the compiled definitions refer to them.</summary>\n");
            b.Append("internal static class PresetGeometryBuiltIns\n{\n");
            b.Append("    /// <summary>The number of built-in guides.</summary>\n");
            b.Append("    internal const int Count = ").Append(GeometryVocabulary.BuiltInGuides.Length.ToString(CultureInfo.InvariantCulture)).Append(";\n\n");
            b.Append("    private static readonly string[] s_names =\n    [\n");
            foreach (string name in GeometryVocabulary.BuiltInGuides)
            {
                b.Append("        \"").Append(name).Append("\",\n");
            }

            b.Append("    ];\n\n");
            b.Append("    /// <summary>Gets the name of a built-in guide.</summary>\n");
            b.Append("    internal static string GetName(int index)\n    {\n        return s_names[index];\n    }\n}\n");
        }

        return b.ToString();
    }

    private static void AppendNumbers(StringBuilder b, IEnumerable<long> values, int perLine)
    {
        int column = 0;
        foreach (long value in values)
        {
            b.Append(column == 0 ? "        " : " ").Append(value.ToString(CultureInfo.InvariantCulture)).Append(',');
            if (++column == perLine)
            {
                b.Append('\n');
                column = 0;
            }
        }

        if (column != 0)
        {
            b.Append('\n');
        }
    }

    private static void AppendUtf8Literal(StringBuilder b, string text)
    {
        const int Width = 100;
        if (text.Length == 0)
        {
            b.Append("        \"\"u8;\n\n");
            return;
        }

        for (int i = 0; i < text.Length; i += Width)
        {
            string chunk = text.Substring(i, Math.Min(Width, text.Length - i)).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
            b.Append(i == 0 ? "        \"" : "        + \"").Append(chunk).Append(i + Width >= text.Length ? "\"u8;\n\n" : "\"u8\n");
        }
    }
}
