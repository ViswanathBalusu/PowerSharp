// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the normalized stack signatures of T36.06.01 (FR-TST-214, spec 36 section 6.7: method names within PowerSharp assemblies, no line numbers, no generic arguments).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StackSignatureTests
{
    /// <summary>Counts only the frames of the fixtures, so the test methods and the runtime do not appear in expectations.</summary>
    private static readonly StackSignatureOptions s_fixtures = new()
    {
        IncludePrefixes = ["PowerSharp.Fuzz.Tests.Fixtures."],
        ExcludePrefixes = [],
    };

    private static Exception Catch(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            return exception;
        }

        throw new AssertFailedException("The action did not throw.");
    }

    private static StackSignature SignatureOf(Action action)
    {
        return StackSignature.Create(FindingKind.UnexpectedException, Catch(action), s_fixtures);
    }

    private static StackSignature FromText(string trace, StackSignatureOptions? options = null)
    {
        return StackSignature.FromStackTraceText(FindingKind.UnexpectedException, "System.InvalidOperationException", trace, options);
    }

    // ------------------------------------------------------------------ real exceptions

    [TestMethod]
    public void Create_NestedCalls_ListsInnermostFrameFirst()
    {
        StackSignature signature = SignatureOf(() => Throwers.Outer());

        CollectionAssert.AreEqual(
            new[] { "PowerSharp.Fuzz.Tests.Fixtures.Throwers.Inner", "PowerSharp.Fuzz.Tests.Fixtures.Throwers.Outer" },
            signature.Frames.ToArray());
        Assert.AreEqual("System.IndexOutOfRangeException", signature.ExceptionType);
        Assert.AreEqual(FindingKind.UnexpectedException, signature.Kind);
    }

    [TestMethod]
    public void Create_ExceptionMessage_IsNotPartOfTheSignature()
    {
        StackSignature first = SignatureOf(() => Throwers.Inner());
        var second = StackSignature.Create(FindingKind.UnexpectedException, Catch(() => Throwers.Inner()), s_fixtures);

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.Hash, second.Hash);
        Assert.DoesNotContain("12345", first.Text, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Create_Recursion_CollapsesRepeatedFrames()
    {
        StackSignature shallow = SignatureOf(() => Throwers.Recurse(2));
        StackSignature deep = SignatureOf(() => Throwers.Recurse(200));

        CollectionAssert.AreEqual(new[] { "PowerSharp.Fuzz.Tests.Fixtures.Throwers.Recurse" }, deep.Frames.ToArray());
        Assert.AreEqual(shallow.Hash, deep.Hash);
    }

    [TestMethod]
    public void Create_StaticLambda_UsesTheEnclosingMethod()
    {
        StackSignature signature = SignatureOf(() => Throwers.ThroughLambda());

        CollectionAssert.AreEqual(new[] { "PowerSharp.Fuzz.Tests.Fixtures.Throwers.ThroughLambda" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void Create_ClosureLambda_UsesTheEnclosingMethod()
    {
        StackSignature signature = SignatureOf(() => Throwers.ThroughClosure(7));

        CollectionAssert.AreEqual(new[] { "PowerSharp.Fuzz.Tests.Fixtures.Throwers.ThroughClosure" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void Create_LocalFunction_AppendsTheLocalName()
    {
        StackSignature signature = SignatureOf(() => Throwers.ThroughLocalFunction());

        CollectionAssert.AreEqual(
            new[] { "PowerSharp.Fuzz.Tests.Fixtures.Throwers.ThroughLocalFunction.Local", "PowerSharp.Fuzz.Tests.Fixtures.Throwers.ThroughLocalFunction" },
            signature.Frames.ToArray());
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Create_AsyncMethod_FoldsTheStateMachineIntoTheMethod()
    {
        StackSignature signature = SignatureOf(() => Throwers.ThroughAsync().GetAwaiter().GetResult());

        Assert.AreEqual("PowerSharp.Fuzz.Tests.Fixtures.Throwers.ThroughAsync", signature.Frames[0]);
        Assert.IsFalse(signature.Text.Contains('<', StringComparison.Ordinal), signature.Text);
        Assert.IsFalse(signature.Text.Contains("MoveNext", StringComparison.Ordinal), signature.Text);
    }

    [TestMethod]
    public void Create_Iterator_FoldsTheStateMachineIntoTheMethod()
    {
        StackSignature signature = SignatureOf(() => Throwers.Drain(Throwers.ThroughIterator()));

        Assert.AreEqual("PowerSharp.Fuzz.Tests.Fixtures.Throwers.ThroughIterator", signature.Frames[0]);
        Assert.IsFalse(signature.Text.Contains('<', StringComparison.Ordinal), signature.Text);
    }

    [TestMethod]
    public void Create_GenericTypeAndMethod_DropsArityAndArguments()
    {
        StackSignature signature = SignatureOf(() => Throwers.ThroughGeneric());

        Assert.AreEqual("PowerSharp.Fuzz.Tests.Fixtures.Box.Fail", signature.Frames[0]);
        Assert.IsFalse(signature.Text.Contains('`', StringComparison.Ordinal), signature.Text);
        Assert.IsFalse(signature.Text.Contains('[', StringComparison.Ordinal), signature.Text);
    }

    [TestMethod]
    public void Create_GenericExceptionType_DropsArityAndArguments()
    {
        StackSignature signature = SignatureOf(() => Throwers.ThroughGenericException());

        Assert.AreEqual("PowerSharp.Fuzz.Tests.Fixtures.GenericFailure", signature.ExceptionType);
    }

    [TestMethod]
    public void Create_ReflectionInvocation_UsesTheInnerException()
    {
        MethodInfo inner = typeof(Throwers).GetMethod(nameof(Throwers.Inner))!;

        StackSignature viaReflection = SignatureOf(() => inner.Invoke(null, null));
        StackSignature direct = SignatureOf(() => Throwers.Inner());

        Assert.AreEqual(direct, viaReflection);
    }

    [TestMethod]
    public void Create_TaskWithOneFailure_UsesTheInnerException()
    {
        StackSignature viaTask = SignatureOf(() => Task.Run(() => Throwers.Inner()).Wait());
        StackSignature direct = SignatureOf(() => Throwers.Inner());

        Assert.AreEqual(direct, viaTask);
    }

    [TestMethod]
    public void Create_DifferentKind_GivesADifferentHash()
    {
        Exception exception = Catch(() => Throwers.Inner());

        var unexpected = StackSignature.Create(FindingKind.UnexpectedException, exception, s_fixtures);
        var assertion = StackSignature.Create(FindingKind.DebugAssertion, exception, s_fixtures);

        Assert.AreNotEqual(unexpected.Hash, assertion.Hash);
    }

    [TestMethod]
    public void Create_DefaultOptions_LeavesOutTheHarnessFrames()
    {
        // The test methods and the fixtures sit in PowerSharp.Fuzz.Tests, which the defaults treat as harness; the signature keeps only the exception type.
        var signature = StackSignature.Create(FindingKind.UnexpectedException, Catch(() => Throwers.Outer()));

        Assert.IsEmpty(signature.Frames);
        Assert.AreEqual("System.IndexOutOfRangeException", signature.ExceptionType);
    }

    // ------------------------------------------------------------------ text traces

    [TestMethod]
    public void FromStackTraceText_LineNumbersAndPaths_DoNotChangeTheSignature()
    {
        const string One = """
               at PowerSharp.Packaging.Zip.ZipReader.ReadEntry(Int32 index) in C:\work\src\ZipReader.cs:line 120
               at PowerSharp.Packaging.Zip.ZipReader.Open(Stream stream) in C:\work\src\ZipReader.cs:line 40
            """;
        const string Two = """
               at PowerSharp.Packaging.Zip.ZipReader.ReadEntry(Int32 index) in /home/ci/build/src/ZipReader.cs:line 7
               at PowerSharp.Packaging.Zip.ZipReader.Open(Stream stream) in /home/ci/build/src/ZipReader.cs:line 903
            """;

        StackSignature first = FromText(One);
        StackSignature second = FromText(Two);

        CollectionAssert.AreEqual(
            new[] { "PowerSharp.Packaging.Zip.ZipReader.ReadEntry", "PowerSharp.Packaging.Zip.ZipReader.Open" },
            first.Frames.ToArray());
        Assert.AreEqual(first.Hash, second.Hash);
    }

    [TestMethod]
    public void FromStackTraceText_DifferentMethod_GivesADifferentHash()
    {
        StackSignature read = FromText("   at PowerSharp.Packaging.Zip.ZipReader.ReadEntry(Int32 index)");
        StackSignature open = FromText("   at PowerSharp.Packaging.Zip.ZipReader.Open(Stream stream)");

        Assert.AreNotEqual(read.Hash, open.Hash);
    }

    [TestMethod]
    public void FromStackTraceText_OnlyPowerSharpFramesCount_AndHarnessFramesDoNot()
    {
        const string Trace = """
               at System.Collections.Generic.List`1.get_Item(Int32 index)
               at PowerSharp.Text.Layout.LineBreaker.Break(ReadOnlySpan`1 text) in C:\a.cs:line 5
               at PowerSharp.Fuzz.Targets.TextTarget.Run(ReadOnlySpan`1 input, OperationScope scope)
               at PowerSharp.Fuzz.Engine.RunOne(Byte[] input)
               at System.Threading.Tasks.Task.Run()
            """;

        StackSignature signature = FromText(Trace);

        CollectionAssert.AreEqual(new[] { "PowerSharp.Text.Layout.LineBreaker.Break" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_NoPowerSharpFrame_FallsBackToTheInnermostFrames()
    {
        const string Trace = """
               at System.Collections.Generic.List`1.get_Item(Int32 index)
               at System.Linq.Enumerable.ElementAt[TSource](IEnumerable`1 source, Int32 index)
               at System.Linq.Enumerable.First[TSource](IEnumerable`1 source)
               at System.Linq.Enumerable.Last[TSource](IEnumerable`1 source)
               at Program.Main()
            """;

        StackSignature signature = FromText(Trace);

        CollectionAssert.AreEqual(
            new[] { "System.Collections.Generic.List.get_Item", "System.Linq.Enumerable.ElementAt", "System.Linq.Enumerable.First" },
            signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_MoreFramesThanTheLimit_KeepsTheInnermost()
    {
        string trace = string.Join('\n', Enumerable.Range(0, 12).Select(i => $"   at PowerSharp.X.Chain.Step{i}()"));

        StackSignature signature = FromText(trace);

        Assert.HasCount(StackSignatureOptions.Default.MaxFrames, signature.Frames);
        Assert.AreEqual("PowerSharp.X.Chain.Step0", signature.Frames[0]);
        Assert.AreEqual("PowerSharp.X.Chain.Step4", signature.Frames[^1]);
    }

    [TestMethod]
    public void FromStackTraceText_AsyncStateMachine_BecomesTheDeclaredMethod()
    {
        StackSignature signature = FromText("   at PowerSharp.X.Reader+<ReadAsync>d__7.MoveNext()\n   at PowerSharp.X.Reader+<>c__DisplayClass3_0+<<Run>b__0>d.MoveNext()");

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Reader.ReadAsync", "PowerSharp.X.Reader.Run" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_NestedStateMachineType_BecomesTheDeclaredMethod()
    {
        StackSignature signature = FromText("   at PowerSharp.X.Reader+<ReadAsync>d__7.MoveNext()");

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Reader.ReadAsync" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_LambdaAndEnclosingMethod_AreOneFrame()
    {
        const string Trace = """
               at PowerSharp.X.Reader+<>c__DisplayClass3_0.<Parse>b__0(Int32 x)
               at PowerSharp.X.Reader+<>c.<Parse>b__3_1(Int32 y)
               at PowerSharp.X.Reader.Parse(String text)
            """;

        StackSignature signature = FromText(Trace);

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Reader.Parse" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_LocalFunctionIncludingAsyncOne_NamesTheLocal()
    {
        StackSignature signature = FromText("   at PowerSharp.X.Reader.<Parse>g__Local|3_0(Int32 x)\n   at PowerSharp.X.Reader+<<Run>g__LocalAsync|1_0>d.MoveNext()");

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Reader.Parse.Local", "PowerSharp.X.Reader.Run.LocalAsync" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_GenericTypesAndMethods_DropArityAndArguments()
    {
        const string Trace = """
               at PowerSharp.X.Cache`2.Get[TKey](TKey key)
               at PowerSharp.X.Cache`2.Add[List`1[System.Int32]](List`1 value)
            """;

        StackSignature signature = FromText(Trace);

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Cache.Get", "PowerSharp.X.Cache.Add" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_ConstructorsAndPropertyAccessors_KeepTheirMetadataNames()
    {
        const string Trace = """
               at PowerSharp.X.Reader..ctor(Int32 size)
               at PowerSharp.X.Reader..cctor()
               at PowerSharp.X.Reader.get_Length()
            """;

        StackSignature signature = FromText(Trace);

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Reader..ctor", "PowerSharp.X.Reader..cctor", "PowerSharp.X.Reader.get_Length" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_LinesThatAreNotFrames_AreIgnored()
    {
        const string Trace = """
            --- End of stack trace from previous location ---
               at PowerSharp.X.Reader.Read()
               --- End of inner exception stack trace ---
            Unhandled exception. System.InvalidOperationException: at the end of at (
            """;

        StackSignature signature = FromText(Trace);

        CollectionAssert.AreEqual(new[] { "PowerSharp.X.Reader.Read" }, signature.Frames.ToArray());
    }

    [TestMethod]
    public void FromStackTraceText_NullOrEmptyTrace_GivesAnEmptySignatureOfTheKind()
    {
        var none = StackSignature.FromStackTraceText(FindingKind.TimeBudgetExceeded, null, null);
        var empty = StackSignature.FromStackTraceText(FindingKind.TimeBudgetExceeded, null, string.Empty);

        Assert.IsEmpty(none.Frames);
        Assert.IsNull(none.ExceptionType);
        Assert.AreEqual(none, empty);
    }

    [TestMethod]
    public void FromStackTraceText_ExceptionTypeWithGenericsAndNesting_IsNormalized()
    {
        var signature = StackSignature.FromStackTraceText(FindingKind.UnexpectedException, "PowerSharp.X.Outer`1+Failure[[System.Int32, System.Private.CoreLib]]", null);

        Assert.AreEqual("PowerSharp.X.Outer.Failure", signature.ExceptionType);
    }

    // ------------------------------------------------------------------ text form

    [TestMethod]
    public void Text_Signature_HasTheCanonicalForm()
    {
        StackSignature signature = FromText("   at PowerSharp.X.Reader.Read(Int32 i) in C:\\a.cs:line 3\n   at PowerSharp.X.Reader.Open()");

        Assert.AreEqual(
            "kind: UnexpectedException\nexception: System.InvalidOperationException\nat PowerSharp.X.Reader.Read\nat PowerSharp.X.Reader.Open\n",
            signature.Text);
        Assert.AreEqual(signature.Text, signature.ToString());
    }

    [TestMethod]
    public void Hash_Signature_IsSixteenLowercaseHexDigitsAndStable()
    {
        StackSignature signature = FromText("   at PowerSharp.X.Reader.Read(Int32 i)\n   at PowerSharp.X.Reader.Open()");

        Assert.HasCount(StackSignature.HashLength, signature.Hash);
        Assert.IsTrue(signature.Hash.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')), signature.Hash);
        // SHA-256 of the canonical text; this value changing means every stored finding folder would be renamed.
        Assert.AreEqual("cb6cd3ddac5f415a", signature.Hash);
    }

    [TestMethod]
    public void Parse_TextOfASignature_RoundTrips()
    {
        StackSignature written = FromText("   at PowerSharp.X.Reader.Read(Int32 i)\n   at PowerSharp.X.Reader.Open()");
        var noException = StackSignature.FromStackTraceText(FindingKind.TimeBudgetExceeded, null, null);

        Assert.AreEqual(written, StackSignature.Parse(written.Text));
        Assert.AreEqual(written.Hash, StackSignature.Parse(written.Text).Hash);
        Assert.AreEqual(noException, StackSignature.Parse(noException.Text));
        Assert.IsNull(StackSignature.Parse(noException.Text).ExceptionType);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("kind: UnexpectedException\n")]
    [DataRow("kind: Nothing\nexception: -\n")]
    [DataRow("kind: 3\nexception: -\n")]
    [DataRow("kind: UnexpectedException\nexception: -\nat\n")]
    [DataRow("kind: UnexpectedException\nexception: -\nin X.Y\n")]
    [DataRow("kind: UnexpectedException\nexception: -")]
    [DataRow("kind: UnexpectedException\r\nexception: -\r\n")]
    public void Parse_NotTheCanonicalForm_Throws(string text)
    {
        Assert.Throws<FormatException>(() => StackSignature.Parse(text));
    }

    [TestMethod]
    public void Equals_SameText_IsEqualAndHashesAlike()
    {
        StackSignature first = FromText("   at PowerSharp.X.Reader.Read()");
        StackSignature second = FromText("   at PowerSharp.X.Reader.Read() in C:\\other.cs:line 9");

        Assert.IsTrue(first.Equals(second));
        Assert.IsTrue(first.Equals((object)second));
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.IsFalse(first.Equals(null));
        Assert.IsFalse(first.Equals("text"));
    }

    [TestMethod]
    public void Options_OutOfRangeLimits_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StackSignatureOptions { MaxFrames = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new StackSignatureOptions { FallbackFrames = 0 });
    }

    [TestMethod]
    public void NormalizeFrame_OnlyGeneratedSegments_ReturnsNull()
    {
        Assert.IsNull(StackSignature.NormalizeFrame("<>c", "<M>b__0_0"));
    }
}
