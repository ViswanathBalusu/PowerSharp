// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Integration.Tests.Telemetry;

/// <summary>Records every span and measurement of PowerSharp while it exists. A test class that uses it must not run beside others.</summary>
internal sealed class TelemetryRecorder : IDisposable
{
    private readonly object _gate = new();
    private readonly List<Activity> _spans = [];
    private readonly List<Measurement> _measurements = [];
    private readonly ActivityListener _activities;
    private readonly MeterListener _meters;

    public TelemetryRecorder()
    {
        _activities = new ActivityListener
        {
            ShouldListenTo = static source => source.Name == PowerSharpTelemetry.SourceName,
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (_gate)
                {
                    _spans.Add(activity);
                }
            },
        };
        _meters = new MeterListener
        {
            InstrumentPublished = static (instrument, listener) =>
            {
                if (instrument.Meter.Name == PowerSharpTelemetry.SourceName)
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            },
        };
        _meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
        _meters.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument, value, tags));
        ActivitySource.AddActivityListener(_activities);
        _meters.Start();
    }

    /// <summary>Gets the spans that ended, in the order of their ends.</summary>
    public IReadOnlyList<Activity> Spans
    {
        get
        {
            lock (_gate)
            {
                return [.. _spans];
            }
        }
    }

    /// <summary>Gets what the instruments recorded.</summary>
    public IReadOnlyList<Measurement> Measurements
    {
        get
        {
            lock (_gate)
            {
                return [.. _measurements];
            }
        }
    }

    /// <summary>Gets the sum of the measurements of an instrument.</summary>
    public double Sum(string instrument)
    {
        return Measurements.Where(measurement => measurement.Instrument == instrument).Sum(static measurement => measurement.Value);
    }

    /// <summary>Gets the operations whose duration was recorded, each with its format.</summary>
    public IReadOnlyList<string> Durations()
    {
        return [.. Measurements
            .Where(static measurement => measurement.Instrument == PowerSharpTelemetry.InstrumentNames.OperationDuration)
            .Select(static measurement => $"{measurement.Tag(PowerSharpTelemetry.TagNames.Operation)} {measurement.Tag(PowerSharpTelemetry.TagNames.Format)}".TrimEnd())];
    }

    /// <summary>Gets every text that an exporter would send: names, tags, events, states and their values.</summary>
    public IReadOnlyList<string> Texts()
    {
        List<string> texts = [];
        foreach (Activity span in Spans)
        {
            texts.AddRange([span.OperationName, span.DisplayName, span.StatusDescription ?? string.Empty, span.TraceStateString ?? string.Empty]);
            AddTags(texts, span.TagObjects);
            AddTags(texts, span.Baggage.Select(static item => KeyValuePair.Create(item.Key, (object?)item.Value)));
            foreach (ActivityEvent happened in span.Events)
            {
                texts.Add(happened.Name);
                AddTags(texts, happened.Tags);
            }

            foreach (ActivityLink link in span.Links)
            {
                AddTags(texts, link.Tags ?? []);
            }
        }

        foreach (Measurement measurement in Measurements)
        {
            texts.Add(measurement.Instrument);
            AddTags(texts, measurement.Tags);
        }

        return texts;
    }

    public void Dispose()
    {
        _activities.Dispose();
        _meters.Dispose();
    }

    private static void AddTags(List<string> texts, IEnumerable<KeyValuePair<string, object?>> tags)
    {
        foreach ((string key, object? value) in tags)
        {
            texts.Add(key + "=" + (value is System.Collections.IEnumerable and not string
                ? string.Join(' ', ((System.Collections.IEnumerable)value).Cast<object?>())
                : Convert.ToString(value, CultureInfo.InvariantCulture)));
        }
    }

    private void Add(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        lock (_gate)
        {
            _measurements.Add(new Measurement(instrument.Name, value, tags.ToArray()));
        }
    }

    /// <summary>One value of an instrument.</summary>
    internal sealed record Measurement(string Instrument, double Value, KeyValuePair<string, object?>[] Tags)
    {
        public object? Tag(string name)
        {
            return Tags.FirstOrDefault(tag => tag.Key == name).Value;
        }
    }
}
