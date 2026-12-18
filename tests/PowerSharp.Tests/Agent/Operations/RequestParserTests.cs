// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The request envelope and its strict reading (T38.03.03, FR-AIX-133, FR-AIX-134, FR-AIX-138): the envelope maps one to one to
/// <see cref="ApplyOptions"/>, the limits are checked before any operation is read (<c>PSA3808</c>), and unknown, duplicate, missing and
/// mistyped members give <c>PSA3805</c> with the JSON Pointer of the offending location. Every pointer below is written by hand from the
/// request text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-133")]
[Requirement("FR-AIX-134")]
[Requirement("FR-AIX-138")]
[Requirement("FR-AIX-132")]
public sealed class RequestParserTests
{
    private const string ValidBounds = """{"op":"setBounds","target":"slide:257/shape:4","bounds":{"x":0,"y":10,"width":200,"height":100}}""";

    private static readonly OperationRegistry s_registry = new OperationRegistryBuilder().Add(new FakeTextModule()).Add(new RequestTestModule()).Build();

    // ------------------------------------------------------------------ the envelope (FR-AIX-133)

    [TestMethod]
    public void Read_FullEnvelope_MapsEveryMemberToApplyOptions()
    {
        RequestReadResult result = Read("""
            {
              "ifMatchVersion": 42, "atomic": false, "dryRun": true, "returnDiff": false, "lint": false,
              "ops": [ { "op": "setTitle", "title": "Q3", "id": "1" }, { "as": "r", "op": "readDeck" } ]
            }
            """);

        Assert.IsTrue(result.Succeeded, Describe(result));
        Assert.AreEqual(new ApplyOptions(Atomic: false, DryRun: true, IfMatchVersion: 42, ReturnDiff: false, Lint: false), result.Request.Options);
        CollectionAssert.AreEqual(
            new DeckOperation[] { new SetTitleOperation { Title = "Q3", Id = "1" }, new ReadDeckOperation { As = "r" } },
            result.Request.Operations.ToArray());
        Assert.IsEmpty(result.Errors);
        Assert.IsFalse(result.HasMoreErrors);
    }

    [TestMethod]
    public void Read_OnlyOps_KeepsTheDefaultsOfApplyOptions()
    {
        RequestReadResult result = Read("""{"ops":[]}""");

        Assert.IsTrue(result.Succeeded);
        Assert.AreEqual(new ApplyOptions(Atomic: true, DryRun: false, IfMatchVersion: null, ReturnDiff: true, Lint: true), result.Request.Options);
        Assert.AreSame(ApplyOptions.Default, result.Request.Options);
        Assert.IsEmpty(result.Request.Operations);
    }

    [TestMethod]
    public void Read_NullIfMatchVersion_IsNoGuard()
    {
        RequestReadResult result = Read("""{"ifMatchVersion":null,"atomic":true,"ops":[]}""");

        Assert.IsTrue(result.Succeeded);
        Assert.IsNull(result.Request.Options.IfMatchVersion);
    }

    [TestMethod]
    public void Read_ComplexOperation_ReadsNestedValues()
    {
        RequestReadResult result = Read(
            """{"ops":[{"op":"setBounds","target":"slide:257/shape:4","bounds":{"x":1,"y":2,"width":3,"height":4},"note":null,"label":"L","steps":[5,6],"weights":{"a":0.5},"shape":{"kind":"circle","radius":2.5},"count":7}]}""");

        Assert.IsTrue(result.Succeeded, Describe(result));
        var operation = (SetBoundsOperation)result.Request.Operations[0];
        Assert.AreEqual(ElementRef.Parse("slide:257/shape:4"), operation.Target);
        Assert.AreEqual(new TestBounds(1, 2, 3, 4), operation.Bounds);
        Assert.IsNull(operation.Note);
        Assert.AreEqual("L", operation.Label);
        Assert.AreEqual("5,6", string.Join(",", operation.Steps));
        Assert.AreEqual(0.5, operation.Weights["a"]);
        Assert.AreEqual(new TestCircle { Radius = 2.5 }, operation.Shape);
        Assert.AreEqual(7, operation.Count);
    }

    [TestMethod]
    public void Read_ByteAndTextForms_GiveTheSameRequest()
    {
        string json = "{\"ops\":[" + ValidBounds + "]}";

        RequestReadResult text = RequestReader.Read(json, s_registry);
        RequestReadResult bytes = RequestReader.Read(Encoding.UTF8.GetBytes(json), s_registry);
        RequestReadResult withBom = RequestReader.Read((byte[])[0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)], s_registry, RequestLimits.Default);

        Assert.IsTrue(text.Succeeded && bytes.Succeeded && withBom.Succeeded, Describe(withBom));
        Assert.AreEqual(text.Request.Operations[0], bytes.Request.Operations[0]);
        Assert.AreEqual(text.Request.Operations[0], withBom.Request.Operations[0]);
    }

    [TestMethod]
    public void Read_EnvelopeErrors_PointAtTheMember()
    {
        RequestReadResult result = Read("""{"dryrun":true,"atomic":"yes","lint":false,"lint":true,"ifMatchVersion":"7","ops":[]}""");

        Assert.IsNull(result.Request);
        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.UnknownMember, "/dryrun", null),
            ("PSA3805", RequestErrorKind.WrongType, "/atomic", null),
            ("PSA3805", RequestErrorKind.DuplicateMember, "/lint", null),
            ("PSA3805", RequestErrorKind.WrongType, "/ifMatchVersion", null));
        Assert.AreEqual("dryRun", result.Errors[0].Expected[0]);
        Assert.AreEqual("dryrun", result.Errors[0].Found);
        Assert.AreEqual("boolean", result.Errors[1].Expected.Single());
        Assert.AreEqual("string", result.Errors[1].Found);
        Assert.AreEqual("The value at /atomic is a string; a boolean is expected.", result.Errors[1].Message);
        Assert.AreEqual("integer", result.Errors[3].Expected.Single());
    }

    [TestMethod]
    public void Read_MissingOrMistypedOps_AreSchemaViolations()
    {
        AssertErrors(Read("""{"atomic":true}"""), ("PSA3805", RequestErrorKind.MissingMember, "/ops", null));
        AssertErrors(Read("""{"ops":{}}"""), ("PSA3805", RequestErrorKind.WrongType, "/ops", null));
        AssertErrors(Read("""[]"""), ("PSA3805", RequestErrorKind.WrongType, string.Empty, null));
        AssertErrors(Read("""{"ifMatchVersion":1.5,"ops":[]}"""), ("PSA3805", RequestErrorKind.InvalidValue, "/ifMatchVersion", null));
        Assert.AreEqual("The request lacks the required member 'ops'.", Read("{}").Errors.Single().Message);
        Assert.AreEqual("The value at the root of the request is an array; an object is expected.", Read("[]").Errors.Single().Message);
    }

    // ------------------------------------------------------------------ operations: op (FR-AIX-132)

    [TestMethod]
    public void Read_UnknownOp_IsPsa3807WithTheClosestNames()
    {
        RequestReadResult result = Read("""{"ops":[{"op":"setTitle","title":"a"},{"op":"setTitel","title":"b"}]}""");

        RequestError error = result.Errors.Single();
        Assert.AreEqual("PSA3807", error.Code);
        Assert.AreEqual(RequestErrorKind.UnknownOperation, error.Kind);
        Assert.AreEqual("/ops/1/op", error.JsonPointer);
        Assert.AreEqual(1, error.OperationIndex);
        Assert.AreEqual("setTitel", error.Found);
        Assert.AreEqual("setTitle", error.Expected[0]);
        Assert.HasCount(3, error.Expected);
        Assert.AreEqual(s_registry.GetUnknownOperationError("setTitel").Message, error.Message);
        Assert.AreEqual("PSA3807: " + error.Message, error.ToString());
    }

    [TestMethod]
    public void Read_MissingMistypedOrDuplicateOp_ArePsa3805()
    {
        RequestReadResult result = Read("""{"ops":[{"title":"a"},{"op":7},{"op":"readDeck","op":"readDeck"},"setTitle"]}""");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.MissingMember, "/ops/0/op", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/1/op", 1),
            ("PSA3805", RequestErrorKind.DuplicateMember, "/ops/2/op", 2),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/3", 3));
        Assert.AreEqual("op", result.Errors[0].Expected.Single());
        Assert.IsNull(result.Errors[0].Found);
        Assert.AreEqual("The operation at /ops/0 lacks the required member 'op'.", result.Errors[0].Message);
        Assert.AreEqual("number", result.Errors[1].Found);
    }

    // ------------------------------------------------------------------ operations: members (FR-AIX-134)

    [TestMethod]
    public void Read_UnknownMember_PointsAtItAndSuggestsTheClosestNames()
    {
        RequestReadResult result = Read("""{"ops":[{"op":"setTitle","titel":"x"}]}""");

        RequestError error = result.Errors.Single();
        Assert.AreEqual(RequestErrorKind.UnknownMember, error.Kind);
        Assert.AreEqual("/ops/0/titel", error.JsonPointer);
        Assert.AreEqual(0, error.OperationIndex);
        Assert.AreEqual("titel", error.Found);
        Assert.AreEqual("title", error.Expected[0]);
        Assert.StartsWith("The operation 'setTitle' at /ops/0 has no member 'titel'. The closest known members are 'title', ", error.Message);
    }

    [TestMethod]
    public void Read_NestedErrors_HaveNestedPointers()
    {
        RequestReadResult result = Read(
            """{"ops":[{"op":"readDeck"},{"op":"setBounds","target":"slide:257/shape:4","bounds":{"x":0,"y":0,"width":"wide","depth":3}}]}""");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.WrongType, "/ops/1/bounds/width", 1),
            ("PSA3805", RequestErrorKind.UnknownMember, "/ops/1/bounds/depth", 1),
            ("PSA3805", RequestErrorKind.MissingMember, "/ops/1/bounds/height", 1));
        Assert.AreEqual("integer", result.Errors[0].Expected.Single());
        Assert.AreEqual("string", result.Errors[0].Found);
        Assert.AreEqual("The value at /ops/1/bounds/width is a string; an integer is expected.", result.Errors[0].Message);
        Assert.AreEqual("The object at /ops/1/bounds lacks the required member 'height'.", result.Errors[2].Message);
    }

    [TestMethod]
    public void Read_MissingRequiredMembers_AreListedInContractOrder()
    {
        // target and bounds are C# required members; text is a constructor parameter without a default.
        RequestReadResult result = Read("""{"ops":[{"op":"setBounds"},{"op":"addNote"}]}""");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.MissingMember, "/ops/0/target", 0),
            ("PSA3805", RequestErrorKind.MissingMember, "/ops/0/bounds", 0),
            ("PSA3805", RequestErrorKind.MissingMember, "/ops/1/text", 1));
    }

    [TestMethod]
    public void Read_Null_IsAcceptedOnlyWhereTheAnnotationsAllowIt()
    {
        RequestReadResult result = Read(
            "{\"ops\":[" + ValidBounds[..^1] + ",\"note\":null,\"label\":null,\"count\":null},{\"op\":\"addNote\",\"text\":null}]}");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/label", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/count", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/1/text", 1));
        Assert.AreEqual("null", result.Errors[0].Found);
        Assert.AreEqual("string", result.Errors[0].Expected.Single());
        Assert.AreEqual("integer", result.Errors[1].Expected.Single());
    }

    [TestMethod]
    public void Read_CollectionItemsAndDictionaryValues_HaveIndexAndKeyPointers()
    {
        RequestReadResult result = Read(
            "{\"ops\":[" + ValidBounds[..^1] + ",\"steps\":[1,\"two\",3,null],\"weights\":{\"a\":1,\"b/c\":true,\"a\":2}}]}");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/steps/1", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/steps/3", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/weights/b~1c", 0),
            ("PSA3805", RequestErrorKind.DuplicateMember, "/ops/0/weights/a", 0));
        Assert.AreEqual("number", result.Errors[2].Expected.Single());
        Assert.AreEqual("boolean", result.Errors[2].Found);
    }

    [TestMethod]
    public void Read_ContainerOfTheWrongKind_IsWrongType()
    {
        RequestReadResult result = Read(
            "{\"ops\":[{\"op\":\"setBounds\",\"target\":\"slide:257/shape:4\",\"bounds\":[0,0,1,1],\"steps\":{},\"weights\":[]}]}");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/bounds", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/steps", 0),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/0/weights", 0));
        Assert.AreEqual("object,array,object", string.Join(",", result.Errors.Select(static e => e.Expected.Single())));
        Assert.AreEqual("array,object,array", string.Join(",", result.Errors.Select(static e => e.Found)));
    }

    [TestMethod]
    public void Read_ValueThatItsConverterRejects_IsInvalidValue()
    {
        RequestReadResult result = Read("""{"ops":[{"op":"setBounds","target":"slide:abc","bounds":{"x":0,"y":0,"width":1,"height":1},"count":1.5}]}""");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.InvalidValue, "/ops/0/target", 0),
            ("PSA3805", RequestErrorKind.InvalidValue, "/ops/0/count", 0));
        Assert.AreEqual("ElementRef", result.Errors[0].Expected.Single());
        Assert.AreEqual("The string at /ops/0/target is not a valid ElementRef.", result.Errors[0].Message);
        Assert.AreEqual("integer", result.Errors[1].Expected.Single());
    }

    [TestMethod]
    public void Read_PolymorphicMember_IsWalkedAsTheNamedKind()
    {
        RequestReadResult result = Read(
            "{\"ops\":["
                + ValidBounds[..^1] + ",\"shape\":{\"kind\":\"circel\"}},"
                + ValidBounds[..^1] + ",\"shape\":{\"radius\":1}},"
                + ValidBounds[..^1] + ",\"shape\":{\"kind\":\"circle\",\"side\":1}},"
                + ValidBounds[..^1] + ",\"shape\":{\"side\":\"s\",\"kind\":\"square\"}}]}");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.InvalidValue, "/ops/0/shape/kind", 0),
            ("PSA3805", RequestErrorKind.MissingMember, "/ops/1/shape/kind", 1),
            ("PSA3805", RequestErrorKind.UnknownMember, "/ops/2/shape/side", 2),
            ("PSA3805", RequestErrorKind.WrongType, "/ops/3/shape/side", 3));
        Assert.AreEqual("circle,square", string.Join(",", result.Errors[0].Expected));
        Assert.AreEqual("circel", result.Errors[0].Found);
        Assert.AreEqual("radius", result.Errors[2].Expected.Single());
    }

    [TestMethod]
    public void Read_MemberNamesAreCaseSensitiveAndEscapedInPointers()
    {
        RequestReadResult result = Read("""{"ops":[{"op":"setTitle","Title":"x","a/b~c":1}]}""");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.UnknownMember, "/ops/0/Title", 0),
            ("PSA3805", RequestErrorKind.UnknownMember, "/ops/0/a~1b~0c", 0));
        Assert.AreEqual("title", result.Errors[0].Expected[0]);
        Assert.AreEqual("a/b~c", result.Errors[1].Found);
    }

    [TestMethod]
    public void Read_ErrorsOfSeveralOperations_ComeInDocumentOrder()
    {
        RequestReadResult result = Read("""{"ops":[{"op":"setTitle","x":1},{"op":"readDeck"},{"op":"nope"},{"op":"readDeck","y":2}],"lint":"no"}""");

        AssertErrors(
            result,
            ("PSA3805", RequestErrorKind.UnknownMember, "/ops/0/x", 0),
            ("PSA3807", RequestErrorKind.UnknownOperation, "/ops/2/op", 2),
            ("PSA3805", RequestErrorKind.UnknownMember, "/ops/3/y", 3),
            ("PSA3805", RequestErrorKind.WrongType, "/lint", null));
    }

    [TestMethod]
    public void Read_ManyErrors_StopsAtMaxErrors()
    {
        var json = new StringBuilder("""{"ops":[{"op":"setTitle" """);
        for (int i = 0; i < 150; i++)
        {
            _ = json.Append(",\"m").Append(i).Append("\":0");
        }

        RequestReadResult result = Read(json.Append("}]}").ToString());

        Assert.HasCount(RequestReader.MaxErrors, result.Errors);
        Assert.AreEqual(100, RequestReader.MaxErrors);
        Assert.IsTrue(result.HasMoreErrors);
        Assert.AreEqual("/ops/0/m99", result.Errors[^1].JsonPointer);
    }

    [TestMethod]
    public void Read_SanitizesRequestTextInMessages()
    {
        RequestReadResult result = Read("{\"ops\":[{\"op\":\"setTitle\",\"x\\n\\u202Ey\":1}]}");

        RequestError error = result.Errors.Single();
        Assert.AreEqual("x\n\u202Ey", error.Found);
        Assert.AreEqual("/ops/0/x\n\u202Ey", error.JsonPointer);
        Assert.Contains("'x\\u000A\\u202Ey'", error.Message);
        Assert.DoesNotContain("\n", error.Message);
    }

    // ------------------------------------------------------------------ limits (FR-AIX-138)

    [TestMethod]
    public void Read_MoreBytesThanTheLimit_IsPsa3808BeforeParsing()
    {
        string json = "{\"ops\":[" + ValidBounds + "]}";
        int bytes = Encoding.UTF8.GetByteCount(json);

        RequestReadResult atLimit = RequestReader.Read(json, s_registry, new RequestLimits { MaxRequestBytes = bytes });
        RequestReadResult over = RequestReader.Read(json, s_registry, new RequestLimits { MaxRequestBytes = bytes - 1 });
        RequestReadResult garbage = RequestReader.Read(new byte[11], s_registry, new RequestLimits { MaxRequestBytes = 10 });

        Assert.IsTrue(atLimit.Succeeded);
        RequestError error = over.Errors.Single();
        Assert.AreEqual("PSA3808", error.Code);
        Assert.AreEqual(RequestErrorKind.RequestTooLarge, error.Kind);
        Assert.AreEqual(string.Empty, error.JsonPointer);
        Assert.IsNull(error.OperationIndex);
        Assert.AreEqual((bytes - 1).ToString(System.Globalization.CultureInfo.InvariantCulture), error.Expected.Single());
        Assert.AreEqual(bytes.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Found);
        Assert.AreEqual(RequestErrorKind.RequestTooLarge, garbage.Errors.Single().Kind);
    }

    [TestMethod]
    public void Read_TextSize_IsCountedInUtf8()
    {
        // "é" is one UTF-16 code unit and two UTF-8 bytes; "😀" is two code units and four bytes.
        string json = """{"ops":[{"op":"setTitle","title":"é😀"}]}""";
        int bytes = json.Length - 3 + 2 + 4;
        Assert.AreEqual(bytes, Encoding.UTF8.GetByteCount(json));

        Assert.IsTrue(RequestReader.Read(json, s_registry, new RequestLimits { MaxRequestBytes = bytes }).Succeeded);
        RequestError error = RequestReader.Read(json, s_registry, new RequestLimits { MaxRequestBytes = bytes - 1 }).Errors.Single();
        Assert.AreEqual(RequestErrorKind.RequestTooLarge, error.Kind);
        Assert.AreEqual(bytes.ToString(System.Globalization.CultureInfo.InvariantCulture), error.Found);

        // A surrogate pair split across the 1 Mi-code-unit chunks of the count is still four bytes.
        string spanning = new string(' ', (1 << 20) - 1) + "😀";
        RequestError large = RequestReader.Read(spanning, s_registry, new RequestLimits { MaxRequestBytes = 10 }).Errors.Single();
        Assert.AreEqual(((1 << 20) - 1 + 4).ToString(System.Globalization.CultureInfo.InvariantCulture), large.Found);
        Assert.AreEqual("The request has 1048579 bytes; MaxRequestBytes allows 10. Split the batch into smaller requests.", large.Message);
    }

    [TestMethod]
    public void Read_MoreOperationsThanTheLimit_IsPsa3808BeforeAnyOperationIsRead()
    {
        // The operations are all invalid: the count is checked first, so none of their errors is reported.
        const string Json = """{"ops":[{"op":"nope"},{"bad":1},7],"atomic":"x"}""";
        var limits = new RequestLimits { MaxOperations = 2 };

        RequestError error = RequestReader.Read(Json, s_registry, limits).Errors.Single();

        Assert.AreEqual("PSA3808", error.Code);
        Assert.AreEqual(RequestErrorKind.TooManyOperations, error.Kind);
        Assert.AreEqual("/ops", error.JsonPointer);
        Assert.AreEqual("2", error.Expected.Single());
        Assert.AreEqual("3", error.Found);
        Assert.AreEqual("The request has 3 operations; MaxOperations allows 2. Split the batch into smaller requests.", error.Message);
        Assert.IsTrue(RequestReader.Read("""{"ops":[{"op":"readDeck"},{"op":"readDeck"}]}""", s_registry, limits).Succeeded);
    }

    [TestMethod]
    public void Read_OperationCount_CountsOnlyTheTopLevelOps()
    {
        var limits = new RequestLimits { MaxOperations = 1 };

        // Nested arrays inside the operation and an "ops" member deeper down do not count.
        RequestReadResult result = RequestReader.Read(
            "{\"ops\":[" + ValidBounds[..^1] + ",\"steps\":[1,2,3],\"weights\":{\"ops\":4}}]}", s_registry, limits);

        Assert.IsTrue(result.Succeeded, Describe(result));
    }

    [TestMethod]
    public void Read_TooManyOperationsThenBrokenJson_ReportsTheCount()
    {
        RequestError error = RequestReader.Read("""{"ops":[1,2,3,""", s_registry, new RequestLimits { MaxOperations = 2 }).Errors.Single();

        Assert.AreEqual(RequestErrorKind.TooManyOperations, error.Kind);
        Assert.AreEqual("The request has at least 3 operations; MaxOperations allows 2. Split the batch into smaller requests.", error.Message);
    }

    [TestMethod]
    public void Limits_HaveTheSpecDefaultsAndRejectNonPositiveValues()
    {
        Assert.AreEqual(1_000, RequestLimits.Default.MaxOperations);
        Assert.AreEqual(16L * 1024 * 1024, RequestLimits.Default.MaxRequestBytes);
        Assert.AreEqual(1_000, RequestLimits.DefaultMaxOperations);
        Assert.AreEqual(16_777_216L, RequestLimits.DefaultMaxRequestBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RequestLimits { MaxOperations = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new RequestLimits { MaxRequestBytes = 0 });
        Assert.AreEqual(new RequestLimits { MaxOperations = 5 }, RequestLimits.Default with { MaxOperations = 5 });
    }

    // ------------------------------------------------------------------ malformed JSON

    [TestMethod]
    [DataRow("""{"ops":[{"op":"setTitle","title":}]}""", "/ops/0/title")]
    [DataRow("""{"ops":[{"op":"readDeck"},]}""", "/ops/0")]
    [DataRow("""{"ops":[] // comment""", "/ops")]
    [DataRow("""{"ops":[{"op":"readDeck"}""", "/ops/0")]
    [DataRow("""{"ops":[]} {}""", "")]
    [DataRow("", "")]
    public void Read_MalformedJson_IsInvalidJsonWithTheLastLocation(string json, string expectedPointer)
    {
        RequestError error = Read(json).Errors.Single();

        Assert.AreEqual("PSA3805", error.Code);
        Assert.AreEqual(RequestErrorKind.InvalidJson, error.Kind);
        Assert.AreEqual(expectedPointer, error.JsonPointer);
        Assert.StartsWith("The request is not valid JSON at line 1, byte ", error.Message);
    }

    [TestMethod]
    public void Read_TooDeep_IsInvalidJson()
    {
        string json = "{\"ops\":[" + ValidBounds[..^1] + ",\"weights\":" + new string('[', 70) + new string(']', 70) + "}]}";

        RequestError error = Read(json).Errors.Single();

        Assert.AreEqual(RequestErrorKind.InvalidJson, error.Kind);
        Assert.StartsWith("The request nests objects and arrays deeper than 64 levels at line 1", error.Message);
        Assert.StartsWith("/ops/0/weights/0/0/0", error.JsonPointer);
    }

    [TestMethod]
    public void Read_InvalidUtf8OrUnpairedSurrogateEscape_IsInvalidJson()
    {
        byte[] invalid = [.. "{\"ops\":[{\"op\":\"setTitle\",\"title\":\""u8, 0xC3, 0x28, .. "\"}]}"u8];

        RequestError utf8 = RequestReader.Read(invalid, s_registry).Errors.Single();
        RequestError surrogate = Read("""{"ops":[{"op":"setTitle","title":"\ud800"}]}""").Errors.Single();

        Assert.AreEqual(RequestErrorKind.InvalidJson, utf8.Kind);
        Assert.AreEqual("The request is not valid UTF-8; send JSON encoded as UTF-8.", utf8.Message);
        Assert.AreEqual(RequestErrorKind.InvalidJson, surrogate.Kind);
        Assert.AreEqual("/ops/0/title", surrogate.JsonPointer);
    }

    // ------------------------------------------------------------------ arguments and types

    [TestMethod]
    public void Read_NullArguments_AreRejected()
    {
        Assert.AreEqual("registry", Assert.Throws<ArgumentNullException>(() => RequestReader.Read("{}", null!)).ParamName);
        Assert.AreEqual("registry", Assert.Throws<ArgumentNullException>(() => RequestReader.Read(ReadOnlyMemory<byte>.Empty, null!)).ParamName);
        Assert.AreEqual("json", Assert.Throws<ArgumentNullException>(() => RequestReader.Read((string)null!, s_registry)).ParamName);
    }

    [TestMethod]
    public void ApplyRequest_CopiesTheOperationsAndDefaultsTheOptions()
    {
        var operations = new List<DeckOperation> { new ReadDeckOperation() };

        var request = new ApplyRequest(operations);
        operations.Add(new ReadDeckOperation());

        Assert.HasCount(1, request.Operations);
        Assert.AreSame(ApplyOptions.Default, request.Options);
        Assert.IsTrue(((ICollection<DeckOperation>)request.Operations).IsReadOnly);
        Assert.AreEqual("operations", Assert.Throws<ArgumentNullException>(() => new ApplyRequest(null!)).ParamName);
        Assert.AreEqual("operations", Assert.Throws<ArgumentException>(() => new ApplyRequest([null!])).ParamName);
    }

    [TestMethod]
    public void Read_IsDeterministic()
    {
        const string Json = """{"ops":[{"op":"setTitle","x":1},{"op":"nope"}],"lint":1}""";

        string first = string.Join("\n", Read(Json).Errors);
        string second = string.Join("\n", Read(Json).Errors);

        Assert.AreEqual(first, second);
    }

    private static RequestReadResult Read(string json)
    {
        return RequestReader.Read(json, s_registry);
    }

    private static string Describe(RequestReadResult result)
    {
        return string.Join("\n", result.Errors.Select(static e => e.JsonPointer + " " + e));
    }

    private static void AssertErrors(RequestReadResult result, params (string Code, RequestErrorKind Kind, string Pointer, int? Index)[] expected)
    {
        Assert.IsNull(result.Request);
        Assert.IsFalse(result.Succeeded);
        string actual = string.Join("\n", result.Errors.Select(static e => e.Code + " " + e.Kind + " " + e.JsonPointer + " " + e.OperationIndex));
        string wanted = string.Join("\n", expected.Select(static e => e.Code + " " + e.Kind + " " + e.Pointer + " " + e.Index));
        Assert.AreEqual(wanted, actual, Describe(result));
    }
}

/// <summary>A fake area operation with nested, required, nullable, collection, dictionary and polymorphic members.</summary>
internal sealed record SetBoundsOperation() : DeckOperation("setBounds")
{
    /// <summary>Gets the target.</summary>
    public required ElementRef Target { get; init; }

    /// <summary>Gets the bounds.</summary>
    public required TestBounds Bounds { get; init; }

    /// <summary>Gets an optional note.</summary>
    public string? Note { get; init; }

    /// <summary>Gets a label that is never null.</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>Gets steps.</summary>
    public IReadOnlyList<int> Steps { get; init; } = [];

    /// <summary>Gets weights by name.</summary>
    public IReadOnlyDictionary<string, double> Weights { get; init; } = new Dictionary<string, double>();

    /// <summary>Gets a shape.</summary>
    public TestShape? Shape { get; init; }

    /// <summary>Gets a count.</summary>
    public int Count { get; init; }
}

/// <summary>A fake operation whose parameter is a constructor parameter.</summary>
/// <param name="Text">The text.</param>
internal sealed record AddNoteOperation(string Text) : DeckOperation("addNote");

/// <summary>Bounds whose members are all constructor parameters.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
internal sealed record TestBounds(long X, long Y, long Width, long Height);

/// <summary>A polymorphic parameter type.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(TestCircle), "circle")]
[JsonDerivedType(typeof(TestSquare), "square")]
internal abstract record TestShape;

/// <summary>A circle.</summary>
internal sealed record TestCircle : TestShape
{
    /// <summary>Gets the radius.</summary>
    public double Radius { get; init; }
}

/// <summary>A square.</summary>
internal sealed record TestSquare : TestShape
{
    /// <summary>Gets the side.</summary>
    public double Side { get; init; }
}

/// <summary>The module of the request test operations.</summary>
internal sealed class RequestTestModule : IOperationModule
{
    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<SetBoundsOperation>(
            "setBounds", "Shapes", OperationFlags.None, RequestTestJsonContext.Default.SetBoundsOperation, Schema, static (_, _) => { }, static (_, _) => { }),
        new OperationDescriptor<AddNoteOperation>(
            "addNote", "Text", OperationFlags.None, RequestTestJsonContext.Default.AddNoteOperation, Schema, static (_, _) => { }, static (_, _) => { }),
    ];

    public string Name => "PowerSharp.Tests.Requests";

    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    private static JsonElement Schema()
    {
        return JsonElement.Parse("""{"type":"object"}""");
    }
}

/// <summary>The source-generated context of the request test operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SetBoundsOperation))]
[JsonSerializable(typeof(AddNoteOperation))]
internal sealed partial class RequestTestJsonContext : JsonSerializerContext;
