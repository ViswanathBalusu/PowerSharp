// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security;

/// <summary>
/// <c>SecretValue</c> and <c>ISecretProvider</c> (T32.03.01, IR-SEC-002, FR-SEC-005): the content sits in a pinned buffer that is zeroed on
/// dispose, is reachable only through an internal span, never appears in text, and passwords for <c>SetPassword</c> are length checked.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SEC-002")]
public sealed class SecretValueTests
{
    private const string Marker = "PSMARK-pässwörd-7Kq2xV9mLw";

    private static readonly string[] s_publicMethodNames = ["Dispose", "FromChars", "ToString"];

    private static char[] BufferOf(SecretValue secret)
    {
        FieldInfo field = typeof(SecretValue).GetField("_buffer", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (char[])field.GetValue(secret)!;
    }

    [TestMethod]
    public void FromChars_CopiesTheCharactersExactly_WithoutNormalization()
    {
        // Decomposed e + combining acute, a lone high surrogate, a NUL and a pair: all are kept code unit for code unit.
        string value = "é-\uD800-\0-😀";

        using var secret = SecretValue.FromChars(value.AsSpan());

        Assert.AreEqual(value.Length, secret.Length);
        Assert.IsTrue(secret.AsSpan().SequenceEqual(value.AsSpan()));
        Assert.AreNotSame(value, new string(secret.AsSpan()), "The content is a copy.");
    }

    [TestMethod]
    public void FromChars_CopiesTheInput_SoChangesToTheSourceDoNotReachTheSecret()
    {
        char[] source = Marker.ToCharArray();
        using var secret = SecretValue.FromChars(source);

        Array.Clear(source);

        Assert.IsTrue(secret.AsSpan().SequenceEqual(Marker.AsSpan()));
    }

    [TestMethod]
    public void FromChars_EmptyInput_GivesAnEmptySecret()
    {
        using var secret = SecretValue.FromChars([]);

        Assert.AreEqual(0, secret.Length);
        Assert.AreEqual(0, secret.AsSpan().Length);
    }

    [TestMethod]
    public void Buffer_IsAllocatedOnThePinnedObjectHeap()
    {
        using var secret = SecretValue.FromChars(Marker.AsSpan());

        char[] buffer = BufferOf(secret);

        // An array of the pinned object heap is logically part of generation 2 from the start; a fresh ordinary array of this size is in generation 0.
        Assert.AreEqual(2, GC.GetGeneration(buffer));
        Assert.AreEqual(0, GC.GetGeneration(new char[Marker.Length]));
        Assert.AreEqual(Marker.Length, buffer.Length);
    }

    [TestMethod]
    public void Dispose_ZeroesTheBufferInPlace()
    {
        var secret = SecretValue.FromChars(Marker.AsSpan());
        char[] buffer = BufferOf(secret);
        Assert.IsTrue(buffer.AsSpan().SequenceEqual(Marker.AsSpan()), "The buffer holds the content before the dispose.");

        secret.Dispose();

        Assert.HasCount(Marker.Length, buffer);
        foreach (char c in buffer)
        {
            Assert.AreEqual('\0', c);
        }
    }

    [TestMethod]
    public void Dispose_IsIdempotent()
    {
        var secret = SecretValue.FromChars(Marker.AsSpan());

        secret.Dispose();
        secret.Dispose();

        Assert.AreEqual(0, secret.Length);
    }

    [TestMethod]
    public void Dispose_FromManyThreads_ZeroesOnceAndNeverThrows()
    {
        var secret = SecretValue.FromChars(Marker.AsSpan());
        char[] buffer = BufferOf(secret);

        Parallel.For(0, 64, _ => secret.Dispose());

        Assert.IsTrue(buffer.All(static c => c == '\0'));
    }

    [TestMethod]
    public void AsSpan_AfterDispose_ThrowsObjectDisposedException_WithoutTheContent()
    {
        var secret = SecretValue.FromChars(Marker.AsSpan());
        secret.Dispose();

        ObjectDisposedException error = Assert.ThrowsExactly<ObjectDisposedException>(() => secret.AsSpan());

        Assert.DoesNotContain(Marker, error.ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    public void ToString_IsAFixedPlaceholder_ForEveryContentAndState()
    {
        var empty = SecretValue.FromChars([]);
        var secret = SecretValue.FromChars(Marker.AsSpan());
        var other = SecretValue.FromChars("x".AsSpan());
        string expected = "SecretValue(redacted)";

        Assert.AreEqual(expected, secret.ToString());
        Assert.AreEqual(expected, empty.ToString());
        Assert.AreEqual(expected, other.ToString(), "The text does not depend on the content or its length.");
        Assert.AreEqual(expected, $"{secret}");
        Assert.AreEqual(expected, string.Format(CultureInfo.InvariantCulture, "{0}", secret));
        Assert.AreEqual(expected, string.Format(CultureInfo.InvariantCulture, "{0,40:G}", secret).Trim());

        secret.Dispose();
        empty.Dispose();
        other.Dispose();
        Assert.AreEqual(expected, secret.ToString(), "The text is the same after dispose.");
    }

    [TestMethod]
    public void GetHashCodeAndEquals_AreByReference_SoNeitherReflectsTheContent()
    {
        using var first = SecretValue.FromChars(Marker.AsSpan());
        using var second = SecretValue.FromChars(Marker.AsSpan());

        Assert.AreEqual(RuntimeHelpers.GetHashCode(first), first.GetHashCode());
        Assert.IsTrue(first.Equals(first));
        Assert.IsFalse(first.Equals(second), "Equal content does not make equal secrets, so no comparison can leak a prefix.");
        Assert.IsFalse(first.Equals(Marker));
    }

    [TestMethod]
    public void PublicSurface_HasNoMemberThatReturnsTheContent()
    {
        Type type = typeof(SecretValue);

        Assert.IsTrue(type.IsSealed);
        Assert.IsTrue(typeof(IDisposable).IsAssignableFrom(type));
        MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
        string[] names = [.. methods.Select(static m => m.Name).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(s_publicMethodNames, names);
        Assert.IsEmpty(type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static));
        Assert.IsEmpty(type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static));
        Assert.IsEmpty(type.GetConstructors(BindingFlags.Public | BindingFlags.Instance));
    }

    // ---- Password length (FR-SEC-005) ----

    [TestMethod]
    [Requirement("FR-SEC-005")]
    public void ValidatePassword_OneToTwoHundredFiftyFiveCodeUnits_IsAccepted()
    {
        using var shortest = SecretValue.FromChars("a".AsSpan());
        using var longest = SecretValue.FromChars(new string('b', 255).AsSpan());

        SecretValue.ValidatePassword(shortest);
        SecretValue.ValidatePassword(longest);
    }

    [TestMethod]
    [Requirement("FR-SEC-005")]
    public void ValidatePassword_Empty_IsRejected_WithArgumentException()
    {
        using var empty = SecretValue.FromChars([]);

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => SecretValue.ValidatePassword(empty, "password"));

        Assert.AreEqual("password", error.ParamName);
        Assert.Contains("empty", error.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-SEC-005")]
    public void ValidatePassword_TwoHundredFiftySixCodeUnits_IsRejected_AndTheMessageHoldsNoContent()
    {
        string tooLong = Marker + new string('z', 256 - Marker.Length);
        Assert.AreEqual(256, tooLong.Length);
        using var secret = SecretValue.FromChars(tooLong.AsSpan());

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => SecretValue.ValidatePassword(secret, "password"));

        Assert.AreEqual("password", error.ParamName);
        Assert.Contains("255", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Marker, error.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("256", error.ToString(), StringComparison.Ordinal, "The message names the rule, not the length of the secret.");
        Assert.DoesNotContain("zzzz", error.ToString(), StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-SEC-005")]
    public void ValidatePassword_CountsCodeUnits_NotCharactersOrBytes()
    {
        // 127 supplementary characters are 254 code units (accepted, 508 bytes of UTF-16); 128 are 256 code units (rejected, though only 128 characters).
        string accepted = string.Concat(Enumerable.Repeat("😀", 127));
        string rejected = string.Concat(Enumerable.Repeat("😀", 128));
        using var fits = SecretValue.FromChars(accepted.AsSpan());
        using var overflows = SecretValue.FromChars(rejected.AsSpan());

        SecretValue.ValidatePassword(fits);
        Assert.ThrowsExactly<ArgumentException>(() => SecretValue.ValidatePassword(overflows));
    }

    [TestMethod]
    [Requirement("FR-SEC-005")]
    public void ValidatePassword_NullAndDisposed_AreRejectedWithTheirOwnExceptions()
    {
        var disposed = SecretValue.FromChars("abc".AsSpan());
        disposed.Dispose();

        ArgumentNullException missing = Assert.ThrowsExactly<ArgumentNullException>(() => SecretValue.ValidatePassword(null!, "password"));
        Assert.AreEqual("password", missing.ParamName);
        Assert.ThrowsExactly<ObjectDisposedException>(() => SecretValue.ValidatePassword(disposed));
    }

    [TestMethod]
    [Requirement("FR-SEC-005")]
    public void ValidatePassword_UsesTheCallerArgumentExpression_WhenNoNameIsGiven()
    {
        using var empty = SecretValue.FromChars([]);

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => SecretValue.ValidatePassword(empty));

        Assert.AreEqual("empty", error.ParamName);
    }

    // ---- ISecretProvider ----

    [TestMethod]
    [Requirement("FR-SEC-302")]
    public void SecretProvider_ReturningNewValues_LetsEachCallerDisposeItsOwn()
    {
        ISecretProvider provider = new FixedProvider(Marker);

        SecretValue? first = provider.GetSecret("deck-password");
        SecretValue? second = provider.GetSecret("deck-password");
        SecretValue? unknown = provider.GetSecret("other");

        Assert.IsNotNull(first);
        Assert.IsNotNull(second);
        Assert.IsNull(unknown);
        Assert.AreNotSame(first, second);
        first.Dispose();
        Assert.IsTrue(second.AsSpan().SequenceEqual(Marker.AsSpan()), "Disposing one secret does not clear another.");
        second.Dispose();
    }

    private sealed class FixedProvider(string value) : ISecretProvider
    {
        public SecretValue? GetSecret(string reference)
        {
            return reference == "deck-password" ? SecretValue.FromChars(value.AsSpan()) : null;
        }
    }
}
