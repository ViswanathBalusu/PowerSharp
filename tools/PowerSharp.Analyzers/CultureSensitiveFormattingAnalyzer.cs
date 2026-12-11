// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace PowerSharp.Analyzers;

/// <summary>
/// PSR006 (FR-CORE-300, TR-CORE-016): a number is formatted or parsed with the host culture. The rule reports
/// <c>ToString</c>, <c>TryFormat</c>, <c>Parse</c> and <c>TryParse</c> on numeric types, <c>Convert.ToString</c> of numbers and
/// <c>Convert.To&lt;Number&gt;(string)</c>, <c>string.Format</c> and <c>StringBuilder.AppendFormat</c> with numeric arguments, and
/// interpolated strings with numeric holes, unless the call passes <c>CultureInfo.InvariantCulture</c>,
/// <c>NumberFormatInfo.InvariantInfo</c> or <c>DateTimeFormatInfo.InvariantInfo</c>. It complements the banned symbols of
/// <c>eng/BannedSymbols.txt</c> (the ambient culture sources) and the compiler analyzers CA1304 and CA1305 (calls that have
/// no provider parameter filled): it also covers interpolation, and it requires the provider to be provably invariant,
/// where CA1305 accepts any non-null provider.
/// </summary>
/// <remarks>
/// Not culture-dependent and therefore accepted: hexadecimal formats of integers (<c>X</c>, <c>x</c> with optional digits),
/// <c>Convert</c> overloads with an explicit base, and an interpolated string that is converted to
/// <see cref="FormattableString"/> (the consumer chooses the culture) or passed to a method together with an invariant
/// <see cref="IFormatProvider"/> such as <c>string.Create(CultureInfo.InvariantCulture, $"...")</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CultureSensitiveFormattingAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(LibraryRules.CultureSensitiveFormatting);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        context.RegisterOperationAction(AnalyzeInterpolatedString, OperationKind.InterpolatedString);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context)
    {
        var invocation = (IInvocationOperation)context.Operation;
        IMethodSymbol method = invocation.TargetMethod;
        INamedTypeSymbol container = method.ContainingType;

        bool isSensitive;
        if (IsType(container, "System", "Convert"))
        {
            isSensitive = CheckConvert(invocation);
        }
        else if ((container.SpecialType == SpecialType.System_String && method.Name == "Format")
            || (IsType(container, "System.Text", "StringBuilder") && method.Name == "AppendFormat"))
        {
            isSensitive = CheckComposite(invocation);
        }
        else
        {
            isSensitive = CheckNumeric(invocation);
        }

        if (isSensitive)
        {
            context.ReportDiagnostic(Diagnostic.Create(LibraryRules.CultureSensitiveFormatting, invocation.Syntax.GetLocation(), "'" + ApiSymbols.DisplayName(method) + "'"));
        }
    }

    private static void AnalyzeInterpolatedString(OperationAnalysisContext context)
    {
        var interpolatedString = (IInterpolatedStringOperation)context.Operation;
        if (HasCultureChosenByConsumer(interpolatedString))
        {
            return;
        }

        foreach (IInterpolatedStringContentOperation part in interpolatedString.Parts)
        {
            IOperation? value = null;
            object? format = null;
            switch (part)
            {
                case IInterpolationOperation hole:
                    value = hole.Expression;
                    format = ConstantOf(hole.FormatString);
                    break;

                case IInterpolatedStringAppendOperation { AppendCall: IInvocationOperation call } when IsAmbientCultureHandler(call.TargetMethod.ContainingType) && call.TargetMethod.Name == "AppendFormatted" && !call.Arguments.IsEmpty:
                    // The part of an interpolated string that is passed to an interpolated string handler parameter.
                    value = call.Arguments[0].Value;
                    format = FindFormat(call);
                    break;
            }

            if (value is null || !IsNumericValue(value) || IsHexadecimalFormat(format, UnderlyingType(value)))
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(LibraryRules.CultureSensitiveFormatting, part.Syntax.GetLocation(), "the interpolation hole '" + part.Syntax + "'"));
        }
    }

    /// <summary>The handlers of the base class library that format a hole with the current culture unless they were created with a provider.</summary>
    private static bool IsAmbientCultureHandler(INamedTypeSymbol handler)
    {
        return handler.Name is "DefaultInterpolatedStringHandler" or "AppendInterpolatedStringHandler" or "TryWriteInterpolatedStringHandler"
            && handler.ContainingNamespace is { } containing
            && containing.ToDisplayString().StartsWith("System", StringComparison.Ordinal);
    }

    /// <summary>ToString, TryFormat, Parse and TryParse of a numeric type, including the static abstract members reached through a numeric type parameter.</summary>
    private static bool CheckNumeric(IInvocationOperation invocation)
    {
        IMethodSymbol method = invocation.TargetMethod;
        if (method.Name is not ("ToString" or "TryFormat" or "Parse" or "TryParse"))
        {
            return false;
        }

        ITypeSymbol? subject = SubjectType(invocation);
        if (subject is null || !IsNumeric(subject))
        {
            return false;
        }

        IArgumentOperation? provider = FindProvider(invocation);
        if (provider is not null && IsInvariantProvider(provider.Value))
        {
            return false;
        }

        return !IsHexadecimalFormat(FindFormat(invocation), subject);
    }

    /// <summary>Convert.ToString(number), Convert.ToString(boxed number) and Convert.To&lt;Number&gt;(string) without an invariant provider and without an explicit base.</summary>
    private static bool CheckConvert(IInvocationOperation invocation)
    {
        IMethodSymbol method = invocation.TargetMethod;
        if (method.Parameters.IsEmpty)
        {
            return false;
        }

        ITypeSymbol first = method.Parameters[0].Type;
        bool candidate;
        if (method.Name == "ToString")
        {
            candidate = IsNumeric(first) || (first.SpecialType == SpecialType.System_Object && invocation.Arguments.Length > 0 && IsNumericValue(invocation.Arguments[0].Value));
        }
        else
        {
            candidate = method.Name.StartsWith("To", StringComparison.Ordinal) && first.SpecialType == SpecialType.System_String && IsNumeric(method.ReturnType);
        }

        if (!candidate || HasParameter(method, "toBase") || HasParameter(method, "fromBase"))
        {
            return false;
        }

        IArgumentOperation? provider = FindProvider(invocation);
        return provider is null || !IsInvariantProvider(provider.Value);
    }

    /// <summary>string.Format and StringBuilder.AppendFormat with a numeric argument and without an invariant provider.</summary>
    private static bool CheckComposite(IInvocationOperation invocation)
    {
        IArgumentOperation? provider = FindProvider(invocation);
        if (provider is not null && IsInvariantProvider(provider.Value))
        {
            return false;
        }

        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            IParameterSymbol? parameter = argument.Parameter;
            if (parameter is null || IsFormatProvider(parameter.Type) || parameter.Name == "format")
            {
                continue;
            }

            foreach (IOperation value in Flatten(argument.Value))
            {
                if (IsNumericValue(value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// True when the interpolated string is not formatted here with the ambient culture: it is converted to
    /// <see cref="FormattableString"/> or <see cref="IFormattable"/> (the consumer formats), or it is an argument of a call that also
    /// receives an invariant provider (<c>string.Create(CultureInfo.InvariantCulture, $"...")</c>).
    /// </summary>
    private static bool HasCultureChosenByConsumer(IInterpolatedStringOperation interpolatedString)
    {
        IOperation? current = interpolatedString.Parent;
        while (current is not null)
        {
            switch (current)
            {
                case IConversionOperation conversion:
                    if (IsFormattableTarget(conversion.Type))
                    {
                        return true;
                    }

                    current = conversion.Parent;
                    continue;

                case IInterpolatedStringHandlerCreationOperation:
                    current = current.Parent;
                    continue;

                case IArgumentOperation { Parent: IInvocationOperation invocation }:
                    IArgumentOperation? provider = FindProvider(invocation);
                    return provider is not null && IsInvariantProvider(provider.Value);

                default:
                    return false;
            }
        }

        return false;
    }

    private static bool IsFormattableTarget(ITypeSymbol? type)
    {
        return type is INamedTypeSymbol named
            && named.Name is "FormattableString" or "IFormattable"
            && ApiSymbols.IsInNamespace(named, "System");
    }

    /// <summary>The type whose formatting or parsing the call performs: the receiver of an instance member, or the type of a static member (the type argument of a static abstract interface member).</summary>
    private static ITypeSymbol? SubjectType(IInvocationOperation invocation)
    {
        IMethodSymbol method = invocation.TargetMethod;
        if (!method.IsStatic)
        {
            return invocation.Instance?.Type;
        }

        INamedTypeSymbol container = method.ContainingType;
        if (container.TypeKind == TypeKind.Interface && container.TypeArguments.Length == 1)
        {
            return container.TypeArguments[0];
        }

        return container;
    }

    /// <summary>The argument for the <see cref="IFormatProvider"/> parameter (an omitted optional argument counts: its value is the default), or <see langword="null"/> when the method has none.</summary>
    private static IArgumentOperation? FindProvider(IInvocationOperation invocation)
    {
        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            if (argument.Parameter is { } parameter && IsFormatProvider(parameter.Type))
            {
                return argument;
            }
        }

        return null;
    }

    /// <summary>The constant format string passed to the call, or <see langword="null"/> when it has none or is not constant.</summary>
    private static object? FindFormat(IInvocationOperation invocation)
    {
        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            if (argument.Parameter is { Name: "format" })
            {
                return ConstantOf(argument.Value);
            }
        }

        return null;
    }

    /// <summary>The constant value of an operation seen through conversions (a string literal passed as a span), or <see langword="null"/>.</summary>
    private static object? ConstantOf(IOperation? value)
    {
        IOperation? current = value;
        while (current is IConversionOperation conversion)
        {
            current = conversion.Operand;
        }

        return current is not null && current.ConstantValue.HasValue ? current.ConstantValue.Value : null;
    }

    private static bool IsInvariantProvider(IOperation value)
    {
        IOperation current = Unwrap(value);
        if (current is not IPropertyReferenceOperation reference)
        {
            return false;
        }

        IPropertySymbol property = reference.Property;
        INamedTypeSymbol container = property.ContainingType;
        switch (property.Name)
        {
            case "InvariantCulture":
                return IsType(container, "System.Globalization", "CultureInfo");

            case "InvariantInfo":
                return IsType(container, "System.Globalization", "NumberFormatInfo") || IsType(container, "System.Globalization", "DateTimeFormatInfo");

            case "NumberFormat":
            case "DateTimeFormat":
                return IsType(container, "System.Globalization", "CultureInfo")
                    && reference.Instance is not null
                    && IsInvariantProvider(reference.Instance);

            default:
                return false;
        }
    }

    /// <summary>A constant hexadecimal format (<c>X</c> or <c>x</c> with optional digits) of an integer type does not consult the culture.</summary>
    private static bool IsHexadecimalFormat(object? format, ITypeSymbol? type)
    {
        if (format is not string text || text.Length == 0 || text[0] is not ('X' or 'x') || type is null || !IsIntegral(type))
        {
            return false;
        }

        for (int i = 1; i < text.Length; i++)
        {
            if (text[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsFormatProvider(ITypeSymbol type)
    {
        return type is { Name: "IFormatProvider", TypeKind: TypeKind.Interface } && ApiSymbols.IsInNamespace(type, "System");
    }

    private static bool HasParameter(IMethodSymbol method, string name)
    {
        foreach (IParameterSymbol parameter in method.Parameters)
        {
            if (parameter.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsType(INamedTypeSymbol type, string namespaceName, string name)
    {
        return type.Name == name && ApiSymbols.IsInNamespace(type, namespaceName);
    }

    /// <summary>True when the value, seen without implicit conversions such as boxing, is a number.</summary>
    private static bool IsNumericValue(IOperation value)
    {
        ITypeSymbol? type = UnderlyingType(value);
        return type is not null && IsNumeric(type);
    }

    private static ITypeSymbol? UnderlyingType(IOperation value)
    {
        return Unwrap(value).Type;
    }

    private static IOperation Unwrap(IOperation value)
    {
        IOperation current = value;
        while (current is IConversionOperation conversion && (conversion.IsImplicit || IsBoxing(conversion)))
        {
            current = conversion.Operand;
        }

        return current;
    }

    /// <summary>True for a conversion of a value type to a reference type (<c>(object)n</c>), which keeps the number inside.</summary>
    private static bool IsBoxing(IConversionOperation conversion)
    {
        return conversion.Operand.Type is { IsValueType: true } && conversion.Type is { IsReferenceType: true };
    }

    /// <summary>The values of an argument: the elements of a params array, otherwise the value itself.</summary>
    private static ImmutableArray<IOperation> Flatten(IOperation value)
    {
        IOperation current = Unwrap(value);
        switch (current)
        {
            case IArrayCreationOperation { Initializer: { } initializer }:
                return initializer.ElementValues;

            case ICollectionExpressionOperation collection:
                // The params ReadOnlySpan<object> overloads of string.Format take their arguments this way.
                return collection.Elements;

            default:
                return ImmutableArray.Create(current);
        }
    }

    private static bool IsNumeric(ITypeSymbol type)
    {
        ITypeSymbol current = type;
        if (current is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            current = nullable.TypeArguments[0];
        }

        switch (current.SpecialType)
        {
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Decimal:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
            case SpecialType.System_IntPtr:
            case SpecialType.System_UIntPtr:
                return true;
        }

        switch (current)
        {
            case ITypeParameterSymbol parameter:
                return HasNumberConstraint(parameter);

            case INamedTypeSymbol named:
                return IsInNamespaceNamed(named, "System", "Half", "Int128", "UInt128")
                    || IsInNamespaceNamed(named, "System.Numerics", "BigInteger", "Complex");

            default:
                return false;
        }
    }

    private static bool IsIntegral(ITypeSymbol type)
    {
        ITypeSymbol current = type;
        if (current is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
        {
            current = nullable.TypeArguments[0];
        }

        switch (current.SpecialType)
        {
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_IntPtr:
            case SpecialType.System_UIntPtr:
                return true;
        }

        return current is INamedTypeSymbol named && IsInNamespaceNamed(named, "System", "Int128", "UInt128");
    }

    private static bool IsInNamespaceNamed(INamedTypeSymbol type, string namespaceName, params string[] names)
    {
        return Array.IndexOf(names, type.Name) >= 0 && ApiSymbols.IsInNamespace(type, namespaceName);
    }

    private static bool HasNumberConstraint(ITypeParameterSymbol parameter)
    {
        foreach (ITypeSymbol constraint in parameter.ConstraintTypes)
        {
            if (IsNumberBase(constraint))
            {
                return true;
            }

            foreach (INamedTypeSymbol contract in constraint.AllInterfaces)
            {
                if (IsNumberBase(contract))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsNumberBase(ITypeSymbol type)
    {
        return type is INamedTypeSymbol { Name: "INumberBase", IsGenericType: true } named && ApiSymbols.IsInNamespace(named, "System.Numerics");
    }
}
