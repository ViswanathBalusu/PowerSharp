# Macro risk rules VBAR

The rules of the macro risk report, which `analyzeMacros` gives and PSL3301 and PSL3302 use (spec 33 section 4.10). They look for names in the source code and run nothing. **A finding is a heuristic, not a verdict**: ordinary macros use some of these too, and a harmful macro can avoid them all.

## VBAR001

- Name: Auto-run procedure
- Meaning: A procedure with a name that the host runs on its own (Auto_Open, Auto_Close, Auto_Exec, AutoExec) starts code without a user action.
- Category: autoExec
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Read the procedure with `getMacroSource`, and remove it if nobody expects code that runs by itself.

## VBAR002

- Name: Slide show event procedure
- Meaning: A procedure with the name OnSlideShowPageChange or OnSlideShowTerminate is called by the host while a slide show runs, so its code starts without a user action.
- Category: autoExec
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Read the procedure with `getMacroSource`, and remove it if nobody expects code that runs by itself.

## VBAR003

- Name: Document or application event handler
- Meaning: An event handler such as Document_Open, *_Activate or App_* in a document or class module runs when the host raises the event, so its code starts without a user action.
- Category: autoExec
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Read the procedure with `getMacroSource`, and remove it if nobody expects code that runs by itself.

## VBAR004

- Name: Shell function
- Meaning: The Shell function starts a program with arguments of the macro's choosing.
- Category: shellAndProcess
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR005

- Name: WScript.Shell object
- Meaning: A WScript.Shell object can run commands, read and write the registry and expand environment variables.
- Category: shellAndProcess
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR006

- Name: Shell.Application object
- Meaning: A Shell.Application object can start programs and open files through the Windows shell.
- Category: shellAndProcess
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR007

- Name: Exec method
- Meaning: A call of .Exec starts a process and can read its output; scripting hosts offer it for running commands.
- Category: shellAndProcess
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR008

- Name: Run method
- Meaning: A call of .Run starts a program or script when the object is a scripting host; it is also the name of harmless calls such as starting a slide show or Application.Run.
- Category: shellAndProcess
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR009

- Name: FileSystemObject
- Meaning: A Scripting.FileSystemObject reads, writes, copies and deletes files and folders.
- Category: shellAndProcess
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR010

- Name: Outlook automation
- Meaning: An Outlook.Application object can read mail and contacts and send mail on behalf of the user.
- Category: shellAndProcess
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR011

- Name: Office automation
- Meaning: Automating Word, Excel or Access lets a macro reach the macros and data of another application.
- Category: shellAndProcess
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know which program it starts and why.

## VBAR012

- Name: HTTP client object
- Meaning: An XMLHTTP, ServerXMLHTTP or WinHttpRequest object sends requests to servers and reads what they return.
- Category: networkAndDownload
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know what it loads, and from where.

## VBAR013

- Name: Internet Explorer automation
- Meaning: An InternetExplorer.Application object opens web pages and can run script in them.
- Category: networkAndDownload
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know what it loads, and from where.

## VBAR014

- Name: URLDownloadToFile
- Meaning: URLDownloadToFile saves the content of a URL to a file; a declaration of it and a call of it both match.
- Category: networkAndDownload
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know what it loads, and from where.

## VBAR015

- Name: ADODB.Stream object
- Meaning: An ADODB.Stream object turns downloaded bytes into a file; it is the usual second half of a download.
- Category: networkAndDownload
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know what it loads, and from where.

## VBAR016

- Name: Socket access
- Meaning: A Winsock control or a call of WSAStartup opens raw network connections.
- Category: networkAndDownload
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know what it loads, and from where.

## VBAR017

- Name: Network API declaration
- Meaning: A Declare of a function in urlmon, wininet, winhttp, wsock32 or ws2_32 gives the macro direct access to downloads and sockets.
- Category: networkAndDownload
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Do not run the macro until you know what it loads, and from where.

## VBAR018

- Name: Application.Run with a computed name
- Meaning: Application.Run with a name that is not a plain string calls a procedure that cannot be read from the source.
- Category: dynamicCodeAndEvasion
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR019

- Name: Eval and Excel 4 macros
- Meaning: Eval and ExecuteExcel4Macro run code that is built as text.
- Category: dynamicCodeAndEvasion
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR020

- Name: Environ function
- Meaning: Environ reads environment variables; macros use it to find folders, user names and paths for dropped files.
- Category: dynamicCodeAndEvasion
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR021

- Name: Chr-heavy string building
- Meaning: A statement that builds text from many Chr or ChrW calls hides the text from a reader and from simple searches.
- Category: dynamicCodeAndEvasion
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR022

- Name: Base64-looking literal
- Meaning: A long string literal of base64 characters can carry an encoded payload.
- Category: dynamicCodeAndEvasion
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR023

- Name: VBA project access
- Meaning: Code that reaches the VBProject, its VBComponents or the VBE can inspect and change the project it runs from.
- Category: dynamicCodeAndEvasion
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR024

- Name: Code written into the project
- Meaning: AddFromString, AddFromFile, InsertLines and ReplaceLine write VBA source into a module at run time (self-modification).
- Category: dynamicCodeAndEvasion
- Severity: high
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Ask the author why the code hides or makes other code. Remove the module if there is no answer.

## VBAR025

- Name: Open for Output or Append
- Meaning: Open ... For Output or For Append creates or extends a file.
- Category: fileSystemAndRegistry
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Check which files or registry keys the macro changes.

## VBAR026

- Name: CreateTextFile
- Meaning: CreateTextFile creates a file and returns a stream to write to it.
- Category: fileSystemAndRegistry
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Check which files or registry keys the macro changes.

## VBAR027

- Name: SaveToFile
- Meaning: SaveToFile writes the content of a stream to a file; macros use it to drop downloaded or decoded bytes.
- Category: fileSystemAndRegistry
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Check which files or registry keys the macro changes.

## VBAR028

- Name: Kill statement
- Meaning: Kill deletes files.
- Category: fileSystemAndRegistry
- Severity: low
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Check which files or registry keys the macro changes.

## VBAR029

- Name: Registry access
- Meaning: RegWrite, RegRead and RegDelete of a WScript.Shell object read and change the registry, for example to persist or to lower security settings.
- Category: fileSystemAndRegistry
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Check which files or registry keys the macro changes.

## VBAR030

- Name: Declare statement
- Meaning: A Declare statement binds a function of a native library to the macro, so the macro can call the operating system directly; the finding names the library and the function.
- Category: declare
- Severity: medium
- Raised by: `MacroRiskReport`, `analyzeMacros`

Remediation: Check which function of the system the declaration calls.
