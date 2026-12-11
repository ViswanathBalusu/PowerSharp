// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>
/// Builds a tiny assembly image in memory that calls the given members, so that a check of the compiled-assembly rules can be shown to
/// catch a violation without a violating library in the repository. The code of the emitted method is never run (and is not verifiable);
/// only the metadata matters: the TypeRef and MemberRef rows that the calls produce.
/// </summary>
internal static class EmittedAssembly
{
    /// <summary>Emits an assembly named <paramref name="assemblyName"/> whose one method calls every given method and constructor.</summary>
    /// <param name="assemblyName">The assembly name.</param>
    /// <param name="calls">The methods and constructors to call.</param>
    /// <returns>The metadata facts of the emitted image.</returns>
    public static MetadataFacts Calling(string assemblyName, params MethodBase[] calls)
    {
        return Build(assemblyName, calls, implementedInterfaceName: null);
    }

    /// <summary>
    /// Emits an assembly with a class that implements an interface of the given full name (defined in the same assembly, so that the test
    /// needs no reference to the package that owns the real interface) and calls the given members.
    /// </summary>
    /// <param name="assemblyName">The assembly name.</param>
    /// <param name="implementedInterfaceName">The full name of the interface, for example <c>Microsoft.Extensions.AI.IChatClient</c>.</param>
    /// <param name="calls">The methods and constructors that the class calls.</param>
    /// <returns>The metadata facts of the emitted image.</returns>
    public static MetadataFacts ImplementingAndCalling(string assemblyName, string implementedInterfaceName, params MethodBase[] calls)
    {
        return Build(assemblyName, calls, implementedInterfaceName);
    }

    private static MetadataFacts Build(string assemblyName, MethodBase[] calls, string? implementedInterfaceName)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(assemblyName), typeof(object).Assembly);
        ModuleBuilder module = assembly.DefineDynamicModule(assemblyName);

        TypeBuilder? contract = null;
        if (implementedInterfaceName is not null)
        {
            contract = module.DefineType(implementedInterfaceName, TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract);
        }

        TypeBuilder type = module.DefineType("Synthetic.Caller", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract);
        if (contract is not null)
        {
            type.AddInterfaceImplementation(contract);
        }

        MethodBuilder method = type.DefineMethod("Run", MethodAttributes.Public | MethodAttributes.Static, typeof(void), Type.EmptyTypes);
        ILGenerator il = method.GetILGenerator();
        foreach (MethodBase call in calls)
        {
            if (call is ConstructorInfo constructor)
            {
                il.Emit(OpCodes.Newobj, constructor);
            }
            else
            {
                il.Emit(OpCodes.Call, (MethodInfo)call);
            }
        }

        il.Emit(OpCodes.Ret);
        contract?.CreateType();
        type.CreateType();

        using var stream = new MemoryStream();
        assembly.Save(stream);
        stream.Position = 0;
        return MetadataFacts.Read(stream, assemblyName + ".dll");
    }
}
