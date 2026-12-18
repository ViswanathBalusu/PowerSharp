// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Schema;

/// <summary>
/// The JSON Schema 2020-12 subset validator (T38.03.04, FR-AIX-135): each keyword that the schema generator can emit, the pointers of
/// nested violations, the codes (<c>PSA3805</c> for the form of a value, <c>PSA3806</c> for bounds), tagged unions, references, the
/// limits and the schemas it refuses. Every expected pointer, code and message is written by hand from the schema and value text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-135")]
public sealed class JsonSchemaValidatorTests
{
    private const string Form = "PSA3805";
    private const string Range = "PSA3806";

    // ------------------------------------------------------------------ type

    [TestMethod]
    [DataRow("string", "\"a\"", true)]
    [DataRow("string", "1", false)]
    [DataRow("integer", "5", true)]
    [DataRow("integer", "5.0", true)]
    [DataRow("integer", "1e2", true)]
    [DataRow("integer", "5.5", false)]
    [DataRow("integer", "\"5\"", false)]
    [DataRow("number", "5.5", true)]
    [DataRow("number", "true", false)]
    [DataRow("boolean", "false", true)]
    [DataRow("boolean", "0", false)]
    [DataRow("null", "null", true)]
    [DataRow("null", "\"null\"", false)]
    [DataRow("object", "{}", true)]
    [DataRow("object", "[]", false)]
    [DataRow("array", "[]", true)]
    [DataRow("array", "{}", false)]
    public void Type_AcceptsOnlyTheNamedJsonType(string type, string instance, bool valid)
    {
        JsonSchemaValidationResult result = Validate("{\"type\":\"" + type + "\"}", instance);

        Assert.AreEqual(valid, result.IsValid, string.Join("\n", result.Violations));
    }

    [TestMethod]
    public void Type_Violation_NamesExpectedFoundAndPointer()
    {
        JsonSchemaViolation violation = Single("""{"type":"object","properties":{"count":{"type":"integer"}}}""", """{"count":"7"}""");

        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("type", violation.Keyword);
        Assert.AreEqual("/count", violation.InstancePointer);
        Assert.AreEqual("/properties/count/type", violation.SchemaPointer);
        AssertSequence(violation.Expected, "integer");
        Assert.AreEqual("string", violation.Found);
        Assert.AreEqual("The value at /count is a string; an integer is expected.", violation.Message);
        Assert.IsNotNull(violation.Hint);
    }

    [TestMethod]
    public void Type_Array_AcceptsAnyOfTheTypesAndListsThemAll()
    {
        const string Schema = """{"type":["string","null"]}""";

        Assert.IsTrue(Validate(Schema, "null").IsValid);
        Assert.IsTrue(Validate(Schema, "\"a\"").IsValid);
        JsonSchemaViolation violation = Single(Schema, "3");
        AssertSequence(violation.Expected, "null", "string");
        Assert.AreEqual("The value at the root of the value is a number; null or a string is expected.", violation.Message);
        Assert.AreEqual(string.Empty, violation.InstancePointer);
    }

    // ------------------------------------------------------------------ enum and const

    [TestMethod]
    public void Enum_ListsAllowedValuesWhenThereAreFew()
    {
        const string Schema = """{"enum":["fit","fill",3,null]}""";

        Assert.IsTrue(Validate(Schema, "\"fill\"").IsValid);
        Assert.IsTrue(Validate(Schema, "3.0").IsValid, "3 and 3.0 are the same JSON value.");
        Assert.IsTrue(Validate(Schema, "null").IsValid);
        JsonSchemaViolation violation = Single(Schema, "\"fit \"");
        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("enum", violation.Keyword);
        AssertSequence(violation.Expected, "fit", "fill", "3", "null");
        Assert.AreEqual("fit ", violation.Found);
        Assert.AreEqual("The value at the root of the value is 'fit ', which is not allowed; it must be one of 'fit', 'fill', '3' or 'null'.", violation.Message);
    }

    [TestMethod]
    public void Enum_WithManyValues_ListsTheThreeClosest()
    {
        string values = string.Join(",", Enumerable.Range(0, 20).Select(static i => "\"item" + i.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) + "\""));
        string schema = "{\"enum\":[" + values + ",\"title\",\"titles\",\"tile\"]}";

        JsonSchemaViolation violation = Single(schema, "\"titel\"");

        Assert.AreEqual(3, violation.Expected.Count);
        AssertSequence(violation.Expected, "title", "titles", "tile");
    }

    [TestMethod]
    public void Enum_ComparesObjectsAndArraysDeeplyWhateverTheMemberOrder()
    {
        const string Schema = """{"enum":[{"a":1,"b":[1,2]}]}""";

        Assert.IsTrue(Validate(Schema, """{"b":[1,2.0],"a":1.0}""").IsValid);
        Assert.IsFalse(Validate(Schema, """{"a":1,"b":[2,1]}""").IsValid);
        Assert.IsFalse(Validate(Schema, """{"a":1,"b":[1,2],"c":0}""").IsValid);
    }

    [TestMethod]
    public void Const_RequiresTheExactValue()
    {
        const string Schema = """{"type":"object","properties":{"op":{"type":"string","const":"setText"}}}""";

        Assert.IsTrue(Validate(Schema, """{"op":"setText"}""").IsValid);
        JsonSchemaViolation violation = Single(Schema, """{"op":"setTitle"}""");
        Assert.AreEqual("const", violation.Keyword);
        Assert.AreEqual("/op", violation.InstancePointer);
        Assert.AreEqual("/properties/op/const", violation.SchemaPointer);
        Assert.AreEqual("The value at /op is 'setTitle'; it must be 'setText'.", violation.Message);
        AssertSequence(violation.Expected, "setText");
    }

    // ------------------------------------------------------------------ numbers

    [TestMethod]
    public void Minimum_AndMaximum_AreInclusiveAndReportPsa3806WithTheRange()
    {
        const string Schema = """{"type":"integer","minimum":0,"maximum":100}""";

        Assert.IsTrue(Validate(Schema, "0").IsValid);
        Assert.IsTrue(Validate(Schema, "100").IsValid);
        JsonSchemaViolation low = Single(Schema, "-1");
        Assert.AreEqual(Range, low.Code);
        Assert.AreEqual("minimum", low.Keyword);
        AssertSequence(low.Expected, "0..100");
        Assert.AreEqual("-1", low.Found);
        Assert.AreEqual("The value -1 at the root of the value is out of range; it must be at least 0 and at most 100.", low.Message);
        JsonSchemaViolation high = Single(Schema, "101");
        Assert.AreEqual(Range, high.Code);
        Assert.AreEqual("maximum", high.Keyword);
        Assert.AreEqual("/maximum", high.SchemaPointer);
    }

    [TestMethod]
    public void ExclusiveBounds_RejectTheBoundItself()
    {
        const string Schema = """{"exclusiveMinimum":0,"exclusiveMaximum":1}""";

        Assert.IsTrue(Validate(Schema, "0.5").IsValid);
        JsonSchemaViolation atMinimum = Single(Schema, "0");
        Assert.AreEqual("exclusiveMinimum", atMinimum.Keyword);
        Assert.AreEqual(Range, atMinimum.Code);
        Assert.AreEqual("The value 0 at the root of the value is out of range; it must be greater than 0 and less than 1.", atMinimum.Message);
        Assert.AreEqual("exclusiveMaximum", Single(Schema, "1.0").Keyword);
    }

    [TestMethod]
    public void Bounds_AreEvaluatedWithoutRoundingErrors()
    {
        // 0.1 + 0.2 as text is exactly 0.3 for a decimal comparison; doubles would disagree at the 17th digit.
        Assert.IsTrue(Validate("""{"maximum":0.3}""", "0.30").IsValid);
        Assert.IsFalse(Validate("""{"maximum":0.3}""", "0.3000000000000000000001").IsValid);
        Assert.IsFalse(Validate("""{"maximum":9223372036854775807}""", "9223372036854775808").IsValid);
        Assert.IsFalse(Validate("""{"maximum":1e308}""", "1e400").IsValid, "A number beyond double is an infinity of its sign.");
        Assert.IsFalse(Validate("""{"minimum":-1e308}""", "-1e400").IsValid);
    }

    [TestMethod]
    public void MultipleOf_IsAFormRuleNotARange()
    {
        const string Schema = """{"multipleOf":0.1}""";

        Assert.IsTrue(Validate(Schema, "0.3").IsValid);
        Assert.IsTrue(Validate(Schema, "12").IsValid);
        JsonSchemaViolation violation = Single(Schema, "0.25");
        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("multipleOf", violation.Keyword);
        Assert.AreEqual("The value 0.25 at the root of the value is not a multiple of 0.1.", violation.Message);
        Assert.IsTrue(Validate("""{"multipleOf":2}""", "1e3").IsValid);
        Assert.IsFalse(Validate("""{"multipleOf":2}""", "1e30001").IsValid);
    }

    [TestMethod]
    public void NumberKeywords_IgnoreOtherJsonTypes()
    {
        Assert.IsTrue(Validate("""{"minimum":5,"multipleOf":2}""", "\"x\"").IsValid);
    }

    // ------------------------------------------------------------------ strings

    [TestMethod]
    public void Length_CountsUnicodeCodePointsAndReportsPsa3806()
    {
        const string Schema = """{"type":"string","minLength":2,"maxLength":3}""";

        Assert.IsTrue(Validate(Schema, "\"\\ud83d\\ude00\\ud83d\\ude00\"").IsValid, "Two emoji are two characters although four UTF-16 units.");
        Assert.IsTrue(Validate(Schema, "\"abc\"").IsValid);
        JsonSchemaViolation tooShort = Single(Schema, "\"a\"");
        Assert.AreEqual(Range, tooShort.Code);
        Assert.AreEqual("minLength", tooShort.Keyword);
        AssertSequence(tooShort.Expected, "2..3");
        Assert.AreEqual("1", tooShort.Found);
        Assert.AreEqual("The text at the root of the value has 1 characters; it must have between 2 and 3 characters.", tooShort.Message);
        Assert.AreEqual("maxLength", Single(Schema, "\"abcd\"").Keyword);
        Assert.AreEqual("maxLength", Single(Schema, "\"\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\\ud83d\\ude00\"").Keyword);
    }

    [TestMethod]
    public void Pattern_MatchesAnywhereAndUsesAsciiClasses()
    {
        const string Schema = """{"type":"string","pattern":"^[0-9a-f]{4}$"}""";

        Assert.IsTrue(Validate(Schema, "\"09af\"").IsValid);
        JsonSchemaViolation violation = Single(Schema, "\"09aG\"");
        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("pattern", violation.Keyword);
        AssertSequence(violation.Expected, "^[0-9a-f]{4}$");
        Assert.AreEqual("The text '09aG' at the root of the value does not match the pattern '^[0-9a-f]{4}$'.", violation.Message);
        Assert.IsTrue(Validate("""{"pattern":"b"}""", "\"abc\"").IsValid, "A pattern is not anchored unless it says so.");
        Assert.IsTrue(Validate("""{"pattern":"^\\d+$"}""", "\"123\"").IsValid);
        Assert.IsFalse(Validate("""{"pattern":"^\\d+$"}""", "\"\\u0663\"").IsValid, "\\d is ASCII in ECMA 262, so an Arabic-Indic digit does not match.");
    }

    [TestMethod]
    public void Pattern_ThatTakesTooLong_IsAViolationNotAHang()
    {
        var limits = new JsonSchemaLimits { PatternTimeout = TimeSpan.FromMilliseconds(20) };
        var validator = JsonSchemaValidator.Create(Parse("""{"type":"string","pattern":"^(a+)+$"}"""), limits);

        JsonSchemaValidationResult result = validator.Validate(Parse("\"" + new string('a', 60) + "b\""));

        JsonSchemaViolation violation = result.Violations.Single();
        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("pattern", violation.Keyword);
        Assert.Contains("took longer than 20 ms", violation.Message);
    }

    [TestMethod]
    public void Format_IsAnAnnotationAndDoesNotAssert()
    {
        Assert.IsTrue(Validate("""{"type":"string","format":"date-time"}""", "\"not a date\"").IsValid);
    }

    // ------------------------------------------------------------------ arrays

    [TestMethod]
    public void Items_ChecksEveryItemAndPointsAtItsIndex()
    {
        const string Schema = """{"type":"object","properties":{"steps":{"type":"array","items":{"type":"integer","minimum":1}}}}""";

        JsonSchemaViolation[] violations = Validate(Schema, """{"steps":[1,"x",0,3,2.5]}""").Violations.ToArray();

        Assert.AreEqual(
            "PSA3805 type /steps/1|PSA3806 minimum /steps/2|PSA3805 type /steps/4",
            string.Join("|", violations.Select(static v => v.Code + " " + v.Keyword + " " + v.InstancePointer)));
        Assert.AreEqual("/properties/steps/items/minimum", violations[1].SchemaPointer);
    }

    [TestMethod]
    public void ItemCounts_ArePsa3806()
    {
        const string Schema = """{"type":"array","minItems":1,"maxItems":2}""";

        Assert.IsTrue(Validate(Schema, "[1]").IsValid);
        JsonSchemaViolation empty = Single(Schema, "[]");
        Assert.AreEqual(Range, empty.Code);
        Assert.AreEqual("minItems", empty.Keyword);
        Assert.AreEqual("The array at the root of the value has 0 items; it must have between 1 and 2 items.", empty.Message);
        Assert.AreEqual("maxItems", Single(Schema, "[1,2,3]").Keyword);
        Assert.AreEqual("3", Single(Schema, "[1,2,3]").Found);
    }

    [TestMethod]
    public void UniqueItems_ComparesByJsonValueAndPointsAtTheLaterItem()
    {
        const string Schema = """{"type":"array","uniqueItems":true}""";

        Assert.IsTrue(Validate(Schema, """[1,"1",true,null,[1],{"a":1}]""").IsValid);
        JsonSchemaViolation[] violations = Validate(Schema, """[1,{"a":1,"b":[2]},1.0,{"b":[2.0],"a":1}]""").Violations.ToArray();

        Assert.AreEqual(2, violations.Length);
        Assert.AreEqual("/2", violations[0].InstancePointer);
        Assert.AreEqual("/3", violations[1].InstancePointer);
        Assert.AreEqual(Form, violations[0].Code);
        Assert.AreEqual("uniqueItems", violations[0].Keyword);
        Assert.AreEqual("The items at /2 and at index 0 are equal; the items must be unique.", violations[0].Message);
        Assert.AreEqual("The items at /3 and at index 1 are equal; the items must be unique.", violations[1].Message);
    }

    // ------------------------------------------------------------------ objects

    [TestMethod]
    public void Required_PointsAtTheMissingMember()
    {
        const string Schema = """{"type":"object","required":["target","bounds"],"properties":{"bounds":{"type":"object","required":["width"]}}}""";

        JsonSchemaViolation[] violations = Validate(Schema, """{"bounds":{}}""").Violations.ToArray();

        Assert.AreEqual(2, violations.Length);
        Assert.AreEqual("/bounds/width", violations[0].InstancePointer, "The nested member comes first: members are walked before the required list.");
        Assert.AreEqual("/target", violations[1].InstancePointer);
        Assert.AreEqual(Form, violations[1].Code);
        Assert.AreEqual("required", violations[1].Keyword);
        AssertSequence(violations[1].Expected, "target");
        Assert.IsNull(violations[1].Found);
        Assert.AreEqual("The object at the root of the value lacks the required member 'target'.", violations[1].Message);
        Assert.AreEqual("The object at /bounds lacks the required member 'width'.", violations[0].Message);
    }

    [TestMethod]
    public void Required_IsSatisfiedByANullMember()
    {
        Assert.IsTrue(Validate("""{"required":["a"]}""", """{"a":null}""").IsValid);
    }

    [TestMethod]
    public void AdditionalPropertiesFalse_RejectsUnknownMembersAndSuggestsNames()
    {
        const string Schema = """{"type":"object","additionalProperties":false,"properties":{"color":{"type":"string"},"id":{"type":"string"},"as":{"type":"string"}}}""";

        JsonSchemaViolation violation = Single(Schema, """{"colour":"red"}""");

        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("additionalProperties", violation.Keyword);
        Assert.AreEqual("/colour", violation.InstancePointer);
        AssertSequence(violation.Expected, "color", "id", "as");
        Assert.AreEqual("colour", violation.Found);
        Assert.AreEqual("The object at the root of the value has no member 'colour'. The closest known members are 'color', 'id' and 'as'.", violation.Message);
    }

    [TestMethod]
    public void AdditionalPropertiesSchema_ChecksTheMembersThatPropertiesDoNotName()
    {
        const string Schema = """{"type":"object","properties":{"a":{"type":"string"}},"additionalProperties":{"type":"integer"}}""";

        Assert.IsTrue(Validate(Schema, """{"a":"x","b":1,"c":2}""").IsValid);
        JsonSchemaViolation violation = Single(Schema, """{"a":"x","b":"1"}""");
        Assert.AreEqual("/b", violation.InstancePointer);
        Assert.AreEqual("/additionalProperties/type", violation.SchemaPointer);
        Assert.IsTrue(Validate("""{"additionalProperties":true}""", """{"z":1}""").IsValid);
    }

    [TestMethod]
    public void MemberCounts_ArePsa3806()
    {
        const string Schema = """{"type":"object","minProperties":1,"maxProperties":2}""";

        Assert.IsTrue(Validate(Schema, """{"a":1}""").IsValid);
        JsonSchemaViolation none = Single(Schema, "{}");
        Assert.AreEqual(Range, none.Code);
        Assert.AreEqual("minProperties", none.Keyword);
        Assert.AreEqual("maxProperties", Single(Schema, """{"a":1,"b":2,"c":3}""").Keyword);
    }

    [TestMethod]
    public void Pointers_EscapeSlashAndTildeInMemberNames()
    {
        const string Schema = """{"type":"object","properties":{"a/b~c":{"type":"integer"}}}""";

        JsonSchemaViolation violation = Single(Schema, """{"a/b~c":"x"}""");

        Assert.AreEqual("/a~1b~0c", violation.InstancePointer);
        Assert.AreEqual("/properties/a~1b~0c/type", violation.SchemaPointer);
    }

    [TestMethod]
    public void AllViolations_AreReportedInDocumentOrder()
    {
        const string Schema = """
            {
              "type": "object", "additionalProperties": false, "required": ["target"],
              "properties": {
                "width": { "type": "integer", "minimum": 0 },
                "name": { "type": "string", "maxLength": 3 },
                "tags": { "type": "array", "maxItems": 1, "items": { "enum": ["a","b"] } }
              }
            }
            """;

        JsonSchemaViolation[] violations = Validate(Schema, """{"width":-5,"name":"long","extra":1,"tags":["a","z"]}""").Violations.ToArray();

        Assert.AreEqual(
            "PSA3806 minimum /width|PSA3806 maxLength /name|PSA3805 additionalProperties /extra|PSA3806 maxItems /tags|PSA3805 enum /tags/1|PSA3805 required /target",
            string.Join("|", violations.Select(static v => v.Code + " " + v.Keyword + " " + v.InstancePointer)));
    }

    // ------------------------------------------------------------------ boolean schemas and references

    [TestMethod]
    public void BooleanSchemas_AllowEverythingOrNothing()
    {
        Assert.IsTrue(Validate("true", "[1]").IsValid);
        Assert.IsFalse(Validate("false", "1").IsValid);
        JsonSchemaViolation violation = Single("""{"properties":{"a":false}}""", """{"a":1}""");
        Assert.AreEqual("/a", violation.InstancePointer);
        Assert.AreEqual("The schema allows no value at /a.", violation.Message);
    }

    [TestMethod]
    public void Ref_FollowsDefinitionsAndReportsTheirLocation()
    {
        const string Schema = """
            {
              "type": "object",
              "properties": { "length": { "$ref": "#/$defs/length" }, "optional": { "anyOf": [ { "$ref": "#/$defs/length" }, { "type": "null" } ] } },
              "$defs": { "length": { "type": "integer", "minimum": 0 } }
            }
            """;

        Assert.IsTrue(Validate(Schema, """{"length":3,"optional":null}""").IsValid);
        JsonSchemaViolation violation = Single(Schema, """{"length":-3}""");
        Assert.AreEqual("/length", violation.InstancePointer);
        Assert.AreEqual("/$defs/length/minimum", violation.SchemaPointer);
        Assert.AreEqual("PSA3806 minimum /optional", Describe(Single(Schema, """{"optional":-1}""")), "The alternative that accepts the value's type reports.");
    }

    [TestMethod]
    public void Ref_SiblingKeywordsApplyToo()
    {
        const string Schema = """{"$ref":"#/$defs/text","maxLength":3,"$defs":{"text":{"type":"string","minLength":1}}}""";

        Assert.IsTrue(Validate(Schema, "\"abc\"").IsValid);
        Assert.AreEqual("minLength", Single(Schema, "\"\"").Keyword);
        Assert.AreEqual("maxLength", Single(Schema, "\"abcd\"").Keyword);
    }

    [TestMethod]
    public void Ref_ToTheRoot_ValidatesRecursiveStructures()
    {
        const string Schema = """{"type":"object","properties":{"name":{"type":"string"},"children":{"type":"array","items":{"$ref":"#"}}},"required":["name"]}""";

        Assert.IsTrue(Validate(Schema, """{"name":"a","children":[{"name":"b","children":[]}]}""").IsValid);
        JsonSchemaViolation violation = Single(Schema, """{"name":"a","children":[{"name":"b","children":[{"name":3}]}]}""");
        Assert.AreEqual("/children/0/children/0/name", violation.InstancePointer);
        Assert.AreEqual("/properties/name/type", violation.SchemaPointer);
    }

    [TestMethod]
    public void Ref_PointerSegments_AreUnescaped()
    {
        const string Schema = """{"$ref":"#/$defs/a~1b%20c","$defs":{"a/b c":{"type":"integer"}}}""";

        Assert.IsTrue(Validate(Schema, "1").IsValid);
        Assert.IsFalse(Validate(Schema, "\"x\"").IsValid);
    }

    // ------------------------------------------------------------------ anyOf and oneOf

    [TestMethod]
    public void AnyOf_AcceptsTheFirstMatchingAlternative()
    {
        const string Schema = """{"anyOf":[{"type":"null"},{"type":"integer","minimum":0},{"type":"string"}]}""";

        Assert.IsTrue(Validate(Schema, "null").IsValid);
        Assert.IsTrue(Validate(Schema, "4").IsValid);
        Assert.IsTrue(Validate(Schema, "\"x\"").IsValid);
    }

    [TestMethod]
    public void AnyOf_WithoutAMatch_ReportsTheAlternativeThatAcceptsTheType()
    {
        const string Schema = """{"anyOf":[{"type":"null"},{"type":"integer","minimum":0,"maximum":10}]}""";

        JsonSchemaViolation violation = Single(Schema, "11");

        Assert.AreEqual(Range, violation.Code);
        Assert.AreEqual("maximum", violation.Keyword);
        Assert.AreEqual("/anyOf/1/maximum", violation.SchemaPointer);
    }

    [TestMethod]
    public void AnyOf_WhereNoAlternativeAcceptsTheType_ListsTheTypes()
    {
        const string Schema = """{"anyOf":[{"type":"null"},{"type":"integer"},{"$ref":"#/$defs/s"}],"$defs":{"s":{"type":"string"}}}""";

        JsonSchemaViolation violation = Single(Schema, "[1]");

        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("anyOf", violation.Keyword);
        AssertSequence(violation.Expected, "null", "integer", "string");
        Assert.AreEqual("array", violation.Found);
        Assert.AreEqual("The value at the root of the value is an array, which none of the allowed forms accepts; null, an integer or a string is expected.", violation.Message);
    }

    [TestMethod]
    public void OneOf_RequiresExactlyOneMatch()
    {
        const string Schema = """{"oneOf":[{"type":"integer"},{"type":"number","minimum":0}]}""";

        Assert.IsTrue(Validate(Schema, "-1").IsValid, "-1 is an integer and below the minimum of the second alternative.");
        Assert.IsTrue(Validate(Schema, "0.5").IsValid);
        JsonSchemaViolation both = Single(Schema, "3");
        Assert.AreEqual(Form, both.Code);
        Assert.AreEqual("oneOf", both.Keyword);
        Assert.AreEqual("The value at the root of the value matches 2 of the 2 alternatives; it must match exactly one.", both.Message);
        Assert.AreEqual("minimum", Single(Schema, "-0.5").Keyword, "No alternative matches; the alternative that accepts a fraction reports.");
    }

    [TestMethod]
    public void OneOf_ByDiscriminator_ChecksOnlyTheNamedAlternative()
    {
        string schema = OperationSchema;

        JsonSchemaViolation[] violations = Validate(schema, """{"op":"resize","width":-4,"name":"toolong"}""").Violations.ToArray();

        Assert.AreEqual(
            "PSA3806 minimum /width|PSA3806 maxLength /name",
            string.Join("|", violations.Select(static v => v.Code + " " + v.Keyword + " " + v.InstancePointer)));
        Assert.AreEqual("/$defs/operation-resize/properties/width/minimum", violations[0].SchemaPointer);
        Assert.IsTrue(Validate(schema, """{"op":"rename","title":"x"}""").IsValid);
    }

    [TestMethod]
    public void OneOf_ByDiscriminator_UnknownTagSuggestsTheClosestKinds()
    {
        JsonSchemaViolation violation = Single(OperationSchema, """{"op":"resise","width":1}""");

        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("oneOf", violation.Keyword);
        Assert.AreEqual("/op", violation.InstancePointer);
        AssertSequence(violation.Expected, "resize", "rename");
        Assert.AreEqual("resise", violation.Found);
        Assert.AreEqual("The 'op' at /op is 'resise', which names no known kind. The closest known kinds are 'resize' and 'rename'.", violation.Message);
    }

    [TestMethod]
    public void OneOf_ByDiscriminator_MissingOrMistypedTag()
    {
        JsonSchemaViolation missing = Single(OperationSchema, """{"width":1}""");
        Assert.AreEqual("/op", missing.InstancePointer);
        Assert.AreEqual("oneOf", missing.Keyword);
        Assert.AreEqual("The object at the root of the value lacks the required member 'op'.", missing.Message);

        JsonSchemaViolation mistyped = Single(OperationSchema, """{"op":7}""");
        Assert.AreEqual("/op", mistyped.InstancePointer);
        Assert.AreEqual("The value at /op is a number; a string is expected.", mistyped.Message);

        JsonSchemaViolation notObject = Single(OperationSchema, "[]");
        Assert.AreEqual(string.Empty, notObject.InstancePointer);
        Assert.AreEqual("The value at the root of the value is an array; an object with a 'op' member is expected.", notObject.Message);
    }

    [TestMethod]
    public void AnyOf_ByDiscriminator_WorksForPolymorphicShapes()
    {
        const string Schema = """
            {
              "type": "object",
              "properties": { "shape": { "anyOf": [
                { "type": "object", "required": ["kind"], "properties": { "kind": { "const": "circle" }, "radius": { "type": "number", "minimum": 0 } } },
                { "type": "object", "required": ["kind"], "properties": { "kind": { "const": "square" }, "side": { "type": "number" } } }
              ] } }
            }
            """;

        Assert.IsTrue(Validate(Schema, """{"shape":{"kind":"circle","radius":2}}""").IsValid);
        JsonSchemaViolation violation = Single(Schema, """{"shape":{"kind":"circle","radius":-2}}""");
        Assert.AreEqual("/shape/radius", violation.InstancePointer);
        Assert.AreEqual("/properties/shape/anyOf/0/properties/radius/minimum", violation.SchemaPointer);
        Assert.AreEqual("/shape/kind", Single(Schema, """{"shape":{"kind":"triangle"}}""").InstancePointer);
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void Limits_DeepValue_StopsWithOneViolationAtTheLimit()
    {
        var limits = new JsonSchemaLimits { MaxDepth = 8 };
        var validator = JsonSchemaValidator.Create(Parse("""{"type":"object","properties":{"next":{"$ref":"#"}}}"""), limits);
        string deep = string.Concat(Enumerable.Repeat("{\"next\":", 40)) + "{}" + new string('}', 40);

        JsonSchemaValidationResult result = validator.Validate(Encoding.UTF8.GetBytes(deep));

        JsonSchemaViolation violation = result.Violations.Single();
        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("json", violation.Keyword, "The text is deeper than MaxDepth, so it does not parse.");
        JsonSchemaValidationResult viaElement = validator.Validate(Parse(string.Concat(Enumerable.Repeat("{\"next\":", 7)) + "{}" + new string('}', 7)));
        JsonSchemaViolation fromSchema = viaElement.Violations.Single();
        Assert.AreEqual("limits", fromSchema.Keyword);
        Assert.AreEqual(Form, fromSchema.Code);
        Assert.IsFalse(viaElement.IsValid);
    }

    [TestMethod]
    public void Limits_ReferenceCycleWithoutAValue_IsBoundedNotAStackOverflow()
    {
        var validator = JsonSchemaValidator.Create(Parse("""{"$ref":"#/$defs/a","$defs":{"a":{"$ref":"#/$defs/b"},"b":{"$ref":"#/$defs/a"}}}"""));

        JsonSchemaValidationResult result = validator.Validate(Parse("1"));

        Assert.AreEqual("limits", result.Violations.Single().Keyword);
    }

    [TestMethod]
    public void Limits_StepBudget_StopsALargeValue()
    {
        var limits = new JsonSchemaLimits { MaxSteps = 50 };
        var validator = JsonSchemaValidator.Create(Parse("""{"type":"array","items":{"type":"integer"}}"""), limits);

        JsonSchemaValidationResult result = validator.Validate(Parse("[" + string.Join(",", Enumerable.Range(0, 500)) + "]"));

        JsonSchemaViolation violation = result.Violations.Single();
        Assert.AreEqual("limits", violation.Keyword);
        Assert.Contains("more than 50 schema applications", violation.Message);
    }

    [TestMethod]
    public void Limits_MaxViolations_CapsTheListAndSaysThereAreMore()
    {
        var limits = new JsonSchemaLimits { MaxViolations = 3 };
        var validator = JsonSchemaValidator.Create(Parse("""{"type":"array","items":{"type":"string"}}"""), limits);

        JsonSchemaValidationResult result = validator.Validate(Parse("[1,2,3,4,5]"));

        Assert.HasCount(3, result.Violations);
        Assert.IsTrue(result.HasMoreViolations);
        Assert.AreEqual("/0,/1,/2", string.Join(",", result.Violations.Select(static v => v.InstancePointer)));
        Assert.IsFalse(Validate("""{"type":"array","items":{"type":"string"}}""", """["a"]""").HasMoreViolations);
    }

    [TestMethod]
    public void Limits_RejectValuesOutsideTheirRange()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonSchemaLimits { MaxDepth = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonSchemaLimits { MaxDepth = 1001 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonSchemaLimits { MaxViolations = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonSchemaLimits { MaxSteps = 0 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonSchemaLimits { PatternTimeout = TimeSpan.Zero });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new JsonSchemaLimits { PatternTimeout = TimeSpan.FromSeconds(11) });
        Assert.AreEqual(256, JsonSchemaLimits.Default.MaxDepth);
        Assert.AreEqual(100, JsonSchemaLimits.Default.MaxViolations);
        Assert.AreEqual(10_000_000L, JsonSchemaLimits.Default.MaxSteps);
        Assert.AreEqual(TimeSpan.FromMilliseconds(200), JsonSchemaLimits.Default.PatternTimeout);
    }

    // ------------------------------------------------------------------ schemas that are refused

    [TestMethod]
    [DataRow("""{"allOf":[{}]}""", "allOf")]
    [DataRow("""{"not":{}}""", "not")]
    [DataRow("""{"if":{},"then":{}}""", "if")]
    [DataRow("""{"patternProperties":{"^a":{}}}""", "patternProperties")]
    [DataRow("""{"prefixItems":[{}]}""", "prefixItems")]
    [DataRow("""{"contains":{}}""", "contains")]
    [DataRow("""{"dependentRequired":{"a":["b"]}}""", "dependentRequired")]
    [DataRow("""{"propertyNames":{}}""", "propertyNames")]
    [DataRow("""{"unevaluatedProperties":false}""", "unevaluatedProperties")]
    [DataRow("""{"$dynamicRef":"#x"}""", "$dynamicRef")]
    public void Create_UnsupportedKeyword_IsRefusedWithItsLocation(string schema, string keyword)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => JsonSchemaValidator.Create(Parse(schema)));

        Assert.Contains("The schema at /" + keyword + " uses the keyword '" + keyword + "'", exception.Message);
    }

    [TestMethod]
    public void Create_UnsupportedKeywordDeepInside_NamesItsLocationAndIsFoundWhenNothingRefersToIt()
    {
        ArgumentException nested = Assert.ThrowsExactly<ArgumentException>(
            () => JsonSchemaValidator.Create(Parse("""{"properties":{"a":{"items":{"allOf":[]}}}}""")));
        ArgumentException unused = Assert.ThrowsExactly<ArgumentException>(
            () => JsonSchemaValidator.Create(Parse("""{"type":"object","$defs":{"never":{"not":{}}}}""")));

        Assert.StartsWith("The schema at /properties/a/items/allOf uses the keyword 'allOf'", nested.Message, StringComparison.Ordinal);
        Assert.StartsWith("The schema at /$defs/never/not uses the keyword 'not'", unused.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("""{"$ref":"https://example.com/schema.json"}""", "only references to the same document")]
    [DataRow("""{"$ref":"#/$defs/missing"}""", "does not exist in the document")]
    [DataRow("""{"$ref":"#anchor"}""", "a fragment is a JSON Pointer")]
    [DataRow("""{"type":"text"}""", "is not one of null, boolean")]
    [DataRow("""{"type":3}""", "must be a type name")]
    [DataRow("""{"minimum":"1"}""", "must be a number")]
    [DataRow("""{"minLength":-1}""", "must be a non-negative integer")]
    [DataRow("""{"multipleOf":0}""", "must be greater than 0")]
    [DataRow("""{"required":"a"}""", "must be an array of strings")]
    [DataRow("""{"properties":[]}""", "must be an object of schemas")]
    [DataRow("""{"anyOf":[]}""", "must be a non-empty array of schemas")]
    [DataRow("""{"pattern":"("}""", "not a regular expression that the validator supports")]
    [DataRow("""{"items":1}""", "a schema is an object or a boolean")]
    [DataRow("""{"uniqueItems":"yes"}""", "must be a boolean")]
    public void Create_InvalidSchema_IsRefusedWithAReason(string schema, string reason)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => JsonSchemaValidator.Create(Parse(schema)));

        Assert.Contains(reason, exception.Message);
    }

    [TestMethod]
    public void Create_UnknownKeywordsAndAnnotations_AreIgnored()
    {
        var validator = JsonSchemaValidator.Create(
            Parse("""{"$schema":"https://json-schema.org/draft/2020-12/schema","$id":"https://example.com/x","$comment":"c","title":"t","description":"d","default":1,"examples":[1],"deprecated":true,"x-vendor":{"allOf":1},"type":"integer"}"""));

        Assert.IsTrue(validator.Validate(Parse("1")).IsValid);
        Assert.IsFalse(validator.Validate(Parse("\"1\"")).IsValid);
    }

    [TestMethod]
    public void Create_CopiesTheSchemaSoItsDocumentMayBeDisposed()
    {
        JsonSchemaValidator validator;
        using (var document = JsonDocument.Parse("""{"type":"object","properties":{"a":{"enum":[1,2]}}}"""))
        {
            validator = JsonSchemaValidator.Create(document.RootElement);
        }

        Assert.IsTrue(validator.Validate(Parse("""{"a":2}""")).IsValid);
        Assert.IsFalse(validator.Validate(Parse("""{"a":3}""")).IsValid);
    }

    [TestMethod]
    public void Create_AndValidate_RejectUndefinedElements()
    {
        Assert.ThrowsExactly<ArgumentException>(() => JsonSchemaValidator.Create(default));
        Assert.ThrowsExactly<ArgumentException>(() => JsonSchemaValidator.Create(Parse("true")).Validate(default(JsonElement)));
    }

    [TestMethod]
    public void SupportedKeywords_ListsTheSubsetTheGeneratorEmits()
    {
        AssertSequence(
            JsonSchemaValidator.SupportedKeywords,
            "type", "enum", "const", "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "multipleOf", "minLength", "maxLength", "pattern",
            "items", "minItems", "maxItems", "uniqueItems", "required", "properties", "additionalProperties", "minProperties", "maxProperties",
            "anyOf", "oneOf", "$ref");
    }

    [TestMethod]
    public void SupportedKeywords_CoverEveryValueKeywordASchemaConstraintMayCarry()
    {
        // The keywords of SchemaConstraint that restrict a value; title, description, default, examples and format only annotate.
        foreach (string keyword in (string[])["type", "enum", "const", "minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "multipleOf", "minLength", "maxLength", "pattern", "minItems", "maxItems", "uniqueItems", "minProperties", "maxProperties", "required"])
        {
            Assert.IsTrue(JsonSchemaValidator.SupportedKeywords.Contains(keyword), keyword);
        }
    }

    // ------------------------------------------------------------------ text input

    [TestMethod]
    public void Validate_Bytes_ParsesAndChecks()
    {
        var validator = JsonSchemaValidator.Create(Parse("""{"type":"object","required":["a"],"properties":{"a":{"type":"integer"}}}"""));

        Assert.IsTrue(validator.Validate(Encoding.UTF8.GetBytes("""{"a":1}""")).IsValid);
        Assert.IsTrue(validator.Validate((byte[])[0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("""{"a":1}""")]).IsValid, "A byte order mark is skipped.");
        JsonSchemaViolation violation = validator.Validate(Encoding.UTF8.GetBytes("""{"a":"x"}""")).Violations.Single();
        Assert.AreEqual("/a", violation.InstancePointer);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{")]
    [DataRow("{\"a\":1,}")]
    [DataRow("{\"a\":1,\"a\":2}")]
    [DataRow("// comment\n{}")]
    public void Validate_Bytes_MalformedText_IsOneJsonViolation(string text)
    {
        var validator = JsonSchemaValidator.Create(Parse("true"));

        JsonSchemaViolation violation = validator.Validate(Encoding.UTF8.GetBytes(text)).Violations.Single();

        Assert.AreEqual(Form, violation.Code);
        Assert.AreEqual("json", violation.Keyword);
        Assert.AreEqual(string.Empty, violation.InstancePointer);
        Assert.Contains("The text is not valid JSON", violation.Message);
    }

    // ------------------------------------------------------------------ the embedded schemas

    [TestMethod]
    public void EmbeddedSchemas_AreAllInTheSupportedSubset()
    {
        foreach (string name in AgentSchemas.Names)
        {
            Assert.IsTrue(AgentSchemas.TryGetText(name, out string? text), name);
            using var document = JsonDocument.Parse(text);

            _ = JsonSchemaValidator.Create(document.RootElement);
        }
    }

    [TestMethod]
    public void EmbeddedDeckViewSchema_AcceptsAViewAndLocatesItsErrors()
    {
        JsonSchemaValidator validator = EmbeddedValidator("deck-view");

        Assert.IsTrue(validator.Validate(Parse("""{"detail":"outline","layout":"available","deck":{"ref":"deck","slides":[{"ref":"slide:256","title":"Q3","hidden":false,"shapes":[1,2.5,null,{"x":[]}]}]},"version":3,"etag":"abc"}""")).IsValid);

        JsonSchemaViolation[] violations = validator.Validate(Parse("""{"detail":"brief","layout":"available","deck":{"ref":""},"version":-1,"etag":""}""")).Violations.ToArray();

        Assert.AreEqual(
            "PSA3805 enum /detail|PSA3806 minLength /deck/ref|PSA3806 minimum /version|PSA3806 minLength /etag",
            string.Join("|", violations.Select(static v => v.Code + " " + v.Keyword + " " + v.InstancePointer)));
        JsonSchemaViolation[] missing = validator.Validate(Parse("""{"detail":"full","layout":"available","deck":{"slides":[]},"version":1}""")).Violations.ToArray();
        Assert.AreEqual("/deck/ref|/etag", string.Join("|", missing.Select(static v => v.InstancePointer)));
    }

    [TestMethod]
    public void EmbeddedPresentationTextSchema_ChecksItemsOfTheArray()
    {
        JsonSchemaValidator validator = EmbeddedValidator("presentation-text");
        string hash = new('a', 64);
        string slide = "{\"index\":0,\"number\":1,\"slideId\":256,\"hidden\":false,\"text\":\"t\",\"masterText\":\"\",\"layoutText\":\"\",\"notesText\":\"\",\"commentsText\":\"\",\"contentHash\":\"" + hash + "\"}";

        Assert.IsTrue(validator.Validate(Parse("[" + slide + "]")).IsValid);
        JsonSchemaViolation[] violations = validator.Validate(Parse("[" + slide + "," + slide.Replace("\"index\":0", "\"index\":-2").Replace(hash, "XYZ") + "]")).Violations.ToArray();

        Assert.AreEqual("PSA3806 /1/index|PSA3805 /1/contentHash", string.Join("|", violations.Select(static v => v.Code + " " + v.InstancePointer)));
    }

    // ------------------------------------------------------------------ helpers

    private static string OperationSchema { get; } = """
        {
          "oneOf": [
            { "$ref": "#/$defs/operation-resize" },
            { "$ref": "#/$defs/operation-rename" }
          ],
          "$defs": {
            "operation-resize": {
              "type": "object", "additionalProperties": false, "required": ["op"],
              "properties": {
                "op": { "type": "string", "const": "resize" },
                "width": { "type": "integer", "minimum": 0 },
                "name": { "type": "string", "maxLength": 5 }
              }
            },
            "operation-rename": {
              "type": "object", "additionalProperties": false, "required": ["op", "title"],
              "properties": {
                "op": { "type": "string", "const": "rename" },
                "title": { "type": "string" }
              }
            }
          }
        }
        """;

    private static void AssertSequence(IReadOnlyList<string> actual, params ReadOnlySpan<string> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), actual.ToArray());
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static JsonSchemaValidationResult Validate(string schema, string instance)
    {
        return JsonSchemaValidator.Create(Parse(schema)).Validate(Parse(instance));
    }

    private static JsonSchemaViolation Single(string schema, string instance)
    {
        JsonSchemaValidationResult result = Validate(schema, instance);
        Assert.HasCount(1, result.Violations, string.Join("\n", result.Violations));
        return result.Violations[0];
    }

    private static string Describe(JsonSchemaViolation violation)
    {
        return violation.Code + " " + violation.Keyword + " " + violation.InstancePointer;
    }

    private static JsonSchemaValidator EmbeddedValidator(string name)
    {
        Assert.IsTrue(AgentSchemas.TryGetText(name, out string? text), name);
        return JsonSchemaValidator.Create(Parse(text));
    }
}
