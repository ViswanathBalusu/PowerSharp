// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Fonts never execute code (FR-LYT-433, T12.21.02): <c>PowerSharp.Text</c> has no hinting interpreter, never installs a font into the
/// operating system and never loads a font through a platform font API. The rules are decided on the compiled assemblies and on the
/// sources, with System.Reflection.Metadata, so nothing is loaded or run:
/// <list type="bullet">
/// <item><description>no type of the assembly is a hinting interpreter or a virtual machine; the one interpreter is the CFF Type 2 charstring interpreter, which builds outlines, has no side effects and is bounded by <c>TextLimits</c>;</description></item>
/// <item><description>the assembly imports no native method (no <c>DllImport</c>, no <c>LibraryImport</c>, no <c>NativeLibrary</c>), so it cannot reach GDI, DirectWrite, CoreText, fontconfig or FreeType, and refers to no <c>System.Drawing</c>, WPF, registry or process API;</description></item>
/// <item><description>it calls no API that creates, writes, copies, moves or deletes a file or directory, and no source of the project opens a file for writing, so no font file can be installed into a system font folder;</description></item>
/// <item><description>the hinting tables <c>fpgm</c>, <c>prep</c> and <c>cvt </c> are named in the sources only by the WOFF2 table-tag list of the decoder, which copies them byte for byte, so no reader of them exists;</description></item>
/// <item><description><c>src/PowerSharp.Text/BannedSymbols.txt</c> is wired into the project and bans the native imports at compile time.</description></item>
/// </list>
/// The fixture assemblies prove that every check fails for what it forbids.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-433")]
public sealed partial class TextSecurityTests
{
    private const string TextAssembly = "PowerSharp.Text";
    private const string TextSourceFolder = "src/PowerSharp.Text";

    private const string NoInterpreter = "Fonts never execute code: no hinting interpreter or bytecode machine may exist (FR-LYT-433).";
    private const string NoPlatformApi = "Fonts are never loaded through platform font APIs, and these are the means to reach them (FR-LYT-433).";
    private const string NoInstallation = "Fonts are never installed into the operating system, so the library writes no files (FR-LYT-433).";

    /// <summary>
    /// The types whose name suggests an interpreter, with why they are not a hinting interpreter. The CFF Type 2 charstring
    /// interpreter turns a glyph description into path segments through a sink: no memory beyond a fixed stack, no host call, and
    /// its subroutine depth, operand stack and operation count are limited (FR-LYT-430). Hint operators in it are skipped.
    /// </summary>
    private static readonly string[] s_allowedInterpreters =
    [
        "PowerSharp.Text.Fonts.OpenType.Cff.Type2Interpreter",
    ];

    /// <summary>
    /// The one source file that writes: the font index, into the folder that the caller names (FR-LYT-045). It holds facts about fonts and no font.
    /// </summary>
    private const string IndexCacheFile = "src/PowerSharp.Text/Fonts/FontIndexCache.cs";

    /// <summary>What the font index does and no other source of the library may: make its folder, write its file as a whole, and share it while it is read.</summary>
    private static readonly string[] s_writesOfTheIndexCache = ["Directory.CreateDirectory", "AtomicFileWriter", "FileShare.Delete"];

    /// <summary>A type name that stands for executing code that a font carries (case-insensitive).</summary>
    [GeneratedRegex("hint|interpret|bytecode|virtualmachine|executor|opcode|instruction", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex InterpreterName();

    /// <summary>Namespaces that no text assembly may refer to anything in, with the reason.</summary>
    private static readonly (string Namespace, string Reason)[] s_deniedNamespaces =
    [
        ("System.Drawing", NoPlatformApi),
        ("System.Windows", NoPlatformApi),
        ("System.Runtime.InteropServices.Marshalling", NoPlatformApi),
        ("Microsoft.Win32", NoPlatformApi),
        ("System.Diagnostics.Process", "Fonts are never handed to a process such as a font installer (FR-LYT-433)."),
    ];

    /// <summary>Types that no text assembly may refer to, with the reason.</summary>
    private static readonly (string Type, string Reason)[] s_deniedTypes =
    [
        ("System.Runtime.InteropServices.DllImportAttribute", NoPlatformApi),
        ("System.Runtime.InteropServices.LibraryImportAttribute", NoPlatformApi),
        ("System.Runtime.InteropServices.NativeLibrary", NoPlatformApi),
        ("System.Runtime.InteropServices.DllImportResolver", NoPlatformApi),
        ("System.Diagnostics.Process", "Fonts are never handed to a process such as a font installer (FR-LYT-433)."),
        ("System.Diagnostics.ProcessStartInfo", "Fonts are never handed to a process such as a font installer (FR-LYT-433)."),
        ("System.Reflection.Emit.DynamicMethod", "Generated code is code execution (FR-LYT-433)."),
        ("System.Reflection.Emit.ILGenerator", "Generated code is code execution (FR-LYT-433)."),
    ];

    /// <summary>Assemblies that no text assembly may reference, by name prefix, with the reason.</summary>
    private static readonly (string Prefix, string Reason)[] s_deniedAssemblies =
    [
        ("System.Drawing", NoPlatformApi),
        ("WindowsBase", NoPlatformApi),
        ("PresentationCore", NoPlatformApi),
        ("PresentationFramework", NoPlatformApi),
        ("System.Windows", NoPlatformApi),
        ("Microsoft.Win32.Registry", NoPlatformApi),
        ("System.Diagnostics.Process", "Fonts are never handed to a process such as a font installer (FR-LYT-433)."),
    ];

    /// <summary>Methods that create, write, copy, move or delete a file or a directory: (declaring type, member names).</summary>
    private static readonly (string Type, string[] Members)[] s_deniedFileWrites =
    [
        ("System.IO.File", ["Create", "CreateText", "AppendText", "OpenWrite", "WriteAllBytes", "WriteAllBytesAsync", "WriteAllText", "WriteAllTextAsync", "WriteAllLines", "WriteAllLinesAsync", "AppendAllBytes", "AppendAllBytesAsync", "AppendAllText", "AppendAllTextAsync", "AppendAllLines", "AppendAllLinesAsync", "Copy", "Move", "Delete", "Replace", "CreateSymbolicLink", "Encrypt", "Decrypt"]),
        ("System.IO.Directory", ["CreateDirectory", "CreateTempSubdirectory", "CreateSymbolicLink", "Delete", "Move"]),
        ("System.IO.FileInfo", ["Create", "CreateText", "AppendText", "OpenWrite", "CopyTo", "MoveTo", "Delete", "Replace", "Encrypt", "Decrypt"]),
        ("System.IO.DirectoryInfo", ["Create", "CreateSubdirectory", "MoveTo", "Delete"]),
        ("System.IO.FileSystemInfo", ["Delete", "CreateAsSymbolicLink"]),
        ("System.IO.Path", ["GetTempFileName"]),
    ];

    // ------------------------------------------------------------------ the scan

    private static bool IsTextAssembly(string name)
    {
        return name == TextAssembly || name.StartsWith(TextAssembly + ".", StringComparison.Ordinal);
    }

    /// <summary>What a scan reads of one assembly: the metadata facts and the native methods that it imports (P/Invoke).</summary>
    private sealed record Subject(MetadataFacts Facts, IReadOnlyList<string> NativeImports);

    private static IReadOnlyList<Subject> ReadTextAssemblies()
    {
        return
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Where(static assembly => IsTextAssembly(assembly.Name))
                .Select(static assembly => new Subject(MetadataFacts.ReadFile(assembly.Path), ReadNativeImports(File.ReadAllBytes(assembly.Path)))),
        ];
    }

    /// <summary>Reads the methods of an assembly image that are implemented by a native library (the ImplMap table), as <c>Type.Method (module)</c>.</summary>
    private static List<string> ReadNativeImports(byte[] image)
    {
        using var stream = new MemoryStream(image, writable: false);
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();
        List<string> imports = [];
        foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            if ((method.Attributes & MethodAttributes.PinvokeImpl) == 0)
            {
                continue;
            }

            MethodImport import = method.GetImport();
            string module = import.Module.IsNil ? "?" : reader.GetString(reader.GetModuleReference(import.Module).Name);
            string type = MetadataFacts.TypeName(reader, method.GetDeclaringType());
            imports.Add($"{type}.{reader.GetString(method.Name)} ({module})");
        }

        return imports;
    }

    /// <summary>Checks one assembly against the rules.</summary>
    /// <param name="subject">The assembly.</param>
    /// <returns>One message per violation.</returns>
    private static IReadOnlyList<string> Check(Subject subject)
    {
        MetadataFacts facts = subject.Facts;
        List<string> violations = [];

        foreach (string import in subject.NativeImports)
        {
            violations.Add($"{facts.AssemblyName} imports the native method {import}. {NoPlatformApi}");
        }

        foreach (TypeDefinitionFact type in facts.DefinedTypes)
        {
            string simpleName = type.FullName[(type.FullName.LastIndexOfAny(['.', '+']) + 1)..];
            if (InterpreterName().IsMatch(simpleName) && !s_allowedInterpreters.Contains(type.FullName, StringComparer.Ordinal))
            {
                violations.Add($"{facts.AssemblyName} defines the type {type.FullName}, which looks like an interpreter of font code. {NoInterpreter} Only {string.Join(", ", s_allowedInterpreters)} is allowed.");
            }
        }

        foreach (string reference in facts.AssemblyReferences)
        {
            foreach ((string prefix, string reason) in s_deniedAssemblies)
            {
                if (reference.StartsWith(prefix, StringComparison.Ordinal))
                {
                    violations.Add($"{facts.AssemblyName} references the assembly {reference}. {reason}");
                }
            }
        }

        foreach (TypeReferenceFact type in facts.TypeReferences)
        {
            foreach ((string denied, string reason) in s_deniedTypes)
            {
                if (type.FullName == denied)
                {
                    violations.Add($"{facts.AssemblyName} refers to the type {type.FullName}. {reason}");
                }
            }

            foreach ((string ns, string reason) in s_deniedNamespaces)
            {
                if (type.FullName.StartsWith(ns + ".", StringComparison.Ordinal))
                {
                    violations.Add($"{facts.AssemblyName} refers to the type {type.FullName}, in the namespace {ns}. {reason}");
                }
            }
        }

        foreach (MemberReferenceFact member in facts.MemberReferences)
        {
            foreach ((string type, string[] names) in s_deniedFileWrites)
            {
                if (member.DeclaringType == type && names.Contains(member.Name, StringComparer.Ordinal))
                {
                    violations.Add($"{facts.AssemblyName} calls {type}.{member.Name}. {NoInstallation}");
                }
            }

            if (member.DeclaringType == "System.IO.StreamWriter" && member.Name == ".ctor" && member.ParameterTypes.Count > 0 && member.ParameterTypes[0] == "System.String")
            {
                violations.Add($"{facts.AssemblyName} opens a file for writing with System.IO.StreamWriter..ctor(string). {NoInstallation}");
            }
        }

        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    // ------------------------------------------------------------------ the source scan

    private static readonly Regex s_writeMode = new(
        @"\bFileMode\s*\.\s*(Create|CreateNew|Append|Truncate|OpenOrCreate)\b|\bFileAccess\s*\.\s*(Write|ReadWrite)\b|\bFileShare\s*\.\s*Delete\b|\bFileOptions\s*\.\s*DeleteOnClose\b|\bDirectory\s*\.\s*CreateDirectory\b|\bAtomicFileWriter\b",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    private static readonly Regex s_hintingTableTag = new(
        "\"(fpgm|prep|cvt |cvt|gasp|hdmx|VDMX)\"",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(2));

    /// <summary>The one source file that names the hinting table tags: the WOFF2 known-table list, which copies the tables byte for byte.</summary>
    private const string HintingTagFile = "src/PowerSharp.Text/Embedding/Woff2Decoder.cs";

    /// <summary>Checks a source file for opening a file for writing.</summary>
    /// <param name="path">The repository-relative path.</param>
    /// <param name="text">The text.</param>
    /// <returns>One message per violation.</returns>
    private static IReadOnlyList<string> CheckWrites(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        return
        [
            .. s_writeMode.Matches(code)
                .Where(match => path != IndexCacheFile || !s_writesOfTheIndexCache.Contains(match.Value, StringComparer.Ordinal))
                .Select(match => $"{path}:{CodeMasker.LineOf(text, match.Index)}: '{match.Value}' opens a file for writing or deletion. {NoInstallation}"),
        ];
    }

    /// <summary>Checks a source file for naming a hinting table tag outside the WOFF2 tag list.</summary>
    /// <param name="path">The repository-relative path.</param>
    /// <param name="text">The text.</param>
    /// <returns>One message per violation.</returns>
    private static List<string> CheckHintingTables(string path, string text)
    {
        if (path == HintingTagFile)
        {
            return [];
        }

        List<string> violations = [];
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimStart();
            if (line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match match in s_hintingTableTag.Matches(line))
            {
                violations.Add($"{path}:{i + 1}: names the hinting or device table {match.Value}. Only {HintingTagFile} (the WOFF2 table-tag list) may; no reader of hinting tables exists (FR-LYT-027, FR-LYT-433).");
            }
        }

        return violations;
    }

    private static IReadOnlyList<string> TextSources()
    {
        return SourceScans.EnumerateCSharpFiles(RepositoryReader.Root, TextSourceFolder);
    }

    // ------------------------------------------------------------------ fixtures

    private static Subject EmitCalling(params MethodBase[] calls)
    {
        return new Subject(EmittedAssembly.Calling(TextAssembly + ".Fixture", calls), []);
    }

    /// <summary>Emits an assembly that defines the given types (one per name, in the namespace of the name) and one native import.</summary>
    private static Subject EmitDefining(string[] typeNames, bool withNativeImport)
    {
        string assemblyName = TextAssembly + ".Fixture";
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(assemblyName), typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule(assemblyName);
        List<TypeBuilder> types = [];
        foreach (string name in typeNames)
        {
            types.Add(module.DefineType(name, TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed));
        }

        if (withNativeImport)
        {
            TypeBuilder native = module.DefineType("Synthetic.Native", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
            native.DefinePInvokeMethod(
                "AddFontMemResourceEx",
                "gdi32.dll",
                MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.PinvokeImpl,
                CallingConventions.Standard,
                typeof(int),
                [typeof(int)],
                CallingConvention.Winapi,
                CharSet.Unicode);
            types.Add(native);
        }

        foreach (TypeBuilder type in types)
        {
            type.CreateType();
        }

        using var stream = new MemoryStream();
        assembly.Save(stream);
        byte[] image = stream.ToArray();
        using var read = new MemoryStream(image, writable: false);
        return new Subject(MetadataFacts.Read(read, assemblyName + ".dll"), ReadNativeImports(image));
    }

    private static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        return type.GetMethod(name, parameters) ?? throw new InvalidOperationException($"{type}.{name} does not exist.");
    }

    private static ConstructorInfo Constructor(Type type, params Type[] parameters)
    {
        return type.GetConstructor(parameters) ?? throw new InvalidOperationException($"{type} has no such constructor.");
    }

    // ------------------------------------------------------------------ the real assemblies

    [TestMethod]
    public void TextAssemblies_HaveNoHintingInterpreterNativeImportPlatformFontApiOrFileWrite()
    {
        IReadOnlyList<Subject> assemblies = ReadTextAssemblies();
        Assert.IsTrue(assemblies.Any(static subject => subject.Facts.AssemblyName == TextAssembly), "The compiled PowerSharp.Text assembly was not found; see layering-assemblies.txt.");

        // The font index makes its folder. TextSources_OpenNoFileForWriting sees to it that no other source does.
        IReadOnlyList<string> violations = [.. assemblies.SelectMany(Check).Where(static violation => violation != $"{TextAssembly} calls System.IO.Directory.CreateDirectory. {NoInstallation}")];

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void TextAssemblies_ScanReadsRealMetadata()
    {
        // A scan that reads nothing passes everything: the assembly must show the font reader, the one interpreter and its file input.
        MetadataFacts text = ReadTextAssemblies().Single(static subject => subject.Facts.AssemblyName == TextAssembly).Facts;

        string[] defined = [.. text.DefinedTypes.Select(static type => type.FullName)];
        CollectionAssert.Contains(defined, "PowerSharp.Text.Fonts.FontFace");
        CollectionAssert.Contains(defined, "PowerSharp.Text.Fonts.OpenType.Cff.Type2Interpreter");
        Assert.IsTrue(text.TypeReferences.Any(static type => type.FullName == "System.IO.Path"), "PowerSharp.Text does not refer to System.IO.Path.");
        Assert.IsGreaterThan(50, defined.Length);
    }

    [TestMethod]
    public void TextAssemblies_AllowedInterpreterExistsAndIsTheOnlyOneMatchedByTheNameRule()
    {
        // The allow-list names a real type, and the name rule really matches it: a typo in either would make the check vacuous.
        MetadataFacts text = ReadTextAssemblies().Single(static subject => subject.Facts.AssemblyName == TextAssembly).Facts;

        string[] matching = [.. text.DefinedTypes.Select(static type => type.FullName).Where(static name => InterpreterName().IsMatch(name[(name.LastIndexOfAny(['.', '+']) + 1)..]))];

        CollectionAssert.AreEqual(s_allowedInterpreters, matching);
    }

    [TestMethod]
    public void TextSources_OpenNoFileForWriting()
    {
        IReadOnlyList<string> files = TextSources();
        Assert.IsGreaterThan(50, files.Count);

        IReadOnlyList<string> violations = [.. files.SelectMany(file => CheckWrites(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))))];

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void TextSources_TheFontIndexStillWritesWhatIsAllowedToIt()
    {
        // An allowance that nothing uses any more would let something else in later.
        string code = CodeMasker.Mask(File.ReadAllText(Path.Combine(RepositoryReader.Root, IndexCacheFile)));

        foreach (string write in s_writesOfTheIndexCache)
        {
            Assert.Contains(write, code);
        }
    }

    [TestMethod]
    public void TextSources_NameTheHintingTablesOnlyInTheWoff2TagList()
    {
        IReadOnlyList<string> files = TextSources();
        Assert.IsTrue(files.Contains(HintingTagFile), $"{HintingTagFile} was not found; update the scan.");
        Assert.Contains("Tag(\"fpgm\")", File.ReadAllText(Path.Combine(RepositoryReader.Root, HintingTagFile)), "The WOFF2 tag list no longer names fpgm; the exemption is stale.");

        IReadOnlyList<string> violations = [.. files.SelectMany(file => CheckHintingTables(file, File.ReadAllText(Path.Combine(RepositoryReader.Root, file))))];

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    // ------------------------------------------------------------------ the banned-symbols file

    [TestMethod]
    public void BannedSymbols_TextProjectWiresTheFileIn()
    {
        string project = File.ReadAllText(Path.Combine(RepositoryReader.Root, TextSourceFolder, "PowerSharp.Text.csproj"));

        Assert.Contains("<AdditionalFiles Include=\"BannedSymbols.txt\" />", project);
        Assert.IsTrue(File.Exists(Path.Combine(RepositoryReader.Root, TextSourceFolder, "BannedSymbols.txt")));
    }

    [TestMethod]
    public void BannedSymbols_BanEveryMeansOfImportingANativeLibrary()
    {
        string[] ids = ReadBannedIds();

        string[] required =
        [
            "T:System.Runtime.InteropServices.DllImportAttribute",
            "T:System.Runtime.InteropServices.LibraryImportAttribute",
            "T:System.Runtime.InteropServices.NativeLibrary",
            "T:System.Runtime.InteropServices.DllImportResolver",
        ];
        foreach (string id in required)
        {
            CollectionAssert.Contains(ids, id);
        }
    }

    [TestMethod]
    public void BannedSymbols_EveryEntryNamesARealTypeWithAReason()
    {
        string path = Path.Combine(RepositoryReader.Root, TextSourceFolder, "BannedSymbols.txt");
        string[] lines = [.. File.ReadAllLines(path).Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal))];
        Assert.IsNotEmpty(lines);

        foreach (string line in lines)
        {
            int separator = line.IndexOf(';', StringComparison.Ordinal);
            Assert.IsGreaterThan(2, separator, $"No documentation ID before the semicolon: {line}");
            Assert.IsGreaterThan(separator + 10, line.Length, $"No reason after the ID: {line}");
            Assert.IsFalse(line[(separator + 1)..].Contains(';', StringComparison.Ordinal), $"The reason contains a semicolon: {line}");
            Assert.StartsWith("T:", line, $"Only type entries are listed in this file: {line}");

            string typeName = line[2..separator];
            Assembly[] framework = [typeof(object).Assembly, typeof(NativeLibrary).Assembly, typeof(DllImportAttribute).Assembly];
            Assert.IsTrue(framework.Any(assembly => assembly.GetType(typeName) is not null), $"{typeName} is not a type of the shared framework.");
        }
    }

    private static string[] ReadBannedIds()
    {
        string path = Path.Combine(RepositoryReader.Root, TextSourceFolder, "BannedSymbols.txt");
        return
        [
            .. File.ReadAllLines(path)
                .Select(static line => line.Trim())
                .Where(static line => line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal))
                .Select(static line => line[..line.IndexOf(';', StringComparison.Ordinal)]),
        ];
    }

    // ------------------------------------------------------------------ every check fails for what it forbids

    [TestMethod]
    public void Check_FixtureThatReadsBytesAndPaths_Passes()
    {
        Subject subject = EmitCalling(
            Constructor(typeof(MemoryStream)),
            Method(typeof(Path), nameof(Path.GetExtension), typeof(string)),
            Method(typeof(File), nameof(File.ReadAllBytes), typeof(string)),
            Method(typeof(Directory), nameof(Directory.Exists), typeof(string)),
            Method(typeof(File), nameof(File.Exists), typeof(string)));

        IReadOnlyList<string> violations = Check(subject);

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Check_FixtureWithOneViolationPerDeniedApi_FailsForEach()
    {
        (string Label, MethodBase Call, string Expected)[] violators =
        [
            ("File.WriteAllBytes", Method(typeof(File), nameof(File.WriteAllBytes), typeof(string), typeof(byte[])), "System.IO.File.WriteAllBytes"),
            ("File.Copy", Method(typeof(File), nameof(File.Copy), typeof(string), typeof(string)), "System.IO.File.Copy"),
            ("File.Move", Method(typeof(File), nameof(File.Move), typeof(string), typeof(string)), "System.IO.File.Move"),
            ("File.Delete", Method(typeof(File), nameof(File.Delete), typeof(string)), "System.IO.File.Delete"),
            ("File.Create", Method(typeof(File), nameof(File.Create), typeof(string)), "System.IO.File.Create"),
            ("File.OpenWrite", Method(typeof(File), nameof(File.OpenWrite), typeof(string)), "System.IO.File.OpenWrite"),
            ("Directory.CreateDirectory", Method(typeof(Directory), nameof(Directory.CreateDirectory), typeof(string)), "System.IO.Directory.CreateDirectory"),
            ("FileInfo.CopyTo", Method(typeof(FileInfo), nameof(FileInfo.CopyTo), typeof(string)), "System.IO.FileInfo.CopyTo"),
            ("Path.GetTempFileName", Method(typeof(Path), nameof(Path.GetTempFileName)), "System.IO.Path.GetTempFileName"),
            ("new StreamWriter(path)", Constructor(typeof(StreamWriter), typeof(string)), "System.IO.StreamWriter..ctor(string)"),
            ("Process.Start", Method(typeof(System.Diagnostics.Process), nameof(System.Diagnostics.Process.Start), typeof(string)), "System.Diagnostics.Process"),
            ("NativeLibrary.Load", Method(typeof(NativeLibrary), nameof(NativeLibrary.Load), typeof(string)), "System.Runtime.InteropServices.NativeLibrary"),
            ("new DynamicMethod", Constructor(typeof(DynamicMethod), typeof(string), typeof(Type), typeof(Type[])), "System.Reflection.Emit.DynamicMethod"),
        ];

        foreach ((string label, MethodBase call, string expected) in violators)
        {
            IReadOnlyList<string> violations = Check(EmitCalling(call));

            Assert.IsTrue(
                violations.Any(text => text.Contains(expected, StringComparison.Ordinal)),
                $"{label} was not flagged as {expected}: {string.Join(" | ", violations)}");
        }
    }

    [TestMethod]
    public void Check_NativeImport_IsFlaggedWithModuleAndMethod()
    {
        Subject subject = EmitDefining(["Synthetic.Fonts.Harmless"], withNativeImport: true);

        string message = Check(subject).Single();

        Assert.StartsWith("PowerSharp.Text.Fixture imports the native method Synthetic.Native.AddFontMemResourceEx (gdi32.dll).", message);
        Assert.Contains("FR-LYT-433", message);
    }

    [TestMethod]
    public void Check_FixtureWithoutNativeImport_ReadsNone()
    {
        Subject subject = EmitDefining(["Synthetic.Fonts.Harmless"], withNativeImport: false);

        Assert.IsEmpty(subject.NativeImports);
        Assert.IsEmpty(Check(subject));
    }

    [TestMethod]
    public void Check_TypesThatLookLikeHintingInterpreters_AreFlagged()
    {
        string[] names =
        [
            "Synthetic.TrueTypeInterpreter",
            "Synthetic.GlyphHinter",
            "Synthetic.HintingEngine",
            "Synthetic.BytecodeMachine",
            "Synthetic.InstructionStream",
            "Synthetic.FontProgramExecutor",
            "Synthetic.VirtualMachine",
            "Synthetic.OpcodeTable",
        ];

        IReadOnlyList<string> violations = Check(EmitDefining(names, withNativeImport: false));

        foreach (string name in names)
        {
            Assert.IsTrue(violations.Any(text => text.Contains("defines the type " + name + ",", StringComparison.Ordinal)), $"{name} was not flagged: {string.Join(" | ", violations)}");
        }
    }

    [TestMethod]
    public void Check_TheCffInterpreterOfTheRealNamespace_IsAllowedButALookalikeElsewhereIsNot()
    {
        Assert.IsEmpty(Check(EmitDefining(["PowerSharp.Text.Fonts.OpenType.Cff.Type2Interpreter"], withNativeImport: false)));
        Assert.IsNotEmpty(Check(EmitDefining(["PowerSharp.Text.Fonts.OpenType.Tables.Type2Interpreter"], withNativeImport: false)));
        Assert.IsNotEmpty(Check(EmitDefining(["PowerSharp.Text.Fonts.OpenType.Cff.Type1Interpreter"], withNativeImport: false)));
    }

    [TestMethod]
    public void CheckWrites_FlagsEveryWayToOpenAFileForWriting()
    {
        string[] writes =
        [
            "new FileStream(p, FileMode.Create)",
            "new FileStream(p, FileMode.CreateNew)",
            "new FileStream(p, FileMode.Append)",
            "new FileStream(p, FileMode.Truncate)",
            "new FileStream(p, FileMode.OpenOrCreate)",
            "new FileStream(p, FileMode.Open, FileAccess.Write)",
            "new FileStream(p, FileMode.Open, FileAccess.ReadWrite)",
            "new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Delete)",
            "FileOptions.DeleteOnClose",
            "Directory.CreateDirectory(p)",
            "AtomicFileWriter.Write(p, w, c)",
        ];

        foreach (string write in writes)
        {
            Assert.IsNotEmpty(CheckWrites("src/PowerSharp.Text/X.cs", "class X { void M() { _ = " + write + "; } }"), write);
        }

        Assert.IsEmpty(CheckWrites("src/PowerSharp.Text/X.cs", "class X { void M() { _ = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read); } }"));
        Assert.IsNotEmpty(CheckWrites(IndexCacheFile, "class X { void M() { _ = new FileStream(p, FileMode.Create); } }"));
        Assert.IsEmpty(CheckWrites("src/PowerSharp.Text/X.cs", "// FileMode.Create is only mentioned here\nclass X { string S = \"FileAccess.Write\"; }"));
    }

    [TestMethod]
    public void CheckHintingTables_FlagsTheTagsOutsideTheWoff2List()
    {
        foreach (string tag in new[] { "fpgm", "prep", "cvt ", "gasp", "hdmx", "VDMX" })
        {
            string text = "class X { static readonly uint T = Tag(\"" + tag + "\"); }";

            Assert.IsNotEmpty(CheckHintingTables("src/PowerSharp.Text/Fonts/X.cs", text), tag);
            Assert.IsEmpty(CheckHintingTables(HintingTagFile, text), tag);
        }

        Assert.IsEmpty(CheckHintingTables("src/PowerSharp.Text/Fonts/X.cs", "/// <c>fpgm</c> is never read\n// \"fpgm\"\nclass X { static readonly uint T = Tag(\"glyf\"); }"));
    }
}
