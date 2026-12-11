// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Diagnostics;

/// <summary>Tests of the diagnostic model types of spec 05 section 3.1 (T05.01.01, FR-DIA-001 to FR-DIA-009, FR-DIA-020).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DiagnosticModelTests
{
    private static Diagnostic Sample()
    {
        return new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0411"),
            Severity = DiagnosticSeverity.Info,
            Category = DiagnosticCategory.MinorFormattingLoss,
            Message = "The value 99 of val is outside the range of ST_Percentage and was clamped to 100.",
        };
    }

    [TestMethod]
    [Requirement("FR-DIA-003")]
    public void Severity_Values_OrderInfoWarningError()
    {
        Assert.AreEqual(1, (int)DiagnosticSeverity.Info);
        Assert.AreEqual(2, (int)DiagnosticSeverity.Warning);
        Assert.AreEqual(3, (int)DiagnosticSeverity.Error);
        CollectionAssert.AreEqual(
            new[] { DiagnosticSeverity.Info, DiagnosticSeverity.Warning, DiagnosticSeverity.Error },
            Enum.GetValues<DiagnosticSeverity>().Order().ToArray());
        Assert.AreEqual(3, Enum.GetValues<DiagnosticSeverity>().Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-004")]
    public void Category_Values_AreTheThirteenOfTheSpecInOrder()
    {
        string[] expected =
        [
            "SourceCorruption", "DataLoss", "MajorFormattingLoss", "MinorFormattingLoss", "Compatibility",
            "UnexpectedContent", "NotImplemented", "KnownIssue", "Security", "Limits", "Signature", "Obsolete",
            "Performance",
        ];

        CollectionAssert.AreEqual(expected, Enum.GetNames<DiagnosticCategory>());
        Assert.AreEqual(13, Enum.GetValues<DiagnosticCategory>().Length);
    }

    [TestMethod]
    [Requirement("FR-DIA-002")]
    public void CodeKind_Values_AreDiagnosticOperationErrorAndLintRule()
    {
        NameAssert.InOrder(Enum.GetNames<DiagnosticCodeKind>(), "Diagnostic", "OperationError", "LintRule");
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Action_Values_AreContinueAndAbort()
    {
        NameAssert.InOrder(Enum.GetNames<DiagnosticAction>(), "Continue", "Abort");
        Assert.AreEqual(0, (int)DiagnosticAction.Continue);
    }

    [TestMethod]
    [Requirement("FR-DIA-001")]
    public void Diagnostic_RequiredMembersOnly_HasDefaultsForTheOptionalOnes()
    {
        Diagnostic diagnostic = Sample();

        Assert.IsNull(diagnostic.Location);
        Assert.IsNull(diagnostic.ElementRef);
        Assert.AreEqual(1, diagnostic.Occurrences);
        Assert.IsFalse(diagnostic.Arguments.IsDefault);
        Assert.IsTrue(diagnostic.Arguments.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-DIA-001")]
    public void Diagnostic_CarriesEveryMemberOfTheSpec()
    {
        var location = new DiagnosticLocation("/ppt/slides/slide1.xml", Line: 12, Column: 40);
        ImmutableArray<KeyValuePair<string, string>> arguments =
        [
            new("value", "99"),
            new("attribute", "val"),
        ];

        Diagnostic diagnostic = Sample() with
        {
            Location = location,
            Arguments = arguments,
            ElementRef = "slide:1/shape:3",
            Occurrences = 4,
        };

        Assert.AreEqual("PS0411", diagnostic.Code.Value);
        Assert.AreSame(location, diagnostic.Location);
        Assert.AreEqual(2, diagnostic.Arguments.Length);
        Assert.AreEqual("slide:1/shape:3", diagnostic.ElementRef);
        Assert.AreEqual(4, diagnostic.Occurrences);
    }

    [TestMethod]
    [Requirement("FR-DIA-001")]
    public void Diagnostic_MissingRequiredMember_IsEnforcedByTheCompilerAttribute()
    {
        string[] required =
        [
            nameof(Diagnostic.Code), nameof(Diagnostic.Severity), nameof(Diagnostic.Category), nameof(Diagnostic.Message),
        ];

        foreach (PropertyInfo property in typeof(Diagnostic).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            bool isRequired = property.GetCustomAttribute<RequiredMemberAttribute>() is not null;
            Assert.AreEqual(required.Contains(property.Name, StringComparer.Ordinal), isRequired, property.Name);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-009")]
    public void Diagnostic_EveryProperty_IsInitOnly()
    {
        foreach (PropertyInfo property in typeof(Diagnostic).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (property.Name == "EqualityContract")
            {
                continue;
            }

            MethodInfo setter = property.SetMethod!;
            Assert.IsNotNull(setter, property.Name);
            bool initOnly = setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit));
            Assert.IsTrue(initOnly, property.Name + " must be init-only");
        }

        Assert.IsTrue(typeof(Diagnostic).IsSealed);
    }

    [TestMethod]
    [Requirement("FR-DIA-009")]
    public void Diagnostic_WithExpression_LeavesTheOriginalUnchanged()
    {
        Diagnostic original = Sample();

        Diagnostic changed = original with { Severity = DiagnosticSeverity.Error, Occurrences = 3 };

        Assert.AreEqual(DiagnosticSeverity.Info, original.Severity);
        Assert.AreEqual(1, original.Occurrences);
        Assert.AreEqual(DiagnosticSeverity.Error, changed.Severity);
        Assert.AreNotEqual(original, changed);
        Assert.AreEqual(original, changed with { Severity = DiagnosticSeverity.Info, Occurrences = 1 });
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Sink_DefaultIsEnabled_AcceptsEverySeverity()
    {
        IDiagnosticsSink sink = new ContinueSink();

        foreach (DiagnosticSeverity severity in Enum.GetValues<DiagnosticSeverity>())
        {
            Assert.IsTrue(sink.IsEnabled(severity), severity.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Sink_Implementation_MayDeclineSeveritiesAndAbort()
    {
        var sink = new AbortOnErrorSink();

        Assert.IsFalse(((IDiagnosticsSink)sink).IsEnabled(DiagnosticSeverity.Info));
        Assert.IsTrue(((IDiagnosticsSink)sink).IsEnabled(DiagnosticSeverity.Error));
        Assert.AreEqual(DiagnosticAction.Continue, sink.Report(Sample()));
        Assert.AreEqual(DiagnosticAction.Abort, sink.Report(Sample() with { Severity = DiagnosticSeverity.Error }));
    }

    [TestMethod]
    [Requirement("FR-DIA-020")]
    public void Sink_Interface_HasReportAndIsEnabledOnly()
    {
        MethodInfo[] methods = typeof(IDiagnosticsSink).GetMethods();

        NameAssert.AnyOrder(methods.Select(m => m.Name), "Report", "IsEnabled");
        Assert.AreSame(typeof(DiagnosticAction), typeof(IDiagnosticsSink).GetMethod("Report")!.ReturnType);
        Assert.IsFalse(typeof(IDiagnosticsSink).GetMethod("IsEnabled")!.IsAbstract, "IsEnabled has a default implementation");
        Assert.IsTrue(typeof(IDiagnosticsSink).GetMethod("Report")!.IsAbstract);
    }

    [TestMethod]
    [Requirement("FR-DIA-001")]
    public void Descriptor_Record_HoldsTheRegistryFields()
    {
        var descriptor = new DiagnosticDescriptor(
            DiagnosticCode.Parse("PS0411"),
            "ValueClamped",
            DiagnosticSeverity.Info,
            DiagnosticCategory.MinorFormattingLoss,
            CompositeFormatTemplate.Parse("The value {value} was clamped to {clamped}."),
            "ps0411");

        Assert.AreEqual("PS0411", descriptor.Code.Value);
        Assert.AreEqual("ValueClamped", descriptor.Name);
        Assert.AreEqual(DiagnosticSeverity.Info, descriptor.DefaultSeverity);
        Assert.AreEqual(DiagnosticCategory.MinorFormattingLoss, descriptor.Category);
        NameAssert.InOrder(descriptor.MessageTemplate.PlaceholderNames, "value", "clamped");
        Assert.AreEqual("ps0411", descriptor.HelpAnchor);
    }

    [TestMethod]
    [Requirement("IR-DIA-001")]
    public void Types_AreInThePrimitivesAssemblyAndTheDiagnosticsNamespace()
    {
        Type[] types =
        [
            typeof(Diagnostic), typeof(DiagnosticCode), typeof(DiagnosticCodeKind), typeof(DiagnosticSeverity),
            typeof(DiagnosticCategory), typeof(DiagnosticLocation), typeof(IDiagnosticsSink), typeof(DiagnosticAction),
            typeof(DiagnosticDescriptor), typeof(CompositeFormatTemplate), typeof(MessageText),
        ];

        foreach (Type type in types)
        {
            Assert.AreEqual("PowerSharp.Primitives.Diagnostics", type.Namespace, type.Name);
            Assert.AreEqual("PowerSharp.Primitives", type.Assembly.GetName().Name, type.Name);
            Assert.IsTrue(type.IsPublic, type.Name);
        }
    }

    private sealed class ContinueSink : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return DiagnosticAction.Continue;
        }
    }

    private sealed class AbortOnErrorSink : IDiagnosticsSink
    {
        public DiagnosticAction Report(Diagnostic diagnostic)
        {
            return diagnostic.Severity == DiagnosticSeverity.Error ? DiagnosticAction.Abort : DiagnosticAction.Continue;
        }

        bool IDiagnosticsSink.IsEnabled(DiagnosticSeverity severity)
        {
            return severity >= DiagnosticSeverity.Warning;
        }
    }
}
