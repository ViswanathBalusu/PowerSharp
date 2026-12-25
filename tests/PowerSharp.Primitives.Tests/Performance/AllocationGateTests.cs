// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Primitives.Tests.Performance;

/// <summary>The gates of T04.14.03: no <c>TryFormat</c> method and no codec allocates, and the code of chapter 04 stays within its size.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AllocationGateTests
{
    private const string Characters = "(Span<char>)";
    private const string Bytes = "(Span<byte>)";

    private static readonly DateTimeOffset s_time = new(2026, 2, 3, 4, 5, 6, TimeSpan.Zero);
    private static readonly BlobId s_blob = BlobId.Compute([1, 2, 3]);
    private static readonly Rect2D s_rect = new(Length.FromPoints(1), Length.FromPoints(2), Length.FromPoints(3), Length.FromPoints(4));

    private static readonly RelativeRect s_edges = new(Ratio.FromPercent(10), Ratio.FromPercent(-20), Ratio.FromPercent(30.5), Ratio.FromPercent(40));

    // One entry for each public TryFormat method of the assembly; Formatting_CoversEveryMethod keeps it so.
    private static readonly Dictionary<string, Action> s_formats = new(StringComparer.Ordinal)
    {
        ["InvariantFormat.TryFormat:Int32" + Characters] = static () => Written(InvariantFormat.TryFormat(int.MinValue, stackalloc char[64], out _)),
        ["InvariantFormat.TryFormat:Int32" + Bytes] = static () => Written(InvariantFormat.TryFormat(int.MinValue, stackalloc byte[64], out _)),
        ["InvariantFormat.TryFormat:Int64" + Characters] = static () => Written(InvariantFormat.TryFormat(long.MinValue, stackalloc char[64], out _)),
        ["InvariantFormat.TryFormat:Int64" + Bytes] = static () => Written(InvariantFormat.TryFormat(long.MinValue, stackalloc byte[64], out _)),
        ["InvariantFormat.TryFormat:Decimal" + Characters] = static () => Written(InvariantFormat.TryFormat(-1234567.890123m, stackalloc char[64], out _)),
        ["InvariantFormat.TryFormat:Decimal" + Bytes] = static () => Written(InvariantFormat.TryFormat(-1234567.890123m, stackalloc byte[64], out _)),
        ["InvariantFormat.TryFormat:Double" + Characters] = static () =>
        {
            Span<char> buffer = stackalloc char[400];
            foreach (DoubleField field in (ReadOnlySpan<DoubleField>)[DoubleField.XsdDouble, DoubleField.XsdFloat, DoubleField.XsdDecimal])
            {
                Written(InvariantFormat.TryFormat(-0.1234567890123, field, buffer, out _));
            }
        },
        ["InvariantFormat.TryFormat:Double" + Bytes] = static () =>
        {
            Span<byte> buffer = stackalloc byte[400];
            foreach (DoubleField field in (ReadOnlySpan<DoubleField>)[DoubleField.XsdDouble, DoubleField.XsdFloat, DoubleField.XsdDecimal])
            {
                Written(InvariantFormat.TryFormat(-0.1234567890123, field, buffer, out _));
            }
        },
        ["InvariantFormat.TryFormatLength:Length" + Characters] = static () => Written(InvariantFormat.TryFormatLength(Length.FromPoints(12.3), LengthUnit.Centimeter, 3, stackalloc char[64], out _)),
        ["InvariantFormat.TryFormatLength:Length" + Bytes] = static () => Written(InvariantFormat.TryFormatLength(Length.FromPoints(12.3), LengthUnit.Centimeter, 3, stackalloc byte[64], out _)),
        ["OoxmlValues.TryFormatCoordinate:Length" + Characters] = static () => Written(OoxmlValues.TryFormatCoordinate(Length.FromPoints(-12), CoordinateType.Coordinate, stackalloc char[64], out _, out _)),
        ["OoxmlValues.TryFormatCoordinate:Length" + Bytes] = static () => Written(OoxmlValues.TryFormatCoordinate(Length.FromPoints(-12), CoordinateType.Coordinate, stackalloc byte[64], out _, out _)),
        ["OoxmlValues.TryFormatAngle:Angle" + Characters] = static () => Written(OoxmlValues.TryFormatAngle(Angle.FromDegrees(33.3), AngleType.Angle, stackalloc char[64], out _, out _)),
        ["OoxmlValues.TryFormatAngle:Angle" + Bytes] = static () => Written(OoxmlValues.TryFormatAngle(Angle.FromDegrees(33.3), AngleType.Angle, stackalloc byte[64], out _, out _)),
        ["OoxmlValues.TryFormatPercentage:Ratio" + Characters] = static () =>
        {
            Written(OoxmlValues.TryFormatPercentage(Ratio.FromPercent(33.333), PercentageType.Percentage, OoxmlValueSyntax.Transitional, stackalloc char[64], out _, out _));
            Written(OoxmlValues.TryFormatPercentage(Ratio.FromPercent(33.333), PercentageType.Percentage, OoxmlValueSyntax.Strict, stackalloc char[64], out _, out _));
        },
        ["OoxmlValues.TryFormatPercentage:Ratio" + Bytes] = static () =>
        {
            Written(OoxmlValues.TryFormatPercentage(Ratio.FromPercent(33.333), PercentageType.Percentage, OoxmlValueSyntax.Transitional, stackalloc byte[64], out _, out _));
            Written(OoxmlValues.TryFormatPercentage(Ratio.FromPercent(33.333), PercentageType.Percentage, OoxmlValueSyntax.Strict, stackalloc byte[64], out _, out _));
        },
        ["OoxmlValues.TryFormatBoolean:Boolean" + Characters] = static () => Written(OoxmlValues.TryFormatBoolean(true, stackalloc char[8], out _)),
        ["OoxmlValues.TryFormatBoolean:Boolean" + Bytes] = static () => Written(OoxmlValues.TryFormatBoolean(true, stackalloc byte[8], out _)),
        ["OoxmlValues.TryFormatBooleanWords:Boolean" + Characters] = static () => Written(OoxmlValues.TryFormatBooleanWords(false, stackalloc char[8], out _)),
        ["OoxmlValues.TryFormatBooleanWords:Boolean" + Bytes] = static () => Written(OoxmlValues.TryFormatBooleanWords(false, stackalloc byte[8], out _)),
        ["OoxmlValues.TryFormatNewW3cDateTime:DateTimeOffset" + Characters] = static () => Written(OoxmlValues.TryFormatNewW3cDateTime(s_time, stackalloc char[64], out _)),
        ["OoxmlValues.TryFormatNewW3cDateTime:DateTimeOffset" + Bytes] = static () => Written(OoxmlValues.TryFormatNewW3cDateTime(s_time, stackalloc byte[64], out _)),
        ["OoxmlValues.TryFormatHexColorRgb:Rgb24" + Characters] = static () => Written(OoxmlValues.TryFormatHexColorRgb(new Rgb24(68, 114, 196), stackalloc char[8], out _)),
        ["OoxmlValues.TryFormatHexColorRgb:Rgb24" + Bytes] = static () => Written(OoxmlValues.TryFormatHexColorRgb(new Rgb24(68, 114, 196), stackalloc byte[8], out _)),
        ["OoxmlValues.TryFormatGuid:Guid" + Characters] = static () => Written(OoxmlValues.TryFormatGuid(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), stackalloc char[64], out _)),
        ["OoxmlValues.TryFormatGuid:Guid" + Bytes] = static () => Written(OoxmlValues.TryFormatGuid(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11), stackalloc byte[64], out _)),
        ["OoxmlValues.TryFormatPoint2D:Point2D" + Characters] = static () => Written(OoxmlValues.TryFormatPoint2D(s_rect.Location, stackalloc char[64], out _, stackalloc char[64], out _, out _)),
        ["OoxmlValues.TryFormatPoint2D:Point2D" + Bytes] = static () => Written(OoxmlValues.TryFormatPoint2D(s_rect.Location, stackalloc byte[64], out _, stackalloc byte[64], out _, out _)),
        ["OoxmlValues.TryFormatPositiveSize2D:Size2D" + Characters] = static () => Written(OoxmlValues.TryFormatPositiveSize2D(s_rect.Size, stackalloc char[64], out _, stackalloc char[64], out _, out _)),
        ["OoxmlValues.TryFormatPositiveSize2D:Size2D" + Bytes] = static () => Written(OoxmlValues.TryFormatPositiveSize2D(s_rect.Size, stackalloc byte[64], out _, stackalloc byte[64], out _, out _)),
        ["OoxmlValues.TryFormatRational:Rational" + Characters] = static () => Written(OoxmlValues.TryFormatRational(new Rational(100, 75), stackalloc char[64], out _, stackalloc char[64], out _)),
        ["OoxmlValues.TryFormatRational:Rational" + Bytes] = static () => Written(OoxmlValues.TryFormatRational(new Rational(100, 75), stackalloc byte[64], out _, stackalloc byte[64], out _)),
        ["OoxmlValues.TryFormatRelativeRect:RelativeRect" + Characters] = static () => Written(OoxmlValues.TryFormatRelativeRect(
            s_edges, OoxmlValueSyntax.Strict, stackalloc char[64], out _, stackalloc char[64], out _, stackalloc char[64], out _, stackalloc char[64], out _)),
        ["OoxmlValues.TryFormatRelativeRect:RelativeRect" + Bytes] = static () => Written(OoxmlValues.TryFormatRelativeRect(
            s_edges, OoxmlValueSyntax.Strict, stackalloc byte[64], out _, stackalloc byte[64], out _, stackalloc byte[64], out _, stackalloc byte[64], out _)),
        ["ColorText.TryFormat:ColorF" + Characters] = static () =>
        {
            Span<char> buffer = stackalloc char[ColorText.MaxFormattedLength];
            for (ColorTextFormat format = 0; format <= ColorTextFormat.Vml; format++)
            {
                Written(ColorText.TryFormat(new ColorF(0.2f, 0.4f, 0.6f, 0.5f), format, buffer, out _));
            }
        },
        ["W3cDateTime.TryFormat:W3cDateTime" + Characters] = static () => Written(W3cDateTime.FromUtc(s_time).TryFormat(stackalloc char[64], out _)),
        ["W3cDateTime.TryFormat:W3cDateTime" + Bytes] = static () => Written(W3cDateTime.FromUtc(s_time).TryFormat(stackalloc byte[64], out _)),
        ["Length.TryFormat:Length" + Characters] = static () => Written(Length.FromPoints(12.34).TryFormat(stackalloc char[64], out _, "cm", CultureInfo.InvariantCulture)),
        ["Length.TryFormat:Length" + Bytes] = static () => Written(Length.FromPoints(12.34).TryFormat(stackalloc byte[64], out _, "cm", CultureInfo.InvariantCulture)),
        ["Angle.TryFormat:Angle" + Characters] = static () => Written(Angle.FromDegrees(12.34).TryFormat(stackalloc char[64], out _, default, CultureInfo.InvariantCulture)),
        ["Angle.TryFormat:Angle" + Bytes] = static () => Written(Angle.FromDegrees(12.34).TryFormat(stackalloc byte[64], out _, default, CultureInfo.InvariantCulture)),
        ["Ratio.TryFormat:Ratio" + Characters] = static () => Written(Ratio.FromPercent(12.34).TryFormat(stackalloc char[64], out _, default, CultureInfo.InvariantCulture)),
        ["Ratio.TryFormat:Ratio" + Bytes] = static () => Written(Ratio.FromPercent(12.34).TryFormat(stackalloc byte[64], out _, default, CultureInfo.InvariantCulture)),
        ["BlobId.TryFormat:BlobId" + Characters] = static () => Written(s_blob.TryFormat(stackalloc char[128], out _)),
    };

    // ParseLanguage is not here: its value is a string.
    private static readonly Dictionary<string, Action> s_parsers = new(StringComparer.Ordinal)
    {
        ["ParseInteger"] = static () =>
        {
            Parsed(OoxmlValues.ParseInteger("-1234567", long.MinValue, long.MaxValue, ParseStrictness.Lenient));
            Parsed(OoxmlValues.ParseInteger(" +0012 ", long.MinValue, long.MaxValue, ParseStrictness.Lenient));
        },
        ["ParseCoordinate"] = static () =>
        {
            Parsed(OoxmlValues.ParseCoordinate("12700000", CoordinateType.Coordinate, ParseStrictness.Lenient));
            Parsed(OoxmlValues.ParseCoordinate("2.54cm", CoordinateType.Coordinate, ParseStrictness.Lenient));
            Parsed(OoxmlValues.ParseCoordinate(" 1.234567890123456789in ", CoordinateType.Coordinate, ParseStrictness.Lenient));
        },
        ["ParseUniversalMeasure"] = static () => Parsed(OoxmlValues.ParseUniversalMeasure("-12.5pt", positiveOnly: false)),
        ["ParseAngle"] = static () => Parsed(OoxmlValues.ParseAngle("5400000", AngleType.Angle)),
        ["ParsePercentage"] = static () =>
        {
            Parsed(OoxmlValues.ParsePercentage("50000", PercentageType.Percentage, OoxmlValueSyntax.Transitional));
            Parsed(OoxmlValues.ParsePercentage("33.333%", PercentageType.Percentage, OoxmlValueSyntax.Strict));
        },
        ["ParseHexColorRgb"] = static () => Parsed(OoxmlValues.ParseHexColorRgb("4472C4")),
        ["ParseDouble"] = static () =>
        {
            Parsed(OoxmlValues.ParseDouble("3.141592653589793"));
            Parsed(OoxmlValues.ParseDouble("-1.7976931348623157E+308"));
        },
        ["ParseDecimal"] = static () => Parsed(OoxmlValues.ParseDecimal("-1234.5678")),
        ["ParseBoolean"] = static () => Parsed(OoxmlValues.ParseBoolean("true")),
        ["ParseOnOff"] = static () => Parsed(OoxmlValues.ParseOnOff("on", OoxmlValueSyntax.Transitional)),
        ["ParseVmlTrueFalse"] = static () => Parsed(OoxmlValues.ParseVmlTrueFalse("t", allowBlank: true)),
        ["ParseGuid"] = static () => Parsed(OoxmlValues.ParseGuid("{00000001-0002-0003-0405-060708090A0B}")),
        ["ParseW3cDateTime"] = static () => Parsed(OoxmlValues.ParseW3cDateTime("2026-02-03T04:05:06Z")),
        ["ParsePoint2D"] = static () => Parsed(OoxmlValues.ParsePoint2D("12700", "-25400", ParseStrictness.Lenient)),
        ["ParsePositiveSize2D"] = static () => Parsed(OoxmlValues.ParsePositiveSize2D("12700", "25400", ParseStrictness.Lenient)),
        ["ParseRational"] = static () => Parsed(OoxmlValues.ParseRational("100", "75", ParseStrictness.Lenient)),
        ["ParseRelativeRect"] = static () => Parsed(OoxmlValues.ParseRelativeRect("50000", "0", "-1000", "100000", OoxmlValueSyntax.Transitional)),
    };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("NFR-CORE-002")]
    [Requirement("FR-CORE-305")]
    public void Formatting_AllocatesNothing()
    {
        AssertNothingAllocated(s_formats);
    }

    [TestMethod]
    [Requirement("NFR-CORE-002")]
    public void Formatting_CoversEveryMethod()
    {
        string[] methods =
        [
            .. typeof(Length).Assembly.GetExportedTypes()
                .SelectMany(static type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                .Where(static method => method.Name.StartsWith("TryFormat", StringComparison.Ordinal))
                .Select(static method =>
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    string value = method.IsStatic ? parameters[0].ParameterType.Name : method.DeclaringType!.Name;
                    return method.DeclaringType!.Name + "." + method.Name + ":" + value
                        + (parameters.Any(static p => p.ParameterType == typeof(Span<char>)) ? Characters : Bytes);
                })
                .Order(StringComparer.Ordinal),
        ];
        Assert.AreSequenceEqual(s_formats.Keys.Order(StringComparer.Ordinal), methods);
    }

    [TestMethod]
    [Requirement("NFR-CORE-001")]
    public void Parsing_AllocatesNothing()
    {
        string[] methods =
        [
            .. typeof(OoxmlValues).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Select(static method => method.Name)
                .Where(static name => name.StartsWith("Parse", StringComparison.Ordinal) && name != "ParseLanguage")
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
        Assert.AreSequenceEqual(s_parsers.Keys.Order(StringComparer.Ordinal), methods);
        AssertNothingAllocated(s_parsers);
    }

    [TestMethod]
    [Requirement("NFR-CORE-001")]
    public void Decoding_AllocatesNothing()
    {
        AssertNothingAllocated(new Dictionary<string, Action>(StringComparer.Ordinal)
        {
            ["base64, characters"] = static () => Assert.AreEqual(System.Buffers.OperationStatus.Done, Base64Text.Decode("AQID BA==", stackalloc byte[16], out _)),
            ["base64, bytes"] = static () => Assert.AreEqual(System.Buffers.OperationStatus.Done, Base64Text.Decode("AQID BA=="u8, stackalloc byte[16], out _)),
            ["hex, characters"] = static () => Assert.AreEqual(System.Buffers.OperationStatus.Done, HexBinaryText.Decode("01020aFF", stackalloc byte[16], out _)),
            ["hex, bytes"] = static () => Assert.AreEqual(System.Buffers.OperationStatus.Done, HexBinaryText.Decode("01020aFF"u8, stackalloc byte[16], out _)),
        });
    }

    [TestMethod]
    [Requirement("NFR-CORE-010")]
    public void Namespaces_StayWithinTheirSizeBudget()
    {
        string root = ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);
        using var budgets = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "eng", "size-budgets.json")));
        foreach (JsonElement budget in budgets.RootElement.GetProperty("budgets").EnumerateArray())
        {
            string assembly = budget.GetProperty("assembly").GetString()!;
            string file = Path.Combine(AppContext.BaseDirectory, assembly + ".dll");
            Dictionary<string, long> sizes = MeasureNamespaces(file);
            long total = 0;
            foreach (JsonElement name in budget.GetProperty("namespaces").EnumerateArray())
            {
                Assert.IsTrue(sizes.TryGetValue(name.GetString()!, out long size), $"{assembly} has no namespace {name}.");
                TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {size} bytes"));
                total += size;
            }

            long limit = budget.GetProperty("maxBytes").GetInt64();
            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{budget.GetProperty("requirement")}: {total} of {limit} bytes; the assembly has {new FileInfo(file).Length}"));
            Assert.IsLessThanOrEqualTo(limit, total);

            // All namespaces together are the file, but for its headers and resources: nothing is left out of the count.
            Assert.IsGreaterThan(new FileInfo(file).Length * 9 / 10, sizes.Values.Sum());
        }
    }

    private static void AssertNothingAllocated(Dictionary<string, Action> operations)
    {
        foreach ((string name, Action operation) in operations)
        {
            // The first calls compile the method and fill caches.
            for (int i = 0; i < 3; i++)
            {
                operation();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                operation();
            }

            Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before, name);
        }
    }

    private static void Written(bool fit)
    {
        if (!fit)
        {
            throw new InvalidOperationException("The text did not fit.");
        }
    }

    private static void Parsed<T>(ValueParseResult<T> result)
    {
        if (!result.HasValue)
        {
            throw new InvalidOperationException("The text was not parsed.");
        }
    }

    // The IL of each namespace, the constant data that its methods refer to, and its share of the metadata, by the number of rows of types, fields and methods.
    private static Dictionary<string, long> MeasureNamespaces(string file)
    {
        using var image = new PEReader(File.OpenRead(file));
        MetadataReader metadata = image.GetMetadataReader();
        var constants = new Dictionary<int, int>();
        foreach (FieldDefinitionHandle handle in metadata.FieldDefinitions)
        {
            FieldDefinition field = metadata.GetFieldDefinition(handle);
            if (field.GetRelativeVirtualAddress() != 0)
            {
                BlobReader signature = metadata.GetBlobReader(field.Signature);
                _ = signature.ReadSignatureHeader();
                constants.Add(MetadataTokens.GetToken(handle), signature.ReadSignatureTypeCode() switch
                {
                    SignatureTypeCode.TypeHandle => metadata.GetTypeDefinition((TypeDefinitionHandle)signature.ReadTypeHandle()).GetLayout().Size,
                    SignatureTypeCode.Int64 or SignatureTypeCode.UInt64 or SignatureTypeCode.Double => 8,
                    SignatureTypeCode.Int32 or SignatureTypeCode.UInt32 or SignatureTypeCode.Single => 4,
                    SignatureTypeCode.Int16 or SignatureTypeCode.UInt16 or SignatureTypeCode.Char => 2,
                    _ => 1,
                });
            }
        }

        var bytes = new Dictionary<string, long>(StringComparer.Ordinal);
        var rows = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (TypeDefinitionHandle handle in metadata.TypeDefinitions)
        {
            TypeDefinition type = metadata.GetTypeDefinition(handle);
            TypeDefinition outer = type;
            while (!outer.GetDeclaringType().IsNil)
            {
                outer = metadata.GetTypeDefinition(outer.GetDeclaringType());
            }

            string name = metadata.GetString(outer.Namespace);
            long size = 0;
            foreach (MethodDefinitionHandle method in type.GetMethods())
            {
                int address = metadata.GetMethodDefinition(method).RelativeVirtualAddress;
                if (address == 0)
                {
                    continue;
                }

                MethodBodyBlock body = image.GetMethodBody(address);
                size += body.Size;
                ReadOnlySpan<byte> code = body.GetILBytes();

                // ldsflda (0x7F) and ldtoken (0xD0) with the token of a constant; it counts for the first method that has it.
                for (int i = 0; i + 5 <= code.Length; i++)
                {
                    if (code[i] is 0x7F or 0xD0 && constants.Remove(BinaryPrimitives.ReadInt32LittleEndian(code[(i + 1)..]), out int length))
                    {
                        size += length;
                    }
                }
            }

            bytes[name] = bytes.GetValueOrDefault(name) + size;
            rows[name] = rows.GetValueOrDefault(name) + 1 + type.GetMethods().Count + type.GetFields().Count;
        }

        bytes[string.Empty] = bytes.GetValueOrDefault(string.Empty) + constants.Values.Sum();
        long all = rows.Values.Sum();
        foreach ((string name, long count) in rows)
        {
            bytes[name] += metadata.MetadataLength * count / all;
        }

        return bytes;
    }
}
