// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Imaging is isolated from the file system, the network and processes (FR-IMG-705, NFR-NFR-175, T14.02.08): no imaging assembly, that is
/// <c>PowerSharp.Imaging</c> and any assembly named <c>PowerSharp.Imaging.*</c> with the codecs and interpreters in it, refers to a file,
/// directory, memory-mapped file, socket, HTTP or process API. Bytes reach a codec as a span or a stream that the caller opened, and
/// external content of metafiles and SVG reaches the interpreters only through the caller's <c>IResourceResolver</c>. The scan reads the
/// referenced types and members of the compiled assemblies against a deny list, with System.Reflection.Metadata, so nothing is loaded
/// or run; the fixture assemblies prove that it fails for each entry of the list.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-705")]
[Requirement("NFR-NFR-175")]
public sealed class ImagingIsolationTests
{
    private const string ImagingAssembly = "PowerSharp.Imaging";

    private const string FileSystemReason = "Imaging code must not open files or directories; the caller passes bytes or a stream, and external content comes only through IResourceResolver (FR-IMG-705).";
    private const string NetworkReason = "Imaging code must not use sockets or HTTP; external content comes only through IResourceResolver (FR-IMG-705, NFR-NFR-175).";
    private const string ProcessReason = "Imaging code must not start or inspect processes (FR-IMG-705).";

    /// <summary>Types that no imaging assembly may refer to, with the reason.</summary>
    private static readonly (string Type, string Reason)[] s_deniedTypes =
    [
        ("System.IO.File", FileSystemReason),
        ("System.IO.FileStream", FileSystemReason),
        ("System.IO.FileStreamOptions", FileSystemReason),
        ("System.IO.FileInfo", FileSystemReason),
        ("System.IO.FileSystemInfo", FileSystemReason),
        ("System.IO.Directory", FileSystemReason),
        ("System.IO.DirectoryInfo", FileSystemReason),
        ("System.IO.DriveInfo", FileSystemReason),
        ("System.IO.FileSystemWatcher", FileSystemReason),
        ("System.IO.RandomAccess", FileSystemReason),
        ("Microsoft.Win32.SafeHandles.SafeFileHandle", FileSystemReason),
        ("System.Diagnostics.Process", ProcessReason),
        ("System.Diagnostics.ProcessStartInfo", ProcessReason),
    ];

    /// <summary>Namespaces that no imaging assembly may refer to anything in, with the reason.</summary>
    private static readonly (string Namespace, string Reason)[] s_deniedNamespaces =
    [
        ("System.Net", NetworkReason),
        ("System.IO.MemoryMappedFiles", FileSystemReason),
        ("System.IO.Enumeration", FileSystemReason),
    ];

    /// <summary>Assemblies that no imaging assembly may reference, by name prefix, with the reason.</summary>
    private static readonly (string Prefix, string Reason)[] s_deniedAssemblies =
    [
        ("System.Net.", NetworkReason),
        ("System.Diagnostics.Process", ProcessReason),
        ("System.IO.MemoryMappedFiles", FileSystemReason),
        ("System.IO.FileSystem.", FileSystemReason),
    ];

    /// <summary>Constructors that open a file when their first parameter is a path: (type, reason).</summary>
    private static readonly (string Type, string Reason)[] s_pathConstructors =
    [
        ("System.IO.StreamReader", FileSystemReason),
        ("System.IO.StreamWriter", FileSystemReason),
    ];

    private static bool IsImagingAssembly(string name)
    {
        return name == ImagingAssembly || name.StartsWith(ImagingAssembly + ".", StringComparison.Ordinal);
    }

    private static IReadOnlyList<MetadataFacts> ReadImagingAssemblies()
    {
        return
        [
            .. RepositoryReader.ReadCompiledAssemblies()
                .Where(static assembly => IsImagingAssembly(assembly.Name))
                .Select(static assembly => MetadataFacts.ReadFile(assembly.Path)),
        ];
    }

    /// <summary>Checks one assembly against the deny list.</summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>One message per violation.</returns>
    private static IReadOnlyList<string> Check(MetadataFacts facts)
    {
        List<string> violations = [];

        foreach (string reference in facts.AssemblyReferences)
        {
            foreach ((string prefix, string reason) in s_deniedAssemblies)
            {
                if (reference.StartsWith(prefix, StringComparison.Ordinal) || reference == prefix)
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
            foreach ((string type, string reason) in s_pathConstructors)
            {
                if (member.DeclaringType == type && member.Name == ".ctor" && member.ParameterTypes.Count > 0 && member.ParameterTypes[0] == "System.String")
                {
                    violations.Add($"{facts.AssemblyName} opens a file with {type}..ctor(string). {reason}");
                }
            }
        }

        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    private static MetadataFacts Emit(params MethodBase[] calls)
    {
        return EmittedAssembly.Calling(ImagingAssembly + ".Fixture", calls);
    }

    private static MethodInfo Method(Type type, string name, params Type[] parameters)
    {
        return type.GetMethod(name, parameters) ?? throw new InvalidOperationException($"{type}.{name} does not exist.");
    }

    private static ConstructorInfo Constructor(Type type, params Type[] parameters)
    {
        return type.GetConstructor(parameters) ?? throw new InvalidOperationException($"{type} has no such constructor.");
    }

    // ------------------------------------------------------------------ the imaging assemblies

    [TestMethod]
    public void ImagingAssemblies_ReferenceNoFileSocketHttpOrProcessApi()
    {
        IReadOnlyList<MetadataFacts> assemblies = ReadImagingAssemblies();
        Assert.IsTrue(assemblies.Any(static facts => facts.AssemblyName == ImagingAssembly), "The compiled PowerSharp.Imaging assembly was not found; see layering-assemblies.txt.");

        IReadOnlyList<string> violations = [.. assemblies.SelectMany(Check)];

        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void ImagingAssemblies_ScanReadsRealMetadata()
    {
        // A scan that reads nothing passes everything: the assembly must show the streams and spans that codecs work on.
        MetadataFacts imaging = ReadImagingAssemblies().Single(static facts => facts.AssemblyName == ImagingAssembly);

        Assert.IsTrue(imaging.TypeReferences.Any(static type => type.FullName == "System.IO.Stream"), "PowerSharp.Imaging does not refer to System.IO.Stream.");
        Assert.IsTrue(imaging.DefinedTypes.Any(static type => type.FullName == "PowerSharp.Imaging.RasterImage"), "PowerSharp.Imaging does not define RasterImage.");
    }

    [TestMethod]
    public void ImagingAssemblies_AreFoundByNameWithTheirSubAssemblies()
    {
        Assert.IsTrue(IsImagingAssembly("PowerSharp.Imaging"));
        Assert.IsTrue(IsImagingAssembly("PowerSharp.Imaging.Codecs"));
        Assert.IsFalse(IsImagingAssembly("PowerSharp.ImagingExtras"));
        Assert.IsFalse(IsImagingAssembly("PowerSharp.Graphics"));
    }

    // ------------------------------------------------------------------ the scan fails for each entry of the deny list

    [TestMethod]
    public void Check_FixtureThatReadsStreamsAndPaths_Passes()
    {
        MetadataFacts facts = Emit(
            Constructor(typeof(MemoryStream)),
            Constructor(typeof(StreamReader), typeof(Stream)),
            Method(typeof(Path), nameof(Path.GetExtension), typeof(string)),
            Method(typeof(Stream), nameof(Stream.Flush)));

        IReadOnlyList<string> violations = Check(facts);

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Check_FixtureWithOneViolationPerDeniedApi_FailsForEach()
    {
        (string Label, MethodBase Call, string Expected)[] violators =
        [
            ("File.Exists", Method(typeof(File), nameof(File.Exists), typeof(string)), "System.IO.File"),
            ("File.ReadAllBytes", Method(typeof(File), nameof(File.ReadAllBytes), typeof(string)), "System.IO.File"),
            ("new FileStream", Constructor(typeof(FileStream), typeof(string), typeof(FileMode)), "System.IO.FileStream"),
            ("new FileInfo", Constructor(typeof(FileInfo), typeof(string)), "System.IO.FileInfo"),
            ("Directory.Exists", Method(typeof(Directory), nameof(Directory.Exists), typeof(string)), "System.IO.Directory"),
            ("new DirectoryInfo", Constructor(typeof(DirectoryInfo), typeof(string)), "System.IO.DirectoryInfo"),
            ("new FileSystemWatcher", Constructor(typeof(FileSystemWatcher)), "System.IO.FileSystemWatcher"),
            ("MemoryMappedFile.CreateFromFile", Method(typeof(MemoryMappedFile), nameof(MemoryMappedFile.CreateFromFile), typeof(string)), "System.IO.MemoryMappedFiles.MemoryMappedFile"),
            ("new StreamReader(path)", Constructor(typeof(StreamReader), typeof(string)), "System.IO.StreamReader..ctor(string)"),
            ("new StreamWriter(path)", Constructor(typeof(StreamWriter), typeof(string)), "System.IO.StreamWriter..ctor(string)"),
            ("Process.Start", Method(typeof(Process), nameof(Process.Start), typeof(string)), "System.Diagnostics.Process"),
            ("new ProcessStartInfo", Constructor(typeof(ProcessStartInfo)), "System.Diagnostics.ProcessStartInfo"),
            ("new HttpClient", Constructor(typeof(HttpClient)), "System.Net.Http.HttpClient"),
            ("new TcpClient", Constructor(typeof(TcpClient)), "System.Net.Sockets.TcpClient"),
            ("Dns.GetHostName", Method(typeof(Dns), nameof(Dns.GetHostName)), "System.Net.Dns"),
            ("WebUtility.HtmlDecode", Method(typeof(WebUtility), nameof(WebUtility.HtmlDecode), typeof(string)), "System.Net.WebUtility"),
        ];

        foreach ((string label, MethodBase call, string expected) in violators)
        {
            IReadOnlyList<string> violations = Check(Emit(call));

            Assert.IsTrue(
                violations.Any(text => text.Contains(expected, StringComparison.Ordinal)),
                $"{label} was not flagged as {expected}: {string.Join(" | ", violations)}");
        }
    }

    [TestMethod]
    public void Check_NetworkFixture_AlsoFlagsTheNetworkAssembly()
    {
        IReadOnlyList<string> violations = Check(Emit(Method(typeof(Dns), nameof(Dns.GetHostName))));

        Assert.IsTrue(
            violations.Any(static text => text.Contains("references the assembly System.Net.", StringComparison.Ordinal)),
            string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void Check_Violation_NamesTheAssemblyTheApiAndTheRule()
    {
        string message = Check(Emit(Method(typeof(File), nameof(File.Exists), typeof(string)))).Single();

        Assert.StartsWith("PowerSharp.Imaging.Fixture refers to the type System.IO.File.", message);
        Assert.Contains("IResourceResolver", message);
        Assert.Contains("FR-IMG-705", message);
    }

    [TestMethod]
    public void DenyList_NamesOnlyRealTypesOfTheSharedFramework()
    {
        // The deny list names real types: a typo would make an entry match nothing and the checks above could never fail for it.
        Assembly[] framework =
        [
            typeof(object).Assembly,
            typeof(Process).Assembly,
            typeof(DriveInfo).Assembly,
            typeof(FileSystemWatcher).Assembly,
            typeof(MemoryMappedFile).Assembly,
            typeof(Microsoft.Win32.SafeHandles.SafeFileHandle).Assembly,
        ];

        foreach ((string type, _) in s_deniedTypes)
        {
            Assert.IsTrue(framework.Any(assembly => assembly.GetType(type) is not null), $"{type} is not a type of the shared framework.");
        }

        foreach ((string ns, _) in s_deniedNamespaces)
        {
            Assert.IsTrue(
                framework.Concat([typeof(HttpClient).Assembly, typeof(Dns).Assembly]).Any(assembly => assembly.GetTypes().Any(type => type.Namespace == ns || (type.Namespace?.StartsWith(ns + ".", StringComparison.Ordinal) ?? false))),
                $"The namespace {ns} has no type in the shared framework.");
        }
    }
}
