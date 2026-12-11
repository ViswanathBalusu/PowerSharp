// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security;

/// <summary>
/// Tests of <see cref="PasswordResolution"/> and the password members of <see cref="LoadOptions"/> (T32.03.03, FR-SEC-003, FR-SEC-004,
/// FR-SEC-233, IR-SEC-003): the fixed password and the provider, the attempt numbers and the limit, cancellation by returning
/// <see langword="null"/>, exhaustion, and that no message carries a password. The verifier is a fake that accepts one literal password, so the
/// expected outcomes come from the attempt sequences written in each test, not from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-003")]
[Requirement("FR-SEC-004")]
[Requirement("FR-SEC-233")]
[Requirement("IR-SEC-003")]
public sealed class PasswordResolutionTests
{
    private const string Right = "PSMARK-right-pässwörd-4Hq7";
    private const string Wrong1 = "PSMARK-wrong-one-Xw3n";
    private const string Wrong2 = "PSMARK-wrong-two-Bv8t";

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource _cancellation = new();

        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: _cancellation.Token);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        /// <summary>The passwords that the verifier was asked to check, as text, in order.</summary>
        public List<string> Verified { get; } = [];

        /// <summary>The requests that the provider received, in order.</summary>
        public List<PasswordRequest> Requests { get; } = [];

        /// <summary>The secrets that the provider returned, in order.</summary>
        public List<SecretValue?> Returned { get; } = [];

        public void Cancel()
        {
            _cancellation.Cancel();
        }

        public bool Verify(SecretValue password)
        {
            string text = new(password.AsSpan());
            Verified.Add(text);
            return string.Equals(text, Right, StringComparison.Ordinal);
        }

        /// <summary>Creates a provider that answers with the given passwords in order, then with null; <c>null</c> entries answer null.</summary>
        public Func<PasswordRequest, SecretValue?> Provider(params string?[] answers)
        {
            int next = 0;
            return request =>
            {
                Requests.Add(request);
                string? answer = next < answers.Length ? answers[next] : null;
                next++;
                SecretValue? secret = answer is null ? null : SecretValue.FromChars(answer.AsSpan());
                Returned.Add(secret);
                return secret;
            };
        }

        public SecretValue Unlock(LoadOptions options, DocumentFormat format = DocumentFormat.Pptx)
        {
            return PasswordResolution.Unlock(options, format, Scope, Verify);
        }

        public void Dispose()
        {
            Scope.Dispose();
            _cancellation.Dispose();
        }
    }

    private static SecretValue Secret(string text)
    {
        return SecretValue.FromChars(text.AsSpan());
    }

    private static bool IsDisposed(SecretValue? secret)
    {
        return secret is not null && secret.Length == 0;
    }

    private static void AssertNoPasswordIn(string text)
    {
        foreach (string password in (string[])[Right, Wrong1, Wrong2])
        {
            Assert.DoesNotContain(password, text, StringComparison.Ordinal);
        }
    }

    // ------------------------------------------------------------------ LoadOptions

    [TestMethod]
    public void LoadOptions_Defaults_HaveNoPasswordAndThreeAttempts()
    {
        var options = new LoadOptions();

        Assert.IsNull(options.Password);
        Assert.IsNull(options.PasswordProvider);
        Assert.AreEqual(3, options.MaxPasswordAttempts);
        options.Validate();
    }

    [TestMethod]
    public void LoadOptions_MaxPasswordAttempts_AcceptsOneToTenOnly()
    {
        new LoadOptions { MaxPasswordAttempts = 1 }.Validate();
        new LoadOptions { MaxPasswordAttempts = 10 }.Validate();

        foreach (int bad in (int[])[0, -1, 11, int.MaxValue])
        {
            ArgumentException exception = Assert.Throws<ArgumentException>(new LoadOptions { MaxPasswordAttempts = bad }.Validate);
            Assert.AreEqual("MaxPasswordAttempts", exception.ParamName);
        }
    }

    [TestMethod]
    public void LoadOptions_ToString_NeverPrintsThePassword()
    {
        using SecretValue password = Secret(Right);
        var options = new LoadOptions { Password = password, PasswordProvider = static _ => null };

        string text = options.ToString();

        AssertNoPasswordIn(text);
        StringAssert.Contains(text, "SecretValue(redacted)");
    }

    // ------------------------------------------------------------------ the fixed password

    [TestMethod]
    public void Unlock_RightPassword_ReturnsACopyAndNeverCallsTheProvider()
    {
        using var run = new Run();
        using SecretValue given = Secret(Right);
        var options = new LoadOptions { Password = given, PasswordProvider = run.Provider(Wrong1) };

        SecretValue result = run.Unlock(options);

        Assert.AreNotSame(given, result, "The options own their password; the loader gets its own copy.");
        Assert.AreEqual(Right, new string(result.AsSpan()));
        CollectionAssert.AreEqual((string[])[Right], run.Verified);
        Assert.IsEmpty(run.Requests);

        given.Dispose();
        Assert.AreEqual(Right, new string(result.AsSpan()), "Disposing the caller's value does not clear the copy.");
        result.Dispose();
        Assert.IsEmpty(run.Sink.Diagnostics);
    }

    [TestMethod]
    public void Unlock_WrongPasswordWithoutProvider_RaisesInvalidPasswordAfterOneAttempt()
    {
        using var run = new Run();
        using SecretValue given = Secret(Wrong1);

        InvalidPasswordException exception = Assert.Throws<InvalidPasswordException>(() => run.Unlock(new LoadOptions { Password = given }));

        CollectionAssert.AreEqual((string[])[Wrong1], run.Verified);
        Assert.AreEqual("PSA3103", exception.Code.Value);
        AssertNoPasswordIn(exception.Message);
        Assert.IsFalse(IsDisposed(given), "The caller's password is never disposed by the resolution.");
    }

    // ------------------------------------------------------------------ no password

    [TestMethod]
    public void Unlock_NoPasswordAndNoProvider_RaisesEncryptedDocumentWithoutVerifying()
    {
        using var run = new Run();

        EncryptedDocumentException exception = Assert.Throws<EncryptedDocumentException>(() => run.Unlock(new LoadOptions(), DocumentFormat.Odp));

        Assert.IsEmpty(run.Verified);
        Assert.AreEqual("PSA3103", exception.Code.Value);
        Assert.AreEqual("The Odp document is encrypted and no password was given.", exception.Message);
        Diagnostic reported = run.Sink.Diagnostics.Single();
        Assert.AreEqual(exception.Code, reported.Code);
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
        Assert.AreEqual(DiagnosticCategory.Security, reported.Category);
        Assert.AreEqual(exception.Message, reported.Message);
    }

    [TestMethod]
    public void Unlock_ProviderReturnsNullAtOnce_RaisesEncryptedDocumentAfterOneCall()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider((string?)null) };

        Assert.Throws<EncryptedDocumentException>(() => run.Unlock(options, DocumentFormat.Ppt));

        Assert.IsEmpty(run.Verified);
        PasswordRequest request = run.Requests.Single();
        Assert.AreEqual(DocumentFormat.Ppt, request.Format);
        Assert.AreEqual(1, request.Attempt);
        Assert.AreEqual(3, request.MaxAttempts);
    }

    // ------------------------------------------------------------------ the provider and the attempt limit

    [TestMethod]
    public void Unlock_ProviderRetries_PassesAttemptNumbersAndStopsAtTheRightPassword()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(Wrong1, Wrong2, Right) };

        SecretValue result = run.Unlock(options, DocumentFormat.Pptx);

        CollectionAssert.AreEqual((string[])[Wrong1, Wrong2, Right], run.Verified);
        CollectionAssert.AreEqual(
            (PasswordRequest[])[new(DocumentFormat.Pptx, 1, 3), new(DocumentFormat.Pptx, 2, 3), new(DocumentFormat.Pptx, 3, 3)],
            run.Requests);
        Assert.IsTrue(IsDisposed(run.Returned[0]), "A rejected password is cleared.");
        Assert.IsTrue(IsDisposed(run.Returned[1]), "A rejected password is cleared.");
        Assert.AreSame(run.Returned[2], result, "The accepted password is handed to the caller, not copied or cleared.");
        Assert.AreEqual(Right, new string(result.AsSpan()));
        result.Dispose();
    }

    [TestMethod]
    public void Unlock_ProviderAlwaysWrong_RaisesInvalidPasswordAfterExactlyThreeCalls()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(Wrong1, Wrong2, Wrong1, Right) };

        InvalidPasswordException exception = Assert.Throws<InvalidPasswordException>(() => run.Unlock(options));

        Assert.HasCount(3, run.Requests, "The fourth answer, the right password, is never asked for.");
        CollectionAssert.AreEqual((string[])[Wrong1, Wrong2, Wrong1], run.Verified);
        Assert.IsTrue(run.Returned.All(IsDisposed), "Every rejected password is cleared.");
        Assert.AreEqual("The password of the Pptx document was not accepted (3 attempt(s) failed).", exception.Message);
        AssertNoPasswordIn(exception.Message);
        Diagnostic reported = run.Sink.Diagnostics.Single();
        Assert.AreEqual(exception.Code, reported.Code);
        Assert.AreEqual(exception.Message, reported.Message);
        AssertNoPasswordIn(reported.Message);
    }

    [TestMethod]
    public void Unlock_ProviderCancelsAfterAWrongPassword_RaisesInvalidPassword()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(Wrong1, null) };

        InvalidPasswordException exception = Assert.Throws<InvalidPasswordException>(() => run.Unlock(options));

        Assert.HasCount(2, run.Requests);
        CollectionAssert.AreEqual((string[])[Wrong1], run.Verified);
        StringAssert.Contains(exception.Message, "(1 attempt(s) failed)");
    }

    [TestMethod]
    public void Unlock_WrongFixedPasswordThenProvider_CountsTheFixedPasswordAsAttemptOne()
    {
        using var run = new Run();
        using SecretValue given = Secret(Wrong1);
        var options = new LoadOptions { Password = given, PasswordProvider = run.Provider(Wrong2, Right) };

        SecretValue result = run.Unlock(options, DocumentFormat.Pptx);

        CollectionAssert.AreEqual((string[])[Wrong1, Wrong2, Right], run.Verified);
        Assert.AreEqual(2, run.Requests[0].Attempt, "The provider is first asked after the fixed password failed.");
        Assert.AreEqual(3, run.Requests[1].Attempt);
        result.Dispose();
    }

    [TestMethod]
    public void Unlock_WrongFixedPasswordAndProviderAlwaysWrong_VerifiesThreeTimesInAll()
    {
        using var run = new Run();
        using SecretValue given = Secret(Wrong1);
        var options = new LoadOptions { Password = given, PasswordProvider = run.Provider(Wrong2, Wrong2, Wrong2) };

        Assert.Throws<InvalidPasswordException>(() => run.Unlock(options));

        Assert.HasCount(3, run.Verified);
        Assert.HasCount(2, run.Requests, "The provider is called MaxPasswordAttempts - 1 times after the fixed password.");
    }

    [TestMethod]
    public void Unlock_OneAttemptAllowed_NeverCallsTheProviderAfterAWrongFixedPassword()
    {
        using var run = new Run();
        using SecretValue given = Secret(Wrong1);
        var options = new LoadOptions { Password = given, PasswordProvider = run.Provider(Right), MaxPasswordAttempts = 1 };

        Assert.Throws<InvalidPasswordException>(() => run.Unlock(options));

        Assert.IsEmpty(run.Requests);
        Assert.HasCount(1, run.Verified);
    }

    [TestMethod]
    public void Unlock_MoreAttemptsAllowed_CallsTheProviderThatOften()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(Wrong1, Wrong1, Wrong1, Wrong1, Wrong1, Right), MaxPasswordAttempts = 5 };

        Assert.Throws<InvalidPasswordException>(() => run.Unlock(options));

        Assert.HasCount(5, run.Requests);
        Assert.AreEqual(5, run.Requests[4].Attempt);
        Assert.AreEqual(5, run.Requests[4].MaxAttempts);
    }

    [TestMethod]
    public void Unlock_EmptyPasswordFromTheProvider_IsOneRejectedAttempt()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(string.Empty, Right) };

        SecretValue result = run.Unlock(options);

        CollectionAssert.AreEqual((string[])[string.Empty, Right], run.Verified);
        result.Dispose();
    }

    // ------------------------------------------------------------------ failures of the caller's code

    [TestMethod]
    public void Unlock_VerifierThrows_PropagatesAndClearsTheCandidate()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(Wrong1) };

        Assert.Throws<CorruptDocumentException>(() => PasswordResolution.Unlock(
            options,
            DocumentFormat.Pptx,
            run.Scope,
            static _ => throw new CorruptDocumentException(DiagnosticCode.Parse("PS3208", System.Globalization.CultureInfo.InvariantCulture), "The verifier is damaged.")));

        Assert.IsTrue(IsDisposed(run.Returned.Single()));
    }

    [TestMethod]
    public void Unlock_ProviderThrows_PropagatesUnchanged()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = static _ => throw new InvalidOperationException("The prompt closed.") };

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => run.Unlock(options));

        Assert.AreEqual("The prompt closed.", exception.Message);
        Assert.IsEmpty(run.Verified);
    }

    [TestMethod]
    public void Unlock_OperationCancelledBeforeAnAttempt_ThrowsAndAsksNoOne()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = run.Provider(Right) };
        run.Cancel();

        Assert.Throws<OperationCanceledException>(() => run.Unlock(options));

        Assert.IsEmpty(run.Requests);
        Assert.IsEmpty(run.Verified);
    }

    [TestMethod]
    public void Unlock_DisposedFixedPassword_ThrowsObjectDisposed()
    {
        using var run = new Run();
        SecretValue given = Secret(Right);
        given.Dispose();

        Assert.Throws<ObjectDisposedException>(() => run.Unlock(new LoadOptions { Password = given }));
    }

    [TestMethod]
    public void Unlock_NullArguments_AreRejected()
    {
        using var run = new Run();

        Assert.Throws<ArgumentNullException>(() => PasswordResolution.Unlock(null!, DocumentFormat.Pptx, run.Scope, run.Verify));
        Assert.Throws<ArgumentNullException>(() => PasswordResolution.Unlock(new LoadOptions(), DocumentFormat.Pptx, null!, run.Verify));
        Assert.Throws<ArgumentNullException>(() => PasswordResolution.Unlock(new LoadOptions(), DocumentFormat.Pptx, run.Scope, null!));
    }
}
