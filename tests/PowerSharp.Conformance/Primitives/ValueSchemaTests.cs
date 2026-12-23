// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using System.Xml.Schema;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

// Not "Primitives": the tests of this project name PowerSharp.Primitives by its last part.
namespace PowerSharp.Conformance.SimpleValues;

/// <summary>
/// What the writers emit for each simple type of spec 04 section 5.3 is valid against the published type of both conformance classes, also when the value had to be clamped, and so is
/// every kind of color with every transform (T04.12.03, TR-CORE-011).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-CORE-011")]
public sealed class ValueSchemaTests
{
    // 0, the neighbours of every limit of the table, values that need rounding in a percent string, and the ends of what the value types hold.
    private static readonly long[] s_numbers =
    [
        0, 1, -1, 3, 12_549, 33_333, 50_001, 99_999, 100_000, 100_001, -99_999, -100_000, -100_001,
        5_399_999, 5_400_000, -5_399_999, -5_400_000, 10_799_999, 10_800_000, 10_800_001, 21_599_999, 21_600_000, 20_116_800, 20_116_801,
        int.MaxValue, int.MinValue, int.MaxValue + 1L, int.MinValue - 1L,
        27_273_042_316_900, 27_273_042_316_901, -27_273_042_329_600, -27_273_042_329_601,
    ];

    /// <summary>Both conformance classes.</summary>
    public static IEnumerable<ConformanceClass> Classes => [ConformanceClass.Transitional, ConformanceClass.Strict];

    [TestMethod]
    [DynamicData(nameof(Classes))]
    public void EveryFormattedValue_IsValidForItsType(ConformanceClass conformance)
    {
        XmlSchemaSet schemas = SchemaAssert.RequireSchemas().For(conformance).Set;
        OoxmlValueSyntax syntax = conformance == ConformanceClass.Strict ? OoxmlValueSyntax.Strict : OoxmlValueSyntax.Transitional;
        List<string> wrong = [];
        int clampedValues = 0;
        Span<char> text = stackalloc char[64];

        foreach (long number in s_numbers)
        {
            foreach (CoordinateType type in Enum.GetValues<CoordinateType>())
            {
                Assert.IsTrue(OoxmlValues.TryFormatCoordinate(new Length(number), type, text, out int written, out bool clamped));
                Check("ST_" + type, text[..written], clamped, number);
            }

            if (number is < int.MinValue or > int.MaxValue)
            {
                continue;
            }

            foreach (AngleType type in Enum.GetValues<AngleType>())
            {
                Assert.IsTrue(OoxmlValues.TryFormatAngle(new Angle((int)number), type, text, out int written, out bool clamped));
                Check(type == AngleType.FovAngle ? "ST_FOVAngle" : "ST_" + type, text[..written], clamped, number);
            }

            foreach (PercentageType type in Enum.GetValues<PercentageType>())
            {
                Assert.IsTrue(OoxmlValues.TryFormatPercentage(new Ratio((int)number), type, syntax, text, out int written, out bool clamped));
                Check("ST_" + type, text[..written], clamped, number);
            }
        }

        foreach (bool value in new[] { false, true })
        {
            Assert.IsTrue(OoxmlValues.TryFormatBoolean(value, text, out int written));
            Check("ST_OnOff", text[..written], false, value);
            CheckBoolean(text[..written]);
            Assert.IsTrue(OoxmlValues.TryFormatBooleanWords(value, text, out written));
            CheckBoolean(text[..written]);
        }

        foreach (Rgb24 color in new[] { new Rgb24(0, 0, 0), new Rgb24(255, 255, 255), new Rgb24(1, 171, 16) })
        {
            Assert.IsTrue(OoxmlValues.TryFormatHexColorRgb(color, text, out int written));
            Check("ST_HexColorRGB", text[..written], false, color);
        }

        foreach (Guid guid in new[] { Guid.Empty, new Guid("0f8fad5b-d9cb-469f-a165-70867728950e") })
        {
            Assert.IsTrue(OoxmlValues.TryFormatGuid(guid, text, out int written));
            Check("ST_Guid", text[..written], false, guid);
        }

        foreach (string plain in new[] { string.Empty, "text", "line\nbreak\ttab", "\u0001 and _x0041_", "\uFFFF" })
        {
            Check("ST_Xstring", OoxmlValues.EncodeXstring(plain), false, plain);
        }

        Assert.IsEmpty(wrong, $"{conformance}:\n{string.Join('\n', wrong.Take(20))}");
        Assert.IsGreaterThan(40, clampedValues, "Too few values were clamped for this to show anything about clamped ones.");

        void CheckBoolean(ReadOnlySpan<char> value)
        {
            if (!Accepts(XmlSchemaType.GetBuiltInSimpleType(XmlTypeCode.Boolean), value.ToString()))
            {
                wrong.Add($"xsd:boolean: '{value}'");
            }
        }

        void Check(string type, ReadOnlySpan<char> value, bool clamped, object source)
        {
            clampedValues += clamped ? 1 : 0;
            foreach (XmlSchemaSimpleType published in Published(schemas, type))
            {
                if (!Accepts(published, value.ToString()))
                {
                    wrong.Add(string.Create(CultureInfo.InvariantCulture, $"{published.QualifiedName}: {source} is written as '{value}'{(clamped ? " (clamped)" : string.Empty)}"));
                }
            }
        }
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    [DataRow(OoxmlConformance.Ecma376First)]
    public void EveryKindOfColor_WithEveryTransform_IsValid(OoxmlConformance conformance)
    {
        SchemaSets sets = SchemaAssert.RequireSchemas();
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        ColorSpec[] models =
        [
            ColorSpec.FromSrgb(new Rgb24(1, 171, 16)),
            ColorSpec.FromScRgb(new Ratio(33_333), new Ratio(0), new Ratio(120_000)),
            ColorSpec.FromHsl(new Angle(14_400_000), new Ratio(50_001), new Ratio(33_333)),
            ColorSpec.FromScheme(SchemeColor.Accent3),
            ColorSpec.FromSystem(SystemColor.WindowText),
            ColorSpec.FromPreset(PresetColor.CornflowerBlue),
        ];
        var bounds = new Rect2D(new Length(0), new Length(0), new Length(914_400), new Length(914_400));
        int count = 0;
        foreach (ColorSpec model in models)
        {
            foreach (ColorTransformKind kind in Enum.GetValues<ColorTransformKind>())
            {
                // The schema requires hue in [0, 21600000) and alpha, tint and shade in 0 to 100 percent; the other transforms take every value.
                foreach (int value in new[] { 0, 33_333, 100_000 })
                {
                    AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds);
                    shape.Format.Fill = new SolidFill(model.AddTransform(new ColorTransform(kind, value)));
                    count++;
                }
            }
        }

        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance } });

        SchemaAssert.Valid(output, sets, count.ToString(CultureInfo.InvariantCulture) + " colors as " + conformance);
    }

    // The type of DrawingML, and the shared one where DrawingML has none. The shared percentages of Transitional are left alone: they are percent strings that only
    // extensions use, and PackageSchemaTests looks at those.
    private static XmlSchemaSimpleType[] Published(XmlSchemaSet schemas, string type)
    {
        XmlSchemaSimpleType[] named = [.. schemas.GlobalTypes.Values.OfType<XmlSchemaSimpleType>().Where(candidate => candidate.Name == type)];
        XmlSchemaSimpleType[] types = [.. named.Where(static candidate => candidate.QualifiedName.Namespace.Contains("/drawingml/", StringComparison.Ordinal))];
        types = types.Length > 0 ? types : [.. named.Where(static candidate => candidate.QualifiedName.Namespace.EndsWith("/sharedTypes", StringComparison.Ordinal))];
        Assert.IsNotEmpty(types, "The schemas have no type " + type + ".");
        return types;
    }

    private static bool Accepts(XmlSchemaSimpleType type, string value)
    {
        try
        {
            _ = type.Datatype!.ParseValue(value, null, null);
            return true;
        }
        catch (XmlSchemaException)
        {
            return false;
        }
    }
}
