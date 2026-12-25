// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the agent request fuzz target (T38.03.10, FR-AIX-133, FR-AIX-138, threat model C12.1): the outcome labels of known requests,
/// the limits that the target reads under, and the seeds, which pass the oracle and between them produce every kind of request error.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-133")]
[Requirement("FR-AIX-138")]
public sealed class AgentRequestTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("agent-request", out IFuzzTarget? target), "The target 'agent-request' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(byte[] input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(input, scope);
    }

    private static FuzzRunResult Run(string json)
    {
        return Run(Encoding.UTF8.GetBytes(json));
    }

    // The files of fuzz/seeds/agent-request, the corpus that a campaign starts from.
    private static List<byte[]> SeedFiles()
    {
        string? seeds = FuzzFolders.Find(FuzzFolders.Seeds);
        Assert.IsNotNull(seeds, "fuzz/seeds was not found above the test assembly.");
        string folder = Path.Combine(seeds, "agent-request");
        Assert.IsTrue(Directory.Exists(folder), "fuzz/seeds/agent-request does not exist.");
        return [.. Directory.EnumerateFiles(folder, "*.bin").OrderBy(static path => path, StringComparer.Ordinal).Select(File.ReadAllBytes)];
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CreateDefault_RegistersTheAgentRequestTarget()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Text, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.IsGreaterThan(5, target.Seeds.Count);
    }

    [TestMethod]
    public void Limits_AreSmallEnoughForTheEnginesInputs()
    {
        Assert.AreEqual(1_024L, AgentRequestTarget.Limits.MaxRequestBytes);
        Assert.AreEqual(8, AgentRequestTarget.Limits.MaxOperations);
        Assert.AreEqual(5, AgentRequestTarget.Registry.Count);
    }

    [TestMethod]
    public void AcceptedRequests_LabelTheOperationsThatWereRead()
    {
        // The operations as bits: readDeck 1, setTitle 2, setBounds 4, addNote 8, setStyle 16.
        Assert.AreEqual("ok-0", Run("""{"ops":[]}""").Outcome);
        Assert.AreEqual("ok-1", Run("""{"ops":[{"op":"readDeck"},{"op":"readDeck"}]}""").Outcome);
        Assert.AreEqual(2, Run("""{"ops":[{"op":"readDeck"},{"op":"readDeck"}]}""").Elements);
        Assert.AreEqual("ok-12", Run("""{"ops":[{"op":"setTitle","title":"a"},{"op":"setStyle","label":"b"}]}""").Outcome);
        Assert.AreEqual(
            "ok-e",
            Run("""{"ops":[{"op":"addNote","text":"a"},{"op":"setBounds","target":"slide:257/shape:4","bounds":{"x":0,"y":0,"width":1,"height":1}},{"op":"setTitle","title":"t"}]}""").Outcome);
    }

    [TestMethod]
    public void RejectedRequests_LabelTheKindsOfTheirErrors()
    {
        // The kinds as bits: InvalidJson 1, RequestTooLarge 2, TooManyOperations 4, UnknownMember 8, DuplicateMember 16, MissingMember 32,
        // WrongType 64, InvalidValue 128, UnknownOperation 256.
        Assert.AreEqual("errors-001", Run("""{"ops":[""").Outcome);
        Assert.AreEqual("errors-002", Run("""{"ops":[]}""" + new string(' ', 1_100)).Outcome);
        Assert.AreEqual("errors-004", Run("""{"ops":[""" + string.Join(",", Enumerable.Repeat("""{"op":"readDeck"}""", 9)) + "]}").Outcome);
        Assert.AreEqual("errors-008", Run("""{"dryrun":true,"ops":[]}""").Outcome);
        Assert.AreEqual("errors-010", Run("""{"lint":true,"lint":false,"ops":[]}""").Outcome);
        Assert.AreEqual("errors-020", Run("""{"atomic":true}""").Outcome);
        Assert.AreEqual("errors-040", Run("""{"ops":{}}""").Outcome);
        Assert.AreEqual("errors-080", Run("""{"ifMatchVersion":1.5,"ops":[]}""").Outcome);
        Assert.AreEqual("errors-100", Run("""{"ops":[{"op":"nope"}]}""").Outcome);
        Assert.AreEqual("errors-158", Run("""{"dryrun":1,"lint":1,"ops":[{"op":"setTitle","title":"a","title":"b","x":1},{"op":"nope"}]}""").Outcome);
    }

    [TestMethod]
    public void RequestsAtTheLimits_AreAcceptedAndOneOverIsNot()
    {
        string eight = """{"ops":[""" + string.Join(",", Enumerable.Repeat("""{"op":"readDeck"}""", 8)) + "]}";
        string padding = new(' ', 1_024 - """{"ops":[]}""".Length);

        Assert.AreEqual("ok-1", Run(eight).Outcome);
        Assert.AreEqual(8, Run(eight).Elements);
        Assert.AreEqual("ok-0", Run("""{"ops":[]}""" + padding).Outcome);
        Assert.AreEqual("errors-002", Run("""{"ops":[]}""" + padding + " ").Outcome);
    }

    [TestMethod]
    public void BytesThatAreNotUtf8Json_AreRejectedWithoutAFinding()
    {
        byte[][] inputs =
        [
            [],
            [0xFF],
            [0xEF, 0xBB, 0xBF],
            [.. "{\"ops\":[{\"op\":\"setTitle\",\"title\":\""u8, 0xC3, 0x28, .. "\"}]}"u8],
            [.. "{\"ops\":[{\"op\":\"setTitle\",\"title\":\"\\ud800\"}]}"u8],
            new byte[1_100],
        ];

        foreach (byte[] input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(Target(), input);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
            Assert.StartsWith("errors-", Run(input).Outcome!);
        }
    }

    [TestMethod]
    public void Digest_IsTheSameForTheSameBytes()
    {
        const string Json = """{"ops":[{"op":"setTitel"},{"op":"setTitle","title":1}],"x":1}""";

        Assert.AreEqual(Run(Json).Digest, Run(Json).Digest);
        Assert.IsNotNull(Run(Json).Digest);
    }

    [TestMethod]
    public void BuiltInSeeds_PassTheOracle()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SeedFiles_PassTheOracle()
    {
        List<byte[]> files = SeedFiles();

        Assert.IsGreaterThan(8, files.Count);
        foreach (byte[] file in files)
        {
            FuzzExecution execution = Engine.RunInput(Target(), file);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void SeedFiles_ProduceEveryKindOfRequestError()
    {
        HashSet<RequestErrorKind> kinds = [];
        int accepted = 0;
        foreach (byte[] file in SeedFiles())
        {
            RequestReadResult result = RequestReader.Read(file, AgentRequestTarget.Registry, AgentRequestTarget.Limits);
            accepted += result.Succeeded ? 1 : 0;
            kinds.UnionWith(result.Errors.Select(static error => error.Kind));
        }

        // Spelled out, so that a kind added to the reader without a seed fails here.
        RequestErrorKind[] expected =
        [
            RequestErrorKind.InvalidJson,
            RequestErrorKind.RequestTooLarge,
            RequestErrorKind.TooManyOperations,
            RequestErrorKind.UnknownMember,
            RequestErrorKind.DuplicateMember,
            RequestErrorKind.MissingMember,
            RequestErrorKind.WrongType,
            RequestErrorKind.InvalidValue,
            RequestErrorKind.UnknownOperation,
        ];
        CollectionAssert.AreEquivalent(expected, Enum.GetValues<RequestErrorKind>(), "A request error kind was added.");
        CollectionAssert.AreEquivalent(expected, kinds.ToArray(), "The seed files lack a kind of request error.");
        Assert.IsGreaterThan(1, accepted, "The seed files hold fewer than two accepted requests.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothing()
    {
        FuzzCampaignResult result = new Engine().Run(Target(), new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings, string.Join(Environment.NewLine, result.Findings.Select(static f => $"{f.Kind} {f.Message}")));
        Assert.IsGreaterThan(Target().Seeds.Count, result.Corpus.Count);
    }
}
