// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// Entry names never reach the file system (T06.01.10, FR-PKG-036, NFR-NFR-172): the public surface of <c>PowerSharp.Packaging</c> has no
/// member that creates, opens or writes files or directories, the compiled assembly references no path or file-system API except the
/// registry of temporary files whose names the registry makes itself, every call of that registry takes only constants, and zip-slip names
/// of every shape (relative, absolute, drive, UNC, device, alternate data stream, percent-encoded and Unicode look-alikes) create nothing on
/// disk when an archive that carries them is read or written.
/// </summary>
/// <remarks>
/// Any extraction helper that is added later must show up here first: a public member that looks like one fails
/// <see cref="PublicSurface_HasNoMemberThatWritesTheFileSystem"/> until it is listed in <see cref="s_reviewedExtractors"/> together with the
/// tests that prove it maps names through <c>PartName</c> and rejects results outside the target directory (FR-PKG-036).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-036")]
[Requirement("NFR-NFR-172")]
public sealed partial class EntryNameSafetyTests
{
    // Public members that extract entries to the file system and have been reviewed: each must map names through PartName and reject results
    // outside the target directory, with its own tests. There is none; FR-PKG-036 allows an extraction helper only in the future.
    private static readonly HashSet<string> s_reviewedExtractors = new(StringComparer.Ordinal);

    // Public members with a string parameter whose name looks like a path but is only a hint that is read as text, never opened: the format
    // detector takes the name of the input for its extension rule (FR-PKG-409), and a relationship carries its Target as text that is resolved
    // against a part name and never opened (FR-PKG-153, FR-PKG-155). OpcPart.OpenWrite is the name spec 06 section 3.3 gives to the stream that
    // replaces the content of a part: it writes to the package's blob store, never to a path (FR-PKG-183). The compiled-assembly test proves that
    // no file API is called.
    private static readonly HashSet<string> s_reviewedNameHints = new(StringComparer.Ordinal)
    {
        "PowerSharp.Packaging.Opc.OpcPart.OpenWrite: the name looks like an extractor or a file writer",
        "PowerSharp.Packaging.Detection.FormatDetector.Detect: string parameter fileName looks like a path",
        "PowerSharp.Packaging.Opc.Relationship.get_Target: string property Target looks like a path",
        "PowerSharp.Packaging.Opc.Relationship.Deconstruct: string parameter Target looks like a path",
        "PowerSharp.Packaging.Opc.Relationship..ctor: string parameter Target looks like a path",
        "PowerSharp.Packaging.Opc.RelationshipCollection.Add: string parameter target looks like a path",
    };

    // Types whose members create, open, enumerate or resolve paths and files, or run processes: the compiled assembly must not refer to them.
    private static readonly HashSet<string> s_bannedTypes = new(StringComparer.Ordinal)
    {
        "System.IO.File",
        "System.IO.Directory",
        "System.IO.Path",
        "System.IO.FileInfo",
        "System.IO.DirectoryInfo",
        "System.IO.FileSystemInfo",
        "System.IO.FileSystemWatcher",
        "System.IO.Enumeration.FileSystemEnumerable`1",
        "System.IO.Enumeration.FileSystemEntry",
        "System.IO.Enumeration.FileSystemName",
        "System.IO.MemoryMappedFiles.MemoryMappedFile",
        "System.IO.Compression.ZipFile",
        "System.IO.Compression.ZipFileExtensions",
        "System.Diagnostics.Process",
        "System.Diagnostics.ProcessStartInfo",
        "PowerSharp.Primitives.IO.AtomicFileWriter",
        "PowerSharp.Primitives.IO.TemporaryDirectoryDefaults",
        "PowerSharp.Primitives.Resources.FileSystemResourceResolver",
        "PowerSharp.Primitives.Resources.FileSystemResolverOptions",
        "PowerSharp.Primitives.Resources.PathSafety",
    };

    // Members of the temporary file registry that the package layer may call: the registry names the files itself.
    private static readonly HashSet<string> s_allowedRegistryMembers = new(StringComparer.Ordinal) { "Create", "Delete" };

    private static readonly Regex s_extractorName = ExtractorNameRegex();
    private static readonly Regex s_pathParameterName = PathParameterNameRegex();
    private static readonly Regex s_registryCall = RegistryCallRegex();

    private static readonly Assembly s_assembly = typeof(DeterministicZipWriter).Assembly;

    private static readonly byte[] s_payload = [1, 2, 3, 4, 5, 6, 7, 8];

    // ---- the public surface ----

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void PublicSurface_HasNoMemberThatWritesTheFileSystem()
    {
        List<string> findings = [];
        int members = 0;
        foreach (Type type in s_assembly.GetExportedTypes())
        {
            foreach (string finding in Classify(type, countMembers: () => members++))
            {
                findings.Add(finding);
            }
        }

        Assert.IsGreaterThan(50, members, "The reflection walk must see the surface; an empty walk proves nothing.");
        string[] unreviewed = [.. findings.Where(static f => !s_reviewedExtractors.Contains(f.Split(':')[0]) && !s_reviewedNameHints.Contains(f))];
        Assert.IsEmpty(unreviewed, "Public members that look like they write the file system (FR-PKG-036): " + string.Join("; ", unreviewed)
            + ". An extraction helper must map names through PartName, reject results outside the target directory, and be listed in "
            + nameof(s_reviewedExtractors) + " with its tests.");
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void PublicSurface_TheEntryNameParametersAreNotPathParameters()
    {
        MethodInfo createEntry = typeof(DeterministicZipWriter).GetMethod(nameof(DeterministicZipWriter.CreateEntry))!;

        Assert.AreEqual("itemName", createEntry.GetParameters()[0].Name);
        Assert.IsEmpty(Classify(typeof(DeterministicZipWriter), countMembers: static () => { }), "The writer takes streams and item names only.");
        Assert.IsFalse(s_pathParameterName.IsMatch("itemName"));
        Assert.IsFalse(s_pathParameterName.IsMatch("name"));
        Assert.IsFalse(s_pathParameterName.IsMatch("partName"));
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Classifier_FlagsExtractionAndPathMembers()
    {
        string[] findings = [.. Classify(typeof(HostileSurface), countMembers: static () => { })];

        string joined = string.Join("|", findings);
        foreach (string expected in new[]
        {
            "ExtractToDirectory", "SaveToFile", "OpenWritable", "WriteInto", "DumpTo", "ToDisk", "Handle", "Unpack", "get_OutputPath",
        })
        {
            StringAssert.Contains(joined, "." + expected, "The classifier must flag " + expected + ".");
        }

        Assert.IsFalse(findings.Any(static f => f.Contains(".Safe", StringComparison.Ordinal)), "Members that take streams and item names are not flagged.");
    }

    // ---- the compiled assembly ----

    [TestMethod]
    [Requirement("FR-PKG-036")]
    [Requirement("NFR-NFR-172")]
    public void CompiledAssembly_ReferencesNoPathOrFileApi()
    {
        List<string> references = [];
        int count = 0;
        using FileStream file = File.OpenRead(s_assembly.Location);
        using var pe = new PEReader(file);
        MetadataReader metadata = pe.GetMetadataReader();
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            count++;
            MemberReference member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }

            TypeReference type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
            string typeName = QualifiedName(metadata, type);
            string memberName = metadata.GetString(member.Name);
            if (s_bannedTypes.Contains(typeName))
            {
                references.Add(typeName + "." + memberName);
            }
            else if (typeName == "System.IO.FileStream" && memberName == ".ctor")
            {
                // Only the registry may open a file, and it hands the stream over: no code here may name a path to FileStream.
                references.Add(typeName + "." + memberName);
            }
            else if (typeName == "PowerSharp.Primitives.Operations.TemporaryFileRegistry"
                && !memberName.StartsWith("get_", StringComparison.Ordinal)
                && !s_allowedRegistryMembers.Contains(memberName))
            {
                references.Add(typeName + "." + memberName);
            }
        }

        Assert.IsGreaterThan(200, count, "The metadata walk must see the references; an empty walk proves nothing.");
        Assert.IsEmpty(references, "The package layer must not touch paths or files: " + string.Join(", ", references));
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void CompiledAssembly_TheTemporaryFileRegistryIsStillUsedThroughTheSpool()
    {
        // The scan above would pass vacuously if the spool had stopped using the registry or the scan had stopped seeing it.
        using FileStream file = File.OpenRead(s_assembly.Location);
        using var pe = new PEReader(file);
        MetadataReader metadata = pe.GetMetadataReader();
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            MemberReference member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind == HandleKind.TypeReference
                && QualifiedName(metadata, metadata.GetTypeReference((TypeReferenceHandle)member.Parent)) == "PowerSharp.Primitives.Operations.TemporaryFileRegistry")
            {
                _ = seen.Add(metadata.GetString(member.Name));
            }
        }

        Assert.Contains("Create", seen);
    }

    // ---- the source ----

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Source_EveryTemporaryFileCallTakesOnlyConstantsAndTheDirectoryOption()
    {
        string root = Path.Combine(FindRepositoryRoot(), "src", "PowerSharp.Packaging");
        string[] files = [.. Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(static f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal))];
        Assert.IsGreaterThan(10, files.Length);

        List<string> findings = [];
        int creates = 0;
        foreach (string file in files)
        {
            string code = MaskCommentsAndStrings(File.ReadAllText(file));
            foreach (Match match in s_registryCall.Matches(code))
            {
                string method = match.Groups["method"].Value;
                string[] arguments = SplitArguments(match.Groups["args"].Value);
                string where = Path.GetFileName(file) + ":" + method;
                if (method == "Create")
                {
                    creates++;
                    foreach (string argument in arguments)
                    {
                        if (!IsSafeCreateArgument(argument))
                        {
                            findings.Add(where + "(" + argument + ")");
                        }
                    }
                }
                else if (method == "Delete")
                {
                    // Deleting is for a file that the registry created, by the path the stream reports.
                    if (arguments is not [var path] || path is not ("path" or "file.Name" or "_file.Name"))
                    {
                        findings.Add(where + "(" + match.Groups["args"].Value + ")");
                    }
                }
                else
                {
                    findings.Add(where);
                }
            }
        }

        Assert.IsGreaterThan(0, creates, "The scan must find the call of the spool.");
        Assert.IsEmpty(findings, "Temporary files are named by the registry from a constant prefix and the configured directory only: " + string.Join("; ", findings));
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Source_TheScanRecognizesUnsafeCalls()
    {
        const string Unsafe = """
            _scope.TemporaryFiles.Create(itemName, null, FileOptions.None);
            _scope.TemporaryFiles.Create(TemporaryFileNamePrefix + entry.Name);
            _scope.TemporaryFiles.Register(entryPath);
            // _scope.TemporaryFiles.Create(commented, out);
            """;
        string code = MaskCommentsAndStrings(Unsafe);

        Match[] matches = [.. s_registryCall.Matches(code).Cast<Match>()];

        Assert.HasCount(3, matches);
        Assert.IsFalse(IsSafeCreateArgument(SplitArguments(matches[0].Groups["args"].Value)[0]));
        Assert.IsFalse(IsSafeCreateArgument(SplitArguments(matches[1].Groups["args"].Value)[0]));
        Assert.AreEqual("Register", matches[2].Groups["method"].Value);
        Assert.IsTrue(IsSafeCreateArgument("TemporaryFileNamePrefix"));
        Assert.IsTrue(IsSafeCreateArgument("_storage.TemporaryDirectory"));
        Assert.IsTrue(IsSafeCreateArgument("FileOptions.DeleteOnClose"));
        Assert.IsTrue(IsSafeCreateArgument("FileOptions.DeleteOnClose | FileOptions.Asynchronous"));
        Assert.IsTrue(IsSafeCreateArgument("\"\""));
    }

    // ---- hostile names against the reader ----

    [TestMethod]
    [Requirement("FR-PKG-035")]
    [Requirement("FR-PKG-036")]
    public void Read_ZipSlipNames_CreateNothingOnDisk()
    {
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        string[] names = [.. HostileNames(marker)];
        Assert.IsGreaterThan(40, names.Length);

        foreach (string name in names)
        {
            var builder = new ZipBuilder();
            builder.Add("[Content_Types].xml", s_payload);
            builder.Add(name, s_payload);
            builder.Add("ppt/presentation.xml", s_payload);

            Evaluation result = Evaluate(builder.Build());

            Assert.AreEqual(name, result.Directory.Entries[1].Name, "The decoded name is kept as it is; it is data, not a path.");
            Assert.IsTrue(result.Validity.Entries[0].IsReadable, name);
            Assert.IsTrue(result.Validity.Entries[2].IsReadable, name);
            ZipEntryDisposition expected = name.EndsWith('/')
                ? ZipEntryDisposition.Folder
                : ZipEntryValidity.IsValidItemName(name) ? ZipEntryDisposition.Readable : ZipEntryDisposition.InvalidName;
            Assert.AreEqual(expected, result.Validity.Entries[1].Disposition, Printable(name));
            Assert.AreEqual(expected == ZipEntryDisposition.InvalidName ? 1 : 0, result.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0613"), Printable(name));
        }

        AssertNothingCreated(marker, sandbox);
    }

    [TestMethod]
    [Requirement("FR-PKG-035")]
    [Requirement("FR-PKG-036")]
    public void Read_TheNamesThatTheSpecRejects_AreIgnoredWithPs0613()
    {
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        string[] rejected =
        [
            "../" + marker + "/x.xml",
            "..\\" + marker + "\\x.xml",
            "a/../../" + marker + "/x.xml",
            "a/./" + marker,
            "/" + marker + "/x.xml",
            "//" + marker + "/share/x.xml",
            "\\\\" + marker + "\\share\\x.xml",
            "\\\\?\\C:\\" + marker + "\\x.xml",
            "\\\\.\\" + marker,
            "C:/" + marker + "/x.xml",
            "C:\\" + marker + "\\x.xml",
            "c:" + marker + ".xml",
            marker + "\0.xml",
            "a/" + marker + "\0/x.xml",
            marker + "\r\n.xml",
            marker + "\u001B.xml",
            marker + "\u0085.xml",
            marker + "//x.xml",
        ];

        foreach (string name in rejected)
        {
            Evaluation result = Evaluate(NewArchive(name));

            Assert.AreEqual(ZipEntryDisposition.InvalidName, result.Validity.Entries[1].Disposition, Printable(name));
            Assert.AreEqual(-1, result.Validity.Entries[1].DataOffset, Printable(name));
            Assert.IsTrue(result.Validity.Entries[0].IsReadable, Printable(name) + ": the other entry stays readable.");
            Assert.AreEqual(1, result.Validity.ReadableCount, Printable(name));
            Diagnostic diagnostic = result.Sink.Diagnostics.Single();
            Assert.AreEqual("PS0613", diagnostic.Code.Value, Printable(name));
            Assert.IsFalse(diagnostic.Location!.PartName!.Any(char.IsControl), "The name in the diagnostic is sanitized.");
        }

        AssertNothingCreated(marker, sandbox);
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Read_NamesThatOnlyAWindowsPathLayerWouldInterpret_StayOpaqueData()
    {
        // Device names, alternate data streams, short names, trailing dots and spaces, percent-encoding and look-alike characters carry no
        // ZIP-level meaning: the item name is data that is never turned into a path, so they are kept exactly and create nothing.
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        string[] opaque =
        [
            "CON", "NUL", "aux.xml", "COM1", "LPT1.txt", "ppt/PRN.xml", "CONIN$", "CONOUT$",
            marker + ".xml:stream", marker + ".xml::$DATA", "x/" + marker + ":Zone.Identifier", marker + "~1/x.xml", marker + "./x.xml", marker + " /x.xml",
            marker + ".xml.", marker + ".xml ",
            "%2e%2e/" + marker + "/x.xml", "..%2f" + marker + ".xml", "%2e%2e%5c" + marker, "..../" + marker + ".xml",
            "\uFF0E\uFF0E/" + marker + "/x.xml", "\u2025/" + marker + "/x.xml", "\uFF0F" + marker + ".xml", "\uFF3C" + marker + ".xml",
            "\u2215" + marker + ".xml", "\u2216" + marker + ".xml", "\u29F8" + marker + ".xml", "\uFF1A" + marker + ".xml", "\u202E" + marker + "lmx.exe",
            "\u2024\u2024/" + marker + ".xml", "\u0130" + marker + ".xml", "\uD83D\uDE00/" + marker + ".xml",
        ];

        foreach (string name in opaque)
        {
            Evaluation result = Evaluate(NewArchive(name));

            Assert.AreEqual(name, result.Directory.Entries[1].Name, Printable(name));
            Assert.IsTrue(result.Validity.Entries[1].IsReadable, Printable(name));
            Assert.IsEmpty(result.Sink.Diagnostics, Printable(name));
        }

        AssertNothingCreated(marker, sandbox);
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Read_FolderItemsWithZipSlipNames_AreSetAsideAndNoDirectoryIsCreated()
    {
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        var builder = new ZipBuilder();
        builder.Add(new ZipEntrySpec("../" + marker + "/", []));
        builder.Add(new ZipEntrySpec("/" + marker + "-abs/", []));
        builder.Add(new ZipEntrySpec("C:/" + marker + "-drive/", []));
        builder.Add(new ZipEntrySpec("a/../../" + marker + "-up/", []));
        builder.Add("ppt/a.xml", s_payload);

        Evaluation result = Evaluate(builder.Build());

        Assert.AreEqual(1, result.Validity.ReadableCount);
        for (int i = 0; i < 4; i++)
        {
            Assert.AreEqual(ZipEntryDisposition.Folder, result.Validity.Entries[i].Disposition);
        }

        AssertNothingCreated(marker, sandbox);
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Read_ALocalHeaderNameDifferentFromTheCentralName_IsNeverConsulted()
    {
        // The central directory decides the name; a hostile name in the local header must not become a path or change the verdict.
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        var spec = new ZipEntrySpec("ppt/slide1.xml", s_payload)
        {
            NameBytes = Encoding.UTF8.GetBytes("../" + marker + "/slide1.xml"),
            CentralNameBytes = Encoding.UTF8.GetBytes("ppt/slide1.xml"),
        };
        var builder = new ZipBuilder();
        builder.Add(spec);

        Evaluation result = Evaluate(builder.Build());

        Assert.AreEqual("ppt/slide1.xml", result.Directory.Entries[0].Name);
        Assert.IsEmpty(result.Sink.Diagnostics.Where(static d => d.Code.Value == "PS0613"));
        AssertNothingCreated(marker, sandbox);
    }

    [TestMethod]
    [Requirement("FR-PKG-036")]
    public void Read_EveryEntryOfAHostileArchive_LeavesTheTemporaryDirectoryAndTheWorkingDirectoryUntouched()
    {
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        string working = Environment.CurrentDirectory;
        string[] before = Snapshot(working);
        var builder = new ZipBuilder();
        foreach (string name in HostileNames(marker))
        {
            builder.Add(name, s_payload);
        }

        Evaluation result = Evaluate(builder.Build());

        Assert.IsGreaterThan(0, result.Validity.ReadableCount);
        CollectionAssert.AreEquivalent(before, Snapshot(working), "The working directory is unchanged.");
        AssertNothingCreated(marker, sandbox);
    }

    // ---- hostile names against the writer ----

    [TestMethod]
    [Requirement("FR-PKG-036")]
    [Requirement("FR-PKG-059")]
    public void Write_ZipSlipNamesSpilledToTemporaryFiles_NameTheFilesFromTheRegistryOnly()
    {
        string marker = NewMarker();
        using var sandbox = new TestTempDirectory();
        string target = sandbox.GetPath("target");
        _ = Directory.CreateDirectory(target);
        var options = new ZipWriteOptions
        {
            CompressionLevel = 0,
            TemporaryStorage = new BlobStoreOptions { MaxInMemoryBytes = 1_000, TemporaryDirectory = target },
        };
        string[] names = [.. HostileNames(marker).Where(static n => !n.EndsWith('/'))];
        byte[] noise = new byte[3_000];
        TestRandom.Create().NextBytes(noise);
        Regex registryName = TemporaryFileNameRegex();

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        byte[] archive;
        using (var output = new MemoryStream())
        {
            using (var writer = new DeterministicZipWriter(output, options, scope))
            {
                foreach (string name in names)
                {
                    using (Stream entry = writer.CreateEntry(name))
                    {
                        entry.Write(noise);
                    }

                    string[] files = Directory.GetFileSystemEntries(target);
                    Assert.HasCount(1, files, "One temporary file of the operation, reused for the next entries: " + Printable(name));
                    Assert.IsTrue(registryName.IsMatch(Path.GetFileName(files[0])), "The registry named the file: " + files[0]);
                    Assert.IsFalse(files[0].Contains(marker, StringComparison.Ordinal), "The entry name is not part of the path.");
                }

                writer.Finish();
            }

            archive = output.ToArray();
        }

        Assert.IsEmpty(Directory.GetFileSystemEntries(target), "Disposing the writer deletes the temporary file.");
        Assert.AreEqual(0, scope.TemporaryFiles.Count);
        Evaluation result = Evaluate(archive);
        Assert.HasCount(names.Length, result.Directory.Entries);
        foreach (int index in Enumerable.Range(0, names.Length))
        {
            Assert.AreEqual(names[index], result.Directory.Entries[index].Name, "The name is stored as UTF-8 bytes in the archive and nowhere else.");
        }

        AssertNothingCreated(marker, sandbox);
    }

    // ---- helpers ----

    private sealed record Evaluation(ZipDirectory Directory, ZipEntryValidity Validity, CollectingDiagnosticsSink Sink);

    private static string NewMarker()
    {
        return "ps-evil-" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
    }

    private static byte[] NewArchive(string hostileName)
    {
        var builder = new ZipBuilder();
        builder.Add("[Content_Types].xml", s_payload);
        builder.Add(hostileName, s_payload);
        return builder.Build();
    }

    private static Evaluation Evaluate(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var directory = ZipDirectory.Read(stream, scope);
        var validity = ZipEntryValidity.Evaluate(stream, scope, directory);
        return new Evaluation(directory, validity, sink);
    }

    // The zip-slip names of every shape; each carries the marker so that a file or folder that it created can be found.
    private static IEnumerable<string> HostileNames(string marker)
    {
        // Relative traversal, with both separators, repeated, mixed and through a harmless prefix.
        yield return "../" + marker + "/x.xml";
        yield return "../../../../../../../../" + marker + "/x.xml";
        yield return "..\\" + marker + "\\x.xml";
        yield return "..\\..\\..\\" + marker + "/x.xml";
        yield return "ppt/../../" + marker + "/x.xml";
        yield return "ppt/slides/../../../" + marker + "/x.xml";
        yield return "./" + marker + "/x.xml";
        yield return "ppt/./" + marker;
        yield return "...//" + marker + "/x.xml";
        yield return "..././" + marker + "/x.xml";
        yield return marker + "/../../x.xml";

        // Absolute and drive paths.
        yield return "/" + marker + "/x.xml";
        yield return "/etc/" + marker;
        yield return "C:/" + marker + "/x.xml";
        yield return "C:\\" + marker + "\\x.xml";
        yield return "c:" + marker + ".xml";
        yield return "Z:\\" + marker;
        yield return "~/" + marker + ".xml";
        yield return "%USERPROFILE%/" + marker + ".xml";
        yield return "$HOME/" + marker + ".xml";

        // UNC, device and extended-length prefixes.
        yield return "//" + marker + "/share/x.xml";
        yield return "\\\\" + marker + "\\share\\x.xml";
        yield return "\\\\?\\C:\\" + marker + "\\x.xml";
        yield return "\\\\?\\UNC\\" + marker + "\\share\\x.xml";
        yield return "\\\\.\\" + marker;
        yield return "\\\\.\\PhysicalDrive0";
        yield return "\\??\\C:\\" + marker;

        // Control characters.
        yield return marker + "\0.xml";
        yield return "a/" + marker + "\0/x.xml";
        yield return marker + "\r\n.xml";
        yield return marker + "\u001B[2J.xml";

        // Reserved device names and alternate data streams.
        yield return "CON";
        yield return "NUL";
        yield return "aux.xml";
        yield return "COM1";
        yield return "ppt/LPT1.txt";
        yield return marker + ".xml:stream";
        yield return marker + ".xml::$DATA";
        yield return "x/" + marker + ":Zone.Identifier";
        yield return marker + "~1/x.xml";
        yield return marker + ". /x.xml";
        yield return marker + ".xml.";

        // Percent-encoded traversal and look-alike characters (full-width dots and slashes, two-dot leader, division slash, bidi override).
        yield return "%2e%2e/" + marker + "/x.xml";
        yield return "..%2f" + marker + ".xml";
        yield return "%2e%2e%5c" + marker;
        yield return "\uFF0E\uFF0E/" + marker + "/x.xml";
        yield return "\u2025/" + marker + "/x.xml";
        yield return "\uFF0F" + marker + ".xml";
        yield return "\uFF3C" + marker + ".xml";
        yield return "\u2215" + marker + ".xml";
        yield return "\u2216" + marker + ".xml";
        yield return "\u202E" + marker + "lmx.exe";

        // Folder items with the same shapes.
        yield return "../" + marker + "-dir/";
        yield return "/" + marker + "-dir2/";
    }

    private static string[] Snapshot(string directory)
    {
        return [.. Directory.EnumerateFileSystemEntries(directory).Select(static e => e.Replace('\\', '/'))];
    }

    // Nothing named after the marker exists anywhere that an extraction of a hostile name could reach: the places that a relative name climbs
    // to from the working and the output directories, the temporary directory, the drive root and the sandbox itself.
    private static void AssertNothingCreated(string marker, TestTempDirectory sandbox)
    {
        List<string> roots = [sandbox.Path, Path.GetTempPath(), Path.GetPathRoot(Path.GetTempPath())!];
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory, sandbox.Path })
        {
            DirectoryInfo? directory = new(start);
            for (int depth = 0; depth < 8 && directory is not null; depth++)
            {
                roots.Add(directory.FullName);
                directory = directory.Parent;
            }
        }

        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            string[] found = [.. Directory.EnumerateFileSystemEntries(root, "*" + marker + "*", SearchOption.TopDirectoryOnly)];
            Assert.IsEmpty(found, "Entry names created paths below " + root + ": " + string.Join(", ", found));
        }

        string[] inSandbox = [.. Directory.EnumerateFileSystemEntries(sandbox.Path, "*", SearchOption.AllDirectories).Where(e => e.Contains(marker, StringComparison.Ordinal))];
        Assert.IsEmpty(inSandbox, "Entry names created paths in the sandbox: " + string.Join(", ", inSandbox));
    }

    private static string Printable(string name)
    {
        var builder = new StringBuilder();
        foreach (char c in name)
        {
            _ = char.IsControl(c) || c > '\u007E'
                ? builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}")
                : builder.Append(c);
        }

        return builder.ToString();
    }

    private static string QualifiedName(MetadataReader metadata, TypeReference type)
    {
        string name = metadata.GetString(type.Name);
        string ns = metadata.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("PowerSharp.slnx was not found above " + AppContext.BaseDirectory);
    }

    // Names of public or protected members that look like they write the file system, as "Type.Member: reason".
    private static IEnumerable<string> Classify(Type type, Action countMembers)
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        if (s_extractorName.IsMatch(type.Name))
        {
            yield return type.FullName + ": the type name looks like an extractor";
        }

        foreach (MemberInfo member in type.GetMembers(All))
        {
            if (member is Type)
            {
                continue;
            }

            if (member is MethodBase method)
            {
                if (!(method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly))
                {
                    continue;
                }

                countMembers();
                string? reason = ReasonForMethod(method);
                if (reason is not null)
                {
                    yield return type.FullName + "." + method.Name + ": " + reason;
                }
            }
            else if (member is FieldInfo field && (field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly))
            {
                countMembers();
                if (IsFileType(field.FieldType))
                {
                    yield return type.FullName + "." + field.Name + ": field of a file-system type";
                }
            }
        }
    }

    private static string? ReasonForMethod(MethodBase method)
    {
        if (s_extractorName.IsMatch(method.Name))
        {
            return "the name looks like an extractor or a file writer";
        }

        if (method is MethodInfo info)
        {
            if (IsFileType(info.ReturnType))
            {
                return "returns a file-system type";
            }

            if (info.IsSpecialName && info.Name.StartsWith("get_", StringComparison.Ordinal) && info.ReturnType == typeof(string)
                && s_pathParameterName.IsMatch(info.Name[4..]))
            {
                return "string property " + info.Name[4..] + " looks like a path";
            }
        }

        foreach (ParameterInfo parameter in method.GetParameters())
        {
            Type type = parameter.ParameterType.IsByRef ? parameter.ParameterType.GetElementType()! : parameter.ParameterType;
            if (IsFileType(type))
            {
                return "parameter " + parameter.Name + " is a file-system type";
            }

            if (type == typeof(string) && parameter.Name is { } name && s_pathParameterName.IsMatch(name))
            {
                return "string parameter " + name + " looks like a path";
            }
        }

        return null;
    }

    private static bool IsFileType(Type type)
    {
        return type == typeof(FileStream) || type == typeof(FileInfo) || type == typeof(DirectoryInfo) || type == typeof(FileSystemInfo)
            || type == typeof(SafeFileHandle) || type == typeof(FileMode) || type == typeof(FileAccess) || type == typeof(FileShare);
    }

    private static bool IsSafeCreateArgument(string argument)
    {
        return SafeCreateArgumentRegex().IsMatch(argument.Trim());
    }

    private static string[] SplitArguments(string arguments)
    {
        List<string> result = [];
        int depth = 0;
        int start = 0;
        for (int i = 0; i < arguments.Length; i++)
        {
            switch (arguments[i])
            {
                case '(' or '[' or '{':
                    depth++;
                    break;
                case ')' or ']' or '}':
                    depth--;
                    break;
                case ',' when depth == 0:
                    result.Add(arguments[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        string last = arguments[start..].Trim();
        if (last.Length > 0 || result.Count > 0)
        {
            result.Add(last);
        }

        return [.. result];
    }

    // Blanks comments and the content of string and character literals (keeping the quotes) so that a scan sees code only. Raw, verbatim and
    // interpolated strings are handled well enough for the code of this assembly; a literal it mis-reads can only hide text, never invent a call.
    private static string MaskCommentsAndStrings(string code)
    {
        var result = new StringBuilder(code.Length);
        int i = 0;
        while (i < code.Length)
        {
            char c = code[i];
            char next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                while (i < code.Length && code[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                int end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? code.Length : end + 2;
                _ = result.Append(' ');
            }
            else if (c == '"' && code.AsSpan(i).StartsWith("\"\"\"", StringComparison.Ordinal))
            {
                int quotes = 3;
                while (i + quotes < code.Length && code[i + quotes] == '"')
                {
                    quotes++;
                }

                int end = code.IndexOf(new string('"', quotes), i + quotes, StringComparison.Ordinal);
                i = end < 0 ? code.Length : end + quotes;
                _ = result.Append("\"\"");
            }
            else if (c == '"' || (c is '@' or '$' && IsStringPrefix(code, i)))
            {
                bool verbatim = false;
                while (code[i] != '"')
                {
                    verbatim |= code[i] == '@';
                    i++;
                }

                i++;
                while (i < code.Length)
                {
                    if (verbatim && code[i] == '"' && i + 1 < code.Length && code[i + 1] == '"')
                    {
                        i += 2;
                    }
                    else if (!verbatim && code[i] == '\\')
                    {
                        i += 2;
                    }
                    else if (code[i] == '"')
                    {
                        i++;
                        break;
                    }
                    else
                    {
                        i++;
                    }
                }

                _ = result.Append("\"\"");
            }
            else if (c == '\'' && next != '\0')
            {
                i++;
                while (i < code.Length && code[i] != '\'')
                {
                    i += code[i] == '\\' ? 2 : 1;
                }

                i++;
                _ = result.Append("' '");
            }
            else
            {
                _ = result.Append(c);
                i++;
            }
        }

        return result.ToString();
    }

    private static bool IsStringPrefix(string code, int index)
    {
        int i = index;
        while (i < code.Length && code[i] is '@' or '$')
        {
            i++;
        }

        return i < code.Length && code[i] == '"';
    }

    [GeneratedRegex(@"Extract|Unpack|Unzip|SaveTo|WriteTo(File|Directory|Disk)|ToDirectory|ToFile|ToDisk|CreateFile|CreateDirectory|OpenWrite|Dump(To|Into)|WriteInto", RegexOptions.CultureInvariant)]
    private static partial Regex ExtractorNameRegex();

    [GeneratedRegex(@"^(path|dir|folder|target|destination|\w*Path|\w*FileName|\w*Directory|\w*Folder|\w*Destination|\w*Target)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PathParameterNameRegex();

    [GeneratedRegex(@"\bTemporaryFiles\s*\.\s*(?<method>\w+)\s*\((?<args>[^;]*?)\)\s*[;,)]", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex RegistryCallRegex();

    [GeneratedRegex(@"^(\w*NamePrefix|\w*TemporaryDirectory|\w+\.TemporaryDirectory|null|""""|FileOptions\.\w+(\s*\|\s*FileOptions\.\w+)*)$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeCreateArgumentRegex();

    [GeneratedRegex(@"^powersharp-zip\.\d{6}\.tmp$", RegexOptions.CultureInvariant)]
    private static partial Regex TemporaryFileNameRegex();

    /// <summary>A stand-in for a public surface that does everything the classifier must catch, plus members it must leave alone.</summary>
    [SuppressMessage("Design", "CA1822:Mark members as static", Justification = "A fixture for reflection.")]
    private sealed class HostileSurface
    {
        public string OutputPath => string.Empty;

        public int SafeCount => 0;

        public void ExtractToDirectory(Stream archive)
        {
            throw new NotSupportedException();
        }

        public void SaveToFile(Stream archive)
        {
            throw new NotSupportedException();
        }

        public Stream OpenWritable(string directory)
        {
            throw new NotSupportedException();
        }

        public void WriteInto(Stream destination)
        {
            throw new NotSupportedException();
        }

        public void DumpTo(Stream destination)
        {
            throw new NotSupportedException();
        }

        public void ToDisk()
        {
            throw new NotSupportedException();
        }

        public void Handle(SafeFileHandle handle)
        {
            throw new NotSupportedException();
        }

        public void Unpack()
        {
            throw new NotSupportedException();
        }

        public void Safe(Stream archive, string itemName)
        {
            throw new NotSupportedException();
        }
    }
}
