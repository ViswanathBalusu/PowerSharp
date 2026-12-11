// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.Serialization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Errors;

/// <summary>Tests of the exception hierarchy of spec 01 section 10 (T01.08.02, IR-ARC-006).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-006")]
public sealed class ExceptionTests
{
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PS0610");

    private static readonly Type[] DerivedTypes =
    [
        typeof(UnsupportedFormatException),
        typeof(CorruptDocumentException),
        typeof(EncryptedDocumentException),
        typeof(InvalidPasswordException),
        typeof(ResourceLimitExceededException),
        typeof(FeatureNotSupportedException),
    ];

    private static IEnumerable<Type> AllTypes => DerivedTypes.Append(typeof(PowerSharpException));

    [TestMethod]
    public void Hierarchy_EveryDerivedType_DerivesDirectlyFromPowerSharpException()
    {
        foreach (Type type in DerivedTypes)
        {
            Assert.AreSame(typeof(PowerSharpException), type.BaseType, type.Name);
        }

        Assert.AreSame(typeof(Exception), typeof(PowerSharpException).BaseType);
    }

    [TestMethod]
    public void Hierarchy_EveryType_IsPublicAndLivesInTheDiagnosticsNamespaceOfPrimitives()
    {
        foreach (Type type in AllTypes)
        {
            Assert.IsTrue(type.IsPublic, type.Name);
            Assert.AreEqual("PowerSharp.Primitives.Diagnostics", type.Namespace, type.Name);
            Assert.AreEqual("PowerSharp.Primitives", type.Assembly.GetName().Name, type.Name);
        }
    }

    [TestMethod]
    public void Hierarchy_DerivedTypes_AreSealedAndTheBaseIsExtensible()
    {
        foreach (Type type in DerivedTypes)
        {
            Assert.IsTrue(type.IsSealed, type.Name);
        }

        Assert.IsFalse(typeof(PowerSharpException).IsSealed);
        Assert.IsFalse(typeof(PowerSharpException).IsAbstract);
    }

    [TestMethod]
    public void Design_EveryType_IsFreeOfBinarySerialization()
    {
        foreach (Type type in AllTypes)
        {
#pragma warning disable SYSLIB0050 // The test proves that the obsolete formatter-based serialization is not opted into.
            Assert.IsFalse(type.IsSerializable, type.Name + " must not be [Serializable].");
#pragma warning restore SYSLIB0050
            foreach (ConstructorInfo constructor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Assert.IsFalse(
                    constructor.GetParameters().Any(parameter => parameter.ParameterType == typeof(SerializationInfo)),
                    type.Name + " must not declare a serialization constructor.");
            }
        }
    }

    [TestMethod]
    public void Catch_AnyDerivedType_IsCaughtAsPowerSharpException()
    {
        PowerSharpException[] exceptions =
        [
            new UnsupportedFormatException(s_code, "format"),
            new CorruptDocumentException(s_code, "reason"),
            new EncryptedDocumentException(s_code, "encrypted"),
            new InvalidPasswordException(s_code, "password"),
            new ResourceLimitExceededException("MaxImagePixels", 1, 2),
            new FeatureNotSupportedException(s_code, "feature"),
        ];

        foreach (PowerSharpException exception in exceptions)
        {
            try
            {
                throw exception;
            }
            catch (PowerSharpException caught)
            {
                Assert.AreSame(exception, caught);
            }
        }
    }

    [TestMethod]
    public void Constructors_MessageAndInnerException_AreKept()
    {
        var inner = new InvalidOperationException("inner");

        Assert.AreEqual("m", new PowerSharpException(s_code, "m").Message);
        Assert.IsNull(new PowerSharpException(s_code, "m").InnerException);
        Assert.AreSame(inner, new PowerSharpException(s_code, "m", innerException: inner).InnerException);
        Assert.AreEqual("u", new UnsupportedFormatException(s_code, "u", innerException: inner).Message);
        Assert.AreSame(inner, new UnsupportedFormatException(s_code, "u", innerException: inner).InnerException);
        Assert.AreEqual("e", new EncryptedDocumentException(s_code, "e").Message);
        Assert.AreSame(inner, new EncryptedDocumentException(s_code, "e", innerException: inner).InnerException);
        Assert.AreEqual("p", new InvalidPasswordException(s_code, "p").Message);
        Assert.AreSame(inner, new InvalidPasswordException(s_code, "p", innerException: inner).InnerException);
        Assert.AreEqual("f", new FeatureNotSupportedException(s_code, "f").Message);
        Assert.AreSame(inner, new FeatureNotSupportedException(s_code, "f", innerException: inner).InnerException);
    }

    // ---- CorruptDocumentException ----

    [TestMethod]
    public void CorruptDocument_PartOffsetAndReason_AreExposed()
    {
        var inner = new FormatException("xml");

        var exception = new CorruptDocumentException(s_code, "Unexpected end of element.", "/ppt/slides/slide1.xml", 1234, inner);

        Assert.AreEqual("Unexpected end of element.", exception.Reason);
        Assert.AreEqual("/ppt/slides/slide1.xml", exception.PartName);
        Assert.AreEqual(1234L, exception.Offset);
        Assert.AreSame(inner, exception.InnerException);
        Assert.AreEqual("Unexpected end of element. (part '/ppt/slides/slide1.xml', offset 1234)", exception.Message);
    }

    [TestMethod]
    public void CorruptDocument_ReasonOnly_UsesTheReasonAsMessage()
    {
        var exception = new CorruptDocumentException(s_code, "Not a package.");

        Assert.AreEqual("Not a package.", exception.Message);
        Assert.IsNull(exception.PartName);
        Assert.IsNull(exception.Offset);
    }

    [TestMethod]
    public void CorruptDocument_PartWithoutOffset_NamesOnlyThePart()
    {
        var exception = new CorruptDocumentException(s_code, "Missing relationship target.", partName: "/ppt/_rels/presentation.xml.rels");

        Assert.AreEqual("Missing relationship target. (part '/ppt/_rels/presentation.xml.rels')", exception.Message);
        Assert.IsNull(exception.Offset);
    }

    [TestMethod]
    public void CorruptDocument_OffsetWithoutPart_NamesOnlyTheOffsetWithoutGrouping()
    {
        var exception = new CorruptDocumentException(s_code, "Bad compound file header.", offset: 1234567);

        Assert.AreEqual("Bad compound file header. (offset 1234567)", exception.Message);
        Assert.IsNull(exception.PartName);
    }

    [TestMethod]
    public void CorruptDocument_OffsetZero_IsAValidOffset()
    {
        var exception = new CorruptDocumentException(s_code, "Bad signature.", "/x", 0);

        Assert.AreEqual(0L, exception.Offset);
        StringAssert.EndsWith(exception.Message, "offset 0)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void CorruptDocument_NegativeOffset_ThrowsArgumentOutOfRange()
    {
        ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() => new CorruptDocumentException(s_code, "r", "/x", -1));

        Assert.AreEqual("offset", thrown.ParamName);
    }

    [TestMethod]
    public void CorruptDocument_NullReason_ThrowsArgumentNull()
    {
        ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => new CorruptDocumentException(s_code, null!));

        Assert.AreEqual("reason", thrown.ParamName);
    }

    // ---- ResourceLimitExceededException ----

    [TestMethod]
    public void ResourceLimit_NameConfiguredAndObservedValue_AreExposed()
    {
        var inner = new OverflowException();

        var exception = new ResourceLimitExceededException("MaxImagePixels", 100_000_000, 250_000_000, inner);

        Assert.AreEqual("MaxImagePixels", exception.LimitName);
        Assert.AreEqual(100_000_000L, exception.ConfiguredValue);
        Assert.AreEqual(250_000_000L, exception.ObservedValue);
        Assert.AreSame(inner, exception.InnerException);
    }

    [TestMethod]
    public void ResourceLimit_Message_NamesTheLimitAndBothValuesWithoutGrouping()
    {
        var exception = new ResourceLimitExceededException("MaxEntryUncompressedBytes", 1048576, 2097152);

        Assert.AreEqual("The limit 'MaxEntryUncompressedBytes' was exceeded: observed 2097152, configured 1048576.", exception.Message);
    }

    [TestMethod]
    public void ResourceLimit_LargeValues_KeepFullPrecision()
    {
        var exception = new ResourceLimitExceededException("MaxTotalBytes", long.MaxValue - 1, long.MaxValue);

        Assert.AreEqual(long.MaxValue - 1, exception.ConfiguredValue);
        Assert.AreEqual(long.MaxValue, exception.ObservedValue);
    }

    [TestMethod]
    public void ResourceLimit_NullLimitName_ThrowsArgumentNull()
    {
        ArgumentNullException thrown = Assert.Throws<ArgumentNullException>(() => new ResourceLimitExceededException(null!, 1, 2));

        Assert.AreEqual("limitName", thrown.ParamName);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void ResourceLimit_BlankLimitName_ThrowsArgumentException(string limitName)
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(() => new ResourceLimitExceededException(limitName, 1, 2));

        Assert.AreEqual("limitName", thrown.ParamName);
    }
}
