// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>A type that an assembly refers to: its full name (<c>Namespace.Outer+Inner</c>) and the assembly that the reference points at, when it names one.</summary>
internal sealed record TypeReferenceFact(string FullName, string? Assembly);

/// <summary>A method or constructor that an assembly refers to (a MemberRef row), with the full names of the parameter types of its signature.</summary>
internal sealed record MemberReferenceFact(string DeclaringType, string Name, IReadOnlyList<string> ParameterTypes);

/// <summary>A type defined in an assembly with the types it inherits from or implements, as far as they are named in the metadata.</summary>
internal sealed record TypeDefinitionFact(string FullName, bool IsNested, IReadOnlyList<string> BaseTypes);

/// <summary>
/// What the security architecture tests need from the metadata of a managed assembly (T35.11.08): the AssemblyRef names, the TypeRef rows,
/// the method MemberRef rows with decoded parameter types, and the defined types with their bases. Read with System.Reflection.Metadata, so
/// the assembly is never loaded or run.
/// </summary>
internal sealed record MetadataFacts(
    string AssemblyName,
    string Path,
    IReadOnlyList<string> AssemblyReferences,
    IReadOnlyList<TypeReferenceFact> TypeReferences,
    IReadOnlyList<MemberReferenceFact> MemberReferences,
    IReadOnlyList<TypeDefinitionFact> DefinedTypes)
{
    /// <summary>Reads the metadata of an assembly file.</summary>
    /// <param name="path">The path of the assembly.</param>
    /// <returns>The facts.</returns>
    public static MetadataFacts ReadFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Read(stream, path);
    }

    /// <summary>Reads the metadata of an assembly image.</summary>
    /// <param name="stream">The image.</param>
    /// <param name="path">The path shown in messages.</param>
    /// <returns>The facts.</returns>
    public static MetadataFacts Read(Stream stream, string path)
    {
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();
        string assemblyName = reader.GetString(reader.GetAssemblyDefinition().Name);

        List<string> assemblyReferences = [.. reader.AssemblyReferences.Select(handle => reader.GetString(reader.GetAssemblyReference(handle).Name))];

        List<TypeReferenceFact> typeReferences = [];
        foreach (TypeReferenceHandle handle in reader.TypeReferences)
        {
            typeReferences.Add(new TypeReferenceFact(TypeName(reader, handle), ScopeAssembly(reader, handle)));
        }

        SignatureNames provider = new();
        List<MemberReferenceFact> memberReferences = [];
        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            if (member.GetKind() != MemberReferenceKind.Method)
            {
                continue;
            }

            string? declaring = member.Parent.Kind switch
            {
                HandleKind.TypeReference => TypeName(reader, (TypeReferenceHandle)member.Parent),
                HandleKind.TypeSpecification => provider.GetTypeFromSpecification(reader, null, (TypeSpecificationHandle)member.Parent, 0),
                _ => null,
            };
            if (declaring is null)
            {
                continue;
            }

            MethodSignature<string> signature = member.DecodeMethodSignature(provider, null);
            memberReferences.Add(new MemberReferenceFact(declaring, reader.GetString(member.Name), [.. signature.ParameterTypes]));
        }

        List<TypeDefinitionFact> definedTypes = [];
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition definition = reader.GetTypeDefinition(handle);
            List<string> bases = [];
            if (!definition.BaseType.IsNil)
            {
                bases.Add(EntityName(reader, provider, definition.BaseType));
            }

            foreach (InterfaceImplementationHandle implementation in definition.GetInterfaceImplementations())
            {
                bases.Add(EntityName(reader, provider, reader.GetInterfaceImplementation(implementation).Interface));
            }

            definedTypes.Add(new TypeDefinitionFact(TypeName(reader, handle), !definition.GetDeclaringType().IsNil, bases));
        }

        return new MetadataFacts(assemblyName, path, assemblyReferences, typeReferences, memberReferences, definedTypes);
    }

    private static string EntityName(MetadataReader reader, SignatureNames provider, EntityHandle handle)
    {
        return handle.Kind switch
        {
            HandleKind.TypeReference => TypeName(reader, (TypeReferenceHandle)handle),
            HandleKind.TypeDefinition => TypeName(reader, (TypeDefinitionHandle)handle),
            HandleKind.TypeSpecification => provider.GetTypeFromSpecification(reader, null, (TypeSpecificationHandle)handle, 0),
            _ => string.Empty,
        };
    }

    internal static string TypeName(MetadataReader reader, TypeReferenceHandle handle)
    {
        TypeReference reference = reader.GetTypeReference(handle);
        string name = reader.GetString(reference.Name);
        if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            return TypeName(reader, (TypeReferenceHandle)reference.ResolutionScope) + "+" + name;
        }

        string ns = reader.GetString(reference.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    internal static string TypeName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        TypeDefinition definition = reader.GetTypeDefinition(handle);
        string name = reader.GetString(definition.Name);
        TypeDefinitionHandle declaring = definition.GetDeclaringType();
        if (!declaring.IsNil)
        {
            return TypeName(reader, declaring) + "+" + name;
        }

        string ns = reader.GetString(definition.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    private static string? ScopeAssembly(MetadataReader reader, TypeReferenceHandle handle)
    {
        TypeReference reference = reader.GetTypeReference(handle);
        return reference.ResolutionScope.Kind switch
        {
            HandleKind.AssemblyReference => reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name),
            HandleKind.TypeReference => ScopeAssembly(reader, (TypeReferenceHandle)reference.ResolutionScope),
            _ => null,
        };
    }

    /// <summary>Decodes the types of a signature to their full names; generic arguments, arrays and modifiers are reduced to the type they decorate.</summary>
    private sealed class SignatureNames : ISignatureTypeProvider<string, object?>
    {
        public string GetArrayType(string elementType, ArrayShape shape)
        {
            return elementType + "[]";
        }

        public string GetByReferenceType(string elementType)
        {
            return elementType;
        }

        public string GetFunctionPointerType(MethodSignature<string> signature)
        {
            return "fnptr";
        }

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        {
            return genericType;
        }

        public string GetGenericMethodParameter(object? genericContext, int index)
        {
            return "!!" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string GetGenericTypeParameter(object? genericContext, int index)
        {
            return "!" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
        {
            return unmodifiedType;
        }

        public string GetPinnedType(string elementType)
        {
            return elementType;
        }

        public string GetPointerType(string elementType)
        {
            return elementType + "*";
        }

        public string GetPrimitiveType(PrimitiveTypeCode typeCode)
        {
            return "System." + typeCode;
        }

        public string GetSZArrayType(string elementType)
        {
            return elementType + "[]";
        }

        public string GetTypeFromDefinition(MetadataReader metadataReader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            return TypeName(metadataReader, handle);
        }

        public string GetTypeFromReference(MetadataReader metadataReader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            return TypeName(metadataReader, handle);
        }

        public string GetTypeFromSpecification(MetadataReader metadataReader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return metadataReader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }
    }
}
