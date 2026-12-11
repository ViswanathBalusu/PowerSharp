// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Execution;

/// <summary>
/// The I/O audit of the rasterizer (T25.08.07, FR-RAS-383): reads the compiled <c>PowerSharp.Rendering</c> assembly with
/// <c>System.Reflection.Metadata</c> and checks that no method of the <c>PowerSharp.Rendering.Raster</c> namespace refers to the file
/// system, the temporary directory or the network, except <c>RenderedImage.Save(string)</c>, which writes the file that the caller named.
/// </summary>
/// <remarks>
/// The scan reads the IL of every method body, so it sees the calls, the object creations, the field accesses and the type tokens
/// (<c>ldtoken</c>, casts, generic arguments) that the compiler emitted, including those in lambdas, iterators and local functions,
/// which live in nested types of the namespace. A second test runs the same scanner over fixtures that do what the audit forbids, so
/// that a scanner that finds nothing cannot pass the audit by accident.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-383")]
public sealed class RasterIoAuditTests
{
    private const string RasterNamespace = "PowerSharp.Rendering.Raster";

    private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(static f => f.FieldType == typeof(OpCode))
        .Select(static f => (OpCode)f.GetValue(null)!)
        .ToDictionary(static o => o.Value);

    // ------------------------------------------------------------------ the audit

    [TestMethod]
    public void RasterNamespace_ReferencesNoFileSystemOrNetworkMember_ExceptRenderedImageSaveToAPath()
    {
        string path = typeof(ManagedRasterBackend).Assembly.Location;

        ScanResult result = Scan(path, static typeName => IsInNamespace(typeName, RasterNamespace), "PowerSharp.Rendering.Raster.RenderedImage", "Save");

        Assert.IsGreaterThan(50, result.MethodsScanned, "The scan reads the methods of the raster namespace.");
        Assert.IsTrue(result.TypesScanned.Contains("PowerSharp.Rendering.Raster.Execution.CommandExecutor"));
        Assert.IsTrue(result.TypesScanned.Contains("PowerSharp.Rendering.Raster.Surfaces.SurfacePool"));
        Assert.IsEmpty(result.Findings, "File system, temporary directory or network references in the raster backend (FR-RAS-383):" + Environment.NewLine + string.Join(Environment.NewLine, result.Findings));
    }

    // ------------------------------------------------------------------ the scanner against known offenders

    [TestMethod]
    public void Scanner_FindsEveryKindOfForbiddenReference_AndOnlyThose()
    {
        string path = typeof(RasterIoAuditTests).Assembly.Location;

        string image = typeof(Fixtures.Image).FullName!.Replace('+', '/');

        ScanResult result = Scan(path, static typeName => typeName.Contains("RasterIoAuditTests/Fixtures", StringComparison.Ordinal), image, "Save");

        // Each finding reads "Namespace.RasterIoAuditTests/Fixtures[/Image]::Method -> reference"; a lambda lives in a nested compiler
        // type, and its method is named after the method it was written in.
        foreach (string offender in new[]
        {
            "Fixtures::CallsFile -> System.IO.File::Exists",
            "Fixtures::ListsADirectory -> System.IO.Directory::GetFiles",
            "Fixtures::CreatesFileStream -> System.IO.FileStream::.ctor",
            "Fixtures::CallsTempPath -> System.IO.Path::GetTempPath",
            "Fixtures::CreatesHttpClient -> System.Net.Http.HttpClient::.ctor",
            "Fixtures::OpensASocket -> System.Net.Sockets.Socket::.ctor",
            "Fixtures::ReadsTheFileTypeToken -> System.IO.File",
            "Fixtures::HidesTheTypeInAGenericArgument -> System.Collections.Generic.List`1<System.IO.FileStream>::.ctor",
            "<HidesTheCallInALambda>",
            "Image::SaveToAStream -> System.IO.FileStream::.ctor",
            "Image::Write -> System.IO.File::WriteAllText",
        })
        {
            Assert.IsTrue(result.Findings.Any(f => f.Contains(offender, StringComparison.Ordinal)), $"The scan misses: {offender}");
        }

        // The exemption is the one method with one string parameter; the same name with another signature, and everything else, is not exempt.
        Assert.IsFalse(result.Findings.Any(static f => f.Contains("Image::Save ->", StringComparison.Ordinal)), "Save(string) is exempt.");

        // Path.Combine, MemoryStream and Stream do not touch the file system.
        Assert.IsFalse(result.Findings.Any(static f => f.Contains("::AllowedCalls", StringComparison.Ordinal)));
        Assert.IsTrue(result.TypesScanned.Contains(image));
    }

    // ------------------------------------------------------------------ the scanner

    private sealed record ScanResult(int MethodsScanned, HashSet<string> TypesScanned, List<string> Findings);

    private static bool IsInNamespace(string typeName, string root)
    {
        return typeName.StartsWith(root + ".", StringComparison.Ordinal);
    }

    // Reads every method body of the types that the filter accepts. A finding reads "Type::Method -> reference".
    private static ScanResult Scan(string assemblyPath, Func<string, bool> typeFilter, string exemptType, string exemptMethod)
    {
        using FileStream stream = File.OpenRead(assemblyPath);
        using var pe = new PEReader(stream);
        MetadataReader reader = pe.GetMetadataReader();
        var names = new NameProvider(reader);
        var findings = new List<string>();
        var types = new HashSet<string>(StringComparer.Ordinal);
        int methods = 0;

        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            string typeName = names.TypeName(typeHandle);
            if (!typeFilter(typeName))
            {
                continue;
            }

            _ = types.Add(typeName);
            foreach (MethodDefinitionHandle methodHandle in reader.GetTypeDefinition(typeHandle).GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0)
                {
                    continue;
                }

                methods++;
                string methodName = reader.GetString(method.Name);
                bool exempt = typeName == exemptType
                    && methodName == exemptMethod
                    && method.DecodeSignature(names, null) is { ParameterTypes: [{ } only] } && only == "System.String";
                if (exempt)
                {
                    continue;
                }

                byte[] il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
                foreach (EntityHandle operand in OperandsOf(il))
                {
                    string? hit = Forbidden(reader, names, operand);
                    if (hit is not null)
                    {
                        findings.Add(typeName + "::" + methodName + " -> " + hit);
                    }
                }
            }
        }

        return new ScanResult(methods, types, findings);
    }

    // The metadata tokens that the instructions of a method body carry: calls, object creations, field accesses and type tokens.
    private static IEnumerable<EntityHandle> OperandsOf(byte[] il)
    {
        int i = 0;
        while (i < il.Length)
        {
            short code = il[i++];
            if (code == 0xFE)
            {
                code = unchecked((short)(0xFE00 | il[i++]));
            }

            OpCode op = s_opCodes[code];
            switch (op.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    i += 8;
                    break;
                case OperandType.InlineSwitch:
                    {
                        int count = BitConverter.ToInt32(il, i);
                        i += 4 + (4 * count);
                        break;
                    }

                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                    yield return MetadataTokens.EntityHandle(BitConverter.ToInt32(il, i));
                    i += 4;
                    break;
                default:
                    // InlineBrTarget, InlineI, InlineSig, InlineString and ShortInlineR are four bytes and name no member.
                    i += 4;
                    break;
            }
        }
    }

    // Describes a forbidden reference, or returns null.
    private static string? Forbidden(MetadataReader reader, NameProvider names, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MemberReference:
                {
                    MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
                    string owner = member.Parent.Kind switch
                    {
                        HandleKind.TypeReference => names.TypeName((TypeReferenceHandle)member.Parent),
                        HandleKind.TypeSpecification => names.TypeName((TypeSpecificationHandle)member.Parent),
                        _ => string.Empty,
                    };
                    string memberName = reader.GetString(member.Name);
                    if (ContainsForbiddenType(owner))
                    {
                        return owner + "::" + memberName;
                    }

                    return IsForbiddenMember(owner, memberName) ? owner + "::" + memberName : null;
                }

            case HandleKind.MethodSpecification:
                {
                    MethodSpecification spec = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                    string? inner = Forbidden(reader, names, spec.Method);
                    if (inner is not null)
                    {
                        return inner;
                    }

                    foreach (string argument in spec.DecodeSignature(names, null))
                    {
                        if (ContainsForbiddenType(argument))
                        {
                            return argument;
                        }
                    }

                    return null;
                }

            case HandleKind.TypeReference:
                {
                    string name = names.TypeName((TypeReferenceHandle)handle);
                    return IsForbiddenType(name) ? name : null;
                }

            case HandleKind.TypeSpecification:
                {
                    string name = names.TypeName((TypeSpecificationHandle)handle);
                    return ContainsForbiddenType(name) ? name : null;
                }

            default:
                // A method or field of this assembly (MethodDefinition, FieldDefinition) is not a reference to another assembly.
                return null;
        }
    }

    private static bool IsForbiddenType(string fullName)
    {
        if (fullName.StartsWith("System.Net.", StringComparison.Ordinal))
        {
            return true;
        }

        foreach (string forbidden in new[] { "System.IO.File", "System.IO.FileStream", "System.IO.Directory" })
        {
            if (fullName == forbidden || fullName.StartsWith(forbidden + "/", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsForbiddenMember(string owner, string member)
    {
        return owner == "System.IO.Path" && member is "GetTempPath" or "GetTempFileName";
    }

    // A type name from a signature may hold generic arguments ("List<System.IO.FileStream>") and array or pointer marks.
    private static bool ContainsForbiddenType(string signatureName)
    {
        foreach (string token in signatureName.Split(['<', '>', ',', '[', ']', '*', '&', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (IsForbiddenType(token))
            {
                return true;
            }
        }

        return false;
    }

    // Names the types of a metadata file: "Namespace.Outer/Nested", with the arguments of a generic instance in angle brackets.
    private sealed class NameProvider(MetadataReader reader) : ISignatureTypeProvider<string, object?>
    {
        internal string TypeName(TypeDefinitionHandle handle)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            TypeDefinitionHandle outer = type.GetDeclaringType();
            string name = reader.GetString(type.Name);
            if (!outer.IsNil)
            {
                return TypeName(outer) + "/" + name;
            }

            string ns = reader.GetString(type.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        internal string TypeName(TypeReferenceHandle handle)
        {
            TypeReference type = reader.GetTypeReference(handle);
            string name = reader.GetString(type.Name);
            if (type.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                return TypeName((TypeReferenceHandle)type.ResolutionScope) + "/" + name;
            }

            string ns = reader.GetString(type.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        internal string TypeName(TypeSpecificationHandle handle)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, null);
        }

        public string GetPrimitiveType(PrimitiveTypeCode typeCode)
        {
            return typeCode == PrimitiveTypeCode.String ? "System.String" : typeCode.ToString();
        }

        public string GetTypeFromDefinition(MetadataReader metadata, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            return TypeName(handle);
        }

        public string GetTypeFromReference(MetadataReader metadata, TypeReferenceHandle handle, byte rawTypeKind)
        {
            return TypeName(handle);
        }

        public string GetTypeFromSpecification(MetadataReader metadata, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return TypeName(handle);
        }

        public string GetSZArrayType(string elementType)
        {
            return elementType + "[]";
        }

        public string GetArrayType(string elementType, ArrayShape shape)
        {
            return elementType + "[]";
        }

        public string GetByReferenceType(string elementType)
        {
            return elementType + "&";
        }

        public string GetPointerType(string elementType)
        {
            return elementType + "*";
        }

        public string GetPinnedType(string elementType)
        {
            return elementType;
        }

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired)
        {
            return unmodifiedType;
        }

        public string GetFunctionPointerType(MethodSignature<string> signature)
        {
            return "fnptr";
        }

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
        {
            return genericType + "<" + string.Join(",", typeArguments) + ">";
        }

        public string GetGenericMethodParameter(object? genericContext, int index)
        {
            return "!!" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string GetGenericTypeParameter(object? genericContext, int index)
        {
            return "!" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    // ------------------------------------------------------------------ fixtures: what the audit must find, and what it must leave alone

    // Never called. Each method does one thing that the audit forbids, or, in AllowedCalls, things that look similar and are allowed.
    internal static class Fixtures
    {
        internal static bool CallsFile(string path)
        {
            return File.Exists(path);
        }

        internal static string[] ListsADirectory(string path)
        {
            return Directory.GetFiles(path);
        }

        internal static int CreatesFileStream(string path)
        {
            using var stream = new FileStream(path, FileMode.Open);
            return stream.ReadByte();
        }

        internal static string CallsTempPath()
        {
            return Path.GetTempPath();
        }

        internal static object CreatesHttpClient()
        {
            return new System.Net.Http.HttpClient();
        }

        internal static object OpensASocket()
        {
            return new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
        }

        internal static Type ReadsTheFileTypeToken()
        {
            return typeof(File);
        }

        internal static object HidesTheTypeInAGenericArgument()
        {
            return new List<FileStream>();
        }

        internal static Func<string, bool> HidesTheCallInALambda()
        {
            return static p => File.Exists(p);
        }

        // Path.Combine, MemoryStream and Stream do not touch the file system.
        internal static long AllowedCalls(string left, string right)
        {
            string combined = Path.Combine(left, right);
            using var memory = new MemoryStream();
            Stream stream = memory;
            return combined.Length + stream.Length;
        }

        // Stands in for RenderedImage: Save(string) is the one exempt method.
        internal sealed class Image
        {
            internal static void Save(string path)
            {
                File.WriteAllBytes(path, []);
            }

            internal static void SaveToAStream(Stream destination)
            {
                using var file = new FileStream("x", FileMode.Create);
                file.CopyTo(destination);
            }

            internal static void Write(string path, int mode)
            {
                File.WriteAllText(path, mode.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }
}
