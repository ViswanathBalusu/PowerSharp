// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Json;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-504")]
public sealed class JsonInputGuardTests
{
    private static readonly AgentHostLimits s_limits = AgentHostLimits.Default with { MaxRequestBytes = 1_000, MaxJsonDepth = 4, MaxJsonStringBytes = 10, MaxJsonArrayItems = 3 };

    [TestMethod]
    public void Defaults_AreThoseOfTheSpec()
    {
        Assert.AreEqual(64, AgentHostLimits.Default.MaxJsonDepth);
        Assert.AreEqual(4 * 1024 * 1024, AgentHostLimits.Default.MaxRequestBytes);
        Assert.AreEqual(8 * 1024, AgentHostLimits.Default.MaxClientContextBytes);
        Assert.AreEqual(500, AgentHostLimits.Default.MaxRequestMessages);
    }

    [TestMethod]
    [DataRow("""[[[["a"]]]]""", """[[[[["a"]]]]]""")]
    [DataRow("""{"a":{"a":{"a":{"a":1}}}}""", """{"a":{"a":{"a":{"a":{}}}}}""")]
    [DataRow("""["1234567890"]""", """["12345678901"]""")]
    [DataRow("""["ääääa"]""", """["äääääa"]""")]
    [DataRow("""{"1234567890":1}""", """{"12345678901":1}""")]
    [DataRow("""[1,[1,2,3],3]""", """[1,[1,2,3,4],3]""")]
    [DataRow("""{"a":1,"b":2,"c":3}""", """{"a":1,"b":2,"c":3,"d":4}""")]
    public async Task Limit_AtItsBoundPassesAndOverItDoesNot(string good, string bad)
    {
        var guard = new JsonInputGuard(s_limits);
        Assert.IsTrue(JsonElement.DeepEquals(JsonElement.Parse(good), await ReadAsync(guard, good)));
        AgentHostException exception = await Assert.ThrowsAsync<AgentHostException>(() => ReadAsync(guard, bad));
        Assert.AreEqual("PSA4110", exception.Code.ToString());
        Assert.IsTrue(exception.IsTooLarge);
    }

    [TestMethod]
    public async Task Size_IsCountedAndNotBelieved()
    {
        var guard = new JsonInputGuard(s_limits);
        string good = "[1]" + new string(' ', 997);
        _ = await ReadAsync(guard, good);
        Assert.IsTrue((await Assert.ThrowsAsync<AgentHostException>(() => ReadAsync(guard, good + " "))).IsTooLarge);

        // A length that is too large ends the call before anything is read, and one that is a lie does not help.
        using var untouched = new MemoryStream(new byte[10]);
        Assert.IsTrue((await Assert.ThrowsAsync<AgentHostException>(async () => await guard.ReadAsync(untouched, 1_001))).IsTooLarge);
        Assert.AreEqual(0, untouched.Position);
        using var liar = new MemoryStream(Encoding.UTF8.GetBytes(good + " "));
        Assert.IsTrue((await Assert.ThrowsAsync<AgentHostException>(async () => await guard.ReadAsync(liar, 3))).IsTooLarge);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{")]
    [DataRow("[1] 2")]
    [DataRow("[1,]")]
    [DataRow("// no\n[1]")]
    [DataRow("""{"a":1,"a":2}""")]
    [DataRow("""{"a":1,"\u0061":2}""")]
    [DataRow("""["\ud800"]""")]
    [DataRow("""{"\udc00":1}""")]
    public async Task Malformed_IsNoMatterOfSize(string json)
    {
        AgentHostException exception = await Assert.ThrowsAsync<AgentHostException>(() => ReadAsync(new JsonInputGuard(s_limits), json));
        Assert.AreEqual("PSA4110", exception.Code.ToString());
        Assert.IsFalse(exception.IsTooLarge);
    }

    [TestMethod]
    public void Bytes_ThatAreNoUtf8_AreMalformed()
    {
        Assert.IsFalse(Assert.Throws<AgentHostException>(() => new JsonInputGuard(s_limits).Parse([(byte)'"', 0xff, (byte)'"'])).IsTooLarge);
    }

    /// <summary>Whatever a client sends within the size, nothing is made of it before all bounds are checked.</summary>
    [TestMethod]
    [DoNotParallelize]
    public void HostileInput_AllocatesLittle()
    {
        var guard = new JsonInputGuard(AgentHostLimits.Default);
        byte[] deep = Encoding.UTF8.GetBytes(new string('[', 4_000_000));
        byte[] wide = Encoding.UTF8.GetBytes("[" + string.Join(',', Enumerable.Repeat("1", 1_900_000)) + "]");
        byte[] text = Encoding.UTF8.GetBytes("\"" + new string('a', 4_000_000) + "\"");
        foreach (byte[] input in (byte[][])[deep, wide, text])
        {
            _ = Assert.Throws<AgentHostException>(() => guard.Parse(input));
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool isTooLarge = false;
            try
            {
                _ = guard.Parse(input);
            }
            catch (AgentHostException exception)
            {
                isTooLarge = exception.IsTooLarge;
            }

            Assert.IsTrue(isTooLarge);
            Assert.IsLessThan(64 * 1024, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }

    private static async Task<JsonElement> ReadAsync(JsonInputGuard guard, string json)
    {
        using var body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return await guard.ReadAsync(body);
    }
}
