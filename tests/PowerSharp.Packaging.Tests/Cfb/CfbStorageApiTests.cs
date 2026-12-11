// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderVersion = PowerSharp.Testing.Builders.CfbVersion;
using FileVersion = PowerSharp.Packaging.Cfb.CfbVersion;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// The storage API of a compound file: opening, creating, navigating by name under the format's comparison, opening streams, adding,
/// removing and replacing content, name validation, metadata and lifetime (T06.04.05, FR-PKG-336, FR-PKG-340, FR-PKG-341, FR-PKG-364,
/// FR-PKG-367).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-341")]
[Requirement("FR-PKG-364")]
public sealed class CfbStorageApiTests
{
    private static byte[] Pattern(int length, int seed = 1)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 7) + (i / 251) + seed) % 251);
        }

        return bytes;
    }

    private static Opened Open(CfbBuilder builder, ResourceLimits? limits = null)
    {
        return Open(builder.Build(), limits);
    }

    private static Opened Open(byte[] bytes, ResourceLimits? limits = null, Stream? source = null)
    {
        var sink = new RecordingDiagnosticsSink();
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        Stream stream = source ?? new MemoryStream(bytes);
        return new Opened(CompoundFile.Open(stream, scope), sink, scope, stream);
    }

    private static byte[] ReadAll(CfbStreamEntry stream)
    {
        using Stream content = stream.OpenRead();
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string[] Names(CfbStorage storage)
    {
        return [.. storage.Entries.Select(entry => entry.Name)];
    }

    // ------------------------------------------------------------------ open and navigate

    [TestMethod]
    public void Open_FileWithStoragesAndStreams_NavigatesByName()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Top", Pattern(10));
        CfbEntrySpec storage = builder.Root.AddStorage("Dir");
        storage.AddStream("Inner", Pattern(5000, 2));
        storage.AddStorage("Deeper").AddStream("Leaf", Pattern(70, 3));
        using Opened file = Open(builder);

        CfbStorage root = file.File.Root;

        Assert.AreEqual("Root Entry", root.Name);
        Assert.AreEqual(2, root.Entries.Count);
        CollectionAssert.AreEqual(Pattern(10), ReadAll(root.GetStream("Top")!));
        CfbStorage dir = root.GetStorage("Dir")!;
        CollectionAssert.AreEqual(Pattern(5000, 2), ReadAll(dir.GetStream("Inner")!));
        CollectionAssert.AreEqual(Pattern(70, 3), ReadAll(dir.GetStorage("Deeper")!.GetStream("Leaf")!));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Get_WrongKindOrMissingName_ReturnsNull()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("S", Pattern(3));
        builder.Root.AddStorage("D");
        using Opened file = Open(builder);

        Assert.IsNull(file.File.Root.GetStorage("S"));
        Assert.IsNull(file.File.Root.GetStream("D"));
        Assert.IsNull(file.File.Root.GetStream("Missing"));
        Assert.IsNull(file.File.Root.GetStorage(string.Empty));
    }

    [TestMethod]
    public void Get_NameThatDiffersInCase_FindsTheEntryUnderTheFormatsComparison()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", Pattern(8));
        builder.Root.AddStream("Ünï", Pattern(9));
        using Opened file = Open(builder);

        Assert.IsNotNull(file.File.Root.GetStream("POWERPOINT DOCUMENT"));
        Assert.IsNotNull(file.File.Root.GetStream("powerpoint document"));
        Assert.IsNotNull(file.File.Root.GetStream("üNÏ"));
        Assert.AreEqual("PowerPoint Document", file.File.Root.GetStream("powerpoint document")!.Name);
    }

    [TestMethod]
    public void Get_NullName_Throws()
    {
        using var file = CompoundFile.Create();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => file.Root.GetStream(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => file.Root.GetStorage(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => file.Root.Remove(null!));
    }

    [TestMethod]
    public void Entries_OfAnOpenedFile_AreInTheNameOrderOfTheFormat()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("zz", Pattern(1));
        builder.Root.AddStream("aaa", Pattern(1));
        builder.Root.AddStream("B", Pattern(1));
        builder.Root.AddStream("c", Pattern(1));
        builder.Root.AddStorage("A");
        using Opened file = Open(builder);

        // Shorter names first, then by code unit after uppercase mapping (spec 06 section 6.11).
        string[] expected = ["A", "B", "c", "zz", "aaa"];
        CollectionAssert.AreEqual(expected, Names(file.File.Root));
    }

    [TestMethod]
    public void Open_ManySiblings_AreListedInOrderAndFoundByEveryName()
    {
        var builder = new CfbBuilder();
        for (int i = 0; i < 300; i++)
        {
            builder.Root.AddStream("S" + i.ToString("D3", CultureInfo.InvariantCulture), Pattern(i % 90, i));
        }

        using Opened file = Open(builder);

        string[] names = Names(file.File.Root);
        string[] sorted = [.. names.Order(CfbNameComparer.Instance)];
        CollectionAssert.AreEqual(sorted, names);
        Assert.HasCount(300, names);
        for (int i = 0; i < 300; i++)
        {
            string name = "s" + i.ToString("D3", CultureInfo.InvariantCulture);
            CfbStreamEntry stream = file.File.Root.GetStream(name)!;
            Assert.IsNotNull(stream, name);
            CollectionAssert.AreEqual(Pattern(i % 90, i), ReadAll(stream), name);
        }
    }

    [TestMethod]
    public void Open_PropertySetStreamName_KeepsTheLeadingControlCharacter()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("\u0005SummaryInformation", Pattern(100));
        builder.Root.AddStream("\u0001CompObj", Pattern(30));
        using Opened file = Open(builder);

        CfbStreamEntry summary = file.File.Root.GetStream("\u0005SummaryInformation")!;

        Assert.IsNotNull(summary);
        Assert.AreEqual("\u0005SummaryInformation", summary.Name);
        Assert.IsNotNull(file.File.Root.GetStream("\u0001compobj"));
        Assert.IsNull(file.File.Root.GetStream("SummaryInformation"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Open_Version_IsThatOfTheFile(bool version4)
    {
        var builder = new CfbBuilder(version4 ? BuilderVersion.V4 : BuilderVersion.V3);
        builder.Root.AddStream("Data", Pattern(5000));
        using Opened file = Open(builder);

        Assert.AreEqual(version4 ? FileVersion.V4 : FileVersion.V3, file.File.Version);
        CollectionAssert.AreEqual(Pattern(5000), ReadAll(file.File.Root.GetStream("Data")!));
    }

    [TestMethod]
    public void Open_NestedStoragesThousandsDeep_BuildsWithoutRecursion()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec current = builder.Root;
        for (int depth = 0; depth < 2000; depth++)
        {
            current = current.AddStorage("D");
        }

        current.AddStream("Leaf", Pattern(40));
        using Opened file = Open(builder);

        CfbStorage storage = file.File.Root;
        for (int depth = 0; depth < 2000; depth++)
        {
            storage = storage.GetStorage("d")!;
            Assert.IsNotNull(storage);
        }

        CollectionAssert.AreEqual(Pattern(40), ReadAll(storage.GetStream("Leaf")!));
    }

    // ------------------------------------------------------------------ metadata

    [TestMethod]
    public void Open_EntryMetadata_IsExposed()
    {
        var created = new DateTime(2024, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        var modified = new DateTime(2025, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        var classId = new Guid("11223344-5566-7788-99aa-bbccddeeff00");
        var rootClass = new Guid("0003000c-0000-0000-c000-000000000046");
        var builder = new CfbBuilder();
        builder.Root.Clsid = rootClass.ToByteArray();
        CfbEntrySpec storage = builder.Root.AddStorage("Dir");
        storage.Clsid = classId.ToByteArray();
        storage.StateBits = 0x1234;
        storage.CreationTime = (ulong)created.ToFileTimeUtc();
        storage.ModifiedTime = (ulong)modified.ToFileTimeUtc();
        builder.Root.AddStream("Plain", Pattern(3));
        using Opened file = Open(builder);

        CfbStorage dir = file.File.Root.GetStorage("Dir")!;

        Assert.AreEqual(rootClass, file.File.Root.ClassId);
        Assert.AreEqual(classId, dir.ClassId);
        Assert.AreEqual(0x1234u, dir.StateBits);
        Assert.AreEqual(created, dir.CreationTimeUtc);
        Assert.AreEqual(DateTimeKind.Utc, dir.CreationTimeUtc!.Value.Kind);
        Assert.AreEqual(modified, dir.ModifiedTimeUtc);
        CfbStreamEntry plain = file.File.Root.GetStream("Plain")!;
        Assert.AreEqual(Guid.Empty, plain.ClassId);
        Assert.IsNull(plain.CreationTimeUtc);
        Assert.IsNull(plain.ModifiedTimeUtc);
    }

    [TestMethod]
    public void Open_TimeThatDateTimeCannotHold_ReadsAsNullAndIsKeptAsStored()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec storage = builder.Root.AddStorage("Dir");
        storage.CreationTime = ulong.MaxValue;
        storage.ModifiedTime = 0x7FFF_FFFF_FFFF_FFFF;
        using Opened file = Open(builder);

        CfbStorage dir = file.File.Root.GetStorage("Dir")!;

        Assert.IsNull(dir.CreationTimeUtc);
        Assert.IsNull(dir.ModifiedTimeUtc);
        Assert.AreEqual(ulong.MaxValue, ((CfbEntry)dir).CreationFileTime);
        Assert.AreEqual(0x7FFF_FFFF_FFFF_FFFFUL, ((CfbEntry)dir).ModifiedFileTime);
    }

    [TestMethod]
    public void Times_SetAndCleared_RoundTripAsUtc()
    {
        using var file = CompoundFile.Create();
        CfbStorage storage = file.Root.AddStorage("Dir");
        var local = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Local);

        storage.CreationTimeUtc = local;
        storage.ModifiedTimeUtc = new DateTime(2021, 5, 6, 7, 8, 9, DateTimeKind.Utc);

        Assert.AreEqual(local.ToUniversalTime(), storage.CreationTimeUtc);
        Assert.AreEqual((ulong)local.ToFileTimeUtc(), storage.CreationFileTime);
        Assert.AreEqual(new DateTime(2021, 5, 6, 7, 8, 9, DateTimeKind.Utc), storage.ModifiedTimeUtc);

        storage.CreationTimeUtc = null;

        Assert.IsNull(storage.CreationTimeUtc);
        Assert.AreEqual(0UL, storage.CreationFileTime);
    }

    [TestMethod]
    public void Times_BeforeTheFileTimeEpoch_AreRejected()
    {
        using var file = CompoundFile.Create();
        CfbStorage storage = file.Root.AddStorage("Dir");

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => storage.CreationTimeUtc = new DateTime(1600, 12, 31, 0, 0, 0, DateTimeKind.Utc));

        Assert.IsNull(storage.CreationTimeUtc);
    }

    [TestMethod]
    public void ClassIdAndStateBits_CanBeSet()
    {
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("S");
        var id = Guid.NewGuid();

        file.Root.ClassId = id;
        file.Root.StateBits = 7;
        stream.StateBits = 9;

        Assert.AreEqual(id, file.Root.ClassId);
        Assert.AreEqual(7u, file.Root.StateBits);
        Assert.AreEqual(9u, stream.StateBits);
    }

    // ------------------------------------------------------------------ create

    [TestMethod]
    public void Create_Default_IsAnEmptyVersion3File()
    {
        using var file = CompoundFile.Create();

        Assert.AreEqual(FileVersion.V3, file.Version);
        Assert.AreEqual("Root Entry", file.Root.Name);
        Assert.IsEmpty(file.Root.Entries);
        Assert.AreEqual(Guid.Empty, file.Root.ClassId);
        Assert.IsNull(file.Root.CreationTimeUtc);
    }

    [TestMethod]
    public void Create_Version4_IsVersion4()
    {
        using var file = CompoundFile.Create(FileVersion.V4);

        Assert.AreEqual(FileVersion.V4, file.Version);
    }

    [TestMethod]
    public void Create_UndefinedVersion_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompoundFile.Create((FileVersion)5));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompoundFile.Create((FileVersion)0));
    }

    // ------------------------------------------------------------------ add and name validation

    [TestMethod]
    public void Add_StoragesAndStreams_AreListedInTheNameOrderOfTheFormat()
    {
        using var file = CompoundFile.Create();

        _ = file.Root.AddStream("zz");
        CfbStorage a = file.Root.AddStorage("A");
        _ = file.Root.AddStream("aaa");
        _ = file.Root.AddStream("b");
        _ = a.AddStream("Inner");

        string[] expected = ["A", "b", "zz", "aaa"];

        CollectionAssert.AreEqual(expected, Names(file.Root));
        Assert.IsInstanceOfType<CfbStorage>(file.Root.Entries[0]);
        Assert.IsInstanceOfType<CfbStreamEntry>(file.Root.Entries[1]);
        Assert.AreSame(a, file.Root.GetStorage("a"));
        Assert.IsNotNull(a.GetStream("INNER"));
    }

    [TestMethod]
    public void Add_StreamToAnOpenedFile_IsNextToTheEntriesOfTheFile()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Old", Pattern(100));
        using Opened file = Open(builder);

        CfbStreamEntry added = file.File.Root.AddStream("New");
        added.SetContent(Pattern(7));

        string[] expected = ["New", "Old"];

        CollectionAssert.AreEqual(expected, Names(file.File.Root));
        CollectionAssert.AreEqual(Pattern(7), ReadAll(added));
        CollectionAssert.AreEqual(Pattern(100), ReadAll(file.File.Root.GetStream("Old")!));
    }

    [TestMethod]
    public void Add_NewStream_IsEmpty()
    {
        using var file = CompoundFile.Create();

        CfbStreamEntry stream = file.Root.AddStream("Empty");

        Assert.AreEqual(0, stream.Length);
        Assert.IsEmpty(ReadAll(stream));
        Assert.AreEqual(Guid.Empty, stream.ClassId);
    }

    [TestMethod]
    [DataRow("a")]
    [DataRow("Name With Spaces")]
    [DataRow("\u0005SummaryInformation")]
    [DataRow("\u0001Ole")]
    [DataRow("Ünï-çödé")]
    [DataRow("a.b-c_d#e$f%g&h")]
    public void Add_ValidName_IsAccepted(string name)
    {
        using var file = CompoundFile.Create();

        CfbStreamEntry stream = file.Root.AddStream(name);
        CfbStorage storage = file.Root.AddStorage(name + "x");

        Assert.AreEqual(name, stream.Name);
        Assert.AreEqual(name + "x", storage.Name);
    }

    [TestMethod]
    public void Add_NameOf31UnitsIsAcceptedAnd32IsNot()
    {
        using var file = CompoundFile.Create();

        CfbStreamEntry longest = file.Root.AddStream(new string('x', 31));
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStream(new string('y', 32)));

        Assert.AreEqual(31, longest.Name.Length);
        Assert.AreEqual("name", exception.ParamName);
        Assert.HasCount(1, file.Root.Entries);
    }

    [TestMethod]
    public void Add_SurrogatePairCountsAsTwoUnits()
    {
        using var file = CompoundFile.Create();
        string fifteenPairs = string.Concat(Enumerable.Repeat("\U0001F600", 15));
        string sixteenPairs = string.Concat(Enumerable.Repeat("\U0001F600", 16));

        CfbStreamEntry stream = file.Root.AddStream(fifteenPairs);

        Assert.AreEqual(30, stream.Name.Length);
        _ = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStream(sixteenPairs));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("a:b")]
    [DataRow("a!b")]
    [DataRow("/")]
    [DataRow("!")]
    [DataRow("a\0b")]
    [DataRow("\0")]
    public void Add_InvalidName_Throws(string name)
    {
        using var file = CompoundFile.Create();

        ArgumentException stream = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStream(name));
        ArgumentException storage = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStorage(name));

        Assert.AreEqual("name", stream.ParamName);
        Assert.AreEqual("name", storage.ParamName);
        Assert.IsEmpty(file.Root.Entries);
    }

    [TestMethod]
    public void Add_NullName_Throws()
    {
        using var file = CompoundFile.Create();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => file.Root.AddStream(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => file.Root.AddStorage(null!));
    }

    [TestMethod]
    [DataRow("Data", "Data")]
    [DataRow("Data", "DATA")]
    [DataRow("Data", "data")]
    [DataRow("é", "É")]
    [DataRow("straße", "STRAßE")]
    public void Add_NameThatEqualsAnotherUnderTheFormatsComparison_Throws(string first, string second)
    {
        using var file = CompoundFile.Create();
        _ = file.Root.AddStream(first);

        _ = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStream(second));
        _ = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStorage(second));

        Assert.HasCount(1, file.Root.Entries);
    }

    [TestMethod]
    public void Add_StorageNameThatAStreamHas_Throws()
    {
        using var file = CompoundFile.Create();
        _ = file.Root.AddStorage("Same");

        _ = Assert.ThrowsExactly<ArgumentException>(() => file.Root.AddStream("same"));
    }

    [TestMethod]
    public void Add_NameOfAnEntryOfAnOpenedFile_Throws()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Existing", Pattern(5));
        using Opened file = Open(builder);

        _ = Assert.ThrowsExactly<ArgumentException>(() => file.File.Root.AddStream("EXISTING"));
    }

    [TestMethod]
    public void Add_SameNameInDifferentStorages_IsFine()
    {
        using var file = CompoundFile.Create();
        CfbStorage one = file.Root.AddStorage("One");
        CfbStorage two = file.Root.AddStorage("Two");

        CfbStreamEntry first = one.AddStream("Data");
        CfbStreamEntry second = two.AddStream("Data");

        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void Open_NameThatThePolicyForbids_IsExposedAsStored()
    {
        // Validation is for names that are added; a file may hold names that this API would not accept.
        var builder = new CfbBuilder();
        builder.Root.AddStream("a:b!c", Pattern(4));
        using Opened file = Open(builder);

        Assert.IsNotNull(file.File.Root.GetStream("a:b!c"));
        Assert.AreEqual("a:b!c", file.File.Root.Entries.Single().Name);
    }

    // ------------------------------------------------------------------ remove

    [TestMethod]
    public void Remove_ExistingName_RemovesTheEntry()
    {
        using var file = CompoundFile.Create();
        _ = file.Root.AddStream("A");
        _ = file.Root.AddStream("Bb");
        _ = file.Root.AddStream("Ccc");

        bool removed = file.Root.Remove("bB");

        Assert.IsTrue(removed);
        string[] expected = ["A", "Ccc"];
        CollectionAssert.AreEqual(expected, Names(file.Root));
        Assert.IsNull(file.Root.GetStream("Bb"));
    }

    [TestMethod]
    public void Remove_MissingName_ReturnsFalse()
    {
        using var file = CompoundFile.Create();
        _ = file.Root.AddStream("A");

        Assert.IsFalse(file.Root.Remove("B"));
        Assert.IsFalse(file.Root.Remove(string.Empty));
        Assert.HasCount(1, file.Root.Entries);
    }

    [TestMethod]
    public void Remove_Storage_RemovesEverythingBelowIt()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec dir = builder.Root.AddStorage("Dir");
        dir.AddStream("Inner", Pattern(5000));
        builder.Root.AddStream("Keep", Pattern(3));
        using Opened file = Open(builder);
        CfbStreamEntry inner = file.File.Root.GetStorage("Dir")!.GetStream("Inner")!;

        Assert.IsTrue(file.File.Root.Remove("dir"));

        string[] expected = ["Keep"];

        CollectionAssert.AreEqual(expected, Names(file.File.Root));
        Assert.IsNull(file.File.Root.GetStorage("Dir"));
        // The entry that was taken out still reads its content: it keeps its place in the file.
        CollectionAssert.AreEqual(Pattern(5000), ReadAll(inner));
    }

    [TestMethod]
    public void Remove_ThenAddTheNameAgain_Works()
    {
        using var file = CompoundFile.Create();
        CfbStreamEntry first = file.Root.AddStream("Data");
        first.SetContent(Pattern(4));

        Assert.IsTrue(file.Root.Remove("Data"));
        CfbStreamEntry second = file.Root.AddStream("data");

        Assert.AreNotSame(first, second);
        Assert.AreEqual(0, second.Length);
        Assert.AreEqual("data", second.Name);
    }

    [TestMethod]
    public void Entries_IsASnapshot()
    {
        using var file = CompoundFile.Create();
        _ = file.Root.AddStream("A");
        IReadOnlyList<CfbEntry> before = file.Root.Entries;

        _ = file.Root.AddStream("B");
        _ = file.Root.Remove("A");

        Assert.HasCount(1, before);
        Assert.AreEqual("A", before[0].Name);
        Assert.AreEqual("B", file.Root.Entries.Single().Name);
    }

    // ------------------------------------------------------------------ content

    [TestMethod]
    public void SetContent_Bytes_AreCopied()
    {
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("S");
        byte[] bytes = [1, 2, 3, 4];

        stream.SetContent(bytes);
        bytes[0] = 99;

        Assert.AreEqual(4, stream.Length);
        byte[] expected = [1, 2, 3, 4];
        CollectionAssert.AreEqual(expected, ReadAll(stream));
    }

    [TestMethod]
    public void SetContent_Empty_MakesTheStreamEmpty()
    {
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("S");
        stream.SetContent(Pattern(10));

        stream.SetContent(ReadOnlyMemory<byte>.Empty);

        Assert.AreEqual(0, stream.Length);
        Assert.IsEmpty(ReadAll(stream));
    }

    [TestMethod]
    public void SetContent_OnAStreamOfAnOpenedFile_ReplacesItButNotWhatWasOpened()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(6000));
        using Opened file = Open(builder);
        CfbStreamEntry stream = file.File.Root.GetStream("Data")!;
        using Stream before = stream.OpenRead();

        stream.SetContent(Pattern(11, 5));

        Assert.AreEqual(11, stream.Length);
        CollectionAssert.AreEqual(Pattern(11, 5), ReadAll(stream));
        Assert.AreEqual(6000, before.Length);
        byte[] old = new byte[6000];
        before.ReadExactly(old);
        CollectionAssert.AreEqual(Pattern(6000), old);
    }

    [TestMethod]
    public void SetContent_BlobOfAStore_IsReadFromTheStore()
    {
        using var store = new BlobStore();
        byte[] data = Pattern(9000, 4);
        BlobId id = store.Add(data);
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("Blob");

        stream.SetContent(id, store);

        Assert.AreEqual(9000, stream.Length);
        CollectionAssert.AreEqual(data, ReadAll(stream));
    }

    [TestMethod]
    public void SetContent_BlobThatTheStoreDoesNotHave_Throws()
    {
        using var store = new BlobStore();
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("Blob");
        stream.SetContent(Pattern(5));

        _ = Assert.ThrowsExactly<KeyNotFoundException>(() => stream.SetContent(BlobId.Compute(Pattern(77)), store));

        CollectionAssert.AreEqual(Pattern(5), ReadAll(stream));
    }

    [TestMethod]
    public void SetContent_BlobSource_IsReadFromTheSource()
    {
        using var store = new BlobStore();
        BlobId id = store.Add(Pattern(300, 8));
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("Source");

        stream.SetContent(store.Get(id));

        Assert.AreEqual(300, stream.Length);
        CollectionAssert.AreEqual(Pattern(300, 8), ReadAll(stream));
    }

    [TestMethod]
    public void SetContent_NullArguments_Throw()
    {
        using var store = new BlobStore();
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("S");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => stream.SetContent(default, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => stream.SetContent((IBlobSource)null!));
    }

    [TestMethod]
    public void OpenRead_ReturnsIndependentReadOnlySeekableStreams()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(5000));
        using Opened file = Open(builder);
        CfbStreamEntry entry = file.File.Root.GetStream("Data")!;

        using Stream one = entry.OpenRead();
        using Stream two = entry.OpenRead();
        one.Seek(4000, SeekOrigin.Begin);

        Assert.IsTrue(one.CanRead);
        Assert.IsTrue(one.CanSeek);
        Assert.IsFalse(one.CanWrite);
        Assert.AreEqual(0, two.Position);
        Assert.AreEqual(Pattern(5000)[0], two.ReadByte());
        Assert.AreEqual(Pattern(5000)[4000], one.ReadByte());
        Assert.AreEqual(5000, entry.Length);
    }

    [TestMethod]
    public void OpenRead_MemoryContent_IsReadOnly()
    {
        using var file = CompoundFile.Create();
        CfbStreamEntry stream = file.Root.AddStream("S");
        stream.SetContent(Pattern(20));

        using Stream content = stream.OpenRead();

        Assert.IsFalse(content.CanWrite);
        Assert.AreEqual(20, content.Length);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => content.WriteByte(1));
    }

    // ------------------------------------------------------------------ laziness, damage and limits

    [TestMethod]
    public void Open_FileWithALargeStream_ReadsNoneOfItsData()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Big", Pattern(2_000_000));
        builder.Root.AddStream("Small", Pattern(50));
        byte[] bytes = builder.Build();
        using var counting = new CountingStream(new MemoryStream(bytes));
        using Opened file = Open(bytes, source: counting);

        CfbStreamEntry big = file.File.Root.GetStream("Big")!;
        long afterOpen = counting.BytesRead;

        Assert.IsLessThan(200_000, afterOpen, "Opening the file must not read stream data.");
        Assert.AreEqual(2_000_000, big.Length);
        Assert.IsLessThan(400_000, counting.BytesRead, "Asking for the length reads the chain, not the data.");
        byte[] content = ReadAll(big);
        Assert.IsGreaterThanOrEqualTo(2_000_000, counting.BytesRead);
        CollectionAssert.AreEqual(Pattern(2_000_000), content);
    }

    [TestMethod]
    public void OpenRead_StreamWithACorruptChain_FailsThereAndNotWhenTheFileIsOpened()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec bad = builder.Root.AddStream("Bad", Pattern(6000));
        builder.Root.AddStream("Good", Pattern(6000, 2));
        uint start = builder.BuildLayout().GetStartSector(bad);
        builder.FatOverrides[start + 3] = start + 1;
        using Opened file = Open(builder);
        file.Sink.AssertNone();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => file.File.Root.GetStream("Bad")!.OpenRead());

        Assert.AreEqual("PS0671", exception.Code.Value);
        CollectionAssert.AreEqual(Pattern(6000, 2), ReadAll(file.File.Root.GetStream("Good")!));
    }

    [TestMethod]
    public void Length_StreamOverTheLimit_Throws()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Big", Pattern(5000));
        builder.Root.AddStream("Small", Pattern(100));
        using Opened file = Open(builder, ResourceLimits.Server with { MaxCfbStreamBytes = 4999 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.File.Root.GetStream("Big")!.Length);

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(100, file.File.Root.GetStream("Small")!.Length);
    }

    [TestMethod]
    public void Open_MoreEntriesThanTheLimit_Throws()
    {
        var builder = new CfbBuilder();
        for (int i = 0; i < 10; i++)
        {
            builder.Root.AddStream("S" + i.ToString(CultureInfo.InvariantCulture), Pattern(3));
        }

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Open(builder, ResourceLimits.Server with { MaxCfbDirectoryEntries = 5 }));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Open_TruncatedFile_ReportsAndReadsWhatIsThere()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(30));
        byte[] bytes = builder.Build();
        byte[] truncated = bytes[..(bytes.Length - 100)];

        using Opened file = Open(truncated);

        Assert.IsNotNull(file.File.Root.GetStream("Data"));
        Assert.IsTrue(file.Sink.Codes.Contains("PS0675"), string.Join(",", file.Sink.Codes));
    }

    [TestMethod]
    public void Open_NotACompoundFile_FailsWithPs0671()
    {
        byte[] bytes = Pattern(2000);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Open(bytes));

        Assert.AreEqual("PS0671", exception.Code.Value);
    }

    [TestMethod]
    public void Open_Arguments_AreChecked()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var builder = new CfbBuilder();
        builder.Root.AddStream("S", Pattern(3));
        using var forward = new ForwardOnlyStream(builder.Build());

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CompoundFile.Open(null!, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CompoundFile.Open(new MemoryStream(), null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => CompoundFile.Open(forward, scope));
    }

    [TestMethod]
    public void Open_Cancelled_Throws()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("S", Pattern(3));
        using var source = new CancellationTokenSource();
        source.Cancel();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()), cancellation: source.Token);

        _ = Assert.Throws<OperationCanceledException>(() => CompoundFile.Open(new MemoryStream(builder.Build()), scope));
        scope.Dispose();
    }

    // ------------------------------------------------------------------ lifetime

    [TestMethod]
    public void Dispose_EndsTheUseOfTheFileButNotOfTheSource()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(5000));
        builder.Root.AddStorage("Dir");
        Opened file = Open(builder);
        CfbStorage root = file.File.Root;
        CfbStreamEntry stream = root.GetStream("Data")!;

        file.File.Dispose();
        file.File.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => file.File.Root);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.OpenRead());
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Length);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.SetContent(Pattern(3)));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => root.AddStream("New"));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => root.AddStorage("New"));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => root.Remove("Dir"));
        Assert.IsTrue(file.Source.CanRead, "The file does not own the stream it was opened from.");
        file.Scope.Dispose();
        file.Source.Dispose();
    }

    [TestMethod]
    public void Version_OfADisposedFile_StillReads()
    {
        var file = CompoundFile.Create(FileVersion.V4);

        file.Dispose();

        Assert.AreEqual(FileVersion.V4, file.Version);
    }

    // ------------------------------------------------------------------ helpers

    private sealed class Opened : IDisposable
    {
        public Opened(CompoundFile file, RecordingDiagnosticsSink sink, OperationScope scope, Stream source)
        {
            File = file;
            Sink = sink;
            Scope = scope;
            Source = source;
        }

        public CompoundFile File { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public Stream Source { get; }

        public void Dispose()
        {
            File.Dispose();
            Scope.Dispose();
            Source.Dispose();
        }
    }

    // A seekable stream that counts the bytes that were read from it.
    private sealed class CountingStream : Stream
    {
        private readonly Stream _inner;

        public CountingStream(Stream inner)
        {
            _inner = inner;
        }

        public long BytesRead { get; private set; }

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = _inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            int read = _inner.Read(buffer);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    // A stream that cannot seek.
    private sealed class ForwardOnlyStream : Stream
    {
        private readonly MemoryStream _inner;

        public ForwardOnlyStream(byte[] bytes)
        {
            _inner = new MemoryStream(bytes);
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
