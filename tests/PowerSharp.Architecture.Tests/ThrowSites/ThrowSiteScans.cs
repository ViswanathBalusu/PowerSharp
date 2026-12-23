// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Architecture.Tests.Security;

namespace PowerSharp.Architecture.Tests.ThrowSites;

/// <summary>A method that constructs exceptions: its type and name as a person writes them, what it constructs and whether it calls a report-before-throw helper.</summary>
/// <param name="Type">The full name of the type, with compiler-generated nested types (closures, state machines) folded into the type that owns the code.</param>
/// <param name="Method">The name of the method, with lambdas, local functions and state machines folded into the method that owns the code.</param>
/// <param name="Constructed">The full names of every type that the method creates with <c>newobj</c>.</param>
/// <param name="Reports">Whether the method calls <c>ReportAndThrow</c> or <c>ThrowLimitExceeded</c> of the reporter.</param>
internal sealed record ThrowSiteMethod(string Type, string Method, IReadOnlyList<string> Constructed, bool Reports);

/// <summary>What the throw-site scan needs from one assembly: the base type of each defined type and the methods that create objects.</summary>
/// <param name="AssemblyName">The assembly name.</param>
/// <param name="Path">The path shown in messages.</param>
/// <param name="Bases">The full name of each defined type, with the full name of its base type when the metadata names one.</param>
/// <param name="Methods">The methods that create at least one object with <c>newobj</c>, or call a report-before-throw helper.</param>
internal sealed record ThrowSiteFacts(
    string AssemblyName,
    string Path,
    IReadOnlyDictionary<string, string?> Bases,
    IReadOnlyList<ThrowSiteMethod> Methods);

/// <summary>A method that constructs a <c>PowerSharpException</c>-derived type without a report-before-throw helper (FR-DIA-112).</summary>
/// <param name="Assembly">The assembly that holds the method.</param>
/// <param name="Type">The full name of the type that owns the code.</param>
/// <param name="Method">The name of the method that owns the code.</param>
/// <param name="Exceptions">The full names of the exception types the method constructs, in ordinal order.</param>
internal sealed record ThrowSite(string Assembly, string Type, string Method, IReadOnlyList<string> Exceptions)
{
    /// <summary>Gets the site as it appears in a message and in the allow-list.</summary>
    public string Name => Type + "::" + Method;
}

/// <summary>One line of <c>eng/throw-site-allowlist.txt</c>: a type, or one method of a type, that may construct exceptions without a reporter, and why.</summary>
/// <param name="Type">The full name of the type.</param>
/// <param name="Method">The method name, or <see langword="null"/> when the entry covers every method of the type.</param>
/// <param name="Reason">Why the site has no reporter yet.</param>
/// <param name="Line">The one-based line of the entry.</param>
internal sealed record ThrowSiteAllowEntry(string Type, string? Method, string Reason, int Line)
{
    /// <summary>Gets whether the entry covers a site.</summary>
    /// <param name="site">The site.</param>
    /// <returns><see langword="true"/> when the type matches and the entry names no method or the same method.</returns>
    public bool Covers(ThrowSite site)
    {
        return string.Equals(Type, site.Type, StringComparison.Ordinal)
            && (Method is null || string.Equals(Method, site.Method, StringComparison.Ordinal));
    }
}

/// <summary>
/// The architecture rule behind FR-DIA-112 (T05.06.03): library code that creates a <c>PowerSharpException</c> delivers the matching diagnostic first, which
/// it does by calling <c>DiagnosticsReporter.ReportAndThrow</c> (or <c>ThrowLimitExceeded</c>) in the same method. The scan reads the IL of the shipped
/// assemblies with System.Reflection.Metadata, so nothing is loaded or run: it finds every <c>newobj</c> of a type that derives from
/// <c>PowerSharpException</c>, and reports the method unless the method also calls a helper or the allow-list names it. An allow-list entry that
/// matches no site is reported too, so the list shrinks as sites gain a reporter.
/// </summary>
internal static class ThrowSiteScans
{
    /// <summary>The full name of the base type of every library exception.</summary>
    public const string RootExceptionType = "PowerSharp.Primitives.Diagnostics.PowerSharpException";

    /// <summary>The full name of the type that holds the report-before-throw helpers.</summary>
    public const string ReporterType = "PowerSharp.Primitives.Diagnostics.DiagnosticsReporter";

    /// <summary>The path of the allow-list below the repository root.</summary>
    public const string AllowListPath = "eng/throw-site-allowlist.txt";

    private static readonly string[] s_helperMethods = ["ReportAndThrow", "ThrowLimitExceeded"];

    private static readonly Dictionary<ushort, OperandType> s_operandTypes = BuildOperandTable();

    /// <summary>Gets the kind of operand of every opcode; those of two bytes are <c>0xFE00</c> and the second byte.</summary>
    internal static IReadOnlyDictionary<ushort, OperandType> OperandTypes => s_operandTypes;

    /// <summary>Reads the base types and the object-creating methods of an assembly image.</summary>
    /// <param name="image">The bytes of the assembly.</param>
    /// <param name="path">The path shown in messages.</param>
    /// <returns>The facts.</returns>
    public static ThrowSiteFacts Read(byte[] image, string path)
    {
        using MemoryStream stream = new(image, writable: false);
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();

        Dictionary<string, string?> bases = new(StringComparer.Ordinal);
        Dictionary<(string Type, string Method), (HashSet<string> Constructed, bool Reports)> methods = [];
        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            bases[MetadataFacts.TypeName(reader, typeHandle)] = BaseName(reader, type.BaseType);

            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0)
                {
                    continue;
                }

                MethodBodyBlock body = peReader.GetMethodBody(method.RelativeVirtualAddress);
                ScanBody(reader, body.GetILBytes() ?? [], out HashSet<string> constructed, out bool reports);
                if (constructed.Count == 0 && !reports)
                {
                    continue;
                }

                (string owner, string name) = Describe(reader, method);
                if (methods.TryGetValue((owner, name), out (HashSet<string> Constructed, bool Reports) known))
                {
                    known.Constructed.UnionWith(constructed);
                    methods[(owner, name)] = (known.Constructed, known.Reports || reports);
                }
                else
                {
                    methods[(owner, name)] = (constructed, reports);
                }
            }
        }

        string assemblyName = reader.GetString(reader.GetAssemblyDefinition().Name);
        List<ThrowSiteMethod> list =
        [
            .. methods
                .OrderBy(static pair => pair.Key.Type, StringComparer.Ordinal)
                .ThenBy(static pair => pair.Key.Method, StringComparer.Ordinal)
                .Select(static pair => new ThrowSiteMethod(pair.Key.Type, pair.Key.Method, [.. pair.Value.Constructed.Order(StringComparer.Ordinal)], pair.Value.Reports)),
        ];
        return new ThrowSiteFacts(assemblyName, path, bases, list);
    }

    /// <summary>Finds the methods that construct an exception without calling a report-before-throw helper, ignoring the allow-list.</summary>
    /// <param name="assemblies">The assemblies; the base types of all of them are merged, so an exception that derives from one in another assembly is found.</param>
    /// <returns>The sites, ordered by assembly, type and method.</returns>
    public static IReadOnlyList<ThrowSite> FindUnreported(IReadOnlyList<ThrowSiteFacts> assemblies)
    {
        Dictionary<string, string?> bases = new(StringComparer.Ordinal);
        foreach (ThrowSiteFacts facts in assemblies)
        {
            foreach (KeyValuePair<string, string?> pair in facts.Bases)
            {
                bases[pair.Key] = pair.Value;
            }
        }

        Dictionary<string, bool> derived = new(StringComparer.Ordinal);
        List<ThrowSite> sites = [];
        foreach (ThrowSiteFacts facts in assemblies.OrderBy(static facts => facts.AssemblyName, StringComparer.Ordinal))
        {
            foreach (ThrowSiteMethod method in facts.Methods)
            {
                if (method.Reports)
                {
                    continue;
                }

                string[] exceptions = [.. method.Constructed.Where(type => IsException(type, bases, derived)).Order(StringComparer.Ordinal)];
                if (exceptions.Length > 0)
                {
                    sites.Add(new ThrowSite(facts.AssemblyName, method.Type, method.Method, exceptions));
                }
            }
        }

        return sites;
    }

    /// <summary>Checks the assemblies against the allow-list.</summary>
    /// <param name="assemblies">The assemblies to scan.</param>
    /// <param name="allowList">The entries of the allow-list.</param>
    /// <returns>One message per violating method and one per allow-list entry that covers no site; empty when the rule holds.</returns>
    public static IReadOnlyList<string> Check(IReadOnlyList<ThrowSiteFacts> assemblies, IReadOnlyList<ThrowSiteAllowEntry> allowList)
    {
        IReadOnlyList<ThrowSite> unreported = FindUnreported(assemblies);
        List<string> violations = [];
        foreach (ThrowSite site in unreported)
        {
            if (!allowList.Any(entry => entry.Covers(site)))
            {
                violations.Add(
                    $"{site.Assembly}: {site.Name} constructs {string.Join(", ", site.Exceptions)} without calling DiagnosticsReporter.ReportAndThrow (FR-DIA-112). Report through the reporter, or add the site with its reason to {AllowListPath}.");
            }
        }

        foreach (ThrowSiteAllowEntry entry in allowList)
        {
            if (!unreported.Any(entry.Covers))
            {
                string target = entry.Method is null ? entry.Type : entry.Type + "::" + entry.Method;
                violations.Add($"{AllowListPath}:{entry.Line}: the entry '{target}' matches no method that constructs an exception without a reporter; remove it.");
            }
        }

        return violations;
    }

    /// <summary>Parses the allow-list.</summary>
    /// <param name="text">
    /// The text: one entry per line as <c>Type | reason</c> or <c>Type::Method | reason</c>; blank lines and lines that start with <c>#</c> are skipped.
    /// </param>
    /// <returns>The entries, in file order.</returns>
    /// <exception cref="FormatException">A line has no type or no reason.</exception>
    public static IReadOnlyList<ThrowSiteAllowEntry> ParseAllowList(string text)
    {
        List<ThrowSiteAllowEntry> entries = [];
        string[] lines = text.Split('\n');
        for (int index = 0; index < lines.Length; index++)
        {
            string line = lines[index].Trim();
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            int bar = line.IndexOf('|', StringComparison.Ordinal);
            string target = bar < 0 ? line : line[..bar].Trim();
            string reason = bar < 0 ? string.Empty : line[(bar + 1)..].Trim();
            if (target.Length == 0 || reason.Length == 0)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{AllowListPath}:{index + 1}: an entry is 'Type | reason' or 'Type::Method | reason'; both parts are required."));
            }

            int separator = target.IndexOf("::", StringComparison.Ordinal);
            entries.Add(separator < 0
                ? new ThrowSiteAllowEntry(target, null, reason, index + 1)
                : new ThrowSiteAllowEntry(target[..separator], target[(separator + 2)..], reason, index + 1));
        }

        return entries;
    }

    private static bool IsException(string type, Dictionary<string, string?> bases, Dictionary<string, bool> cache)
    {
        if (cache.TryGetValue(type, out bool known))
        {
            return known;
        }

        // Walk the chain of base types; a cycle cannot occur in valid metadata, but the walk is bounded anyway.
        bool result = false;
        string? current = type;
        for (int depth = 0; current is not null && depth < 64; depth++)
        {
            if (string.Equals(current, RootExceptionType, StringComparison.Ordinal))
            {
                result = true;
                break;
            }

            current = bases.GetValueOrDefault(current);
        }

        cache[type] = result;
        return result;
    }

    private static string? BaseName(MetadataReader reader, EntityHandle handle)
    {
        if (handle.IsNil)
        {
            return null;
        }

        return handle.Kind switch
        {
            HandleKind.TypeReference => MetadataFacts.TypeName(reader, (TypeReferenceHandle)handle),
            HandleKind.TypeDefinition => MetadataFacts.TypeName(reader, (TypeDefinitionHandle)handle),
            _ => null,
        };
    }

    /// <summary>
    /// Walks the instructions of a method body and collects the types that <c>newobj</c> creates and whether a helper is called. Only the opcodes
    /// <c>call</c>, <c>callvirt</c> and <c>newobj</c> matter; every other opcode is skipped by the size of its operand.
    /// </summary>
    private static void ScanBody(MetadataReader reader, byte[] il, out HashSet<string> constructed, out bool reports)
    {
        constructed = new HashSet<string>(StringComparer.Ordinal);
        reports = false;
        int position = 0;
        while (position < il.Length)
        {
            ushort opcode = il[position++];
            if (opcode == 0xFE && position < il.Length)
            {
                opcode = (ushort)(0xFE00 | il[position++]);
            }

            if (!s_operandTypes.TryGetValue(opcode, out OperandType operand))
            {
                return;
            }

            int size = OperandSize(operand, il, position);
            bool isCall = opcode is 0x28 or 0x6F;
            bool isNewObject = opcode == 0x73;
            if ((isCall || isNewObject) && position + 4 <= il.Length)
            {
                int token = BitConverter.ToInt32(il, position);
                (string Type, string Name)? target = ResolveMethod(reader, MetadataTokens.EntityHandle(token));
                if (target is { } method)
                {
                    if (isNewObject)
                    {
                        constructed.Add(method.Type);
                    }
                    else if (string.Equals(method.Type, ReporterType, StringComparison.Ordinal) && s_helperMethods.Contains(method.Name, StringComparer.Ordinal))
                    {
                        reports = true;
                    }
                }
            }

            position += size;
        }
    }

    internal static int OperandSize(OperandType operand, byte[] il, int position)
    {
        switch (operand)
        {
            case OperandType.InlineNone:
                return 0;
            case OperandType.ShortInlineBrTarget:
            case OperandType.ShortInlineI:
            case OperandType.ShortInlineVar:
                return 1;
            case OperandType.InlineVar:
                return 2;
            case OperandType.InlineI8:
            case OperandType.InlineR:
                return 8;
            case OperandType.InlineSwitch:
                return position + 4 <= il.Length ? 4 + (4 * BitConverter.ToInt32(il, position)) : il.Length;
            default:
                return 4;
        }
    }

    private static (string Type, string Name)? ResolveMethod(MetadataReader reader, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            MethodDefinition definition = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
            return (MetadataFacts.TypeName(reader, definition.GetDeclaringType()), reader.GetString(definition.Name));
        }

        if (handle.Kind == HandleKind.MemberReference)
        {
            MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
            string? type = member.Parent.Kind switch
            {
                HandleKind.TypeReference => MetadataFacts.TypeName(reader, (TypeReferenceHandle)member.Parent),
                HandleKind.TypeDefinition => MetadataFacts.TypeName(reader, (TypeDefinitionHandle)member.Parent),
                _ => null,
            };
            return type is null ? null : (type, reader.GetString(member.Name));
        }

        if (handle.Kind == HandleKind.MethodSpecification)
        {
            return ResolveMethod(reader, reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method);
        }

        return null;
    }

    /// <summary>
    /// Names the code that owns a method. A lambda, a local function, a closure class and an async or iterator state machine are compiler-generated; the
    /// name of the method that holds them is between the angle brackets (<c>&lt;Load&gt;d__3</c>, <c>&lt;Run&gt;b__0_1</c>), so the site is named by the
    /// type and method a person wrote.
    /// </summary>
    internal static (string Type, string Method) Describe(MetadataReader reader, MethodDefinition method)
    {
        TypeDefinitionHandle typeHandle = method.GetDeclaringType();
        string? owner = null;
        while (true)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            TypeDefinitionHandle outer = type.GetDeclaringType();
            string name = reader.GetString(type.Name);
            if (outer.IsNil || !name.Contains('<', StringComparison.Ordinal))
            {
                break;
            }

            owner ??= Between(name);
            typeHandle = outer;
        }

        string methodName = reader.GetString(method.Name);
        owner ??= Between(methodName);
        return (MetadataFacts.TypeName(reader, typeHandle), owner ?? methodName);
    }

    private static string? Between(string name)
    {
        int open = name.IndexOf('<', StringComparison.Ordinal);
        int close = name.IndexOf('>', StringComparison.Ordinal);
        return open == 0 && close > 1 ? name[1..close] : null;
    }

    private static Dictionary<ushort, OperandType> BuildOperandTable()
    {
        Dictionary<ushort, OperandType> table = [];
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode opcode)
            {
                table[unchecked((ushort)opcode.Value)] = opcode.OperandType;
            }
        }

        return table;
    }
}
