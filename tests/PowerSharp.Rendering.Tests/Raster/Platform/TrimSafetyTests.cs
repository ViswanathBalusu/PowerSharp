// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Platform;

/// <summary>
/// The IL of the rasterizer uses nothing that trimming or NativeAOT cannot follow (NFR-RAS-012, NFR-ARC-001, T25.16.06). The
/// IL2xxx and IL3xxx analyzers of the library build are warnings as errors; this reads what was compiled.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-RAS-012")]
[Requirement("NFR-ARC-001")]
public sealed class TrimSafetyTests
{
    private const string Raster = "PowerSharp.Rendering.Raster";

    private static readonly Dictionary<short, OpCode> s_opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    private static bool IsForbidden(string member)
    {
        return member is "System.Type.GetType" or "System.Type.MakeGenericType" or "System.Reflection.MethodInfo.MakeGenericMethod"
            || member.StartsWith("System.Activator.CreateInstance", StringComparison.Ordinal)
            || member.StartsWith("System.Reflection.Emit.", StringComparison.Ordinal)
            || member.StartsWith("Microsoft.CSharp.RuntimeBinder.", StringComparison.Ordinal)
            || (member.StartsWith("System.Linq.Expressions.", StringComparison.Ordinal) && member.EndsWith(".Compile", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheRasterNamespace_UsesNoDynamicCode()
    {
        List<string> members = MembersUsed(typeof(ManagedRasterBackend).Assembly.Location, Raster);

        Assert.IsTrue(members.Count > 100, "the scan found the member references of the namespace");
        Assert.AreEqual(string.Empty, string.Join(", ", members.Where(IsForbidden).Distinct()));
    }

    [TestMethod]
    public void TheScan_FindsAForbiddenMember()
    {
        List<string> members = MembersUsed(typeof(TrimSafetyTests).Assembly.Location, typeof(TrimProbe).FullName!);

        CollectionAssert.Contains(members, "System.Type.GetType");
        Assert.IsTrue(members.Any(IsForbidden));
    }

    // The full names of the members of other assemblies that the method bodies of the types under a namespace (or of one type) use.
    private static List<string> MembersUsed(string assembly, string scope)
    {
        using FileStream stream = File.OpenRead(assembly);
        using var portable = new PEReader(stream);
        MetadataReader reader = portable.GetMetadataReader();
        var members = new List<string>();
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            TypeDefinition outer = type;
            while (!outer.GetDeclaringType().IsNil)
            {
                outer = reader.GetTypeDefinition(outer.GetDeclaringType());
            }

            string space = reader.GetString(outer.Namespace);
            string name = space + "." + reader.GetString(outer.Name);
            if (space != scope && name != scope && !space.StartsWith(scope + ".", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (MethodDefinitionHandle method in type.GetMethods())
            {
                int address = reader.GetMethodDefinition(method).RelativeVirtualAddress;
                if (address != 0)
                {
                    Scan(reader, portable.GetMethodBody(address).GetILBytes()!, members);
                }
            }
        }

        return members;
    }

    private static void Scan(MetadataReader reader, byte[] il, List<string> members)
    {
        int at = 0;
        while (at < il.Length)
        {
            short value = il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at];
            at += il[at] == 0xFE ? 2 : 1;
            OpCode code = s_opcodes[value];
            switch (code.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                    at += 1;
                    break;
                case OperandType.InlineVar:
                    at += 2;
                    break;
                case OperandType.InlineI8 or OperandType.InlineR:
                    at += 8;
                    break;
                case OperandType.InlineSwitch:
                    at += 4 + (4 * BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(at)));
                    break;
                case OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok:
                    Name(reader, MetadataTokens.EntityHandle(BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(at))), members);
                    at += 4;
                    break;
                default:
                    at += 4;
                    break;
            }
        }
    }

    private static void Name(MetadataReader reader, EntityHandle handle, List<string> members)
    {
        switch (handle.Kind)
        {
            case HandleKind.MethodSpecification:
                Name(reader, reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method, members);
                break;
            case HandleKind.MemberReference:
                MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
                if (member.Parent.Kind == HandleKind.TypeReference)
                {
                    members.Add(TypeName(reader, (TypeReferenceHandle)member.Parent) + "." + reader.GetString(member.Name));
                }

                break;
            case HandleKind.TypeReference:
                members.Add(TypeName(reader, (TypeReferenceHandle)handle));
                break;
            default:
                break;
        }
    }

    private static string TypeName(MetadataReader reader, TypeReferenceHandle handle)
    {
        TypeReference type = reader.GetTypeReference(handle);
        return reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
    }
}

// Calls a member that trimming cannot follow, so that the scan can be seen to find one.
internal static class TrimProbe
{
    internal static Type? Find(string name)
    {
        return Type.GetType(name);
    }
}
