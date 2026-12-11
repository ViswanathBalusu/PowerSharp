// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>The bugs that <see cref="PlantedZipBugTarget"/> can contain (TR-TST-004: a crash on a specific structure per input format).</summary>
internal enum PlantedZipBug
{
    /// <summary>Two entries with one name: the target keeps a dictionary by name.</summary>
    DuplicateNames,

    /// <summary>A central directory record points beyond the end of the data.</summary>
    OffsetBeyondEnd,

    /// <summary>An entry claims to inflate to more than a hundred times its compressed size.</summary>
    RatioBomb,

    /// <summary>A Zip64 end record whose size field is not 44.</summary>
    Zip64RecordSize,

    /// <summary>An entry name with a parent-directory segment.</summary>
    TraversalName,

    /// <summary>The end record counts more entries than the central directory holds.</summary>
    EntryCountMismatch,
}

/// <summary>
/// A ZIP target that reads the central directory safely and throws an exception that the oracle does not accept when the one planted
/// structure appears, so that a test can check that the ZIP mutator reaches it.
/// </summary>
internal sealed class PlantedZipBugTarget(PlantedZipBug bug, IReadOnlyList<ReadOnlyMemory<byte>> seeds) : IFuzzTarget
{
    public string Name => "planted-zip-" + bug.ToString().ToLowerInvariant();

    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => seeds;

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        var facts = ZipFacts.TryRead(input);
        if (facts is null)
        {
            return new FuzzRunResult(0, "invalid");
        }

        if (HasBug(facts))
        {
            Crash(bug);
        }

        return new FuzzRunResult(facts.Entries.Count, "ok");
    }

    private bool HasBug(ZipFacts facts)
    {
        return bug switch
        {
            PlantedZipBug.DuplicateNames => facts.Entries.GroupBy(static entry => entry.NameText, StringComparer.Ordinal).Any(static group => group.Count() > 1),
            PlantedZipBug.OffsetBeyondEnd => facts.Entries.Any(entry => entry.Offset >= facts.Length),
            PlantedZipBug.RatioBomb => facts.Entries.Any(static entry => entry.Method == 8 && entry.CompressedSize > 0 && entry.UncompressedSize / 100UL >= entry.CompressedSize),
            PlantedZipBug.Zip64RecordSize => facts.HasZip64Locator && facts.Zip64RecordSizeLow != 44,
            PlantedZipBug.TraversalName => facts.Entries.Any(static entry => entry.NameText.Contains("../", StringComparison.Ordinal)),
            _ => facts.TotalEntriesField > facts.Entries.Count,
        };
    }

    private static void Crash(PlantedZipBug bug)
    {
        throw new InvalidOperationException("planted zip bug: " + bug);
    }
}

/// <summary>The bugs that <see cref="PlantedXmlBugTarget"/> can contain.</summary>
internal enum PlantedXmlBug
{
    /// <summary>A <c>cx</c> attribute beyond the 32-bit range, which a reader that parses it as <see cref="int"/> would get wrong.</summary>
    CoordinateBeyondInt32,

    /// <summary>Elements nested more than 100 deep.</summary>
    DeepNesting,

    /// <summary>A <c>Requires</c> attribute of an <c>mc:Choice</c> that names a prefix that is not declared on the element.</summary>
    McePrefixUndeclared,

    /// <summary>A document that is not UTF-8 and has a byte order mark.</summary>
    ByteOrderMark,

    /// <summary>An element with the same name as its parent.</summary>
    NestedSameName,

    /// <summary>A sibling element repeated more than 20 times.</summary>
    WideSiblings,
}

/// <summary>
/// An XML target that reads a document with <see cref="XmlReader"/> (the reader's own <see cref="XmlException"/> is an outcome) and throws
/// when the one planted structure appears in a document that parses.
/// </summary>
internal sealed class PlantedXmlBugTarget(PlantedXmlBug bug, IReadOnlyList<ReadOnlyMemory<byte>> seeds) : IFuzzTarget
{
    public string Name => "planted-xml-" + bug.ToString().ToLowerInvariant();

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => seeds;

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersInDocument = 1_000_000 };
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        int depth = 0;
        int maxDepth = 0;
        bool bad = false;
        Dictionary<string, int> siblings = new(StringComparer.Ordinal);
        Stack<Dictionary<string, int>> siblingStack = [];
        Stack<string> names = [];
        try
        {
            using var reader = XmlReader.Create(stream, settings);
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        bad |= IsPlantedElement(reader, names, siblings);
                        if (!reader.IsEmptyElement)
                        {
                            depth++;
                            maxDepth = Math.Max(maxDepth, depth);
                            siblingStack.Push(siblings);
                            siblings = new Dictionary<string, int>(StringComparer.Ordinal);
                            names.Push(reader.Name);
                        }

                        break;
                    case XmlNodeType.EndElement:
                        depth--;
                        siblings = siblingStack.Pop();
                        _ = names.Pop();
                        break;
                    default:
                        break;
                }
            }
        }
        catch (XmlException)
        {
            return new FuzzRunResult(maxDepth, "xml-error");
        }

        bool encodedWithBom = input.Length >= 2 && ((input[0] == 0xFF && input[1] == 0xFE) || (input[0] == 0xFE && input[1] == 0xFF));
        if (bad || (bug == PlantedXmlBug.DeepNesting && maxDepth > 100) || (bug == PlantedXmlBug.ByteOrderMark && encodedWithBom))
        {
            Crash(bug);
        }

        return new FuzzRunResult(maxDepth, "ok");
    }

    private bool IsPlantedElement(XmlReader reader, Stack<string> names, Dictionary<string, int> siblings)
    {
        switch (bug)
        {
            case PlantedXmlBug.CoordinateBeyondInt32:
                string? cx = reader.GetAttribute("cx");
                return cx is not null && long.TryParse(cx, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out long value) && value > int.MaxValue;
            case PlantedXmlBug.McePrefixUndeclared:
                if (reader.LocalName == "Choice" && reader.NamespaceURI == "http://schemas.openxmlformats.org/markup-compatibility/2006")
                {
                    string? requires = reader.GetAttribute("Requires");
                    return requires is not null && requires.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(prefix => reader.LookupNamespace(prefix) is null);
                }

                return false;
            case PlantedXmlBug.NestedSameName:
                return names.Count > 0 && names.Peek() == reader.Name;
            case PlantedXmlBug.WideSiblings:
                siblings[reader.Name] = siblings.GetValueOrDefault(reader.Name) + 1;
                return siblings[reader.Name] > 20;
            default:
                return false;
        }
    }

    private static void Crash(PlantedXmlBug bug)
    {
        throw new InvalidOperationException("planted xml bug: " + bug);
    }
}

/// <summary>Text helpers for the seeds of the mutator tests.</summary>
internal static class MutatorSeeds
{
    public static IReadOnlyList<ReadOnlyMemory<byte>> Xml(params string[] documents)
    {
        return [.. documents.Select(static document => new ReadOnlyMemory<byte>(Encoding.UTF8.GetBytes(document)))];
    }
}
