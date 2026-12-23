# Functions of the chart workbook

The formula engine of PowerSharp evaluates the functions below (spec 16 sections 6.11.8 and 6.11.9). A call to any other function evaluates to `#NAME?`: the cell keeps its cached value, `PS1610` is reported once per function and workbook, and chart caches are not overwritten. The engine reads no file, opens no connection and starts no process.

P0 functions are the base set, P1 functions complete the chart subset and P2 functions are modern Excel functions. "Stored as" is the name written in the file. A volatile function is evaluated again only when the recalculation asks for volatile functions.

## Supported functions

<!-- supported:begin -->
| Function | Priority | Stored as | Volatile |
|---|---|---|---|
| SUM | P0 | `SUM` | no |
| AVERAGE | P0 | `AVERAGE` | no |
| MIN | P0 | `MIN` | no |
| MAX | P0 | `MAX` | no |
| COUNT | P0 | `COUNT` | no |
| COUNTA | P0 | `COUNTA` | no |
| IF | P0 | `IF` | no |
| AND | P0 | `AND` | no |
| OR | P0 | `OR` | no |
| NOT | P0 | `NOT` | no |
| ROUND | P0 | `ROUND` | no |
| ABS | P0 | `ABS` | no |
| CONCAT | P0 | `_xlfn.CONCAT` | no |
| CONCATENATE | P0 | `CONCATENATE` | no |
| TRUE | P0 | `TRUE` | no |
| FALSE | P0 | `FALSE` | no |
| ROUNDUP | P1 | `ROUNDUP` | no |
| ROUNDDOWN | P1 | `ROUNDDOWN` | no |
| INT | P1 | `INT` | no |
| TRUNC | P1 | `TRUNC` | no |
| SIGN | P1 | `SIGN` | no |
| MOD | P1 | `MOD` | no |
| POWER | P1 | `POWER` | no |
| SQRT | P1 | `SQRT` | no |
| EXP | P1 | `EXP` | no |
| LN | P1 | `LN` | no |
| LOG | P1 | `LOG` | no |
| LOG10 | P1 | `LOG10` | no |
| PI | P1 | `PI` | no |
| PRODUCT | P1 | `PRODUCT` | no |
| SUMPRODUCT | P1 | `SUMPRODUCT` | no |
| RAND | P1 | `RAND` | yes |
| RANDBETWEEN | P1 | `RANDBETWEEN` | yes |
| SUMIF | P1 | `SUMIF` | no |
| SUMIFS | P1 | `SUMIFS` | no |
| COUNTIF | P1 | `COUNTIF` | no |
| COUNTIFS | P1 | `COUNTIFS` | no |
| AVERAGEIF | P1 | `AVERAGEIF` | no |
| AVERAGEIFS | P1 | `AVERAGEIFS` | no |
| COUNTBLANK | P1 | `COUNTBLANK` | no |
| MEDIAN | P1 | `MEDIAN` | no |
| STDEV | P1 | `STDEV` | no |
| STDEV.S | P1 | `_xlfn.STDEV.S` | no |
| STDEV.P | P1 | `_xlfn.STDEV.P` | no |
| VAR | P1 | `VAR` | no |
| VAR.S | P1 | `_xlfn.VAR.S` | no |
| VAR.P | P1 | `_xlfn.VAR.P` | no |
| LARGE | P1 | `LARGE` | no |
| SMALL | P1 | `SMALL` | no |
| RANK | P1 | `RANK` | no |
| RANK.EQ | P1 | `_xlfn.RANK.EQ` | no |
| PERCENTILE | P1 | `PERCENTILE` | no |
| PERCENTILE.INC | P1 | `_xlfn.PERCENTILE.INC` | no |
| QUARTILE | P1 | `QUARTILE` | no |
| QUARTILE.INC | P1 | `_xlfn.QUARTILE.INC` | no |
| IFERROR | P1 | `IFERROR` | no |
| IFNA | P1 | `_xlfn.IFNA` | no |
| ISBLANK | P1 | `ISBLANK` | no |
| ISNUMBER | P1 | `ISNUMBER` | no |
| ISTEXT | P1 | `ISTEXT` | no |
| ISLOGICAL | P1 | `ISLOGICAL` | no |
| ISERROR | P1 | `ISERROR` | no |
| ISERR | P1 | `ISERR` | no |
| ISNA | P1 | `ISNA` | no |
| NA | P1 | `NA` | no |
| TEXT | P1 | `TEXT` | no |
| VALUE | P1 | `VALUE` | no |
| LEFT | P1 | `LEFT` | no |
| RIGHT | P1 | `RIGHT` | no |
| MID | P1 | `MID` | no |
| LEN | P1 | `LEN` | no |
| FIND | P1 | `FIND` | no |
| SEARCH | P1 | `SEARCH` | no |
| UPPER | P1 | `UPPER` | no |
| LOWER | P1 | `LOWER` | no |
| TRIM | P1 | `TRIM` | no |
| SUBSTITUTE | P1 | `SUBSTITUTE` | no |
| REPT | P1 | `REPT` | no |
| DATE | P1 | `DATE` | no |
| TIME | P1 | `TIME` | no |
| YEAR | P1 | `YEAR` | no |
| MONTH | P1 | `MONTH` | no |
| DAY | P1 | `DAY` | no |
| HOUR | P1 | `HOUR` | no |
| MINUTE | P1 | `MINUTE` | no |
| SECOND | P1 | `SECOND` | no |
| EDATE | P1 | `EDATE` | no |
| EOMONTH | P1 | `EOMONTH` | no |
| WEEKDAY | P1 | `WEEKDAY` | no |
| TODAY | P1 | `TODAY` | yes |
| NOW | P1 | `NOW` | yes |
| INDEX | P1 | `INDEX` | no |
| MATCH | P1 | `MATCH` | no |
| VLOOKUP | P1 | `VLOOKUP` | no |
| HLOOKUP | P1 | `HLOOKUP` | no |
| CHOOSE | P1 | `CHOOSE` | no |
| ROW | P1 | `ROW` | no |
| COLUMN | P1 | `COLUMN` | no |
| ROWS | P1 | `ROWS` | no |
| COLUMNS | P1 | `COLUMNS` | no |
| XLOOKUP | P2 | `_xlfn.XLOOKUP` | no |
| XMATCH | P2 | `_xlfn.XMATCH` | no |
| IFS | P2 | `_xlfn.IFS` | no |
| SWITCH | P2 | `_xlfn.SWITCH` | no |
| MAXIFS | P2 | `_xlfn.MAXIFS` | no |
| MINIFS | P2 | `_xlfn.MINIFS` | no |
| TEXTJOIN | P2 | `_xlfn.TEXTJOIN` | no |
| LET | P2 | `_xlfn.LET` | no |
| SEQUENCE | P2 | `_xlfn.SEQUENCE` | no |
| FILTER | P2 | `_xlfn._xlws.FILTER` | no |
| SORT | P2 | `_xlfn._xlws.SORT` | no |
| UNIQUE | P2 | `_xlfn.UNIQUE` | no |
<!-- supported:end -->

## Unsupported functions

| Function or family | Reason | Planned |
|---|---|---|
| INDIRECT | Volatile. Builds references from text at run time | P3 candidate |
| OFFSET | Volatile. Computes references from offsets, and is often used for dynamic chart ranges | P3 candidate |
| WEBSERVICE | Network access | Never |
| FILTERXML | Processes XML retrieved from web services | Never |
| IMAGE | Downloads images | Never |
| STOCKHISTORY, TRANSLATE, DETECTLANGUAGE and other functions backed by online services | Network access | Never |
| CALL, REGISTER.ID | Load and call native code | Never |
| RTD | Real-time data servers | Never |
| CUBEKPIMEMBER, CUBEMEMBER, CUBEMEMBERPROPERTY, CUBERANKEDMEMBER, CUBESET, CUBESETCOUNT, CUBEVALUE | Connections to OLAP data sources | Never |
| PY | Runs Python in a cloud service | Never |
| INFO, CELL | Return information about the host environment and the file | Not planned |
| LAMBDA, MAP, REDUCE, SCAN, BYROW, BYCOL, MAKEARRAY, ISOMITTED, and names defined as a LAMBDA | User-defined functions | Not planned |
| VBA, XLL and automation add-in functions; macro-sheet names (`function` or `xlm` set) | Code execution | Never |
| `[n]Sheet!A1` references beyond the cached values of the external-link part; DDE and OLE links | Would need file, network or inter-process access | Never: cached values only |
| Every other function: the financial, engineering, database and web families, the remaining statistical functions, GETPIVOTDATA, RANDARRAY, SORTBY, TEXTSPLIT, GROUPBY, PIVOTBY and the rest | Outside the chart-workbook subset | Only by an owner decision |
