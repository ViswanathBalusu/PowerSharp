using System.Reflection;
using System.Reflection.Emit;
using PowerSharp.Testing;

namespace PowerSharp.Tools.Tests.RequirementCoverage;

/// <summary>
/// Writes a small test assembly to disk with <see cref="PersistedAssemblyBuilder"/> (never loaded or run) that has exactly the
/// shapes the requirement scanner must handle, so the tests read real metadata instead of a mock (T36.11.03).
/// </summary>
/// <remarks>
/// The assembly <c>Fixture.Tests</c> holds:
/// <list type="bullet">
/// <item><c>AlphaTests</c> with [Requirement("FR-AAA-001")] on the class; <c>Test1</c> ([TestMethod]), <c>Test2</c> ([TestMethod],
/// FR-AAA-003 and the undefined FR-ZZZ-999) and <c>Helper</c> (no attributes; the class ID must not reach it).</item>
/// <item><c>AlphaTests+Inner</c> with <c>NestedTest</c> ([TestMethod], FR-AAA-001).</item>
/// <item><c>BetaTests</c> with <c>AnnotatedHelper</c> (NFR-BBB-001 but no test attribute) and <c>Uncovered</c> ([TestMethod], no ID).</item>
/// <item><c>CustomTestMethodAttribute</c>, derived from MSTest's attribute, used by <c>BetaTests.Custom</c> (FR-AAA-003).</item>
/// </list>
/// </remarks>
internal static class FixtureAssembly
{
    public const string Name = "Fixture.Tests";

    public static string Write(string directory, string fileName = Name + ".dll")
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, fileName);
        PersistedAssemblyBuilder assembly = new(new AssemblyName(Name), typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule(Name);

        TypeBuilder custom = module.DefineType("Fixture.Tests.CustomTestMethodAttribute", TypeAttributes.Public | TypeAttributes.Class, typeof(TestMethodAttribute));
        ConstructorBuilder customConstructor = custom.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
        customConstructor.GetILGenerator().Emit(OpCodes.Ret);

        TypeBuilder alpha = module.DefineType("Fixture.Tests.AlphaTests", TypeAttributes.Public | TypeAttributes.Class);
        alpha.SetCustomAttribute(Requirement("FR-AAA-001"));
        AddMethod(alpha, "Test1", TestMethod());
        AddMethod(alpha, "Test2", TestMethod(), Requirement("FR-AAA-003"), Requirement("FR-ZZZ-999"));
        AddMethod(alpha, "Helper");

        TypeBuilder beta = module.DefineType("Fixture.Tests.BetaTests", TypeAttributes.Public | TypeAttributes.Class);
        AddMethod(beta, "AnnotatedHelper", Requirement("NFR-BBB-001"));
        AddMethod(beta, "Uncovered", TestMethod());
        AddMethod(beta, "Custom", new CustomAttributeBuilder(customConstructor, []), Requirement("FR-AAA-003"));

        // Nested types are created after their enclosing type.
        custom.CreateType();
        TypeBuilder inner = alpha.DefineNestedType("Inner", TypeAttributes.NestedPublic | TypeAttributes.Class);
        AddMethod(inner, "NestedTest", TestMethod(), Requirement("FR-AAA-001"));
        alpha.CreateType();
        inner.CreateType();
        beta.CreateType();

        assembly.Save(path);
        return path;
    }

    private static void AddMethod(TypeBuilder type, string name, params CustomAttributeBuilder[] attributes)
    {
        MethodBuilder method = type.DefineMethod(name, MethodAttributes.Public, typeof(void), Type.EmptyTypes);
        method.GetILGenerator().Emit(OpCodes.Ret);
        foreach (CustomAttributeBuilder attribute in attributes)
        {
            method.SetCustomAttribute(attribute);
        }
    }

    private static CustomAttributeBuilder Requirement(string id)
    {
        return new CustomAttributeBuilder(typeof(RequirementAttribute).GetConstructor([typeof(string)])!, [id]);
    }

    private static CustomAttributeBuilder TestMethod()
    {
        ConstructorInfo constructor = typeof(TestMethodAttribute).GetConstructors().OrderBy(c => c.GetParameters().Length).First();
        object?[] arguments = [.. constructor.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : null)];
        return new CustomAttributeBuilder(constructor, arguments);
    }
}
