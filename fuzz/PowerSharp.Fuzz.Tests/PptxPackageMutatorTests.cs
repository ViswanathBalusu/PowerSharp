// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the structure-aware mutator for PPTX packages (T21.18.01, TR-PPTX-012, FR-TST-212): that it edits the ZIP entries, the content types, the relationships, the
/// XML structure, the attribute values and the MCE blocks of the seed packages, that it stays within the length limit, and that it is a function of the seed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PPTX-012")]
public sealed class PptxPackageMutatorTests
{
    private const int MaxLength = 4096;
    private const string Package = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static readonly XNamespace s_relationships = Package;
    private static readonly XNamespace s_types = ContentTypes;
    private static readonly XNamespace s_mce = PptxCatalog.Mce;

    private sealed record Rel(string Rels, string Id, string Type, string Target, string Mode);

    private static MutationContext Context(long seed)
    {
        return new MutationContext(new FuzzRandom(seed), MaxLength, PptxSeedPackages.Dictionary.Select(static token => Encoding.UTF8.GetBytes(token)).ToArray());
    }

    private static PptxPackage Open(int template)
    {
        return PptxPackage.TryParse(PptxSeedPackages.Templates[template].Span) ?? throw new InvalidOperationException("The seed is not an archive.");
    }

    private static List<(string Name, byte[] Content)> Snapshot(PptxPackage package)
    {
        return [.. package.Entries.Select(static entry => (PptxPackage.NameOf(entry), PptxPackage.ContentOf(entry) ?? []))];
    }

    private static bool Same(List<(string Name, byte[] Content)> first, List<(string Name, byte[] Content)> second)
    {
        return first.Count == second.Count && first.Zip(second).All(static pair => pair.First.Name == pair.Second.Name && pair.First.Content.AsSpan().SequenceEqual(pair.Second.Content));
    }

    private static XDocument Xml(PptxPackage package, string name)
    {
        ZipEntryModel? entry = package.Find(name);
        Assert.IsNotNull(entry, name);
        return XDocument.Parse(Encoding.UTF8.GetString(PptxPackage.ContentOf(entry)!));
    }

    /// <summary>Runs an operation on each seed with seeds 1 to 60 until it changes the package, and returns the package before and after.</summary>
    private static (PptxPackage Before, PptxPackage After) Apply(PptxOperation operation, int template, out long seed)
    {
        for (seed = 1; seed <= 60; seed++)
        {
            PptxPackage before = Open(template);
            PptxPackage after = Open(template);
            if (operation(after, Context(seed)) && !Same(Snapshot(before), Snapshot(after)))
            {
                return (before, after);
            }
        }

        throw new AssertFailedException($"The operation changed nothing in 60 tries on seed package {template}.");
    }

    private static (PptxPackage Before, PptxPackage After) Apply(PptxOperation operation)
    {
        return Apply(operation, 1, out _);
    }

    private static List<Rel> Relationships(PptxPackage package)
    {
        List<Rel> all = [];
        foreach (ZipEntryModel entry in package.Entries.Where(static entry => PptxPackage.IsRelationships(PptxPackage.NameOf(entry))))
        {
            foreach (XElement relationship in XDocument.Parse(Encoding.UTF8.GetString(PptxPackage.ContentOf(entry)!)).Descendants(s_relationships + "Relationship"))
            {
                all.Add(new Rel(PptxPackage.NameOf(entry), (string?)relationship.Attribute("Id") ?? "-", (string?)relationship.Attribute("Type") ?? "-", (string?)relationship.Attribute("Target") ?? "-", (string?)relationship.Attribute("TargetMode") ?? "-"));
            }
        }

        return all;
    }

    private static List<string> TypeItems(PptxPackage package)
    {
        return [.. Xml(package, PptxPackage.ContentTypesName).Root!.Elements().Select(static item => item.Name.LocalName + "|" + string.Join('|', item.Attributes().Select(static attribute => attribute.Name.LocalName + "=" + attribute.Value)))];
    }

    private static int ElementCount(PptxPackage package)
    {
        return package.Entries.Where(static entry => PptxPackage.IsXmlPart(PptxPackage.NameOf(entry))).Sum(entry => XDocument.Parse(Encoding.UTF8.GetString(PptxPackage.ContentOf(entry)!)).Descendants().Count());
    }

    // ------------------------------------------------------------------ the seed packages

    [TestMethod]
    public void SeedPackages_AreConformingArchivesBelowTheLengthLimit()
    {
        Assert.HasCount(4, PptxSeedPackages.Templates);
        foreach (ReadOnlyMemory<byte> seed in PptxSeedPackages.Templates)
        {
            Assert.IsLessThanOrEqualTo(4096, seed.Length);
            var package = PptxPackage.TryParse(seed.Span);
            Assert.IsNotNull(package);
            Assert.IsTrue(package.Entries.Count >= 10);
            Assert.IsNotNull(package.Find(PptxPackage.ContentTypesName));
            Assert.IsNotNull(package.Find("_rels/.rels"));
            Assert.IsNotNull(package.Find("ppt/presentation.xml"));
            foreach (ZipEntryModel entry in package.Entries.Where(static entry => PptxPackage.IsXmlPart(PptxPackage.NameOf(entry)) || PptxPackage.IsRelationships(PptxPackage.NameOf(entry))))
            {
                _ = XDocument.Parse(Encoding.UTF8.GetString(PptxPackage.ContentOf(entry)!));
            }
        }
    }

    [TestMethod]
    public void SeedPackages_HaveTheBlocksTheMutatorEdits()
    {
        Assert.IsNotNull(Xml(Open(1), "ppt/slides/slide1.xml").Descendants(s_mce + "AlternateContent").SingleOrDefault());
        Assert.IsNotNull(Open(2).Find("ppt/notesSlides/notesSlide1.xml"));
        Assert.IsNotNull(Open(2).Find("ppt/comments/comment1.xml"));
        Assert.Contains("purl.oclc.org/ooxml/presentationml/main", Encoding.UTF8.GetString(PptxPackage.ContentOf(Open(3).Find("ppt/slides/slide1.xml")!)!));
    }

    // ------------------------------------------------------------------ the families

    [TestMethod]
    public void ZipEntries_RemoveDuplicateRenameAndAdd_ChangeTheListOfParts()
    {
        (PptxPackage before, PptxPackage after) = Apply(PptxEntryOperations.RemovePart);
        Assert.AreEqual(before.Entries.Count - 1, after.Entries.Count);

        (before, after) = Apply(PptxEntryOperations.DuplicatePart);
        Assert.AreEqual(before.Entries.Count + 1, after.Entries.Count);

        (before, after) = Apply(PptxEntryOperations.AddOrphanPart);
        Assert.AreEqual(before.Entries.Count + 1, after.Entries.Count);
        string added = after.Entries.Select(PptxPackage.NameOf).Except(before.Entries.Select(PptxPackage.NameOf)).Single();
        Assert.IsFalse(Relationships(after).Any(relationship => relationship.Target.EndsWith(added[(added.LastIndexOf('/') + 1)..], StringComparison.Ordinal)), "Nothing leads to an orphan.");

        (before, after) = Apply(PptxEntryOperations.RenamePart);
        Assert.AreEqual(before.Entries.Count, after.Entries.Count);
        Assert.AreEqual(1, after.Entries.Select(PptxPackage.NameOf).Except(before.Entries.Select(PptxPackage.NameOf)).Count());

        (before, after) = Apply(PptxEntryOperations.SwapPartNames);
        CollectionAssert.AreEquivalent(before.Entries.Select(PptxPackage.NameOf).ToArray(), after.Entries.Select(PptxPackage.NameOf).ToArray());
        Assert.IsFalse(before.Entries.Select(PptxPackage.NameOf).SequenceEqual(after.Entries.Select(PptxPackage.NameOf)));
    }

    [TestMethod]
    public void ZipEntries_ContentAcrossReorderGarbleAndTruncate_ChangeWhatAPartHolds()
    {
        (PptxPackage before, PptxPackage after) = Apply(PptxEntryOperations.CopyContentAcross);
        List<(string Name, byte[] Content)> changed = [.. Snapshot(after).Zip(Snapshot(before)).Where(static pair => !pair.First.Content.AsSpan().SequenceEqual(pair.Second.Content)).Select(static pair => pair.First)];
        Assert.HasCount(1, changed);
        Assert.IsTrue(Snapshot(before).Any(part => part.Content.AsSpan().SequenceEqual(changed[0].Content) && part.Name != changed[0].Name), "The content of another part.");

        (before, after) = Apply(PptxEntryOperations.ReorderParts);
        CollectionAssert.AreEquivalent(before.Entries.Select(PptxPackage.NameOf).ToArray(), after.Entries.Select(PptxPackage.NameOf).ToArray());
        Assert.IsFalse(before.Entries.Select(PptxPackage.NameOf).SequenceEqual(after.Entries.Select(PptxPackage.NameOf)));

        (before, after) = Apply(PptxEntryOperations.GarblePart);
        Assert.AreEqual(1, Snapshot(after).Zip(Snapshot(before)).Count(static pair => !pair.First.Content.AsSpan().SequenceEqual(pair.Second.Content)));

        (before, after) = Apply(PptxEntryOperations.TruncatePart);
        Assert.AreEqual(1, Snapshot(after).Zip(Snapshot(before)).Count(static pair => pair.First.Content.Length < pair.Second.Content.Length));
    }

    [TestMethod]
    public void ContentTypes_ChangeRemoveAddAndConflict_EditTheItems()
    {
        (PptxPackage before, PptxPackage after) = Apply(PptxOpcOperations.ChangeContentType);
        List<string> was = TypeItems(before);
        List<string> now = TypeItems(after);
        Assert.AreEqual(was.Count, now.Count);
        Assert.AreEqual(1, now.Zip(was).Count(static pair => pair.First != pair.Second));

        (before, after) = Apply(PptxOpcOperations.RemoveContentType);
        Assert.AreEqual(TypeItems(before).Count - 1, TypeItems(after).Count);

        (before, after) = Apply(PptxOpcOperations.AddOverride);
        Assert.AreEqual(TypeItems(before).Count + 1, TypeItems(after).Count);
        Assert.AreEqual(1, TypeItems(after).Except(TypeItems(before)).Count(static item => item.StartsWith("Override|", StringComparison.Ordinal)));

        (before, after) = Apply(PptxOpcOperations.ChangeDefaultExtension);
        Assert.AreNotEqual(string.Join('\n', TypeItems(before)), string.Join('\n', TypeItems(after)));

        (before, after) = Apply(PptxOpcOperations.ConflictingContentType);
        Assert.AreEqual(TypeItems(before).Count + 1, TypeItems(after).Count);

        (before, after) = Apply(PptxOpcOperations.RemoveContentTypesPart);
        Assert.IsNull(after.Find(PptxPackage.ContentTypesName));
        Assert.AreEqual(before.Entries.Count - 1, after.Entries.Count);

        (before, after) = Apply(PptxOpcOperations.MutateContentTypesXml);
        Assert.AreNotEqual(0, PptxPackage.ContentOf(after.Find(PptxPackage.ContentTypesName)!)!.Length);
    }

    [TestMethod]
    public void Relationships_ChangeTypeTargetModeAndId_EditOneRelationship()
    {
        (PptxPackage before, PptxPackage after) = Apply(PptxOpcOperations.ChangeRelationshipType);
        List<Rel> was = Relationships(before);
        List<Rel> now = Relationships(after);
        Assert.AreEqual(was.Count, now.Count);
        Assert.AreEqual(1, now.Zip(was).Count(static pair => pair.First.Type != pair.Second.Type));
        Assert.IsTrue(now.Zip(was).All(static pair => pair.First.Id == pair.Second.Id && pair.First.Target == pair.Second.Target));

        (before, after) = Apply(PptxOpcOperations.RetargetRelationship);
        was = Relationships(before);
        now = Relationships(after);
        Assert.AreEqual(was.Count, now.Count);
        Assert.IsTrue(now.Zip(was).Count(static pair => pair.First.Target != pair.Second.Target) <= 1);
        Assert.IsTrue(now.Zip(was).All(static pair => pair.First.Type == pair.Second.Type));

        (before, after) = Apply(PptxOpcOperations.ChangeTargetMode, 1, out _);
        Assert.AreNotEqual(string.Join('\n', Relationships(before).Select(static r => r.Mode)), string.Join('\n', Relationships(after).Select(static r => r.Mode)));

        (before, after) = Apply(PptxOpcOperations.ChangeRelationshipId);
        Assert.AreNotEqual(string.Join('\n', Relationships(before).Select(static r => r.Id + r.Type + r.Target)), string.Join('\n', Relationships(after).Select(static r => r.Id + r.Type + r.Target)));
    }

    [TestMethod]
    public void Relationships_AddRemoveSwapAndCreate_ChangeTheGraph()
    {
        (PptxPackage before, PptxPackage after) = Apply(PptxOpcOperations.AddRelationships);
        Assert.IsGreaterThan(Relationships(before).Count, Relationships(after).Count);

        (before, after) = Apply(PptxOpcOperations.RemoveRelationship);
        Assert.IsLessThan(Relationships(before).Count, Relationships(after).Count);

        (before, after) = Apply(PptxOpcOperations.RemoveRelationshipAttribute);
        Assert.AreEqual(Relationships(before).Count, Relationships(after).Count);
        Assert.IsTrue(Relationships(after).Any(static r => r.Id == "-" || r.Type == "-" || r.Target == "-"));

        (before, after) = Apply(PptxOpcOperations.SwapRelationshipTargets);
        Assert.AreEqual(Relationships(before).Count, Relationships(after).Count);
        CollectionAssert.AreEquivalent(Relationships(before).Select(static r => r.Target).ToArray(), Relationships(after).Select(static r => r.Target).ToArray());

        (before, after) = Apply(PptxOpcOperations.CreateRelationshipsPart, 2, out _);
        Assert.AreEqual(before.Entries.Count + 1, after.Entries.Count);
        Assert.IsGreaterThan(Relationships(before).Count, Relationships(after).Count);

        (before, after) = Apply(PptxOpcOperations.RemoveRelationshipsPart);
        Assert.AreEqual(before.Entries.Count - 1, after.Entries.Count);

        (before, after) = Apply(PptxOpcOperations.MutateRelationshipsXml);
        Assert.IsFalse(Same(Snapshot(before), Snapshot(after)));
    }

    [TestMethod]
    public void XmlStructure_TreeEdits_KeepTheDocumentWellFormedAndChangeItsShape()
    {
        int changed = 0;
        for (int template = 0; template < 4; template++)
        {
            for (long seed = 1; seed <= 80; seed++)
            {
                PptxPackage before = Open(template);
                PptxPackage after = Open(template);
                if (!PptxXmlOperations.EditTree(after, Context(seed)))
                {
                    continue;
                }

                // Every part still parses: the tree edits move, copy and remove elements and carry the declarations that they need.
                Assert.IsGreaterThan(0, ElementCount(after));
                changed += Same(Snapshot(before), Snapshot(after)) ? 0 : 1;
            }
        }

        Assert.IsGreaterThan(200, changed);
    }

    [TestMethod]
    public void XmlStructure_TreeEdits_ReachShapesGroupsContainersAndGrafts()
    {
        int baseline = ElementCount(Open(1));
        int more = 0;
        int fewer = 0;
        int deep = 0;
        for (long seed = 1; seed <= 300; seed++)
        {
            PptxPackage after = Open(1);
            if (!PptxXmlOperations.EditTree(after, Context(seed)))
            {
                continue;
            }

            int elements = ElementCount(after);
            more += elements > baseline ? 1 : 0;
            fewer += elements < baseline ? 1 : 0;
            deep += after.Entries.Any(entry => PptxPackage.IsXmlPart(PptxPackage.NameOf(entry)) && XDocument.Parse(Encoding.UTF8.GetString(PptxPackage.ContentOf(entry)!)).Descendants().Any(element => element.Ancestors().Count() > 14)) ? 1 : 0;
        }

        Assert.IsGreaterThan(30, more, "Shapes repeat and groups nest.");
        Assert.IsGreaterThan(10, fewer, "Containers are removed.");
        Assert.IsGreaterThan(5, deep, "Groups nest deeply.");
    }

    [TestMethod]
    public void XmlStructure_TheXmlMutator_ChangesAPart()
    {
        (PptxPackage before, PptxPackage after) = Apply(PptxXmlOperations.MutateXmlStructure);
        Assert.AreEqual(1, Snapshot(after).Zip(Snapshot(before)).Count(static pair => !pair.First.Content.AsSpan().SequenceEqual(pair.Second.Content)));
    }

    [TestMethod]
    public void AttributeValues_Change_KeepTheElementsAndChangeValues()
    {
        for (int template = 0; template < 4; template++)
        {
            (PptxPackage before, PptxPackage after) = Apply(PptxXmlOperations.ChangeAttributeValues, template, out _);
            Assert.AreEqual(ElementCount(before), ElementCount(after), "Only attributes change.");
            Assert.IsGreaterThan(0, Snapshot(after).Zip(Snapshot(before)).Count(static pair => !pair.First.Content.AsSpan().SequenceEqual(pair.Second.Content)));
        }

        // Boundary values reach the attributes: a value outside the range of 32 bits or a token of an enumeration appears in some run.
        string[] edges = ["2147483648", "9223372036854775807", "-27273042329600", "NaN", "rId99", "ctrTitle", "99999999999999999999"];
        HashSet<string> seen = [];
        for (long seed = 1; seed <= 400; seed++)
        {
            PptxPackage after = Open(0);
            if (!PptxXmlOperations.ChangeAttributeValues(after, Context(seed)))
            {
                continue;
            }

            string text = string.Concat(Snapshot(after).Select(static part => Encoding.UTF8.GetString(part.Content)));
            foreach (string edge in edges.Where(edge => text.Contains($"=\"{edge}\"", StringComparison.Ordinal)))
            {
                _ = seen.Add(edge);
            }
        }

        Assert.IsGreaterThan(3, seen.Count, string.Join(',', seen));
    }

    [TestMethod]
    public void MceBlocks_AreWrappedEditedAndMisplaced()
    {
        // A block is added to a package that has none.
        (PptxPackage before, PptxPackage after) = Apply(PptxXmlOperations.EditMarkupCompatibility, 0, out _);
        Assert.IsFalse(Snapshot(before).Any(static part => Encoding.UTF8.GetString(part.Content).Contains(PptxCatalog.Mce, StringComparison.Ordinal)));
        Assert.IsTrue(Snapshot(after).Any(static part => Encoding.UTF8.GetString(part.Content).Contains(PptxCatalog.Mce, StringComparison.Ordinal)));

        // Over many runs on a package that has a block: the block gets a second choice, loses its fallback or its choices, nests in itself, and the directives change.
        HashSet<string> observed = [];
        int blocks = Open(1).Entries.Sum(static entry => Encoding.UTF8.GetString(PptxPackage.ContentOf(entry)!).Split("<mc:AlternateContent").Length - 1);
        Assert.AreEqual(1, blocks);
        for (long seed = 1; seed <= 600; seed++)
        {
            PptxPackage after2 = Open(1);
            if (!PptxXmlOperations.EditMarkupCompatibility(after2, Context(seed)))
            {
                continue;
            }

            string slide = Encoding.UTF8.GetString(PptxPackage.ContentOf(after2.Find("ppt/slides/slide1.xml")!)!);
            int count = slide.Split("<mc:AlternateContent").Length - 1;
            _ = count > 1 ? observed.Add("more blocks") : observed.Add("no more");
            _ = slide.Contains("mc:Ignorable=\"", StringComparison.Ordinal) ? observed.Add("ignorable") : observed.Add("no ignorable");
            _ = slide.Contains("<mc:Fallback", StringComparison.Ordinal) ? observed.Add("fallback") : observed.Add("no fallback");
            _ = slide.Contains("mc:MustUnderstand", StringComparison.Ordinal) ? observed.Add("must understand") : observed.Add("no must understand");
            _ = slide.Contains("mc:ProcessContent", StringComparison.Ordinal) ? observed.Add("process content") : observed.Add("no process content");
            _ = slide.Contains("mc:PreserveElements", StringComparison.Ordinal) ? observed.Add("preserve elements") : observed.Add("no preserve elements");
            _ = slide.Contains("Requires=\"undeclared\"", StringComparison.Ordinal) ? observed.Add("undeclared requires") : observed.Add("no undeclared requires");
            _ = slide.Contains("<mc:Choice Requires=\"p14\"><mc:AlternateContent>", StringComparison.Ordinal) || slide.Contains("<mc:Choice Requires=\"p14\"><p:sp>", StringComparison.Ordinal) ? observed.Add("shape in choice") : observed.Add("other");
        }

        foreach (string wanted in new[] { "more blocks", "no more", "ignorable", "fallback", "no fallback", "must understand", "process content", "preserve elements", "undeclared requires" })
        {
            Assert.Contains(wanted, observed, $"No run produced: {wanted}.");
        }
    }

    // ------------------------------------------------------------------ the mutator

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutator_IsAStructureMutatorOfThePptxFormatOnly()
    {
        var mutator = new PptxPackageMutator();

        Assert.AreEqual("pptx-package", mutator.Name);
        Assert.AreEqual(MutatorKind.Structure, mutator.Kind);
        Assert.IsTrue(mutator.AppliesTo(FuzzInputFormat.Pptx));
        Assert.IsFalse(Enum.GetValues<FuzzInputFormat>().Where(static format => format != FuzzInputFormat.Pptx).Any(mutator.AppliesTo));
        Assert.IsFalse(new ZipMutator().AppliesTo(FuzzInputFormat.Pptx));
        Assert.IsTrue(DefaultMutators.All.Any(static candidate => candidate is PptxPackageMutator));
        Assert.IsGreaterThan(25, PptxPackageMutator.OperationCount);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PptxPackageMutator(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PptxPackageMutator(101));
    }

    [TestMethod]
    [Requirement("SR-TST-006")]
    public void Mutate_IsAFunctionOfTheInputAndTheSeed()
    {
        var mutator = new PptxPackageMutator();
        foreach (ReadOnlyMemory<byte> seed in PptxSeedPackages.Templates)
        {
            byte[] first = Chain(mutator, seed.ToArray(), 4242, 60);
            byte[] second = Chain(mutator, seed.ToArray(), 4242, 60);
            byte[] other = Chain(mutator, seed.ToArray(), 4243, 60);

            CollectionAssert.AreEqual(first, second);
            CollectionAssert.AreNotEqual(first, other);
        }
    }

    [TestMethod]
    public void Mutate_AnyInput_StaysWithinTheLengthLimitAndChangesIt()
    {
        var mutator = new PptxPackageMutator();
        byte[][] inputs = [.. PptxSeedPackages.Templates.Select(static seed => seed.ToArray()), [], [0x50, 0x4B], new byte[300], Encoding.UTF8.GetBytes("<p:sld/>"), ZipFuzz.MinimalPackage()];
        int unchanged = 0;
        int total = 0;
        foreach (byte[] input in inputs)
        {
            for (long seed = 1; seed <= 150; seed++)
            {
                byte[] output = mutator.Mutate(input, Context(seed));

                Assert.IsLessThanOrEqualTo(MaxLength, output.Length);
                total++;
                unchanged += output.AsSpan().SequenceEqual(input) ? 1 : 0;
            }
        }

        Assert.IsLessThan(total / 10, unchanged, $"{unchanged} of {total} calls gave back the input.");
    }

    [TestMethod]
    public void Mutate_Chains_StayWithinTheLengthLimitAndKeepMostPackagesReadable()
    {
        var mutator = new PptxPackageMutator();
        int readable = 0;
        int total = 0;
        foreach (ReadOnlyMemory<byte> seed in PptxSeedPackages.Templates)
        {
            for (long run = 1; run <= 25; run++)
            {
                byte[] current = seed.ToArray();
                MutationContext context = Context(run * 31);
                for (int step = 0; step < 40; step++)
                {
                    current = mutator.Mutate(current, context);

                    Assert.IsLessThanOrEqualTo(MaxLength, current.Length);
                }

                total++;
                readable += PptxPackage.TryParse(current) is not null ? 1 : 0;
            }
        }

        Assert.IsGreaterThan(total / 2, readable, $"{readable} of {total} chains end in an archive.");
    }

    [TestMethod]
    public void Mutate_ZeroContainerPercent_NeverDamagesTheZipStructureOfAPackage()
    {
        var mutator = new PptxPackageMutator(0);
        for (long seed = 1; seed <= 200; seed++)
        {
            byte[] output = mutator.Mutate(PptxSeedPackages.Templates[(int)(seed % 4)].Span, Context(seed));

            Assert.IsNotNull(PptxPackage.TryParse(output), $"Seed {seed} damaged the archive.");
        }
    }

    [TestMethod]
    public void Mutate_EveryOperationOfTheTable_ChangesSomePackage()
    {
        PptxOperation[] operations =
        [
            PptxEntryOperations.RemovePart, PptxEntryOperations.DuplicatePart, PptxEntryOperations.RenamePart, PptxEntryOperations.SwapPartNames, PptxEntryOperations.ReorderParts,
            PptxEntryOperations.AddOrphanPart, PptxEntryOperations.CopyContentAcross, PptxEntryOperations.GarblePart, PptxEntryOperations.TruncatePart,
            PptxOpcOperations.ChangeContentType, PptxOpcOperations.RemoveContentType, PptxOpcOperations.AddOverride, PptxOpcOperations.ChangeDefaultExtension,
            PptxOpcOperations.ConflictingContentType, PptxOpcOperations.MutateContentTypesXml, PptxOpcOperations.RemoveContentTypesPart,
            PptxOpcOperations.ChangeRelationshipType, PptxOpcOperations.RetargetRelationship, PptxOpcOperations.ChangeTargetMode, PptxOpcOperations.ChangeRelationshipId,
            PptxOpcOperations.RemoveRelationshipAttribute, PptxOpcOperations.AddRelationships, PptxOpcOperations.RemoveRelationship, PptxOpcOperations.SwapRelationshipTargets,
            PptxOpcOperations.CreateRelationshipsPart, PptxOpcOperations.RemoveRelationshipsPart, PptxOpcOperations.MutateRelationshipsXml,
            PptxXmlOperations.MutateXmlStructure, PptxXmlOperations.EditTree, PptxXmlOperations.ChangeAttributeValues, PptxXmlOperations.EditMarkupCompatibility,
        ];

        foreach (PptxOperation operation in operations)
        {
            bool changed = false;
            for (int template = 0; template < 4 && !changed; template++)
            {
                for (long seed = 1; seed <= 60 && !changed; seed++)
                {
                    PptxPackage before = Open(template);
                    PptxPackage after = Open(template);
                    changed = operation(after, Context(seed)) && !Same(Snapshot(before), Snapshot(after));
                }
            }

            Assert.IsTrue(changed, $"{operation.Method.Name} changed none of the seed packages.");
        }
    }

    [TestMethod]
    public void Mutate_OperationsOnAPackageWithoutTheirTarget_ReturnFalse()
    {
        PptxPackage empty = PptxPackage.TryParse(ZipFuzz.Archive(ZipFuzz.Stored("a.bin", "x")).AsSpan())!;
        MutationContext context = Context(1);

        Assert.IsFalse(PptxOpcOperations.ChangeContentType(empty, context));
        Assert.IsFalse(PptxOpcOperations.ChangeRelationshipType(empty, context));
        Assert.IsFalse(PptxOpcOperations.AddRelationships(empty, context));
        Assert.IsFalse(PptxOpcOperations.RemoveRelationshipsPart(empty, context));
        Assert.IsFalse(PptxXmlOperations.EditTree(empty, context));
        Assert.IsFalse(PptxXmlOperations.ChangeAttributeValues(empty, context));
        Assert.IsFalse(PptxXmlOperations.EditMarkupCompatibility(empty, context));
        Assert.IsFalse(PptxEntryOperations.RemovePart(empty, context));
    }

    [TestMethod]
    public void RelativePath_AndDamagedName_FollowThePartNameRules()
    {
        Assert.AreEqual("../slideLayouts/slideLayout1.xml", PptxEntryOperations.RelativePath("ppt/slides/", "ppt/slideLayouts/slideLayout1.xml"));
        Assert.AreEqual("slides/slide1.xml", PptxEntryOperations.RelativePath("ppt/", "ppt/slides/slide1.xml"));
        Assert.AreEqual("ppt/presentation.xml", PptxEntryOperations.RelativePath(string.Empty, "ppt/presentation.xml"));
        Assert.AreEqual("_rels/slide1.xml.rels", PptxOpcOperationsRelsName("slide1.xml"));
        Assert.AreEqual("ppt/slides/_rels/slide1.xml.rels", PptxOpcOperationsRelsName("ppt/slides/slide1.xml"));
        for (long seed = 1; seed <= 100; seed++)
        {
            Assert.AreNotEqual("ppt/slides/slide1.xml", PptxEntryOperations.DamagedName("ppt/slides/slide1.xml", new FuzzRandom(seed)));
        }
    }

    private static string PptxOpcOperationsRelsName(string partName)
    {
        return PptxOpcOperations.RelsNameOf(partName);
    }

    private static byte[] Chain(PptxPackageMutator mutator, byte[] input, long seed, int steps)
    {
        MutationContext context = Context(seed);
        byte[] current = input;
        for (int i = 0; i < steps; i++)
        {
            current = mutator.Mutate(current, context);
        }

        return current;
    }
}
