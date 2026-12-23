// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Architecture.Tests.ThrowSites;

namespace PowerSharp.Architecture.Tests.Determinism;

/// <summary>A place whose result can depend on the process or the processor.</summary>
/// <param name="Type">The full name of the type that owns the code.</param>
/// <param name="Method">The method, with lambdas and state machines folded into the one that a person wrote.</param>
/// <param name="Use">What it uses.</param>
internal sealed record DeterminismSite(string Type, string Method, string Use)
{
    /// <summary>Gets the site as it appears in a message and in the list of exceptions.</summary>
    public string Name => Type + "::" + Method;
}

/// <summary>
/// The rules of spec 24 section 6.19 (T24.19.06, NFR-SCN-009), read from the IL with System.Reflection.Metadata, so nothing is loaded or run:
/// <list type="bullet">
/// <item><description>no enumeration of a collection in the order of its hashes: its enumerator, its keys and values, and handing it to something that takes a sequence. A LINQ operator whose result does not depend on the order, as sorting and counting, may take it;</description></item>
/// <item><description>no hardware intrinsic, no vector of a size that depends on the processor and no fused or estimated arithmetic, which round differently on different processors.</description></item>
/// </list>
/// </summary>
/// <remarks>
/// A collection that is handed on is seen when it is loaded directly before the call, with at most a lambda between. A method that returns one as another type hides it.
/// </remarks>
internal static class DeterminismScans
{
    private const string Pair = "System.Collections.Generic.KeyValuePair`2<";
    private const string Sequence = "System.Collections.Generic.IEnumerable`1<";

    private static readonly string[] s_hashOrdered =
    [
        "System.Collections.Generic.Dictionary`2",
        "System.Collections.Generic.HashSet`1",
        "System.Collections.Generic.ISet`1",
        "System.Collections.Generic.IReadOnlySet`1",
        "System.Collections.Generic.IDictionary`2",
        "System.Collections.Generic.IReadOnlyDictionary`2",
        "System.Collections.Concurrent.ConcurrentDictionary`2",
        "System.Collections.Concurrent.ConcurrentBag`1",
        "System.Collections.Frozen.FrozenDictionary`2",
        "System.Collections.Frozen.FrozenSet`1",
        "System.Collections.Immutable.ImmutableDictionary`2",
        "System.Collections.Immutable.ImmutableHashSet`1",
        "System.Collections.ObjectModel.ReadOnlyDictionary`2",
        "System.Collections.ObjectModel.ReadOnlySet`1",
        "System.Runtime.CompilerServices.ConditionalWeakTable`2",
        "System.Collections.Hashtable",
    ];

    private static readonly HashSet<string> s_enumerating = new(StringComparer.Ordinal) { "GetEnumerator", "get_Items", "CopyTo", "ToArray" };

    // What these give does not depend on the order in which they see the elements.
    private static readonly HashSet<string> s_orderFree = new(StringComparer.Ordinal)
    {
        "All", "Any", "Contains", "Count", "LongCount", "Order", "OrderBy", "OrderByDescending", "OrderDescending", "ToDictionary", "ToFrozenDictionary", "ToFrozenSet", "ToHashSet", "TryGetNonEnumeratedCount",
    };

    private static readonly string[] s_vectorTypes = ["System.Runtime.Intrinsics.", "System.Numerics.Vector`1", "System.Numerics.Tensors.TensorPrimitives"];

    private static readonly HashSet<string> s_inexactMethods = new(StringComparer.Ordinal) { "FusedMultiplyAdd", "MultiplyAddEstimate", "ReciprocalEstimate", "ReciprocalSqrtEstimate" };

    /// <summary>Finds the places that break a rule.</summary>
    /// <param name="image">The bytes of the assembly.</param>
    /// <param name="isScanned">Tells whether the code of a type is scanned, by the full name of the outermost type.</param>
    /// <returns>The sites, each once, in the order of their names, and the number of methods that were read.</returns>
    public static (IReadOnlyList<DeterminismSite> Sites, int Methods) Find(byte[] image, Func<string, bool> isScanned)
    {
        using MemoryStream stream = new(image, writable: false);
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();
        HashSet<DeterminismSite> sites = [];
        int methods = 0;
        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            if (!isScanned(MetadataFacts.TypeName(reader, typeHandle).Split('+')[0]))
            {
                continue;
            }

            foreach (MethodDefinitionHandle methodHandle in reader.GetTypeDefinition(typeHandle).GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                if (method.RelativeVirtualAddress == 0)
                {
                    continue;
                }

                methods++;
                foreach (string use in ScanBody(reader, method, peReader.GetMethodBody(method.RelativeVirtualAddress)))
                {
                    (string type, string name) = ThrowSiteScans.Describe(reader, method);
                    _ = sites.Add(new DeterminismSite(type, name, use));
                }
            }
        }

        return ([.. sites.OrderBy(static site => site.Name, StringComparer.Ordinal).ThenBy(static site => site.Use, StringComparer.Ordinal)], methods);
    }

    private static IEnumerable<string> ScanBody(MetadataReader reader, MethodDefinition method, MethodBodyBlock body)
    {
        byte[] il = body.GetILBytes() ?? [];
        ImmutableArray<string> locals = body.LocalSignature.IsNil ? [] : reader.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(TypeNames.Instance, null);
        MethodSignature<string> own = method.DecodeSignature(TypeNames.Instance, null);

        // The collection that the last instructions put on the stack, and the property with its keys or values when it is one of them.
        string? loaded = null;
        string? view = null;
        for (int position = 0; position < il.Length;)
        {
            ushort opcode = il[position++];
            if (opcode == 0xFE)
            {
                opcode = (ushort)(0xFE00 | il[position++]);
            }

            OperandType operand = ThrowSiteScans.OperandTypes[opcode];
            if (GetLoaded(reader, opcode, il, position, locals, own) is { } value)
            {
                loaded = IsHashOrdered(value) ? value : CanFollow(value) ? loaded : null;
                view = loaded is null ? null : view;
            }
            else if (operand == OperandType.InlineMethod && Resolve(reader, MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position))) is { } target)
            {
                // The delegate of a lambda comes between the collection and the call that takes both.
                bool isDelegate = opcode is 0xFE06 or 0xFE07 || (opcode == 0x73 && (target.Type.StartsWith("System.Func`", StringComparison.Ordinal) || target.Type.StartsWith("System.Action`", StringComparison.Ordinal)));
                if (GetViolation(target, loaded, isDelegate ? null : view) is { } use)
                {
                    yield return use;
                }

                if (isDelegate)
                {
                    position += ThrowSiteScans.OperandSize(operand, il, position);
                    continue;
                }

                view = IsHashOrdered(target.Type) && target.Name is "get_Keys" or "get_Values" ? "the order of " + ShortName(target.Type) + "." + target.Name : null;
                loaded = view is not null ? target.Type : opcode is 0x28 or 0x6F && IsHashOrdered(target.Returned) ? target.Returned : null;
            }
            else if (operand == OperandType.InlineType && IsVector(GetTypeName(reader, MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position)))))
            {
                yield return "a vector of the processor";
            }
            else if (opcode is 0x7D or 0x2A or 0x13 or 0xFE0E or (>= 0x0A and <= 0x0D))
            {
                // It went to a field, to the caller or to a variable. Where the keys of a dictionary are used then is not followed.
                if (view is not null && opcode != 0x7D)
                {
                    yield return view;
                }

                (loaded, view) = (null, null);
            }

            position += ThrowSiteScans.OperandSize(operand, il, position);
        }
    }

    // The type of the value that an instruction loads from a variable, a parameter or a field.
    private static string? GetLoaded(MetadataReader reader, ushort opcode, byte[] il, int position, ImmutableArray<string> locals, MethodSignature<string> own)
    {
        int first = own.Header.IsInstance ? 1 : 0;
        return opcode switch
        {
            >= 0x02 and <= 0x05 => Parameter(opcode - 0x02),
            0x0E => Parameter(il[position]),
            0xFE09 => Parameter(BitConverter.ToUInt16(il, position)),
            >= 0x06 and <= 0x09 => locals[opcode - 0x06],
            0x11 => locals[il[position]],
            0xFE0C => locals[BitConverter.ToUInt16(il, position)],
            0x7B or 0x7E => Field(MetadataTokens.EntityHandle(BitConverter.ToInt32(il, position))),
            _ => null,
        };

        string Parameter(int index)
        {
            return index < first ? string.Empty : own.ParameterTypes[index - first];
        }

        string Field(EntityHandle handle)
        {
            return handle.Kind == HandleKind.FieldDefinition
                ? reader.GetFieldDefinition((FieldDefinitionHandle)handle).DecodeSignature(TypeNames.Instance, null)
                : reader.GetMemberReference((MemberReferenceHandle)handle).DecodeFieldSignature(TypeNames.Instance, null);
        }
    }

    // What can stand between a collection and the call that takes it: this, the object with the variables of a lambda, and numbers.
    private static bool CanFollow(string type)
    {
        return type.Length == 0 || type.Contains("+<>c", StringComparison.Ordinal) || type is "System.Int32" or "System.Boolean" or "System.String" or "System.Single" or "System.Double"
            || type.StartsWith("System.Func`", StringComparison.Ordinal);
    }

    private static string? GetViolation(Target target, string? loaded, string? view)
    {
        if (IsVector(target.Type) || s_inexactMethods.Contains(target.Name))
        {
            return "the arithmetic " + ShortName(target.Type) + "." + target.Name;
        }

        bool isLinq = target.Type == "System.Linq.Enumerable";
        if (isLinq && s_orderFree.Contains(target.Name))
        {
            return null;
        }

        if (view is not null)
        {
            return view;
        }

        if (IsHashOrdered(target.Type))
        {
            // The elements of an enumerator are asked for one by one; getting it is the site.
            return s_enumerating.Contains(target.Name) && !target.Type.Contains("Enumerator", StringComparison.Ordinal) ? "the order of " + ShortName(target.Type) + "." + target.Name : null;
        }

        if ((target.Type.StartsWith(Sequence + Pair, StringComparison.Ordinal) && target.Name == "GetEnumerator") || (isLinq && target.Arguments.Length > 0 && target.Arguments[0].StartsWith(Pair, StringComparison.Ordinal)))
        {
            return "the order of the pairs of a dictionary in " + ShortName(target.Type) + "." + target.Name;
        }

        // A method that takes the collection as what it is does not have it from its sequence parameter; its own code is scanned.
        return loaded is not null && target.Parameters.Any(static parameter => parameter.StartsWith(Sequence, StringComparison.Ordinal)) && !target.Parameters.Any(IsHashOrdered)
            ? "the order of " + ShortName(loaded) + " in " + ShortName(target.Type) + "." + target.Name
            : null;
    }

    private static bool IsHashOrdered(string type)
    {
        return s_hashOrdered.Any(name => type.StartsWith(name, StringComparison.Ordinal) && (type.Length == name.Length || type[name.Length] is '<' or '+'));
    }

    private static bool IsVector(string type)
    {
        return type == "System.Numerics.Vector" || s_vectorTypes.Any(name => type.StartsWith(name, StringComparison.Ordinal));
    }

    private static string ShortName(string type)
    {
        int end = type.IndexOf('<', StringComparison.Ordinal);
        string name = end < 0 ? type : type[..end];
        return name[(name.LastIndexOf('.') + 1)..];
    }

    private static string GetTypeName(MetadataReader reader, EntityHandle handle)
    {
        return handle.Kind switch
        {
            HandleKind.TypeReference => MetadataFacts.TypeName(reader, (TypeReferenceHandle)handle),
            HandleKind.TypeDefinition => MetadataFacts.TypeName(reader, (TypeDefinitionHandle)handle),
            HandleKind.TypeSpecification => TypeNames.Instance.GetTypeFromSpecification(reader, null, (TypeSpecificationHandle)handle, 0),
            _ => string.Empty,
        };
    }

    private static Target? Resolve(MetadataReader reader, EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.MethodSpecification:
                MethodSpecification specification = reader.GetMethodSpecification((MethodSpecificationHandle)handle);
                return Resolve(reader, specification.Method) is { } generic
                    ? generic with { Arguments = specification.DecodeSignature(TypeNames.Instance, null) }
                    : null;
            case HandleKind.MemberReference:
                MemberReference member = reader.GetMemberReference((MemberReferenceHandle)handle);
                return Create(GetTypeName(reader, member.Parent), reader.GetString(member.Name), member.DecodeMethodSignature(TypeNames.Instance, null));
            case HandleKind.MethodDefinition:
                MethodDefinition definition = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
                return Create(GetTypeName(reader, definition.GetDeclaringType()), reader.GetString(definition.Name), definition.DecodeSignature(TypeNames.Instance, null));
            default:
                return null;
        }

        static Target Create(string type, string name, MethodSignature<string> signature)
        {
            return new Target(type, name, signature.ReturnType, signature.ParameterTypes, []);
        }
    }

    private sealed record Target(string Type, string Name, string Returned, ImmutableArray<string> Parameters, ImmutableArray<string> Arguments);

    /// <summary>The full names of types with their generic arguments.</summary>
    private sealed class TypeNames : ISignatureTypeProvider<string, object?>
    {
        public static TypeNames Instance { get; } = new();

        public string GetArrayType(string elementType, ArrayShape shape)
        {
            return elementType + "[,]";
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
            return genericType + "<" + string.Join(",", typeArguments) + ">";
        }

        public string GetGenericMethodParameter(object? genericContext, int index)
        {
            return FormattableString.Invariant($"!!{index}");
        }

        public string GetGenericTypeParameter(object? genericContext, int index)
        {
            return FormattableString.Invariant($"!{index}");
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

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            return MetadataFacts.TypeName(reader, handle);
        }

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            return MetadataFacts.TypeName(reader, handle);
        }

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind)
        {
            return reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
        }
    }
}
