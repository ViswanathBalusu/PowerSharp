# How long does the talk take?

PowerSharp estimates the time of each slide from its speaker notes, its transitions and animations and its media, and it finds notes that are hard to read aloud. It is an estimate: it counts words and does not listen to you.

The code of this guide is the program [samples/PowerSharp.Samples.Rehearsal](../../samples/PowerSharp.Samples.Rehearsal/Program.cs).

```bash
dotnet run --project samples/PowerSharp.Samples.Rehearsal -c Release
```

## Estimate

`WordsPerMinute` is 130 when you do not set it.

<!-- snippet-context
using PowerSharp;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Rehearsal;
using PowerSharp.Reporting;
static Presentation deck = null!;
static RehearsalOptions options = null!;
-->

```csharp
var options = new RehearsalOptions { WordsPerMinute = 100 };
TimeSpan total = TimeSpan.Zero;
foreach (Slide slide in deck.Slides)
{
    SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide, options);
    total += estimate.Total;
}
```

An estimate also has `SpeakingTime`, `TransitionTime`, `AnimationTime` and `MediaTime` on their own. When the length of a sound or a video is not known, `HasUnknownDurations` is set.

## Notes that are hard to read

Every slide with notes gives an information finding with the rule ID `notesReadability`: the number of words and sentences, the average and the longest sentence. When the average is more than 25 words, or the slide has more than 200 words, the message also says that this is hard to follow.

```csharp
foreach (Finding finding in NotesReadability.Check(deck, options))
{
    Console.WriteLine($"{finding.RuleId}: {finding.Message}");
}
```

## With an agent

The tool `estimate_rehearsal` gives a model the same numbers as a JSON report. It changes nothing.

```csharp
EstimateRehearsalResult result = EstimateRehearsalTool.Run(deck, wordsPerMinute: 100);
```
