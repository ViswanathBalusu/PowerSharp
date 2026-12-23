# Media and objects: interoperability checks in PowerPoint

The manual checks of T15.21.04 (TR-MED-004, TR-MED-005, TR-MED-006). They run on the Windows reference runner for each PowerPoint build that is checked, by a person: the checks play media and open embedded objects, which no test and no agent does.

## Decks

Create each deck with PowerSharp (the operations in brackets), from files the team made itself.

| Deck | Content |
|---|---|
| video | An MP4 (H.264, AAC) video with a poster, a trim and two bookmarks (`addVideo`) |
| audio | An MP3 and a WAV sound, one set to play across slides (`addAudio`) |
| ole | A Package object with a text file and an embedded XLSX workbook (`addOleObject`) |
| controls | A Forms command button and a text box kept as property bags (`addActiveXControl`) |
| zooms | A slide zoom, a section zoom and a summary zoom, each set to return (`addZoom`) |

## Checks

1. Each deck opens without a repair prompt and without a warning other than the one PowerPoint shows for controls.
2. video and audio: each plays in slide show; the trim and the bookmarks are honoured.
3. ole: a double click opens the Package file and the workbook in their applications.
4. controls: the controls load with the properties set, after the security prompt.
5. zooms: a click navigates to the target and returns.

## Results

One row per PowerPoint build and deck: pass, or what failed.

| Date | PowerPoint build | Deck | Result |
|---|---|---|---|
| | | | not run yet |
