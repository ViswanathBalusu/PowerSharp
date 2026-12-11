// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Errors;

/// <summary>
/// Tests of the code and the location on every exception (T05.06.01, FR-DIA-110, FR-DIA-114): each type carries the code it was
/// given, rejects a missing code, keeps the optional location, and builds one-line messages in which document text is truncated and
/// escaped.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-110")]
public sealed class ExceptionCodeTests
{
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PS0610");

    private static readonly DiagnosticLocation s_location = new("/ppt/slides/slide2.xml", ByteOffset: 77, Line: 3, Column: 9, SlideIndex: 1);

    /// <summary>The types whose constructors take the code from the caller, with a factory for each.</summary>
    private static readonly (Type Type, Func<DiagnosticCode, string, DiagnosticLocation?, Exception?, PowerSharpException> Create)[] s_codeFirstTypes =
    [
        (typeof(PowerSharpException), (code, message, location, inner) => new PowerSharpException(code, message, location, inner)),
        (typeof(UnsupportedFormatException), (code, message, location, inner) => new UnsupportedFormatException(code, message, location, inner)),
        (typeof(EncryptedDocumentException), (code, message, location, inner) => new EncryptedDocumentException(code, message, location, inner)),
        (typeof(InvalidPasswordException), (code, message, location, inner) => new InvalidPasswordException(code, message, location, inner)),
        (typeof(FeatureNotSupportedException), (code, message, location, inner) => new FeatureNotSupportedException(code, message, location, inner)),
        (typeof(CorruptDocumentException), (code, message, location, inner) => location is null
            ? new CorruptDocumentException(code, message, innerException: inner)
            : new CorruptDocumentException(code, message, location, inner)),
    ];

    public static IEnumerable<object[]> CodeFirstTypes => s_codeFirstTypes.Select(entry => new object[] { entry.Type });

    private static Func<DiagnosticCode, string, DiagnosticLocation?, Exception?, PowerSharpException> FactoryOf(Type type)
    {
        return s_codeFirstTypes.Single(entry => entry.Type == type).Create;
    }

    // ---- Code ----

    [TestMethod]
    [DynamicData(nameof(CodeFirstTypes))]
    public void Code_EveryCodeFirstType_CarriesTheCodeItWasGiven(Type type)
    {
        PowerSharpException exception = FactoryOf(type)(s_code, "Failed.", null, null);

        Assert.AreEqual(s_code, exception.Code);
        Assert.IsFalse(exception.Code.IsDefault);
        Assert.IsNull(exception.Location);
        Assert.IsNull(exception.InnerException);
        Assert.AreEqual("Failed.", exception.Message);
    }

    [TestMethod]
    [DynamicData(nameof(CodeFirstTypes))]
    public void Code_DifferentCodes_AreKeptApart(Type type)
    {
        var other = DiagnosticCode.Parse("PSA3102");

        Assert.AreEqual(other, FactoryOf(type)(other, "Failed.", null, null).Code);
        Assert.AreEqual(s_code, FactoryOf(type)(s_code, "Failed.", null, null).Code);
    }

    [TestMethod]
    [DynamicData(nameof(CodeFirstTypes))]
    public void Code_DefaultCode_ThrowsArgumentException(Type type)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => FactoryOf(type)(default, "Failed.", null, null));

        Assert.AreEqual("code", thrown.ParamName);
    }

    [TestMethod]
    [DynamicData(nameof(CodeFirstTypes))]
    public void Message_Null_ThrowsArgumentNull(Type type)
    {
        Assert.Throws<ArgumentNullException>(() => FactoryOf(type)(s_code, null!, null, null));
    }

    [TestMethod]
    public void Code_AnyDerivedType_IsReadableThroughTheBaseType()
    {
        PowerSharpException exception = new FeatureNotSupportedException(DiagnosticCode.Parse("PS3117"), "Public-key security handlers are not supported.");

        Assert.AreEqual("PS3117", exception.Code.Value);
        Assert.AreEqual(DiagnosticCodeKind.Diagnostic, exception.Code.Kind);
    }

    [TestMethod]
    public void Code_OperationErrorAndLintCodes_AreAccepted()
    {
        Assert.AreEqual(DiagnosticCodeKind.OperationError, new PowerSharpException(DiagnosticCode.Parse("PSA0401"), "m").Code.Kind);
        Assert.AreEqual(DiagnosticCodeKind.LintRule, new PowerSharpException(DiagnosticCode.Parse("PSL3801"), "m").Code.Kind);
    }

    [TestMethod]
    public void Code_ResourceLimitExceeded_IsPs0511ForEveryLimitButMaxDuration()
    {
        var limit = new ResourceLimitExceededException(LimitIds.MaxImagePixels, 1, 2);
        var time = new ResourceLimitExceededException(LimitIds.MaxDuration, 5000, 5001);

        Assert.AreEqual("PS0511", limit.Code.Value);
        Assert.AreEqual(DiagnosticDescriptors.LimitExceeded.Code, limit.Code);
        Assert.AreEqual("PS0512", time.Code.Value);
        Assert.AreEqual(DiagnosticDescriptors.TimeLimitExceeded.Code, time.Code);
        Assert.IsNull(limit.Location);
    }

    [TestMethod]
    public void Code_DiagnosticAborted_IsPs0504AndTakesTheLocationOfTheCause()
    {
        var cause = new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0411"),
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = "Cause.",
            Location = s_location,
        };

        var exception = new DiagnosticAbortedException(cause);

        Assert.AreEqual("PS0504", exception.Code.Value);
        Assert.AreSame(s_location, exception.Location);
        Assert.AreSame(cause, exception.Diagnostic);
    }

    [TestMethod]
    public void Constructors_PublicConstructorsOfEveryDerivedType_TakeACodeOrFixIt()
    {
        // FR-DIA-110: no public way to build an exception without a code. Only the two types whose spec fixes the code (PS0511 or
        // PS0512, and PS0504) may omit the parameter.
        Type[] codeFixedByType = [typeof(ResourceLimitExceededException), typeof(DiagnosticAbortedException)];

        IEnumerable<Type> types = typeof(PowerSharpException).Assembly.GetTypes()
            .Where(type => type.IsPublic && typeof(PowerSharpException).IsAssignableFrom(type));
        foreach (Type type in types)
        {
            foreach (ConstructorInfo constructor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(c => c.IsPublic || c.IsFamily))
            {
                bool takesCode = constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(DiagnosticCode));
                Assert.IsTrue(takesCode || codeFixedByType.Contains(type), type.Name + " has a constructor without a code: " + constructor);
            }
        }
    }

    // ---- Location ----

    [TestMethod]
    [DynamicData(nameof(CodeFirstTypes))]
    public void Location_WhenGiven_IsKept(Type type)
    {
        PowerSharpException exception = FactoryOf(type)(s_code, "Failed.", s_location, null);

        Assert.AreSame(s_location, exception.Location);
    }

    [TestMethod]
    [DynamicData(nameof(CodeFirstTypes))]
    public void InnerException_WhenGiven_IsKept(Type type)
    {
        var inner = new InvalidOperationException("inner");

        PowerSharpException exception = FactoryOf(type)(s_code, "Failed.", null, inner);

        Assert.AreSame(inner, exception.InnerException);
    }

    // ---- Messages (FR-DIA-114) ----

    [TestMethod]
    [Requirement("FR-DIA-114")]
    [DynamicData(nameof(CodeFirstTypes))]
    public void Message_ControlCharactersAndBidiMarks_AreEscapedOnOneLine(Type type)
    {
        PowerSharpException exception = FactoryOf(type)(s_code, "line one\nline two\ttabbed‮gnp.exe\u0000", null, null);

        Assert.AreEqual("line one\\u000Aline two\\u0009tabbed\\u202Egnp.exe\\u0000", exception.Message);
        Assert.IsFalse(exception.Message.Contains('\n', StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void Message_AlreadySanitizedText_IsNotChangedAgain()
    {
        string sanitized = MessageText.Sanitize("a\nb" + new string('x', 100));

        var exception = new PowerSharpException(s_code, "Value '" + sanitized + "' is bad.");

        Assert.AreEqual("Value '" + sanitized + "' is bad.", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void Message_BaseType_NeverTruncates()
    {
        string message = new('m', 500);

        Assert.AreEqual(message, new PowerSharpException(s_code, message).Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void Message_UnpairedSurrogate_IsEscaped()
    {
        var exception = new PowerSharpException(s_code, "bad \uD800 text");

        Assert.AreEqual("bad \\uD800 text", exception.Message);
    }

    // ---- CorruptDocumentException ----

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void CorruptDocument_LongPartName_IsTruncatedInTheMessageButKeptInTheProperty()
    {
        string partName = "/ppt/slides/" + new string('a', 200) + ".xml";

        var exception = new CorruptDocumentException(s_code, "Unexpected end of element.", partName, 12);

        Assert.AreEqual(partName, exception.PartName);
        Assert.AreEqual(partName, exception.Location!.PartName);
        string expected = "Unexpected end of element. (part '" + partName[..MessageText.MaxValueLength] + MessageText.Ellipsis + "', offset 12)";
        Assert.AreEqual(expected, exception.Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void CorruptDocument_PartNameWithControlCharacters_IsEscapedInTheMessage()
    {
        var exception = new CorruptDocumentException(s_code, "Bad name.", "/ppt/a\nb‮.xml");

        Assert.AreEqual("Bad name. (part '/ppt/a\\u000Ab\\u202E.xml')", exception.Message);
        Assert.AreEqual("/ppt/a\nb‮.xml", exception.PartName);
    }

    [TestMethod]
    [Requirement("FR-DIA-114")]
    public void CorruptDocument_ReasonWithLineBreak_IsEscaped()
    {
        var exception = new CorruptDocumentException(s_code, "first\nsecond");

        Assert.AreEqual("first\\u000Asecond", exception.Message);
        Assert.AreEqual("first\nsecond", exception.Reason);
    }

    [TestMethod]
    public void CorruptDocument_PartAndOffset_BecomeTheLocation()
    {
        var exception = new CorruptDocumentException(s_code, "Bad.", "/ppt/slides/slide1.xml", 1234);

        Assert.AreEqual(new DiagnosticLocation(PartName: "/ppt/slides/slide1.xml", ByteOffset: 1234), exception.Location);
    }

    [TestMethod]
    public void CorruptDocument_OffsetOnly_BecomesALocationWithoutPart()
    {
        var exception = new CorruptDocumentException(s_code, "Bad.", offset: 5);

        Assert.AreEqual(new DiagnosticLocation(ByteOffset: 5), exception.Location);
    }

    [TestMethod]
    public void CorruptDocument_NeitherPartNorOffset_HasNoLocation()
    {
        Assert.IsNull(new CorruptDocumentException(s_code, "Bad.").Location);
    }

    [TestMethod]
    public void CorruptDocument_GivenALocation_KeepsItAndTakesPartAndOffsetFromIt()
    {
        var inner = new FormatException("xml");

        var exception = new CorruptDocumentException(s_code, "Unexpected end.", s_location, inner);

        Assert.AreSame(s_location, exception.Location);
        Assert.AreEqual("/ppt/slides/slide2.xml", exception.PartName);
        Assert.AreEqual(77L, exception.Offset);
        Assert.AreSame(inner, exception.InnerException);
        Assert.AreEqual("Unexpected end. (part '/ppt/slides/slide2.xml', offset 77)", exception.Message);
    }

    [TestMethod]
    public void CorruptDocument_LocationWithoutInnerException_Works()
    {
        var exception = new CorruptDocumentException(s_code, "Unexpected end.", s_location);

        Assert.AreSame(s_location, exception.Location);
        Assert.IsNull(exception.InnerException);
    }

    [TestMethod]
    public void CorruptDocument_LocationWithoutPartOrOffset_UsesTheReasonAsMessage()
    {
        var exception = new CorruptDocumentException(s_code, "Bad slide.", new DiagnosticLocation(SlideIndex: 4));

        Assert.AreEqual("Bad slide.", exception.Message);
        Assert.IsNull(exception.PartName);
        Assert.IsNull(exception.Offset);
        Assert.AreEqual(4, exception.Location!.SlideIndex);
    }

    [TestMethod]
    public void CorruptDocument_NullLocation_ThrowsArgumentNull()
    {
        ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => new CorruptDocumentException(s_code, "Bad.", null!));

        Assert.AreEqual("location", thrown.ParamName);
    }

    [TestMethod]
    public void CorruptDocument_LocationWithNegativeOffset_ThrowsArgumentOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CorruptDocumentException(s_code, "Bad.", new DiagnosticLocation(PartName: "/x", ByteOffset: -1)));
    }

    [TestMethod]
    public void CorruptDocument_DefaultCode_ThrowsArgumentExceptionForTheLocationOverloadToo()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => new CorruptDocumentException(default, "Bad.", s_location));

        Assert.AreEqual("code", thrown.ParamName);
    }

    // ---- Report-before-throw interplay (FR-DIA-112) ----

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void ReportAndThrow_ThrowsTheExceptionWithItsCodeAndLocation()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        var exception = new CorruptDocumentException(s_code, "Central directory is inconsistent.", s_location);

        CorruptDocumentException thrown = Assert.ThrowsExactly<CorruptDocumentException>(
            () => reporter.ReportAndThrow(DiagnosticDescriptors.LimitExceeded, exception, exception.Location, [new("limit", "L"), new("configured", "1"), new("observed", "2")]));

        Assert.AreSame(exception, thrown);
        Assert.AreEqual(s_code, thrown.Code);
        Assert.AreSame(s_location, sink.Diagnostics.Single().Location);
    }
}
