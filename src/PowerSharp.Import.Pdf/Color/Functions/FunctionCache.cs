// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>
/// Keeps the results of a function for the inputs that were evaluated last (spec 31 FR-IMP-149), so that an image with few colors does not evaluate its tint
/// transform for every pixel. It is not safe for use by several threads.
/// </summary>
internal sealed class FunctionCache
{
    /// <summary>The number of inputs that are kept. When it is reached, the cache starts anew.</summary>
    public const int Capacity = 4096;

    private const int InitialEntries = 64;

    private readonly PdfFunction _function;
    private int[] _buckets = new int[InitialEntries];
    private int[] _next = new int[InitialEntries];
    private double[] _inputs;
    private double[] _outputs;

    /// <summary>Initializes a cache.</summary>
    /// <param name="function">The function.</param>
    public FunctionCache(PdfFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        _function = function;
        _inputs = new double[InitialEntries * function.InputCount];
        _outputs = new double[InitialEntries * function.OutputCount];
    }

    /// <summary>Gets the number of results that are kept.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the number of evaluations of the function so far.</summary>
    public long EvaluationCount { get; private set; }

    /// <summary>Gets the outputs of the function for some inputs.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="outputs">Receives the outputs.</param>
    public void Evaluate(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        int hash = Hash(inputs);
        int width = _function.InputCount;
        int height = _function.OutputCount;
        for (int entry = _buckets[hash & (_buckets.Length - 1)]; entry != 0; entry = _next[entry - 1])
        {
            if (inputs.SequenceEqual(_inputs.AsSpan((entry - 1) * width, width)))
            {
                _outputs.AsSpan((entry - 1) * height, height).CopyTo(outputs);
                return;
            }
        }

        EvaluationCount++;
        _function.Evaluate(inputs, outputs);
        if (Count == Capacity)
        {
            Count = 0;
            Array.Clear(_buckets);
        }
        else if (Count == _next.Length)
        {
            Grow();
        }

        inputs.CopyTo(_inputs.AsSpan(Count * width));
        outputs.CopyTo(_outputs.AsSpan(Count * height));
        Link(Count, hash);
        Count++;
    }

    private static int Hash(ReadOnlySpan<double> inputs)
    {
        ulong hash = 14695981039346656037;
        foreach (double input in inputs)
        {
            hash = (hash ^ (ulong)BitConverter.DoubleToInt64Bits(input)) * 0x9E3779B97F4A7C15;
            hash ^= hash >> 32;
        }

        return (int)(hash & int.MaxValue);
    }

    private void Grow()
    {
        int entries = _next.Length * 2;
        Array.Resize(ref _inputs, entries * _function.InputCount);
        Array.Resize(ref _outputs, entries * _function.OutputCount);
        _next = new int[entries];
        _buckets = new int[entries];
        for (int i = 0; i < Count; i++)
        {
            Link(i, Hash(_inputs.AsSpan(i * _function.InputCount, _function.InputCount)));
        }
    }

    // Entries are numbered from 1 in the chains, so that 0 is the end.
    private void Link(int entry, int hash)
    {
        ref int bucket = ref _buckets[hash & (_buckets.Length - 1)];
        _next[entry] = bucket;
        bucket = entry + 1;
    }
}
