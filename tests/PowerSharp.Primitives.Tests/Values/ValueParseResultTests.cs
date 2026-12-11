// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Values;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ValueParseResultTests
{
    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void Status_MembersAndDeclarationOrder_FollowTheSpec()
    {
        ValueParseStatus[] declared = Enum.GetValues<ValueParseStatus>();

        CollectionAssert.AreEqual(
            new[]
            {
                ValueParseStatus.Ok,
                ValueParseStatus.NonCanonical,
                ValueParseStatus.Clamped,
                ValueParseStatus.Rounded,
                ValueParseStatus.Invalid,
                ValueParseStatus.Empty,
            },
            declared);
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void GetSeverity_FollowsInvalidClampedRoundedNonCanonicalOk()
    {
        ValueParseStatus[] ascending =
        [
            ValueParseStatus.Ok,
            ValueParseStatus.NonCanonical,
            ValueParseStatus.Rounded,
            ValueParseStatus.Clamped,
            ValueParseStatus.Invalid,
            ValueParseStatus.Empty,
        ];

        for (int i = 1; i < ascending.Length; i++)
        {
            Assert.IsTrue(ascending[i].GetSeverity() > ascending[i - 1].GetSeverity(), ascending[i].ToString());
        }

        Assert.AreEqual(0, ValueParseStatus.Ok.GetSeverity());
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void MostSevere_PicksTheMoreSevereStatusForEveryPair()
    {
        ValueParseStatus[] all = Enum.GetValues<ValueParseStatus>();
        foreach (ValueParseStatus first in all)
        {
            foreach (ValueParseStatus second in all)
            {
                ValueParseStatus expected = second.GetSeverity() > first.GetSeverity() ? second : first;
                Assert.AreEqual(expected, first.MostSevere(second), $"{first} {second}");
                Assert.AreEqual(first.MostSevere(second).GetSeverity(), second.MostSevere(first).GetSeverity());
            }
        }

        // The cases of spec 04 section 6.3, rule 4.
        Assert.AreEqual(ValueParseStatus.Clamped, ValueParseStatus.Rounded.MostSevere(ValueParseStatus.Clamped));
        Assert.AreEqual(ValueParseStatus.Rounded, ValueParseStatus.NonCanonical.MostSevere(ValueParseStatus.Rounded));
        Assert.AreEqual(ValueParseStatus.Invalid, ValueParseStatus.Clamped.MostSevere(ValueParseStatus.Invalid));
        Assert.AreEqual(ValueParseStatus.NonCanonical, ValueParseStatus.Ok.MostSevere(ValueParseStatus.NonCanonical));
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void GetSeverity_UndefinedMember_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((ValueParseStatus)99).GetSeverity());
    }

    [TestMethod]
    [Requirement("FR-CORE-231")]
    public void Result_IsAValueWithStructuralEquality()
    {
        ValueParseResult<long> a = new(5, ValueParseStatus.Clamped, "PS0411");
        ValueParseResult<long> b = new(5, ValueParseStatus.Clamped, "PS0411");
        ValueParseResult<long> c = new(5, ValueParseStatus.Ok, null);

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
        Assert.IsTrue(a.HasValue);
        Assert.IsTrue(c.HasValue);
        Assert.IsFalse(new ValueParseResult<long>(0, ValueParseStatus.Invalid, "PS0410").HasValue);
        Assert.IsFalse(new ValueParseResult<long>(0, ValueParseStatus.Empty, null).HasValue);

        (long value, ValueParseStatus status, string? code) = a;
        Assert.AreEqual(5L, value);
        Assert.AreEqual(ValueParseStatus.Clamped, status);
        Assert.AreEqual("PS0411", code);
    }
}
