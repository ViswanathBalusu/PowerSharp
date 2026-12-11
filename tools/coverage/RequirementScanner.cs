using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace PowerSharp.Coverage;

/// <summary>A test method (or a method that names requirements) and the requirement IDs it carries.</summary>
/// <param name="Assembly">The simple name of the test assembly.</param>
/// <param name="Name">The type and method, <c>Namespace.Type.Method</c> (a nested type is <c>Namespace.Outer+Inner</c>).</param>
/// <param name="Ids">The requirement IDs of the method and of its class, sorted and distinct.</param>
/// <param name="IsTest">Whether the method has a test-method attribute.</param>
internal sealed record ScannedTest(string Assembly, string Name, IReadOnlyList<string> Ids, bool IsTest);

/// <summary>The requirement attributes of one test assembly.</summary>
/// <param name="Assembly">The simple name of the assembly.</param>
/// <param name="TestCount">The number of test methods, with or without IDs.</param>
/// <param name="Tests">The methods that carry at least one ID, ordered by name.</param>
internal sealed record AssemblyScan(string Assembly, int TestCount, IReadOnlyList<ScannedTest> Tests);

/// <summary>A file that is not a managed assembly.</summary>
internal sealed class AssemblyFormatException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="AssemblyFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public AssemblyFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AssemblyFormatException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="inner">The cause.</param>
    public AssemblyFormatException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="AssemblyFormatException"/> class.</summary>
    public AssemblyFormatException()
    {
    }
}

/// <summary>
/// Collects the <c>[Requirement("FR-…")]</c> attributes (FR-TST-012) of compiled test assemblies by reading their
/// metadata with <c>System.Reflection.Metadata</c> (T36.11.03). Nothing is loaded, resolved or executed, so the scan works on assemblies
/// of any target framework and cannot run test code.
/// </summary>
/// <remarks>
/// <para>
/// The attribute is recognized by its name, <c>PowerSharp.Testing.RequirementAttribute</c>, and the ID is decoded from the first
/// constructor argument. A test is a method with <c>TestMethodAttribute</c> of MSTest or an attribute whose name ends with
/// <c>TestMethodAttribute</c> or that derives from one inside the assembly. The IDs of a class apply to each of its test methods
/// (the attribute is not inherited, so base classes and nested classes do not pass theirs on). A method that carries the
/// attribute itself counts even without a test-method attribute, because its author named a requirement it verifies; a class-level ID
/// never makes a helper method a test.
/// </para>
/// <para>
/// A data-driven test is one test whatever its number of rows. The same test found in several copies of an assembly (the culture-matrix
/// configuration writes a second build) counts once.
/// </para>
/// </remarks>
internal static class RequirementScanner
{
    private const string RequirementNamespace = "PowerSharp.Testing";
    private const string RequirementName = "RequirementAttribute";
    private const string TestMethodSuffix = "TestMethodAttribute";

    /// <summary>Expands files and directories into the assemblies to scan.</summary>
    /// <param name="paths">Assembly files, which are taken as they are, and directories, which are searched recursively for <paramref name="pattern"/> (build output under <c>obj</c> is skipped).</param>
    /// <param name="pattern">The file name pattern for directories, for example <c>*.Tests.dll</c>.</param>
    /// <returns>The full paths, sorted (ordinal) and distinct.</returns>
    /// <exception cref="AssemblyFormatException">A path does not exist.</exception>
    public static IReadOnlyList<string> FindAssemblies(IEnumerable<string> paths, string pattern)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        List<string> files = [];
        foreach (string path in paths)
        {
            if (File.Exists(path))
            {
                files.Add(Path.GetFullPath(path));
            }
            else if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path, pattern, SearchOption.AllDirectories)
                    .Where(f => !IsBuildIntermediate(f))
                    .Select(Path.GetFullPath));
            }
            else
            {
                throw new AssemblyFormatException($"the test assembly path '{path}' does not exist");
            }
        }

        return [.. files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Reads the requirement attributes of an assembly file.</summary>
    /// <param name="path">The assembly.</param>
    /// <returns>The scan: the assembly name, the number of test methods and the methods that carry at least one ID.</returns>
    /// <exception cref="AssemblyFormatException">The file is not a managed assembly.</exception>
    public static AssemblyScan Scan(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using PEReader pe = new(stream);
            if (!pe.HasMetadata)
            {
                throw new AssemblyFormatException($"'{path}' is not a managed assembly");
            }

            return Scan(pe.GetMetadataReader());
        }
        catch (BadImageFormatException ex)
        {
            throw new AssemblyFormatException($"'{path}' is not a managed assembly: {ex.Message}", ex);
        }
    }

    /// <summary>Reads the requirement attributes from metadata.</summary>
    /// <param name="reader">The metadata of the assembly.</param>
    /// <returns>The scan: the assembly name, the number of test methods and the methods that carry at least one ID.</returns>
    public static AssemblyScan Scan(MetadataReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        string assembly = reader.IsAssembly ? reader.GetString(reader.GetAssemblyDefinition().Name) : string.Empty;
        HashSet<TypeDefinitionHandle> testAttributes = FindLocalTestMethodAttributes(reader);
        List<ScannedTest> found = [];
        int tests = 0;
        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            List<string> classIds = ReadIds(reader, type.GetCustomAttributes());
            string typeName = FullName(reader, type);
            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                bool isTest = IsTest(reader, method.GetCustomAttributes(), testAttributes);
                if (isTest)
                {
                    tests++;
                }

                List<string> ids = ReadIds(reader, method.GetCustomAttributes());
                if (isTest)
                {
                    ids.AddRange(classIds);
                }

                if (ids.Count == 0)
                {
                    continue;
                }

                found.Add(new ScannedTest(
                    assembly,
                    typeName + "." + reader.GetString(method.Name),
                    [.. ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                    isTest));
            }
        }

        return new AssemblyScan(assembly, tests, [.. found.OrderBy(t => t.Name, StringComparer.Ordinal)]);
    }

    private static bool IsBuildIntermediate(string path)
    {
        string normalized = path.Replace('\\', '/');
        return normalized.Contains("/obj/", StringComparison.Ordinal) || normalized.Contains("/ref/", StringComparison.Ordinal) || normalized.Contains("/refint/", StringComparison.Ordinal);
    }

    // The attribute types of this assembly that derive (directly or through other local types) from an MSTest test-method attribute.
    private static HashSet<TypeDefinitionHandle> FindLocalTestMethodAttributes(MetadataReader reader)
    {
        HashSet<TypeDefinitionHandle> derived = [];
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
            {
                if (derived.Contains(handle))
                {
                    continue;
                }

                EntityHandle baseType = reader.GetTypeDefinition(handle).BaseType;
                bool isTestAttribute = baseType.Kind switch
                {
                    HandleKind.TypeReference => IsTestMethodAttribute(reader, reader.GetTypeReference((TypeReferenceHandle)baseType)),
                    HandleKind.TypeDefinition => derived.Contains((TypeDefinitionHandle)baseType),
                    _ => false,
                };
                if (isTestAttribute)
                {
                    derived.Add(handle);
                    changed = true;
                }
            }
        }

        return derived;
    }

    private static bool IsTestMethodAttribute(MetadataReader reader, TypeReference type)
    {
        // MSTest's TestMethodAttribute and DataTestMethodAttribute, and the derived attributes of other assemblies by their conventional name.
        return reader.GetString(type.Name).EndsWith(TestMethodSuffix, StringComparison.Ordinal);
    }

    private static bool IsTest(MetadataReader reader, CustomAttributeHandleCollection attributes, HashSet<TypeDefinitionHandle> localTestAttributes)
    {
        foreach (CustomAttributeHandle handle in attributes)
        {
            EntityHandle constructor = reader.GetCustomAttribute(handle).Constructor;
            if (TryGetAttributeType(reader, constructor, out EntityHandle type))
            {
                if (type.Kind == HandleKind.TypeReference && IsTestMethodAttribute(reader, reader.GetTypeReference((TypeReferenceHandle)type)))
                {
                    return true;
                }

                if (type.Kind == HandleKind.TypeDefinition && localTestAttributes.Contains((TypeDefinitionHandle)type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<string> ReadIds(MetadataReader reader, CustomAttributeHandleCollection attributes)
    {
        List<string> ids = [];
        foreach (CustomAttributeHandle handle in attributes)
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (!TryGetAttributeType(reader, attribute.Constructor, out EntityHandle type) || !IsRequirementAttribute(reader, type))
            {
                continue;
            }

            BlobReader blob = reader.GetBlobReader(attribute.Value);
            const ushort Prolog = 0x0001;
            if (blob.RemainingBytes < sizeof(ushort) || blob.ReadUInt16() != Prolog)
            {
                continue;
            }

            try
            {
                string? id = blob.ReadSerializedString();
                if (!string.IsNullOrEmpty(id))
                {
                    ids.Add(id);
                }
            }
            catch (BadImageFormatException)
            {
                // A malformed attribute blob names no requirement; the compiler never writes one.
            }
        }

        return ids;
    }

    private static bool IsRequirementAttribute(MetadataReader reader, EntityHandle type)
    {
        switch (type.Kind)
        {
            case HandleKind.TypeReference:
                TypeReference reference = reader.GetTypeReference((TypeReferenceHandle)type);
                return reader.StringComparer.Equals(reference.Name, RequirementName) && reader.StringComparer.Equals(reference.Namespace, RequirementNamespace);
            case HandleKind.TypeDefinition:
                TypeDefinition definition = reader.GetTypeDefinition((TypeDefinitionHandle)type);
                return reader.StringComparer.Equals(definition.Name, RequirementName) && reader.StringComparer.Equals(definition.Namespace, RequirementNamespace);
            default:
                return false;
        }
    }

    private static bool TryGetAttributeType(MetadataReader reader, EntityHandle constructor, out EntityHandle type)
    {
        switch (constructor.Kind)
        {
            case HandleKind.MemberReference:
                type = reader.GetMemberReference((MemberReferenceHandle)constructor).Parent;
                return true;
            case HandleKind.MethodDefinition:
                type = reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType();
                return true;
            default:
                type = default;
                return false;
        }
    }

    private static string FullName(MetadataReader reader, TypeDefinition type)
    {
        TypeDefinitionHandle declaring = type.GetDeclaringType();
        string name = reader.GetString(type.Name);
        if (!declaring.IsNil)
        {
            return FullName(reader, reader.GetTypeDefinition(declaring)) + "+" + name;
        }

        string ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }
}
