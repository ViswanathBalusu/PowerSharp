// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>
/// The security rules of spec 35 that are decided on the compiled assemblies (T35.11.08): no library refers to network, process, script,
/// code-generation or COM APIs (NFR-NFR-174, NFR-NFR-175, spec 00 section 6, consistent with <c>eng/BannedSymbols.txt</c>), XML is read only through
/// readers that have settings (NFR-NFR-171), and ZIP archives are opened only by the assembly that owns the limited factory (NFR-NFR-172).
/// Every method is a pure function of <see cref="MetadataFacts"/> and returns one message per violation.
/// </summary>
internal static class MetadataScans
{
    /// <summary>The assembly that owns the limited ZIP factory (<see cref="SourceScans.ZipFactoryPattern"/>) and so may refer to <c>ZipArchive</c>.</summary>
    public const string ZipFactoryAssembly = "PowerSharp.Packaging";

    private const string Network = "Library code must not do network I/O (NFR-NFR-175, spec 00 C3); external resources come from caller-supplied resolvers.";
    private const string Process = "Library code must not launch processes (spec 00 C3).";
    private const string Script = "Document scripts, VBA, ActiveX, PDF and HTML scripts must never be executed, so no script host may be linked (NFR-NFR-174).";
    private const string CodeGeneration = "Runtime code generation is not NativeAOT or trim safe and runs code that nobody reviewed (spec 00 C4, NFR-NFR-174).";
    private const string Platform = "Library code must stay platform independent (spec 00 C3).";

    /// <summary>Whole namespaces that no library may refer to, with the reason. A reference to the namespace or to anything below it is a violation.</summary>
    private static readonly (string Namespace, string Reason)[] s_bannedNamespaces =
    [
        ("System.Net.Sockets", Network),
        ("System.Net.WebSockets", Network),
        ("System.Net.Mail", Network),
        ("System.Net.Quic", Network),
        ("System.Net.NetworkInformation", Network),
        ("System.Net.Security", Network),
        ("System.Net.Http.Json", Network),
        ("System.Reflection.Emit", CodeGeneration),
        ("System.Drawing", Platform),
        ("System.Management.Automation", Script),
        ("Microsoft.PowerShell", Script),
        ("Microsoft.CodeAnalysis.Scripting", Script),
        ("Microsoft.CodeAnalysis.CSharp.Scripting", Script),
        ("Microsoft.ClearScript", Script),
        ("Microsoft.Scripting", Script),
        ("Microsoft.JScript", Script),
        ("Microsoft.VisualBasic.Vsa", Script),
        ("Jint", Script),
        ("Jurassic", Script),
        ("NiL.JS", Script),
        ("YantraJS", Script),
        ("Acornima", Script),
        ("MoonSharp", Script),
        ("NLua", Script),
        ("KeraLua", Script),
        ("IronPython", Script),
        ("IronRuby", Script),
        ("Python.Runtime", Script),
        ("Microsoft.Win32.Registry", Platform),
    ];

    /// <summary>Single types that no library may refer to, with the reason.</summary>
    private static readonly (string Type, string Reason)[] s_bannedTypes =
    [
        ("System.Net.Http.HttpClient", Network),
        ("System.Net.Http.HttpClientHandler", Network),
        ("System.Net.Http.HttpMessageHandler", Network),
        ("System.Net.Http.SocketsHttpHandler", Network),
        ("System.Net.WebClient", Network),
        ("System.Net.WebRequest", Network),
        ("System.Net.HttpWebRequest", Network),
        ("System.Net.FtpWebRequest", Network),
        ("System.Net.HttpListener", Network),
        ("System.Net.ServicePointManager", Network),
        ("System.Net.Dns", Network),
        ("System.Diagnostics.ProcessStartInfo", Process),
        ("Microsoft.Win32.Registry", Platform),
        ("Microsoft.Win32.RegistryKey", Platform),
        ("Microsoft.CSharp.CSharpCodeProvider", CodeGeneration),
        // System.CodeDom.Compiler is banned by type, not as a namespace: source generators (System.Text.Json and others) mark their output
        // with GeneratedCodeAttribute from that namespace, which is compile-time code and harmless.
        ("System.CodeDom.Compiler.CodeDomProvider", CodeGeneration),
        ("System.CodeDom.Compiler.ICodeCompiler", CodeGeneration),
        ("System.CodeDom.Compiler.CompilerParameters", CodeGeneration),
        ("System.Runtime.InteropServices.ComImportAttribute", Platform),
        ("System.Runtime.InteropServices.Marshalling.GeneratedComInterfaceAttribute", Platform),
        ("System.Xml.Xsl.XslCompiledTransform", Script),
        ("System.Xml.Xsl.XsltSettings", Script),
        ("System.Xml.XmlTextReader", "XmlTextReader parses DTDs by default and resolves external entities; read XML with SafeXml.CreateReader (NFR-NFR-171)."),
        ("System.Xml.XmlValidatingReader", "XmlValidatingReader processes DTDs; read XML with SafeXml.CreateReader (NFR-NFR-171)."),
        ("System.Xml.XmlUrlResolver", "A URL resolver fetches external entities and schemas; XML must never resolve external resources (NFR-NFR-171, NFR-NFR-175)."),
        ("System.Xml.XmlSecureResolver", "A resolver fetches external entities and schemas; XML must never resolve external resources (NFR-NFR-171, NFR-NFR-175)."),
        ("System.IO.Packaging.Package", "ZIP packages are opened by the limited factory only (NFR-NFR-172)."),
    ];

    /// <summary>Methods that no library may refer to: (declaring type, method name, reason). Every overload is banned.</summary>
    private static readonly (string Type, string Method, string Reason)[] s_bannedMethods =
    [
        ("System.Diagnostics.Process", "Start", Process),
        ("System.Type", "GetTypeFromProgID", Platform),
        ("System.Type", "GetTypeFromCLSID", Platform),
        ("System.Linq.Expressions.LambdaExpression", "Compile", CodeGeneration),
        ("System.Linq.Expressions.Expression`1", "Compile", CodeGeneration),
    ];

    /// <summary>Assemblies that no library may reference at all: script hosts and network stacks that have no use in a library.</summary>
    private static readonly (string Assembly, string Reason)[] s_bannedAssemblies =
    [
        ("System.Net.Sockets", Network),
        ("System.Net.WebSockets", Network),
        ("System.Net.WebSockets.Client", Network),
        ("System.Net.Requests", Network),
        ("System.Net.WebClient", Network),
        ("System.Net.Mail", Network),
        ("System.Net.HttpListener", Network),
        ("System.Net.Quic", Network),
        ("System.Net.NameResolution", Network),
        ("System.Net.Ping", Network),
        ("System.Net.Http.Json", Network),
        ("Jint", Script),
        ("Jurassic", Script),
        ("NiL.JS", Script),
        ("YantraJS.Core", Script),
        ("Acornima", Script),
        ("MoonSharp.Interpreter", Script),
        ("NLua", Script),
        ("KeraLua", Script),
        ("IronPython", Script),
        ("IronRuby", Script),
        ("Microsoft.Scripting", Script),
        ("Microsoft.ClearScript.Core", Script),
        ("Microsoft.ClearScript.V8", Script),
        ("Microsoft.CodeAnalysis.Scripting", Script),
        ("Microsoft.CodeAnalysis.CSharp.Scripting", Script),
        ("Microsoft.JScript", Script),
        ("System.Management.Automation", Script),
        ("Python.Runtime", Script),
    ];

    /// <summary>Gets the banned namespaces for tests that compare the policy with <c>eng/BannedSymbols.txt</c>.</summary>
    public static IReadOnlyList<string> BannedNamespaces { get; } = [.. s_bannedNamespaces.Select(static entry => entry.Namespace)];

    /// <summary>Gets whether a type is banned (a banned type, or a type in a banned namespace).</summary>
    /// <param name="fullName">The full name, <c>Namespace.Type</c> or <c>Namespace.Outer+Inner</c>.</param>
    /// <returns><see langword="true"/> when no library may refer to the type.</returns>
    public static bool IsBannedType(string fullName)
    {
        return BannedTypeReason(fullName) is not null;
    }

    /// <summary>Gets whether a method is banned.</summary>
    /// <param name="declaringType">The full name of the declaring type.</param>
    /// <param name="method">The method name (<c>.ctor</c> for a constructor).</param>
    /// <returns><see langword="true"/> when no library may call the method.</returns>
    public static bool IsBannedMethod(string declaringType, string method)
    {
        return s_bannedMethods.Any(entry => entry.Type == declaringType && entry.Method == method);
    }

    /// <summary>Checks that the assembly refers to no network, process, script, code-generation, registry or COM API (NFR-NFR-174, NFR-NFR-175).</summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckNoNetworkProcessOrScriptApis(MetadataFacts facts)
    {
        List<string> violations = [];

        foreach (string reference in facts.AssemblyReferences)
        {
            foreach ((string assembly, string reason) in s_bannedAssemblies)
            {
                if (string.Equals(reference, assembly, StringComparison.Ordinal))
                {
                    violations.Add($"{facts.AssemblyName} references the assembly {reference}. {reason}");
                }
            }
        }

        foreach (TypeReferenceFact type in facts.TypeReferences)
        {
            if (BannedTypeReason(type.FullName) is { } reason)
            {
                violations.Add($"{facts.AssemblyName} refers to the type {type.FullName}. {reason}");
            }
        }

        foreach (MemberReferenceFact member in facts.MemberReferences)
        {
            foreach ((string type, string method, string reason) in s_bannedMethods)
            {
                if (member.DeclaringType == type && member.Name == method)
                {
                    violations.Add($"{facts.AssemblyName} calls {type}.{method}. {reason}");
                }
            }
        }

        return Distinct(violations);
    }

    /// <summary>
    /// Checks that XML is never read with the framework's default settings: <c>XmlReader.Create</c> needs an <c>XmlReaderSettings</c>, and the
    /// loaders of <c>XDocument</c>, <c>XElement</c>, <c>XmlDocument</c> and <c>XPathDocument</c> must be given an <c>XmlReader</c> (NFR-NFR-171).
    /// </summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckXmlReadersHaveSettings(MetadataFacts facts)
    {
        List<string> violations = [];
        foreach (MemberReferenceFact member in facts.MemberReferences)
        {
            bool hasSettings = member.ParameterTypes.Contains("System.Xml.XmlReaderSettings", StringComparer.Ordinal);
            bool hasReader = member.ParameterTypes.Contains("System.Xml.XmlReader", StringComparer.Ordinal);
            if (member.DeclaringType == "System.Xml.XmlReader" && member.Name == "Create" && !hasSettings)
            {
                violations.Add($"{facts.AssemblyName} calls XmlReader.Create({string.Join(", ", member.ParameterTypes)}) without XmlReaderSettings. Create readers with SafeXml.CreateReader or settings that prohibit DTDs and have no resolver (NFR-NFR-171).");
            }

            bool implicitLoader =
                (member.DeclaringType is "System.Xml.Linq.XDocument" or "System.Xml.Linq.XElement" && member.Name is "Load" or "Parse")
                || (member.DeclaringType == "System.Xml.XmlDocument" && member.Name is "Load" or "LoadXml")
                || (member.DeclaringType == "System.Xml.XPath.XPathDocument" && member.Name == ".ctor");
            if (implicitLoader && !hasReader)
            {
                violations.Add($"{facts.AssemblyName} calls {member.DeclaringType}.{member.Name}({string.Join(", ", member.ParameterTypes)}), which creates its own XmlReader with default settings. Pass an XmlReader from SafeXml.CreateReader (NFR-NFR-171).");
            }
        }

        return Distinct(violations);
    }

    /// <summary>
    /// Checks that only the assembly of the limited ZIP factory refers to <c>ZipArchive</c>, <c>ZipFile</c> and their helpers (NFR-NFR-172). An assembly
    /// without such references passes.
    /// </summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckZipArchiveOnlyInTheFactoryAssembly(MetadataFacts facts)
    {
        if (string.Equals(facts.AssemblyName, ZipFactoryAssembly, StringComparison.Ordinal))
        {
            return [];
        }

        return Distinct(
        [
            .. facts.TypeReferences
                .Where(static type => type.FullName is "System.IO.Compression.ZipArchive" or "System.IO.Compression.ZipArchiveEntry" or "System.IO.Compression.ZipFile" or "System.IO.Compression.ZipFileExtensions")
                .Select(type => $"{facts.AssemblyName} refers to {type.FullName}. ZIP archives are opened only by the limited factory ({SourceScans.ZipFactoryPattern}, assembly {ZipFactoryAssembly}) so that entry count, sizes, ratio and names are limited (NFR-NFR-172)."),
        ]);
    }

    /// <summary>Finds the types of an assembly whose names say that they parse untrusted input: a name that ends in <c>Parser</c> or <c>Importer</c> (NFR-NFR-170).</summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The simple names of the parser types, ordered and without duplicates.</returns>
    public static IReadOnlyList<string> FindParserTypes(MetadataFacts facts)
    {
        return
        [
            .. facts.DefinedTypes
                .Where(static type => !type.IsNested && !type.FullName.Contains('<', StringComparison.Ordinal))
                .Select(static type => type.FullName[(type.FullName.LastIndexOf('.') + 1)..])
                .Where(static name => name.EndsWith("Parser", StringComparison.Ordinal) || name.EndsWith("Importer", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string? BannedTypeReason(string fullName)
    {
        foreach ((string type, string reason) in s_bannedTypes)
        {
            if (fullName == type || fullName.StartsWith(type + "+", StringComparison.Ordinal))
            {
                return reason;
            }
        }

        foreach ((string ns, string reason) in s_bannedNamespaces)
        {
            if (fullName.StartsWith(ns + ".", StringComparison.Ordinal) || fullName == ns)
            {
                return reason;
            }
        }

        return null;
    }

    private static List<string> Distinct(IEnumerable<string> violations)
    {
        return [.. violations.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }
}
