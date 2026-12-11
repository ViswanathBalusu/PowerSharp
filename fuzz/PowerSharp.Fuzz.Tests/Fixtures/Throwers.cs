// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Runtime.CompilerServices;

namespace PowerSharp.Fuzz.Tests.Fixtures;

/// <summary>An exception type that the runtime names without a debugger attached: the name the oracle recognizes (DebugProvider.DebugAssertException).</summary>
internal sealed class DebugAssertException(string message) : Exception(message);

/// <summary>A generic exception type, to prove that generic arity does not reach the signature.</summary>
internal sealed class GenericFailure<T>(string message) : Exception(message)
{
    public T? Value { get; init; }
}

/// <summary>Methods that fail in the ways that change the shape of a stack trace: nesting, recursion, lambdas, local functions, async methods, iterators and generics.</summary>
internal static class Throwers
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Inner()
    {
        throw new IndexOutOfRangeException("Index 12345 was outside the bounds");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Outer()
    {
        int result = Inner();
        return result + 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static int Recurse(int depth)
    {
        if (depth == 0)
        {
            throw new InvalidOperationException("bottom");
        }

        int result = Recurse(depth - 1);
        return result + 1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThroughLambda()
    {
        Action fail = static () => throw new InvalidOperationException("in a lambda");
        fail();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThroughClosure(int captured)
    {
        Action fail = () => throw new InvalidOperationException("closure " + captured);
        fail();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThroughLocalFunction()
    {
        Local();
        return;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Local()
        {
            throw new InvalidOperationException("in a local function");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static async Task ThroughAsync()
    {
        await Task.Yield();
        throw new InvalidOperationException("after an await");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IEnumerable<int> ThroughIterator()
    {
        yield return 1;
        throw new InvalidOperationException("in an iterator");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThroughGeneric()
    {
        Box<int>.Fail<string>("x");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ThroughGenericException()
    {
        throw new GenericFailure<List<int>>("generic") { Value = [1] };
    }

    public static void Drain(IEnumerable sequence)
    {
        foreach (object? item in sequence)
        {
            GC.KeepAlive(item);
        }
    }
}

/// <summary>A generic class with a generic method.</summary>
internal sealed class Box<T>
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Fail<TOther>(TOther other)
    {
        GC.KeepAlive(other);
        throw new InvalidOperationException("generic " + typeof(T).Name);
    }
}
