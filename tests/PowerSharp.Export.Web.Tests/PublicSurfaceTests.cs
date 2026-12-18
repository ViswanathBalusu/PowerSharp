// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests;

/// <summary>
/// The shape of the public surface of the web exporters (T30.01.01, IR-WEB-004, ADR-0001): the only public interfaces are the four extension
/// points, and every other public type is a sealed class (a static class counts), a record, a struct, an enumeration or a delegate. The rule
/// is applied to the real assembly, which holds no public type yet, and to a fixture that breaks it in each way, so the test cannot pass by
/// looking at nothing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-WEB-004")]
public sealed class PublicSurfaceTests
{
    private static readonly string[] s_extensionPoints = ["IHtmlBuilder", "IWebTemplateEngine", "IWebTemplate", "IWebOutputSink"];

    private interface IFixtureAllowed;

    private interface IFixtureOther;

    private static List<string> FindViolations(IEnumerable<Type> exportedTypes, IReadOnlyCollection<string> extensionPoints)
    {
        var violations = new List<string>();
        foreach (Type type in exportedTypes)
        {
            if (type.IsInterface)
            {
                if (!extensionPoints.Contains(type.Name, StringComparer.Ordinal))
                {
                    violations.Add(type.FullName + " is a public interface that is not an extension point.");
                }
            }
            else if (type.IsClass && !type.IsSealed && !typeof(Delegate).IsAssignableFrom(type))
            {
                violations.Add(type.FullName + " is a public class that is not sealed.");
            }
        }

        return violations;
    }

    [TestMethod]
    public void WebAssembly_PublicInterfacesAreOnlyTheExtensionPoints_AndOtherClassesAreSealed()
    {
        Assembly web = typeof(WebOptionsValidation).Assembly;

        Assert.AreEqual("PowerSharp.Export.Web", web.GetName().Name);
        Assert.IsEmpty(FindViolations(web.GetExportedTypes(), s_extensionPoints), "The public surface of PowerSharp.Export.Web breaks IR-WEB-004.");
    }

    [TestMethod]
    public void WebOptionsValidation_StaysInternal()
    {
        Assert.IsFalse(typeof(WebOptionsValidation).IsVisible);
    }

    [TestMethod]
    public void Rule_FlagsAnInterfaceThatIsNotAnExtensionPointAndAnOpenClass()
    {
        List<string> violations = FindViolations(
            [typeof(IFixtureAllowed), typeof(IFixtureOther), typeof(OpenFixture), typeof(SealedFixture), typeof(StaticFixture), typeof(IEquatable<int>), typeof(DayOfWeek), typeof(Action)],
            ["IFixtureAllowed"]);

        Assert.HasCount(3, violations);
        Assert.IsTrue(violations.Any(static v => v.Contains("IFixtureOther", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static v => v.Contains("OpenFixture", StringComparison.Ordinal)));
        Assert.IsTrue(violations.Any(static v => v.Contains("IEquatable", StringComparison.Ordinal)));
    }

    private class OpenFixture;

    private sealed class DerivedFixture : OpenFixture;

    private sealed class SealedFixture;

    private static class StaticFixture;
}
