// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Options;

/// <summary>Tests of the options conventions of spec 01 section 7 (T01.08.01, IR-ARC-005, IR-ARC-009).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-005")]
[Requirement("IR-TXT-006")]
public sealed class OptionsTests
{
    private static readonly Type[] s_coreOptionsTypes = [typeof(LoadOptions), typeof(SaveOptions), typeof(CreateOptions)];

    // ---- Defaults ----

    [TestMethod]
    [Requirement("IR-ARC-009")]
    public void TimeProvider_DefaultOfEveryOptionsType_IsTimeProviderSystem()
    {
        Assert.AreSame(TimeProvider.System, new LoadOptions().TimeProvider);
        Assert.AreSame(TimeProvider.System, new SaveOptions().TimeProvider);
        Assert.AreSame(TimeProvider.System, new CreateOptions().TimeProvider);
    }

    [TestMethod]
    [Requirement("IR-ARC-009")]
    public void UpdateModifiedTime_Default_IsFalse()
    {
        Assert.IsFalse(new SaveOptions().UpdateModifiedTime);
    }

    // ---- With copies and equality ----

    [TestMethod]
    public void With_TimeProvider_CopiesAndLeavesTheOriginalUnchanged()
    {
        var clock = new TestClock();
        var original = new LoadOptions();

        LoadOptions copy = original with { TimeProvider = clock };

        Assert.AreNotSame(original, copy);
        Assert.AreSame(clock, copy.TimeProvider);
        Assert.AreSame(TimeProvider.System, original.TimeProvider);
    }

    [TestMethod]
    public void With_UpdateModifiedTime_CopiesSaveOptionsAndKeepsOtherMembers()
    {
        var clock = new TestClock();
        SaveOptions original = new() { TimeProvider = clock };

        SaveOptions copy = original with { UpdateModifiedTime = true };

        Assert.IsTrue(copy.UpdateModifiedTime);
        Assert.IsFalse(original.UpdateModifiedTime);
        Assert.AreSame(clock, copy.TimeProvider);
    }

    [TestMethod]
    public void Equality_SameValues_AreEqualAndDifferentValuesAreNot()
    {
        var clock = new TestClock();

        Assert.AreEqual(new SaveOptions(), new SaveOptions());
        Assert.AreEqual(new SaveOptions { TimeProvider = clock, UpdateModifiedTime = true }, new SaveOptions { TimeProvider = clock, UpdateModifiedTime = true });
        Assert.AreNotEqual(new SaveOptions(), new SaveOptions { UpdateModifiedTime = true });
        Assert.AreNotEqual(new LoadOptions(), new LoadOptions { TimeProvider = clock });
    }

    // ---- Validation ----

    [TestMethod]
    public void Validate_Defaults_DoNotThrow()
    {
        new LoadOptions().Validate();
        new SaveOptions().Validate();
        new CreateOptions().Validate();
        new SaveOptions { UpdateModifiedTime = true, TimeProvider = new TestClock() }.Validate();
    }

    [TestMethod]
    public void Validate_NullTimeProvider_ThrowsArgumentExceptionNamingTheProperty()
    {
        OptionsBase[] options =
        [
            new LoadOptions { TimeProvider = null! },
            new SaveOptions { TimeProvider = null! },
            new CreateOptions { TimeProvider = null! },
        ];

        foreach (OptionsBase candidate in options)
        {
            ArgumentException thrown = Assert.Throws<ArgumentException>(candidate.Validate);

            Assert.AreEqual("TimeProvider", thrown.ParamName, candidate.GetType().Name);
            StringAssert.Contains(thrown.Message, "TimeProvider", StringComparison.Ordinal);
        }
    }

    // ---- Conventions of every options type ----

    [TestMethod]
    public void Convention_CoreOptions_DeriveFromOptionsBase()
    {
        foreach (Type type in s_coreOptionsTypes)
        {
            Assert.IsTrue(typeof(OptionsBase).IsAssignableFrom(type), type.Name);
        }
    }

    [TestMethod]
    public void Convention_EveryPublicOptionsType_IsASealedRecordWithInitOnlyPropertiesAndNoCancellationToken()
    {
        Type[] optionsTypes = typeof(LoadOptions).Assembly.GetExportedTypes()
            .Concat(typeof(OptionsBase).Assembly.GetExportedTypes())
            .Where(type => type.IsClass && type.Name.EndsWith("Options", StringComparison.Ordinal))
            .ToArray();

        Assert.IsNotEmpty(optionsTypes);
        foreach (Type type in optionsTypes)
        {
            // The options of a transition are a closed family: an abstract record with a sealed one for each kind of transition (spec 20 section 3.7).
            Assert.IsTrue(type.IsSealed || type == typeof(PowerSharp.Transitions.TransitionOptions), type.FullName + " must be sealed.");
            Assert.IsNotNull(type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance), type.FullName + " must be a record.");
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Assert.AreNotEqual(typeof(CancellationToken), property.PropertyType, type.FullName + "." + property.Name + ": the cancellation token is a method parameter, not an option.");
                MethodInfo? setter = property.SetMethod;
                if (setter is not null && setter.IsPublic)
                {
                    Assert.IsTrue(
                        setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)),
                        type.FullName + "." + property.Name + " must be init-only.");
                }
            }
        }
    }

    [TestMethod]
    public void Convention_CoreOptions_AreInTheRootNamespaceOfTheCoreAssembly()
    {
        foreach (Type type in s_coreOptionsTypes)
        {
            Assert.AreEqual("PowerSharp", type.Namespace, type.Name);
            Assert.AreEqual("PowerSharp", type.Assembly.GetName().Name, type.Name);
        }
    }

    [TestMethod]
    public void Convention_OptionsBase_IsAbstractRecordInPrimitivesWithAbstractValidate()
    {
        Type type = typeof(OptionsBase);

        Assert.IsTrue(type.IsAbstract);
        Assert.AreEqual("PowerSharp.Primitives", type.Assembly.GetName().Name);
        Assert.IsTrue(type.GetMethod("Validate")!.IsAbstract);
    }
}
