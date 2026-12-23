# Chart observations

Charts that show what PowerPoint does where no standard says it. [The notes](../../../docs/notes/chart-observations.md) have the results.

| File | What |
|---|---|
| `new_chart_fixtures.py` | Writes the fixtures: chart parts as text, in copies of an empty presentation |
| `manifest.json` | The statements with their fixtures and results, and every fixture with the SHA-256 of its chart part (UTF-8) |

The decks are not in git (FR-TST-040). To make them again, run the script with Python 3 in an empty folder that holds `blank.pptx`, a presentation with one blank slide:

```bash
python new_chart_fixtures.py .
```

It also writes `fixtures.json` with the XML of every chart. Author: PowerSharp team. License: CC0-1.0.
