// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The length, point and bounds values of operation JSON (T09.13.01, FR-SHP-401, FR-AIX-211, FR-AIX-212): EMU numbers and unit strings in,
/// EMU numbers out; percents kept as written and resolved against the slide when the operation runs; errors with the code, the JSON Pointer
/// and the allowed forms; the schema definitions; source-generated serialization only.
/// </summary>
/// <remarks>
/// Expected EMU values are computed by hand from the unit sizes: 1 in = 914,400 EMU = 72 pt (12,700 each) = 2.54 cm (360,000 each) =
/// 25.4 mm (36,000 each) = 96 px (9,525 each) = 6 pc (152,400 each). The slide is 13.333 in by 7.5 in: 12,192,000 by 6,858,000 EMU.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-401")]
[Requirement("FR-AIX-211")]
[Requirement("FR-AIX-212")]
public sealed class LengthJsonTests
{
    private static readonly SlideSize s_slide = new(new Length(12_192_000), new Length(6_858_000));

    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new PlaceModule()).Build();

    // ------------------------------------------------------------------ every unit in, EMU out

    [TestMethod]
    [DataRow("72pt", 914_400L)]
    [DataRow("1in", 914_400L)]
    [DataRow("2.54cm", 914_400L)]
    [DataRow("25.4mm", 914_400L)]
    [DataRow("96px", 914_400L)]
    [DataRow("6pc", 914_400L)]
    [DataRow("914400emu", 914_400L)]
    [DataRow("914400", 914_400L)]
    [DataRow("12.5pt", 158_750L)]
    [DataRow("0.5in", 457_200L)]
    [DataRow("10mm", 360_000L)]
    [DataRow("-1in", -914_400L)]
    [DataRow("0pt", 0L)]
    [DataRow("72PT", 914_400L)]
    [DataRow("  72pt  ", 914_400L)]
    [DataRow("1IN", 914_400L)]
    public void Read_UnitString_GivesTheEmuOfTheUnit(string text, long emu)
    {
        LengthJson length = ReadLength(JsonSerializer.Serialize(text));

        Assert.IsFalse(length.IsPercent);
        Assert.AreEqual(emu, length.AbsoluteLength!.Value.Emu);
        Assert.IsNull(length.Percent);
        Assert.AreEqual(new Length(emu), length.Resolve(new Length(123_456_789)), "an absolute length ignores the reference");
    }

    [TestMethod]
    [DataRow("914400", 914_400L)]
    [DataRow("0", 0L)]
    [DataRow("-12700", -12_700L)]
    [DataRow("9223372036854775807", long.MaxValue)]
    public void Read_JsonInteger_IsACountOfEmu(string json, long emu)
    {
        LengthJson length = ReadLength(json);

        Assert.AreEqual(emu, length.AbsoluteLength!.Value.Emu);
    }

    [TestMethod]
    public void Write_AbsoluteLength_IsAnEmuNumberWhateverUnitItWasWrittenIn()
    {
        foreach (string text in new[] { "\"72pt\"", "\"1in\"", "\"2.54cm\"", "\"25.4mm\"", "\"96px\"", "\"6pc\"", "914400" })
        {
            Assert.AreEqual("914400", JsonSerializer.Serialize(ReadLength(text), PlaceJsonContext.Default.LengthJson), text);
        }
    }

    // ------------------------------------------------------------------ percent: kept as written, resolved when the operation runs

    [TestMethod]
    public void Read_Percent_IsKeptAsWrittenUntilItIsResolved()
    {
        LengthJson length = ReadLength("\"12.5%\"");

        Assert.IsTrue(length.IsPercent);
        Assert.IsNull(length.AbsoluteLength);
        Assert.AreEqual(12_500, length.Percent!.Value.Units, "12.5% is 12,500 of 100,000 units");
        Assert.AreEqual(new Length(1_524_000), length.Resolve(s_slide.Width), "12.5% of 12,192,000");
        Assert.AreEqual(new Length(857_250), length.Resolve(s_slide.Height), "12.5% of 6,858,000");
        Assert.AreEqual("\"12.5%\"", JsonSerializer.Serialize(length, PlaceJsonContext.Default.LengthJson), "a percent is written back as the percent");
    }

    [TestMethod]
    [DataRow("50%", 6_096_000L, 3_429_000L)]
    [DataRow("100%", 12_192_000L, 6_858_000L)]
    [DataRow("25%", 3_048_000L, 1_714_500L)]
    [DataRow("0%", 0L, 0L)]
    [DataRow("-10%", -1_219_200L, -685_800L)]
    [DataRow("33.333%", 4_063_959L, 2_285_977L)]
    public void Resolve_Percent_UsesTheDimensionOfItsAxis(string text, long ofWidth, long ofHeight)
    {
        LengthJson length = ReadLength(JsonSerializer.Serialize(text));

        Assert.AreEqual(new Length(ofWidth), length.Resolve(s_slide.Width), "horizontal: x and width");
        Assert.AreEqual(new Length(ofHeight), length.Resolve(s_slide.Height), "vertical: y and height");
    }

    [TestMethod]
    public void TryResolve_PercentWithoutReference_ReportsPsa0408AtTheMember()
    {
        ValidationContext context = NewContext();
        LengthJson length = ReadLength("\"50%\"");

        bool resolved = length.TryResolve(context, "/margin", null, out Length result);

        Assert.IsFalse(resolved);
        Assert.AreEqual(Length.Zero, result);
        ValidationError error = Single(context);
        Assert.AreEqual("PSA0408", error.Code);
        Assert.AreEqual("/ops/2/margin", error.JsonPointer);
        StringAssert.Contains(error.Message, "/ops/2/margin");
        StringAssert.Contains(error.Message, "50%");
        Assert.IsNotNull(error.Hint);
        StringAssert.Contains(error.Hint, "pt");
        Assert.AreEqual("50%", error.Found);
    }

    [TestMethod]
    public void TryResolve_PercentWithReferenceAndAbsolute_ReportsNothing()
    {
        ValidationContext context = NewContext();

        Assert.IsTrue(ReadLength("\"50%\"").TryResolve(context, "/x", s_slide.Width, out Length half));
        Assert.IsTrue(ReadLength("\"1in\"").TryResolve(context, "/y", null, out Length inch));

        Assert.AreEqual(new Length(6_096_000), half);
        Assert.AreEqual(new Length(914_400), inch);
        Assert.IsFalse(context.HasErrors);
    }

    // ------------------------------------------------------------------ invalid values: code, pointer and what is allowed

    [TestMethod]
    [DataRow("\"\"", "PSA0401")]
    [DataRow("\"abc\"", "PSA0401")]
    [DataRow("\"12xyz\"", "PSA0401")]
    [DataRow("\"pt\"", "PSA0401")]
    [DataRow("\"1..2pt\"", "PSA0401")]
    [DataRow("\"1.5\"", "PSA0401")]
    [DataRow("\"1e3\"", "PSA0401")]
    [DataRow("\"12 %\"", "PSA0401")]
    [DataRow("\"%\"", "PSA0401")]
    [DataRow("\"50 percent\"", "PSA0401")]
    [DataRow("1.5", "PSA0401")]
    [DataRow("1e3", "PSA0401")]
    [DataRow("true", "PSA0401")]
    [DataRow("[1]", "PSA0401")]
    [DataRow("{\"emu\":1}", "PSA0401")]
    [DataRow("\"99999999999999999999pt\"", "PSA0407")]
    [DataRow("\"9223372036854775808\"", "PSA0407")]
    [DataRow("\"99999999999%\"", "PSA0407")]
    [DataRow("9223372036854775808", "PSA0407")]
    public void Read_InvalidLength_IsRejectedWithItsCodePointerAndAllowedForms(string value, string code)
    {
        RequestReadResult result = Read("{\"op\":\"place\",\"width\":" + value + ",\"bounds\":" + ValidBounds + "}");

        Assert.IsFalse(result.Succeeded);
        RequestError error = result.Errors.Single();
        Assert.AreEqual(code, error.Code, error.Message);
        Assert.AreEqual("/ops/0/width", error.JsonPointer);
        Assert.AreEqual(0, error.OperationIndex);
        StringAssert.Contains(error.Message, "/ops/0/width", "the message names the JSON path");
        Assert.IsNotNull(error.Found);
        Assert.IsGreaterThan(0, error.Expected.Count, "what is allowed is listed");
        Assert.IsFalse(string.IsNullOrWhiteSpace(error.Hint));
        Assert.IsTrue(error.Message.StartsWith(PsaCodes.Get(code).MessageTemplate, StringComparison.Ordinal), "the message starts with the catalog text of the code");
        var operationError = OpError.From(error);
        Assert.AreEqual(code, operationError.Code);
        Assert.AreEqual(error.Hint, operationError.Hint);
    }

    [TestMethod]
    public void Read_InvalidUnit_ListsTheUnitsThatAreAllowed()
    {
        RequestError error = Read("{\"op\":\"place\",\"width\":\"12furlong\",\"bounds\":" + ValidBounds + "}").Errors.Single();

        Assert.AreEqual("PSA0401", error.Code);
        StringAssert.Contains(error.Message, "furlong");
        foreach (string unit in new[] { "emu", "pt", "in", "cm", "mm", "px", "%" })
        {
            StringAssert.Contains(error.Message + " " + error.Hint, unit);
        }

        Assert.AreEqual("12furlong", error.Found);
    }

    [TestMethod]
    public void Read_TooLongString_IsPsa0410()
    {
        RequestError error = Read("{\"op\":\"place\",\"width\":\"" + new string('1', 1025) + "\",\"bounds\":" + ValidBounds + "}").Errors.Single();

        Assert.AreEqual("PSA0410", error.Code);
        Assert.AreEqual("/ops/0/width", error.JsonPointer);
        StringAssert.Contains(error.Message, "1,024");
        Assert.IsLessThan(600, error.Message.Length, "the long text is not echoed");
    }

    [TestMethod]
    public void Read_ErrorsInSeveralMembers_AreAllReported()
    {
        RequestReadResult result = Read(
            "{\"ops\":[{\"op\":\"place\",\"width\":\"x\",\"bounds\":{\"x\":\"1x\",\"y\":\"2pt\",\"width\":\"bad\",\"height\":\"3 furlongs\"}}]}",
            wrap: false);

        Assert.AreEqual(
            "/ops/0/width|/ops/0/bounds/x|/ops/0/bounds/width|/ops/0/bounds/height",
            string.Join("|", result.Errors.Select(static e => e.JsonPointer)));
    }

    // ------------------------------------------------------------------ bounds and point

    [TestMethod]
    public void Read_Bounds_ReadsFourLengthsOfAnyForm()
    {
        RequestReadResult result = Read("{\"op\":\"place\",\"bounds\":{\"x\":\"1in\",\"y\":\"25%\",\"width\":457200,\"height\":\"10mm\"},\"from\":{\"x\":\"10%\",\"y\":0}}");

        Assert.IsTrue(result.Succeeded, Describe(result));
        var operation = (PlaceOperation)result.Request.Operations[0];
        Assert.AreEqual(914_400, operation.Bounds.X.AbsoluteLength!.Value.Emu);
        Assert.AreEqual(25_000, operation.Bounds.Y.Percent!.Value.Units);
        Assert.AreEqual(457_200, operation.Bounds.Width.AbsoluteLength!.Value.Emu);
        Assert.AreEqual(360_000, operation.Bounds.Height.AbsoluteLength!.Value.Emu);
        Assert.AreEqual(10_000, operation.From!.X.Percent!.Value.Units);
        Assert.AreEqual(0, operation.From.Y.AbsoluteLength!.Value.Emu);
    }

    [TestMethod]
    public void Read_BoundsMissingAndUnknownMembers_NameTheMember()
    {
        RequestReadResult missing = Read("{\"op\":\"place\",\"bounds\":{\"x\":1,\"y\":2,\"width\":3}}");
        RequestReadResult unknown = Read("{\"op\":\"place\",\"bounds\":{\"x\":1,\"y\":2,\"width\":3,\"height\":4,\"w\":5}}");

        Assert.AreEqual("/ops/0/bounds/height", missing.Errors.Single().JsonPointer);
        Assert.AreEqual("PSA3805", missing.Errors.Single().Code);
        RequestError extra = unknown.Errors.Single();
        Assert.AreEqual("/ops/0/bounds/w", extra.JsonPointer);
        CollectionAssert.Contains(extra.Expected.ToArray(), "width");
    }

    [TestMethod]
    public void TryResolve_Bounds_ResolvesPercentsPerAxisAndKeepsAbsoluteValues()
    {
        ValidationContext context = NewContext();
        BoundsJson bounds = ReadBounds("{\"x\":\"10%\",\"y\":\"50%\",\"width\":\"50%\",\"height\":\"1in\"}");

        bool ok = bounds.TryResolve(context, "/bounds", s_slide, out Rect2D rect);

        Assert.IsTrue(ok, string.Join("; ", context.Errors.Select(static e => e.Message)));
        Assert.AreEqual(new Rect2D(new Length(1_219_200), new Length(3_429_000), new Length(6_096_000), new Length(914_400)), rect);
        Assert.IsFalse(context.HasErrors);
    }

    [TestMethod]
    public void TryResolve_BoundsWithNegativeSize_ReportsPsa3806AtTheMember()
    {
        ValidationContext context = NewContext();
        BoundsJson bounds = ReadBounds("{\"x\":0,\"y\":0,\"width\":-1,\"height\":\"-10%\"}");

        bool ok = bounds.TryResolve(context, "/bounds", s_slide, out Rect2D rect);

        Assert.IsFalse(ok);
        Assert.AreEqual(default, rect);
        Assert.AreEqual("/ops/2/bounds/width|/ops/2/bounds/height", string.Join("|", context.Errors.Select(static e => e.JsonPointer)));
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3806"));
    }

    [TestMethod]
    public void TryResolve_BoundsOutsideTheCoordinateRange_ReportsPsa0917WithTheRange()
    {
        ValidationContext context = NewContext();
        BoundsJson bounds = ReadBounds("{\"x\":27273042316901,\"y\":-27273042329601,\"width\":1,\"height\":1}");

        bool ok = bounds.TryResolve(context, "/bounds", s_slide, out _);

        Assert.IsFalse(ok);
        Assert.AreEqual("/ops/2/bounds/x|/ops/2/bounds/y", string.Join("|", context.Errors.Select(static e => e.JsonPointer)));
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA0917"));
        StringAssert.Contains(context.Errors[0].Message, "27273042316900");
        Assert.AreEqual("-27273042329600 to 27273042316900 EMU", context.Errors[0].Expected![0]);
    }

    [TestMethod]
    public void TryResolve_Point_ResolvesXAgainstWidthAndYAgainstHeight()
    {
        ValidationContext context = NewContext();
        PointJson point = JsonSerializer.Deserialize("{\"x\":\"50%\",\"y\":\"50%\"}", PlaceJsonContext.Default.PointJson)!;

        Assert.IsTrue(point.TryResolve(context, "/from", s_slide, out Point2D resolved));

        Assert.AreEqual(new Point2D(new Length(6_096_000), new Length(3_429_000)), resolved);
    }

    [TestMethod]
    public void Write_Bounds_IsEmuNumbersInTheOrderXYWidthHeight()
    {
        BoundsJson bounds = ReadBounds("{\"height\":\"10mm\",\"width\":\"1in\",\"y\":\"20%\",\"x\":\"72pt\"}");

        Assert.AreEqual("{\"x\":914400,\"y\":\"20%\",\"width\":914400,\"height\":360000}", JsonSerializer.Serialize(bounds, PlaceJsonContext.Default.BoundsJson));
    }

    // ------------------------------------------------------------------ source generation, culture, schema

    [TestMethod]
    public void Serialization_NeedsNoReflection_TheContextAloneResolvesEveryContract()
    {
        // A context made with its own options and no reflection resolver: a type without a source-generated contract would throw.
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
        var context = new PlaceJsonContext(options);
        Assert.AreSame(context, context.Options.TypeInfoResolver);
        var operation = new PlaceOperation { Bounds = BoundsJson.Create(LengthJson.FromEmu(1), LengthJson.FromPercent(new Ratio(50_000)), LengthJson.FromEmu(3), LengthJson.FromEmu(4)), Width = LengthJson.FromEmu(5) };

        string json = JsonSerializer.Serialize(operation, context.PlaceOperation);
        PlaceOperation back = JsonSerializer.Deserialize(json, context.PlaceOperation)!;

        Assert.AreEqual("{\"width\":5,\"bounds\":{\"x\":1,\"y\":\"50%\",\"width\":3,\"height\":4}}", json);
        Assert.AreEqual(operation, back);
        Assert.IsTrue(typeof(LengthJson).GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonConverterAttribute), inherit: false).Length == 1, "the converter is named by the type");
    }

    [TestMethod]
    public void ReadAndWrite_DoNotDependOnTheCurrentCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "de-DE", "fr-FR", "tr-TR", "ar-SA" })
            {
                CultureInfo culture;
                try
                {
                    culture = CultureInfo.GetCultureInfo(name);
                }
                catch (CultureNotFoundException)
                {
                    continue;
                }

                CultureInfo.CurrentCulture = culture;
                LengthJson length = ReadLength("\"12.5pt\"");
                LengthJson percent = ReadLength("\"12.5%\"");

                Assert.AreEqual(158_750, length.AbsoluteLength!.Value.Emu, name);
                Assert.AreEqual("\"12.5%\"", JsonSerializer.Serialize(percent, PlaceJsonContext.Default.LengthJson), name);
                Assert.AreEqual("158750", length.ToString(), name);
                Assert.AreEqual("12.5%", percent.ToString(), name);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void Schema_DefinesLengthPointAndBoundsAndSaysWhichStringsAreAllowed()
    {
        SchemaConstraints core = SchemaConstraints.Core;

        Assert.IsTrue(core.TryGetDefinition(typeof(LengthJson), out SharedSchemaDefinition? length));
        Assert.IsTrue(core.TryGetDefinition(typeof(PointJson), out SharedSchemaDefinition? point));
        Assert.IsTrue(core.TryGetDefinition(typeof(BoundsJson), out SharedSchemaDefinition? bounds));
        Assert.AreEqual("lengthValue", length.Name);
        Assert.AreEqual("pointValue", point.Name);
        Assert.AreEqual("boundsValue", bounds.Name);
        Assert.AreEqual("integer,string", string.Join(",", length.Schema.GetProperty("type").EnumerateArray().Select(static t => t.GetString())));
        Assert.AreEqual(1024, length.Schema.GetProperty("maxLength").GetInt32());
        StringAssert.Contains(length.Schema.GetProperty("description").GetString(), "pt", "the description names the units");
        Assert.AreEqual("x,y,width,height", string.Join(",", bounds.Schema.GetProperty("required").EnumerateArray().Select(static t => t.GetString())));
        Assert.AreEqual("#/$defs/lengthValue", bounds.Schema.GetProperty("properties").GetProperty("width").GetProperty("$ref").GetString());
        Assert.IsFalse(bounds.Schema.GetProperty("additionalProperties").GetBoolean());
    }

    [TestMethod]
    [DataRow("72pt", true)]
    [DataRow("72PT", true)]
    [DataRow("1.5in", true)]
    [DataRow(".5cm", true)]
    [DataRow("5.mm", true)]
    [DataRow("-3px", true)]
    [DataRow("+3pc", true)]
    [DataRow("914400emu", true)]
    [DataRow("914400", true)]
    [DataRow("-914400", true)]
    [DataRow("50%", true)]
    [DataRow("12.5%", true)]
    [DataRow("-10%", true)]
    [DataRow("1.5", false)]
    [DataRow("", false)]
    [DataRow("pt", false)]
    [DataRow("%", false)]
    [DataRow("12 %", false)]
    [DataRow("12furlong", false)]
    [DataRow("1e3pt", false)]
    [DataRow("0x10pt", false)]
    [DataRow("1pt2", false)]
    public void Schema_LengthPatternAcceptsTheStringsTheConverterParses(string text, bool allowed)
    {
        Assert.AreEqual(allowed, Regex.IsMatch(text, OperationValueSchemasProbe.LengthPattern, RegexOptions.ECMAScript, TimeSpan.FromSeconds(1)), "schema pattern: " + text);
        Assert.AreEqual(allowed, LengthJson.TryParse(text, out _), "converter: " + text);
    }

    [TestMethod]
    public void Schema_ValidatorAcceptsAndRejectsLengthsAsTheConverterDoes()
    {
        JsonSchemaValidator validator = ValidatorFor("lengthValue");

        foreach (string valid in new[] { "914400", "\"72pt\"", "\"50%\"", "\"914400\"", "-5" })
        {
            Assert.IsTrue(validator.Validate(JsonElement.Parse(valid)).IsValid, valid);
        }

        foreach (string invalid in new[] { "1.5", "\"1.5\"", "\"12furlong\"", "true", "null", "[1]", "{}", "\"\"" })
        {
            Assert.IsFalse(validator.Validate(JsonElement.Parse(invalid)).IsValid, invalid);
        }
    }

    [TestMethod]
    public void Schema_ValidatorChecksBoundsMembersAndAllowsPercents()
    {
        JsonSchemaValidator validator = ValidatorFor("boundsValue");

        Assert.IsTrue(validator.Validate(JsonElement.Parse("{\"x\":\"10%\",\"y\":0,\"width\":\"1in\",\"height\":100}")).IsValid);
        Assert.IsFalse(validator.Validate(JsonElement.Parse("{\"x\":0,\"y\":0,\"width\":1}")).IsValid, "height is required");
        Assert.IsFalse(validator.Validate(JsonElement.Parse("{\"x\":0,\"y\":0,\"width\":1,\"height\":1,\"w\":1}")).IsValid, "no other members");
        Assert.IsFalse(validator.Validate(JsonElement.Parse("{\"x\":0,\"y\":0,\"width\":\"wide\",\"height\":1}")).IsValid);
    }

    [TestMethod]
    public void Schema_SerializedValuesValidateAgainstTheirDefinition()
    {
        JsonSchemaValidator validator = ValidatorFor("boundsValue");
        BoundsJson bounds = ReadBounds("{\"x\":\"72pt\",\"y\":\"20%\",\"width\":\"3in\",\"height\":5}");

        var json = JsonElement.Parse(JsonSerializer.Serialize(bounds, PlaceJsonContext.Default.BoundsJson));

        Assert.IsTrue(validator.Validate(json).IsValid);
    }

    [TestMethod]
    public void Schema_ExportReplacesTheValueTypesWithTheirDefinitions()
    {
        // The schema export (tools/PowerSharp.SchemaGen) replaces a CLR type by its shared definition when the table has one for exactly that
        // type: the members of an operation must therefore be the classes themselves, nullable only by annotation.
        foreach (Type type in new[] { typeof(LengthJson), typeof(PointJson), typeof(BoundsJson), typeof(ColorValueJson) })
        {
            Assert.IsTrue(SchemaConstraints.Core.TryGetDefinition(type, out _), type.Name);
            Assert.IsTrue(type.IsClass && type.IsSealed, type.Name);
        }

        System.Reflection.PropertyInfo width = typeof(PlaceOperation).GetProperty(nameof(PlaceOperation.Width))!;
        Assert.AreEqual(typeof(LengthJson), width.PropertyType);
    }

    // ------------------------------------------------------------------ helpers

    private static string ValidBounds => "{\"x\":0,\"y\":0,\"width\":1,\"height\":1}";

    private static LengthJson ReadLength(string json)
    {
        return JsonSerializer.Deserialize(json, PlaceJsonContext.Default.LengthJson)!;
    }

    private static BoundsJson ReadBounds(string json)
    {
        return JsonSerializer.Deserialize(json, PlaceJsonContext.Default.BoundsJson)!;
    }

    private static RequestReadResult Read(string operationJson, bool wrap = true)
    {
        string json = wrap ? "{\"ops\":[" + operationJson + "]}" : operationJson;
        return RequestReader.Read(Encoding.UTF8.GetBytes(json), s_registry);
    }

    private static string Describe(RequestReadResult result)
    {
        return string.Join("; ", result.Errors.Select(static e => e.ToString() + " at " + e.JsonPointer));
    }

    private static ValidationContext NewContext()
    {
        return new ValidationContext(new Presentation(), 2, null, null);
    }

    private static ValidationError Single(ValidationContext context)
    {
        Assert.HasCount(1, context.Errors);
        return context.Errors[0];
    }

    private static JsonSchemaValidator ValidatorFor(string definition)
    {
        var builder = new StringBuilder("{ \"$defs\": {");
        bool first = true;
        foreach (SharedSchemaDefinition shared in SchemaConstraints.Core.Definitions)
        {
            builder.Append(first ? string.Empty : ",").Append('"').Append(shared.Name).Append("\":").Append(shared.Schema.GetRawText());
            first = false;
        }

        builder.Append("}, \"$ref\": \"#/$defs/").Append(definition).Append("\" }");
        return JsonSchemaValidator.Create(JsonElement.Parse(builder.ToString()));
    }
}

/// <summary>Reaches the pattern that the <c>length</c> definition carries, from its published schema text.</summary>
internal static class OperationValueSchemasProbe
{
    /// <summary>Gets the pattern of the <c>length</c> definition.</summary>
    public static string LengthPattern { get; } = ReadPattern();

    private static string ReadPattern()
    {
        _ = SchemaConstraints.Core.TryGetDefinition("lengthValue", out SharedSchemaDefinition? length);
        return length!.Schema.GetProperty("pattern").GetString()!;
    }
}
