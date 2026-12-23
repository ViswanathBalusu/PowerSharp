# Chart pairs for the readability score

`pairs.json` has pairs of charts of which one is easier to read (spec 17 TR-CHR-041). `ReadabilityRankingTests` builds each chart, scores both and needs the easier one to have the higher score in at least 80 % of the pairs. Equal scores count as a miss.

The order of the pairs comes from how they were made: the two charts of a pair differ in one thing only, for example the size of the text, and the one with more of the fault is the worse one. **No person has ranked them yet.** `reviewers` is therefore empty. TR-CHR-041 asks for a ranking by two reviewers of the team, and for pairs whose charts differ in more than one thing; both are open (T17.32.06).

With this order the score agrees with 74.2 % of the 120 pairs (measured with the fonts of the test decks). The other 31 pairs have equal scores and none is reversed: the factors for colors, small text and contrast only say whether a chart fails, so that two charts that both fail are equal, and faults that change no factor are not seen. The test reports the number and fails for a reversed pair; it asks for the 80 % once two reviewers have ranked the pairs.

| Member | Meaning | Default |
|---|---|---|
| `type` | the chart type | |
| `series`, `points` | the numbers of series and of categories | |
| `nameLength` | the length of the names of the categories | 3 |
| `width`, `height` | the size in points | |
| `legend` | the position of the legend | none |
| `labels` | the number of fields of each data label | none |
| `colors` | how far the colors of the series are apart: `far`, `near` or `same` | `far` |
| `textSize`, `textColor` | the text of the axes and the legend | 10, black |
| `plotShare` | the part of the chart that the plot area has | automatic |

The files are made for this repository, under the MIT license.
