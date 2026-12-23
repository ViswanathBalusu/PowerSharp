// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using PowerSharp.Privacy;
using PowerSharp.Privacy.Detectors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Privacy;

/// <summary>Patterns of the caller (T40.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-083")]
public sealed class CustomPatternDetectorTests
{
    [TestMethod]
    public void Match_HasTheNameOfThePattern()
    {
        EmailIpDetectorTests.Check(new CustomPatternDetector([new PiiPattern("staff-id", "EMP-[0-9]{5}")]), "staff-id", "EMP-00001 and EMP-00002", "EMP-00001|EMP-00002");
    }

    [TestMethod]
    [DataRow("(a)\\1", "cannot run without backtracking")]
    [DataRow("(?=a)b", "cannot run without backtracking")]
    [DataRow("secret(", "is not a regular expression")]
    [DataRow("", "is empty")]
    public void RejectedPattern_FailsWithItsName(string pattern, string reason)
    {
        var options = new RedactionOptions { Patterns = [new PiiPattern("staff-id", pattern)] };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        StringAssert.Contains(exception.Message, "'staff-id'");
        StringAssert.Contains(exception.Message, reason);
        Assert.DoesNotContain("secret", exception.Message);
    }

    [TestMethod]
    [DataRow("jane@example.com")]
    [DataRow("")]
    [DataRow("1a")]
    public void Name_MustBeAnIdentifier(string name)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(new RedactionOptions { Patterns = [new PiiPattern(name, "a")] }.Validate);
        Assert.DoesNotContain("jane", exception.Message);
        Assert.ThrowsExactly<ArgumentException>(new RedactionOptions { Patterns = [new PiiPattern("a", "a"), new PiiPattern("a", "b")] }.Validate);
    }

    [TestMethod]
    public void NestedQuantifiers_AreLinear()
    {
        var detector = new CustomPatternDetector([new PiiPattern("slow", "(a+)+$")]);
        string text = new string('a', 5_000) + "!";
        var watch = Stopwatch.StartNew();

        Assert.IsEmpty(detector.Detect(text, CancellationToken.None));

        // An engine that backtracks needs 2^5000 steps.
        Assert.IsLessThan(8_000, watch.ElapsedMilliseconds);
    }

    [TestMethod]
    public void BuiltInDetectors_AreLinear()
    {
        var scanner = new PiiScanner(new RedactionOptions(), CancellationToken.None);
        foreach (string unit in new[] { "a", "a.", "1", "1 ", "12-", "@", "a@", "a@b.", ":", "1:", "(1", "DE89 ", "+1 ", "0 " })
        {
            _ = scanner.Scan(string.Concat(Enumerable.Repeat(unit, 200_000 / unit.Length)));
        }
    }
}
