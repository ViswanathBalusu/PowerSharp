// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Architecture.Tests.Security;

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>A member of a defined type: the full name of the type and the name of the method, field, property or event.</summary>
internal sealed record MemberFact(string DeclaringType, string Name);

/// <summary>A literal (<c>const</c>) field that a consumer can see: public, or protected in a type that a consumer can derive from.</summary>
internal sealed record ExposedConstantFact(string DeclaringType, string Name);

/// <summary>
/// What the compliance architecture tests need from the metadata of a managed assembly (T37.02.01, T37.02.03): the assembly version, the
/// informational version attribute, every defined type and member name, the exposed constants, the user strings of the code and the
/// references that the security tests already read (<see cref="MetadataFacts"/>). Read with System.Reflection.Metadata, so the assembly is
/// never loaded or run.
/// </summary>
internal sealed record ComplianceFacts(
    string AssemblyName,
    string Path,
    Version AssemblyVersion,
    string? InformationalVersion,
    IReadOnlyList<string> TypeNames,
    IReadOnlyList<MemberFact> Members,
    IReadOnlyList<ExposedConstantFact> ExposedConstants,
    IReadOnlyList<string> UserStrings,
    MetadataFacts References)
{
    /// <summary>Reads the facts of an assembly file.</summary>
    /// <param name="path">The path of the assembly.</param>
    /// <returns>The facts.</returns>
    public static ComplianceFacts ReadFile(string path)
    {
        return Read(File.ReadAllBytes(path), path);
    }

    /// <summary>Reads the facts of an assembly image.</summary>
    /// <param name="image">The bytes of the assembly.</param>
    /// <param name="path">The path shown in messages.</param>
    /// <returns>The facts.</returns>
    public static ComplianceFacts Read(byte[] image, string path)
    {
        using MemoryStream stream = new(image, writable: false);
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();
        AssemblyDefinition assembly = reader.GetAssemblyDefinition();

        List<string> typeNames = [];
        List<MemberFact> members = [];
        List<ExposedConstantFact> constants = [];
        Dictionary<TypeDefinitionHandle, bool> exposure = [];
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            string fullName = MetadataFacts.TypeName(reader, handle);
            if (IsCompilerGenerated(fullName))
            {
                continue;
            }

            typeNames.Add(fullName);
            bool exposed = IsExposed(reader, type, exposure);
            bool isEnum = BaseTypeName(reader, type) == "System.Enum";

            foreach (MethodDefinitionHandle method in type.GetMethods())
            {
                AddMember(reader, members, fullName, reader.GetMethodDefinition(method).Name);
            }

            foreach (PropertyDefinitionHandle property in type.GetProperties())
            {
                AddMember(reader, members, fullName, reader.GetPropertyDefinition(property).Name);
            }

            foreach (EventDefinitionHandle evt in type.GetEvents())
            {
                AddMember(reader, members, fullName, reader.GetEventDefinition(evt).Name);
            }

            foreach (FieldDefinitionHandle field in type.GetFields())
            {
                FieldDefinition definition = reader.GetFieldDefinition(field);
                AddMember(reader, members, fullName, definition.Name);
                FieldAttributes access = definition.Attributes & FieldAttributes.FieldAccessMask;
                bool visible = access is FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem;
                if (exposed && !isEnum && visible && (definition.Attributes & FieldAttributes.Literal) != 0)
                {
                    constants.Add(new ExposedConstantFact(fullName, reader.GetString(definition.Name)));
                }
            }
        }

        List<string> userStrings = [];
        UserStringHandle userString = MetadataTokens.UserStringHandle(0);
        while (true)
        {
            userString = reader.GetNextHandle(userString);
            if (userString.IsNil)
            {
                break;
            }

            userStrings.Add(reader.GetUserString(userString));
        }

        return new ComplianceFacts(
            reader.GetString(assembly.Name),
            path,
            assembly.Version,
            ReadInformationalVersion(reader, assembly),
            typeNames,
            members,
            constants,
            userStrings,
            MetadataFacts.Read(new MemoryStream(image, writable: false), path));
    }

    private static void AddMember(MetadataReader reader, List<MemberFact> members, string declaringType, StringHandle name)
    {
        string text = reader.GetString(name);
        if (!IsCompilerGenerated(text))
        {
            members.Add(new MemberFact(declaringType, text));
        }
    }

    private static bool IsCompilerGenerated(string name)
    {
        return name.Contains('<', StringComparison.Ordinal) || name == "<Module>";
    }

    private static string? ReadInformationalVersion(MetadataReader reader, AssemblyDefinition assembly)
    {
        foreach (CustomAttributeHandle handle in assembly.GetCustomAttributes())
        {
            CustomAttribute attribute = reader.GetCustomAttribute(handle);
            if (AttributeTypeName(reader, attribute) != "System.Reflection.AssemblyInformationalVersionAttribute")
            {
                continue;
            }

            BlobReader value = reader.GetBlobReader(attribute.Value);
            if (value.ReadUInt16() != 1)
            {
                return null;
            }

            return value.ReadSerializedString();
        }

        return null;
    }

    private static string? AttributeTypeName(MetadataReader reader, CustomAttribute attribute)
    {
        return attribute.Constructor.Kind switch
        {
            HandleKind.MemberReference when reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent.Kind == HandleKind.TypeReference
                => MetadataFacts.TypeName(reader, (TypeReferenceHandle)reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent),
            HandleKind.MethodDefinition
                => MetadataFacts.TypeName(reader, reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()),
            _ => null,
        };
    }

    private static string? BaseTypeName(MetadataReader reader, TypeDefinition type)
    {
        if (type.BaseType.IsNil)
        {
            return null;
        }

        return type.BaseType.Kind switch
        {
            HandleKind.TypeReference => MetadataFacts.TypeName(reader, (TypeReferenceHandle)type.BaseType),
            HandleKind.TypeDefinition => MetadataFacts.TypeName(reader, (TypeDefinitionHandle)type.BaseType),
            _ => null,
        };
    }

    /// <summary>A type is exposed when a consumer outside the assembly can name it, or derive from it for a nested protected type.</summary>
    private static bool IsExposed(MetadataReader reader, TypeDefinition type, Dictionary<TypeDefinitionHandle, bool> cache)
    {
        TypeAttributes visibility = type.Attributes & TypeAttributes.VisibilityMask;
        if (visibility == TypeAttributes.Public)
        {
            return true;
        }

        if (visibility is not (TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem))
        {
            return false;
        }

        TypeDefinitionHandle declaring = type.GetDeclaringType();
        if (cache.TryGetValue(declaring, out bool known))
        {
            return known;
        }

        bool exposed = IsExposed(reader, reader.GetTypeDefinition(declaring), cache);
        cache[declaring] = exposed;
        return exposed;
    }
}
