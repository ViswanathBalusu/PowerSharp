// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;

namespace PowerSharp.Architecture.Tests.ThrowSites;

/// <summary>
/// Builds a small assembly image in memory that contains every shape of throw site the scan must tell apart (T05.06.03): a direct throw that the scan must flag,
/// a throw that reports first, throws inside a lambda and a state machine, a derived exception and an exception that does not belong to PowerSharp. The
/// image defines its own <c>PowerSharpException</c> and <c>DiagnosticsReporter</c> under the real full names, so the test needs no reference to the library. The
/// code is never run (and is not verifiable); only the metadata and the IL bytes matter.
/// </summary>
internal static class ThrowSiteFixture
{
    /// <summary>The full name of the exception that derives from the fixture's own <c>PowerSharpException</c>.</summary>
    public const string DerivedException = "Fixture.CustomException";

    /// <summary>Emits the fixture assembly.</summary>
    /// <returns>The facts that the scan reads from it.</returns>
    public static ThrowSiteFacts Build()
    {
        const string FixtureName = "Fixture.ThrowSites";
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(FixtureName), typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule(FixtureName);

        // The library types that the scan keys on, defined here under their real full names.
        TypeBuilder root = module.DefineType(ThrowSiteScans.RootExceptionType, TypeAttributes.Public | TypeAttributes.Class, typeof(Exception));
        ConstructorBuilder rootConstructor = DefineConstructor(root, typeof(Exception).GetConstructor(Type.EmptyTypes)!);
        TypeBuilder reporter = module.DefineType(ThrowSiteScans.ReporterType, TypeAttributes.Public | TypeAttributes.Class);
        ConstructorBuilder reporterConstructor = DefineConstructor(reporter, typeof(object).GetConstructor(Type.EmptyTypes)!);
        MethodBuilder reportAndThrow = DefineEmptyInstanceMethod(reporter, "ReportAndThrow", root);
        MethodBuilder throwLimitExceeded = DefineEmptyInstanceMethod(reporter, "ThrowLimitExceeded");
        MethodBuilder unrelated = DefineEmptyInstanceMethod(reporter, "Report", root);
        root.CreateType();
        reporter.CreateType();

        TypeBuilder derived = module.DefineType(DerivedException, TypeAttributes.Public | TypeAttributes.Class, root);
        ConstructorBuilder derivedConstructor = DefineConstructor(derived, rootConstructor);
        derived.CreateType();

        ConstructorInfo invalidOperation = typeof(InvalidOperationException).GetConstructor(Type.EmptyTypes)!;

        // A direct throw of a derived exception, and of the base exception itself: both must be flagged.
        TypeBuilder direct = module.DefineType("Fixture.Direct", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        EmitStatic(direct, "ThrowDerived", il => EmitThrow(il, derivedConstructor));
        EmitStatic(direct, "ThrowBase", il => EmitThrow(il, rootConstructor));
        direct.CreateType();

        // A method that creates the exception and hands it to the reporter: must not be flagged. So must one that calls the limit helper.
        TypeBuilder reported = module.DefineType("Fixture.Reported", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        EmitStatic(
            reported,
            "ReportThenThrow",
            il =>
            {
                il.Emit(OpCodes.Newobj, reporterConstructor);
                il.Emit(OpCodes.Newobj, derivedConstructor);
                il.Emit(OpCodes.Callvirt, reportAndThrow);
                il.Emit(OpCodes.Ret);
            });
        EmitStatic(
            reported,
            "ThrowLimit",
            il =>
            {
                il.Emit(OpCodes.Newobj, derivedConstructor);
                il.Emit(OpCodes.Pop);
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Callvirt, throwLimitExceeded);
                il.Emit(OpCodes.Ret);
            });
        reported.CreateType();

        // A method that calls a different method of the reporter than a helper is still flagged.
        TypeBuilder notAHelper = module.DefineType("Fixture.NotAHelper", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        EmitStatic(
            notAHelper,
            "ReportOnly",
            il =>
            {
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Newobj, derivedConstructor);
                il.Emit(OpCodes.Callvirt, unrelated);
                il.Emit(OpCodes.Ldnull);
                il.Emit(OpCodes.Throw);
            });
        notAHelper.CreateType();

        // An exception of the framework is not a PowerSharp exception.
        TypeBuilder framework = module.DefineType("Fixture.Framework", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        EmitStatic(framework, "ThrowInvalid", il => EmitThrow(il, invalidOperation));
        framework.CreateType();

        // The sites of an allow-list: a whole type, and one method of a type.
        TypeBuilder allowedType = module.DefineType("Fixture.AllowedType", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        EmitStatic(allowedType, "One", il => EmitThrow(il, derivedConstructor));
        EmitStatic(allowedType, "Two", il => EmitThrow(il, derivedConstructor));
        allowedType.CreateType();
        TypeBuilder allowedMethod = module.DefineType("Fixture.AllowedMethod", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        EmitStatic(allowedMethod, "Allowed", il => EmitThrow(il, derivedConstructor));
        EmitStatic(allowedMethod, "NotAllowed", il => EmitThrow(il, derivedConstructor));
        allowedMethod.CreateType();

        // A lambda (closure class <>c) and an async state machine (<Load>d__1) are named by the method that owns them.
        TypeBuilder owner = module.DefineType("Fixture.Owner", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        TypeBuilder closure = owner.DefineNestedType("<>c", TypeAttributes.NestedPublic | TypeAttributes.Class | TypeAttributes.Sealed);
        EmitStatic(closure, "<Run>b__0_0", il => EmitThrow(il, derivedConstructor));
        TypeBuilder machine = owner.DefineNestedType("<Load>d__1", TypeAttributes.NestedPublic | TypeAttributes.Class | TypeAttributes.Sealed);
        EmitStatic(machine, "MoveNext", il => EmitThrow(il, derivedConstructor));
        owner.CreateType();
        closure.CreateType();
        machine.CreateType();

        using MemoryStream stream = new();
        assembly.Save(stream);
        return ThrowSiteScans.Read(stream.ToArray(), FixtureName + ".dll");
    }

    private static ConstructorBuilder DefineConstructor(TypeBuilder type, ConstructorInfo baseConstructor)
    {
        ConstructorBuilder constructor = type.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, Type.EmptyTypes);
        ILGenerator il = constructor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, baseConstructor);
        il.Emit(OpCodes.Ret);
        return constructor;
    }

    private static MethodBuilder DefineEmptyInstanceMethod(TypeBuilder type, string name, params Type[] parameters)
    {
        MethodBuilder method = type.DefineMethod(name, MethodAttributes.Public, typeof(void), parameters);
        method.GetILGenerator().Emit(OpCodes.Ret);
        return method;
    }
    private static void EmitStatic(TypeBuilder type, string name, Action<ILGenerator> body)
    {
        MethodBuilder method = type.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Static, typeof(void), Type.EmptyTypes);
        body(method.GetILGenerator());
    }

    private static void EmitThrow(ILGenerator il, ConstructorInfo constructor)
    {
        il.Emit(OpCodes.Newobj, constructor);
        il.Emit(OpCodes.Throw);
    }
}
