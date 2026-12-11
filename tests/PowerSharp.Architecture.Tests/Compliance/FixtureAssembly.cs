// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>
/// Builds a tiny assembly image in memory from a description, so that the checks of <see cref="ComplianceScans"/> can be shown to catch a
/// violation without a violating library in the repository (T37.02.01, T37.02.03). The image has the metadata that the checks read: assembly
/// version, informational version attribute, types, methods, constants, called members and string literals. Its code is never run.
/// </summary>
internal sealed class FixtureAssembly
{
    private readonly string _name;
    private readonly List<(string Type, bool IsPublic)> _types = [];
    private readonly List<(string Type, string Method)> _methods = [];
    private readonly List<(string Type, string Name, object Value, FieldAttributes Access)> _constants = [];
    private readonly List<MethodBase> _calls = [];
    private readonly List<string> _strings = [];
    private Version _version = new(1, 0, 0, 0);
    private string? _informationalVersion;

    /// <summary>Initializes a new instance of the <see cref="FixtureAssembly"/> class.</summary>
    /// <param name="name">The assembly name.</param>
    public FixtureAssembly(string name)
    {
        _name = name;
    }

    /// <summary>Sets the assembly version.</summary>
    /// <param name="version">The version.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithAssemblyVersion(Version version)
    {
        _version = version;
        return this;
    }

    /// <summary>Adds <c>AssemblyInformationalVersionAttribute</c> with the given value.</summary>
    /// <param name="value">The value of the attribute.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithInformationalVersion(string value)
    {
        _informationalVersion = value;
        return this;
    }

    /// <summary>Defines a class.</summary>
    /// <param name="fullName">The full name, <c>Namespace.Name</c>.</param>
    /// <param name="isPublic">Whether the class is public; otherwise it is internal.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithType(string fullName, bool isPublic = true)
    {
        _types.Add((fullName, isPublic));
        return this;
    }

    /// <summary>Defines an empty public static method on a class that is defined with <see cref="WithType"/>.</summary>
    /// <param name="type">The full name of the class.</param>
    /// <param name="method">The method name.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithMethod(string type, string method)
    {
        _methods.Add((type, method));
        return this;
    }

    /// <summary>Defines a <c>const string</c> field on a class that is defined with <see cref="WithType"/>.</summary>
    /// <param name="type">The full name of the class.</param>
    /// <param name="name">The field name.</param>
    /// <param name="value">The value.</param>
    /// <param name="isPublic">Whether the field is public; otherwise it is internal.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithConstant(string type, string name, string value, bool isPublic = true)
    {
        _constants.Add((type, name, value, isPublic ? FieldAttributes.Public : FieldAttributes.Assembly));
        return this;
    }

    /// <summary>Makes the code of the assembly call a method or constructor.</summary>
    /// <param name="call">The member to call.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithCall(MethodBase call)
    {
        _calls.Add(call);
        return this;
    }

    /// <summary>Makes the code of the assembly load a string literal.</summary>
    /// <param name="text">The literal.</param>
    /// <returns>This builder.</returns>
    public FixtureAssembly WithString(string text)
    {
        _strings.Add(text);
        return this;
    }

    /// <summary>Emits the assembly and reads its facts.</summary>
    /// <returns>The facts of the emitted image.</returns>
    public ComplianceFacts Build()
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName(_name) { Version = _version }, typeof(object).Assembly);
        if (_informationalVersion is not null)
        {
            ConstructorInfo constructor = typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!;
            assembly.SetCustomAttribute(new CustomAttributeBuilder(constructor, [_informationalVersion]));
        }

        ModuleBuilder module = assembly.DefineDynamicModule(_name);
        Dictionary<string, TypeBuilder> types = [];
        foreach ((string name, bool isPublic) in _types)
        {
            types[name] = module.DefineType(name, (isPublic ? TypeAttributes.Public : TypeAttributes.NotPublic) | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
        }

        foreach ((string type, string method) in _methods)
        {
            EmitMethod(types[type], method, [], []);
        }

        foreach ((string type, string name, object value, FieldAttributes access) in _constants)
        {
            FieldBuilder field = types[type].DefineField(name, value.GetType(), access | FieldAttributes.Static | FieldAttributes.Literal);
            field.SetConstant(value);
        }

        if (_calls.Count > 0 || _strings.Count > 0)
        {
            TypeBuilder caller = module.DefineType("Synthetic.Caller", TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Abstract | TypeAttributes.Sealed);
            EmitMethod(caller, "Run", _calls, _strings);
            caller.CreateType();
        }

        foreach (TypeBuilder type in types.Values)
        {
            type.CreateType();
        }

        using MemoryStream stream = new();
        assembly.Save(stream);
        return ComplianceFacts.Read(stream.ToArray(), _name + ".dll");
    }

    private static void EmitMethod(TypeBuilder type, string name, List<MethodBase> calls, List<string> strings)
    {
        MethodBuilder method = type.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Static, typeof(void), Type.EmptyTypes);
        ILGenerator il = method.GetILGenerator();
        foreach (MethodBase call in calls)
        {
            if (call is ConstructorInfo constructor)
            {
                il.Emit(OpCodes.Newobj, constructor);
                il.Emit(OpCodes.Pop);
            }
            else
            {
                il.Emit(OpCodes.Call, (MethodInfo)call);
            }
        }

        foreach (string text in strings)
        {
            il.Emit(OpCodes.Ldstr, text);
            il.Emit(OpCodes.Pop);
        }

        il.Emit(OpCodes.Ret);
    }
}
