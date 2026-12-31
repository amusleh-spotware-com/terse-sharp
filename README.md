<p align="center"><img src="docs/logo.svg" width="112" alt="TerseSharp logo"/></p>

<h1 align="center">TerseSharp</h1>

<p align="center">
  <b>Roslyn for your coding agent — 86 tools over MCP.</b><br/>
  Fewer tokens. Fewer turns of the loop. Only code you would merge.
</p>

<p align="center">
  <a href="https://www.nuget.org/packages/TerseSharp"><img src="https://img.shields.io/nuget/v/TerseSharp.svg?logo=nuget&label=NuGet" alt="NuGet"/></a>
  <a href="https://www.nuget.org/packages/TerseSharp"><img src="https://img.shields.io/nuget/dt/TerseSharp.svg?logo=nuget&label=downloads" alt="Downloads"/></a>
  <a href="https://github.com/amusleh-spotware-com/terse-sharp/actions/workflows/ci.yml"><img src="https://github.com/amusleh-spotware-com/terse-sharp/actions/workflows/ci.yml/badge.svg" alt="CI"/></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-yellow.svg" alt="MIT"/></a>
  <img src="https://img.shields.io/badge/.NET-11-512BD4.svg?logo=dotnet&logoColor=white" alt=".NET 11"/>
  <img src="https://img.shields.io/badge/tools-86-26C281.svg" alt="86 tools"/>
  <img src="https://img.shields.io/badge/tokens-10--30×_fewer-26C281.svg" alt="10-30x fewer tokens"/>
</p>

<p align="center">
  <a href="#-install">Install</a> ·
  <a href="#-save-tokens">Save tokens</a> ·
  <a href="#-go-faster">Go faster</a> ·
  <a href="#-ship-better-code">Ship better code</a> ·
  <a href="#-your-stack">Your stack</a> ·
  <a href="#-dashboard">Dashboard</a> ·
  <a href="#-all-86-tools">All tools</a> ·
  <a href="#-report-a-problem">Report a problem</a>
</p>

---

## What it is

Coding agents read C# as text: whole files, grep hits, line numbers. TerseSharp loads your solution into Roslyn once
and answers by meaning.

> **Without it:** grep `Submit` → 40 hits → read a 2,000-line file → read three callers.
>
> **With it:** `find_usages` → the 6 real references, ~200 tokens, one call.

| 💸 Fewer tokens | ⚡ Fewer calls | 🧪 Better code |
|:---:|:---:|:---:|
| **4.56M** saved in one measured week | **6.1 s** saved per call removed | every edit is **compile-gated** |

## 🚀 Install

```bash
dotnet tool install -g TerseSharp
terse install --skill --guard
```

Restart your agent and ask it about your code. Works with Claude Code, Cursor, VS Code, Windsurf and any MCP client.
No IDE, no licence, no API key. `terse doctor` checks the setup.

<details>
<summary>Manual setup, requirements, updates</summary>

```json
{ "mcpServers": { "terse-sharp": { "command": "terse", "args": ["serve", "--workspace", "C:/path/to/App.slnx"] } } }
```

- **Requirements.** The .NET 11 runtime. A solution pinned to the .NET 10 SDK still loads.
- **Updates.** `terse update` prints the command, and on Windows the running servers that lock the files. A daily check for new
  releases can be turned off with `TERSE_UPDATE=0`.
- **From source.** `dotnet pack src/TerseSharp.Server -c Release -o artifacts/nupkg`, then, outside the repository,
  `dotnet tool install -g TerseSharp --add-source <repo>/artifacts/nupkg --prerelease`.
- **Without a client.** `terse call batch` runs up to 25 tool calls from the shell.
</details>

## 💸 Save tokens

| You ask | Built-in tools | TerseSharp | Saving |
|---|---:|---:|:---:|
| What is on this 2,000-line type? | ~6,000 tokens | ~450 | **13×** |
| Who calls this method? | ~4,000 | ~200 | **20×** |
| Rename it everywhere | ~5,000 | ~150 | **30×** |
| Why is the build red? | ~8,000 | ~600 | **13×** |

Success answers in one line. Failures, rollbacks and warnings always print in full.

<details>
<summary>How it was measured</summary>

We replayed 508 real Claude Code sessions on a 31,000-file solution, and ran the built-in tool behind each of the 6,045
TerseSharp calls.

| | Tokens |
|---|---:|
| TerseSharp | **2.41M** |
| `Read`, `Grep` and the shell | **6.97M** |
| **Saved** | **4.56M, 2.9× the bill** |

| Call | Built-in cost | TerseSharp cost | |
|---|---:|---:|---:|
| `find_implementations` × 72 | 192k | 4k | **44.9×** |
| `find_usages` × 274 | 1.26M | 111k | **11.4×** |
| ranged `read_text` × 446 | 1.59M | 308k | **5.2×** |
| `get_file_outline` × 162 | 402k | 112k | **3.6×** |
| `search_symbols` × 520 | 860k | 272k | **3.2×** |
| `get_symbol_source` × 630 | 1.26M | 405k | **3.1×** |

With every assumption pushed *against* TerseSharp, the saving is still 2.09M tokens, 1.9×. Two tools, `diff_symbols` and
`list_tests`, cost more than the raw command in that week.
</details>

## ⚡ Go faster

Every tool call costs the agent about **6.1 seconds** before the tool even runs. TerseSharp needs fewer of them.

- **One call, not a chain.** `get_symbol usages=true` says what a symbol is, who uses it and what implements it.
- **Batches.** 10 files, 25 edits or 10 searches in one call.
- **Edits that land together.** A new signature and all its callers, in one step.
- **Milliseconds at any size.** With 161 projects and 36,000 files loaded on Windows, a warm `find_usages` takes 11 ms and a text search 15 ms.
- **Fast tests.** Built once, run in parallel, **38% faster**.

## 🧪 Ship better code

### Every edit is compile-gated

An edit that adds a compile error is **rolled back**, in dependent projects too. Results are tagged `EXACT` (proven by
Roslyn) or `HEURISTIC` (a text match). TerseSharp never guesses.

### Code health, scored on every edit

Each edited file gets a **score from 1 to 10**, in the style of
[CodeScene](https://codescene.io/docs/guides/technical/code-health.html). An edit that takes it below 9 is reported:

```
WARNING policy  TERSE114  src/Orders.cs:1  <file>  code health 7.5 (Brain Method Orders.Classify, Complex Method Orders.Classify, Large Method Orders.Classify) is below 9
```

<details>
<summary>What lowers the score</summary>

| Smell | Triggers when a method… | Penalty |
|---|---|:---:|
| Brain Method | is complex **and** large (on top of those two, so 2.5 in all) | 1.5 |
| Deep Nested Complexity | nests 4 or more levels | 0.75 |
| Complex Method | has a cyclomatic complexity of 10 or more | 0.5 |
| Large Method | has more than 70 lines | 0.5 |
| Bumpy Road | has 2 or more separate blocks of nested logic | 0.5 |
| Excess Function Arguments | takes more than 4 parameters | 0.25 |
| Complex Conditional | joins 3 or more conditions | 0.25 |
| Code Duplication | repeats another method of the file | 0.5 |
| Low Cohesion | *(a type)* splits into 3 or more unrelated groups of members | 1.0 |
| Large File | *(the file)* is over 1,000 lines | 1.0 |

</details>

### 80 policy rules, your standards

Tell the agent once how your team writes C#. Every edit is judged before it lands, and each finding says what to write
instead:

```
WARNING policy  TERSE124  src/Orders.cs:5  Orders.Load  blocks on client.GetStringAsync("/orders").Result
  fix: make Load async and await client.GetStringAsync("/orders")
```

Rules warn until you say `reject`, in `.terse.json`:

```json
{ "policy": {
    "groups":    { "async": "reject", "dates": "off" },
    "rules":     { "codeHealth": { "action": "reject", "limit": 9 }, "blockingWait": "warn" },
    "analyzers": { "CA1822": "reject" },
    "bans":      { "apis": { "T:System.Collections.ArrayList": "use List<T>" }, "presets": ["syncOverAsync"] },
    "overrides": [ { "paths": ["UnitTests/"], "rules": { "codeHealth": "warn" } } ] } }
```

🤖 **Or let your agent write it.** In Claude Code, `/terse-policy CLAUDE.md` turns your coding guidelines into policies.

<details>
<summary>What the rules cover</summary>

| Topic | What it catches | Rules |
|---|---|:---:|
| structure | Long methods, deep nesting, vague names, comments, poor code health | 22 |
| `strings` | Comparisons that follow the machine's culture | 2 |
| `async` | Blocked threads, lost tasks, tokens not passed on | 5 |
| `exceptions` | Swallowed failures, lost causes | 3 |
| `lifetime` | Leaked handlers, timers and disposables, broken locks | 4 |
| `values` | Dropped results, swapped arguments, saved numbers that move | 5 |
| `dates` | Wrong calendar math, mixed time zones | 3 |
| `patternMatching` | `if` ladders that are one `switch` expression | 1 |
| `performance` | Needless copies, LINQ that works twice | 4 |
| `modernApi` | Old calls where every target has a newer one | 1 |
| `security` | Injection, unchecked input, constant keys | 3 |
| `types` | Classes left open by accident | 3 |
| `frameworks` | ASP.NET Core, EF Core, Blazor, WPF, WinForms, Avalonia, MAUI, Unity, XAML, AOT and test mistakes | 10 |
| `generators` | Source generators that run again on every edit | 1 |
| `functional` *(off)* | Mutable data, side effects in your core | 3 |
| `bans` *(off)* | The APIs, constructs, text and files you list | 5 |
| `conventions` *(off)* | Your house rules: paired calls, member order, type contracts | 5 |

</details>

<details>
<summary>Settings, and how they apply</summary>

| Setting | What it does |
|---|---|
| `groups` | Sets a whole topic: `reject`, `warn` or `off`. |
| `rules` | Sets one rule and its limit. Beats the group. |
| `analyzers` | Judges edits, `analyze` and `gate` with any analyzer id your projects reference. |
| `bans` | APIs, constructs and text your team does not use, and files nobody edits by hand. Reads `BannedSymbols.txt` too. |
| `overrides` | Changes rules for part of the tree. The most specific path wins. |

- Only what the edit **introduces** counts. Old findings never block a clean change.
- A newer syntax or API is offered only where every target framework has it.
- Without a `policy` section, only the two comment rules run.
- `allowPolicy=true` lets one edit through and names what it skipped. `"allowOverride": false` closes that door.
- Files cascade like `.editorconfig`, from your home folder down to the repository root.

</details>

<details>
<summary>The prompt for agents other than Claude Code</summary>

```text
Read our coding guidelines in CLAUDE.md and docs/coding-standards.md.
Turn every rule that can be checked on an edit into TerseSharp policies, in .terse.json beside the solution.
Reference: https://github.com/amusleh-spotware-com/terse-sharp#80-policy-rules-your-standards

- Keep what .terse.json already holds.
- Prefer a built-in rule or group. Use bans, conventions, naming or an analyzer id for the rest.
- Set every rule to "warn". Give each ban a message that says what to write instead.
- Where a guideline holds for one folder only, limit the rule with paths and except.
- Prove each rule with write_text dryRun=true: code that breaks it is reported, code that follows it is not.
- Tell me how many findings each rule has in our code today, and which guidelines cannot be a policy.
```

Commit `.terse.json`, then raise the rules you trust from `warn` to `reject`.

</details>

<details>
<summary>House rules: what your CLAUDE.md asks for, checked on every edit</summary>

```json
{ "policy": {
    "bans": {
      "apis":  { "T:System.IO.File": { "message": "use the injected file service", "action": "reject", "paths": ["src/"], "except": ["src/Files/"] },
                 "M:System.Globalization.CultureInfo.set_CurrentCulture(*)": "let the test framework set the culture" },
      "text":  { "^\\s*#if\\b.*\\bMACOS\\b": { "message": "put the difference behind an interface", "paths": ["src/Shared/"] } },
      "paths": { "**/*.g.cs": { "message": "run the generator", "action": "reject" }, "Directory.Packages.props": "warn" } },
    "rules": {
      "pairedCalls":    { "pairs": ["AddListener -> RemoveListener", "+= -> -="] },
      "baseCalls":      { "methods": ["OnDispose"] },
      "typeContracts":  { "require": ["class *ViewModel => INotifyPropertyChanged", "enum => [ProtoContract] in src/Wire/"] },
      "memberOrder":    { "order": ["constants | staticFields", "fields", "[SetUp]", "Create*", "methods", "tests"], "paths": ["tests/"] },
      "memberSpacing":  { "compact": ["Mock"], "paths": ["tests/"] } } } }
```

| Entry | What an edit may not do |
|---|---|
| `bans.apis` with `paths`, `except` | Use the API in that part of the tree. The id of a property setter (`set_...`) bans the write and leaves the read legal. |
| `bans.text` | Add text that matches a regular expression, in any file. `^` and `$` match at each line. |
| `bans.paths` | Change, move or delete a file nobody edits by hand. The closest entry decides, so `"off"` opens one file under a wider glob. |
| `stableNumbers` | Change a number that saved data knows: `[ProtoMember]`, `[Key]`, `[Id]`, `[MemoryPackOrder]`, `[DataMember(Order = ...)]`, or the value of a public enum member. It is on by default; `"attributes"` adds your own. |
| `pairedCalls` | Open a pair without closing it in the same file, on the same receiver and argument. |
| `baseCalls` | Override one of these methods and never call its base. |
| `typeContracts` | Add a type without what its kind must have. Write `kind Name* : Base => [Attribute]` or `=> Interface`, with `in folder/` at the end if it holds there alone. The kinds are `type`, `class`, `struct`, `interface`, `enum` and `enumMember`; the name and the base are optional. |
| `memberOrder` | Put a member out of order. A slot is a kind (`constants`, `staticFields`, `fields`, `constructors`, `properties`, `events`, `methods`, `nestedTypes`, `tests`), an `[Attribute]` or a method name such as `Create*`; <code>&#124;</code> puts several in one slot. |
| `memberSpacing` | Leave out the blank line between two members. Fields of the types in `compact` may stand together. |

A convention is off until you name it, and warns until you add `"action": "reject"`. Each one takes `paths` and `except`, so
it can hold for one folder. An entry that cannot be read is named on the next edit, never dropped in silence.

</details>

<details>
<summary>All 80 rules</summary>

| Topic | Rule | Catches | Default |
|---|---|---|---|
| Structure | `TERSE100` `cognitiveComplexity` | Cognitive complexity of a method | 15 |
|  | `TERSE101` `methodStatements` | Statements per method | 10 |
|  | `TERSE102` `typeMethods` | Methods per type | 10 |
|  | `TERSE103` `constructorDependencies` | Constructor dependencies | 5 |
|  | `TERSE104` `parameterCount` | Parameters | 5 |
|  | `TERSE105` `methodNameLength` | Shortest method name | 3 |
|  | `TERSE106` `meaninglessSuffix` | Type names ending in `Manager`, `Helper` or `Processor` | on |
|  | `TERSE107` `naming` | Naming pattern per kind of declaration | on |
|  | `TERSE108` `asyncVoid` | `async void` | on |
|  | `TERSE109` `complexCondition` | Operands in one condition | 3 |
|  | `TERSE110` `chainedReferences` | Reaching through one object into the next | off |
|  | `TERSE111` `nestingDepth` | Nesting depth | 3 |
|  | `TERSE112` `comments` | Comments | on, always |
|  | `TERSE113` `xmlDocs` | XML doc comments | on, always |
|  | `TERSE114` `codeHealth` | Code health score of the file | 9 |
|  | `TERSE115` `duplicatedLiterals` | The same text literal again and again | 3 uses |
|  | `TERSE116` `fieldsPerType` | Fields per type | 15 |
|  | `TERSE117` `localsPerMethod` | Locals per method | 15 |
|  | `TERSE118` `delegateReturn` | A method that returns a lambda | on |
|  | `TERSE119` `constantLambda` | A lambda that only wraps a constant | on |
|  | `TERSE120` `lambdaLocal` | A lambda kept in a local only to pass it on | on |
|  | `TERSE121` `localFunctions` | Local functions | on |
| `strings` | `TERSE122` `stringEquality` | `==` or `Equals` on two strings without a `StringComparison` | on |
|  | `TERSE123` `cultureDefault` | Text searched, compared or sorted by the machine's culture | on |
| `async` | `TERSE124` `blockingWait` | `.Result`, `Wait()`, or a synchronous call with an async twin | on |
|  | `TERSE125` `asyncShape` | Async code that loses its work or its exception | on |
|  | `TERSE126` `cancellationToken` | A token in reach that is not passed on | on |
|  | `TERSE127` `acceptToken` | An async method that takes no token | off |
|  | `TERSE128` `explicitNoToken` | `CancellationToken.None` while a token is in reach | off |
| `exceptions` | `TERSE129` `exceptionShape` | Empty catches, lost causes, swallowed cancellation | on |
|  | `TERSE130` `catchAll` | `catch (Exception)` without a filter | off |
|  | `TERSE131` `exceptionFlow` | Exceptions used as normal flow where a `TryX` form exists | on |
| `lifetime` | `TERSE132` `lifetimeAndLocks` | An `HttpClient` per call, lost timers, locks on the wrong object | on |
|  | `TERSE133` `keptAlive` | Handlers, registrations and static lists that keep objects alive | on |
|  | `TERSE134` `undisposed` | Disposables and native memory not released on every path | on |
|  | `TERSE135` `eventLambda` | Lambdas that can never be unsubscribed | on |
| `values` | `TERSE136` `ignoredOrWrongValue` | Dropped results, integer division used as a fraction | on |
|  | `TERSE137` `suspiciousCode` | Shapes taken from real bug fixes: useless null tests, swapped arguments | on |
|  | `TERSE138` `suppressions` | `#pragma warning disable` and `[SuppressMessage]` without a reason | on |
|  | `TERSE139` `nullForgiving` | The null-forgiving `!` | off |
|  | `TERSE174` `stableNumbers` | A `[ProtoMember]`, `[Key]` or `[Id]` number or a public enum value that saved data knows, changed or used again | on |
| `dates` | `TERSE140` `calendarMath` | Years and months counted in days | on |
|  | `TERSE141` `dateEqualityAndZones` | Local time mixed with UTC | on |
|  | `TERSE142` `dateText` | Date formats with the wrong letters, or no culture | on |
| `patternMatching` | `TERSE143` `branchShape` | `if` ladders, nested conditionals, `return true` / `return false` | on |
| `performance` | `TERSE144` `copyToLook` | `Substring`, `Trim` or `Split` only to look at the text | on |
|  | `TERSE145` `extraCopy` | Strings and buffers built twice | on |
|  | `TERSE146` `linqWaste` | LINQ with a pass or a copy too many | on |
|  | `TERSE147` `perCallFactory` | `Regex`, `SearchValues` or frozen sets built on every call | on |
| `modernApi` | `TERSE148` `modernApi` | Calls and forms every target framework has a newer one for | on |
| `security` | `TERSE149` `securityBasics` | Values joined into SQL or a shell command, constant keys, disabled certificate checks | on |
|  | `TERSE168` `webSecurity` | Request input that reaches a redirect, path, page or script unchecked | on |
|  | `TERSE169` `resourceLimits` | Removed size limits, uploads unpacked without one | on |
| `types` | `TERSE150` `inheritance` | Inheriting from your own classes | off |
|  | `TERSE151` `sealedByDefault` | A class nobody said may be derived from | on |
|  | `TERSE152` `closedByDefault` | Hierarchies that could be `closed`, a catch-all over a closed type | on |
| `frameworks` | `TERSE156` `frameworkMisuse` | Logs without the exception, two calls on one `DbContext` | on |
|  | `TERSE157` `blazor` | Renders asked for from the wrong thread, `Dispose` nobody calls | on |
|  | `TERSE158` `aspNetCore` | Middleware in the wrong order, results nobody returns | on |
|  | `TERSE159` `efCore` | Queries that throw, leak a tenant or read the whole table | on |
|  | `TERSE160` `unity` | Unity calls too early, off the main thread or on every frame | on |
|  | `TERSE161` `aotSafety` | Code a native AOT or trimmed publish breaks | on |
|  | `TERSE166` `testStrength` | Tests that cannot fail | on |
|  | `TERSE167` `libraryMisuse` | Polly, FluentValidation, Orleans and gRPC calls without effect | on |
|  | `TERSE170` `uiCode` | Thread and property rules of WPF, WinForms, Avalonia and MAUI | on |
|  | `TERSE171` `xamlRules` | XAML that builds and then throws, stays empty or ignores a value | on |
| `generators` | `TERSE162` `sourceGenerator` | Values that never compare equal, colliding output names | on |
| `functional` | `TERSE153` `immutableData` | Data that can change after construction | off |
|  | `TERSE154` `functionalCore` | Files, clocks and other side effects in the folders you name | off |
|  | `TERSE155` `errorsAsResults` | Your own exceptions thrown for expected outcomes | off |
| `bans` | `TERSE163` `bannedApis` | The APIs and presets you list | off |
|  | `TERSE164` `bannedConstructs` | The constructs you switch on, such as `region` or `dynamic` | off |
|  | `TERSE165` `events` | New `event` members | off |
|  | `TERSE172` `bannedText` | Text that matches your patterns, in C# and in every other file | off |
|  | `TERSE173` `protectedPaths` | A change to a file you protect | off |
| `conventions` | `TERSE175` `pairedCalls` | An opening call with no closing call in the file | off |
|  | `TERSE176` `baseCalls` | An override that never calls its base method | off |
|  | `TERSE177` `typeContracts` | A type without the attribute or interface its kind must have | off |
|  | `TERSE178` `memberOrder` | A member outside its place in the type | off |
|  | `TERSE179` `memberSpacing` | Two members with no blank line between them | off |

A number is the limit. *Always* means also without a `policy` section.

</details>

### One call for the whole quality gate

`gate` analyzes, formats and cleans up the files you changed, and answers one line:
`clean analyzed=42 fixed=3 remaining=0`.

## 🛡️ Stays on the rails

- **The guard.** A hook blocks `Read`, `Grep`, `cat` and `dotnet build` on C#, and hands the agent the exact call to make instead.
- **Folder rules.** Nested `CLAUDE.md` files reach the agent when it first touches that folder.
- **Read-only mode.** `terse serve --read-only` refuses every write.
- **A small surface.** A solution with no XAML, Razor or `.resx` advertises **55 tools, ≤25,700 tokens**. The full list stays under
  a **31,100-token ceiling**.

<details>
<summary>What the guard blocks, and which solution loads</summary>

- **Blocked in a .NET tree:** built-in reads and edits of `.cs`, `.razor`, `.xaml`, `.resx`, `.csproj`, `.sln` and friends; shell text
  tools (`grep`, `cat`, `sed`, `ls`…); `dotnet build`, `test`, `format`, `clean` and `list package`; `git status`, `diff`, `log`,
  `ls-files` and tag listings; a `sleep` longer than two seconds. Also behind `bash -c`, `env` or `command`, and a build or a write
  to source behind `xargs`, `time` and the like.
- **Allowed:** `dotnet restore`, `pack`, `publish` and `run`, `git blame`, every git command that changes history, what runs in
  `docker`, `podman` or `wsl`, anything outside a .NET
  tree or under the temp folder, and a shell write to a file that is no .NET source.
- A cheap read beside other work (`git log`, `ls`, `grep`…) just runs. A build or a read of source is taken out of the command when
  that is provably safe, and so is a later read of the log that build would have written.
- While no server is connected, built-in tools go through with a note to reconnect with `/mcp`.
- `terse uninstall` removes the guard. `TERSE_GUARD_LOG=<path>` logs each decision.
- With several solutions in one folder, the one named for your OS loads first. `workspace.path` in `.terse.json` pins it.
- `--tools core` narrows the tool list further, and `.terse.json` can hide any group or tool.

</details>

## 🧩 Your stack

| | What you get |
|---|---|
| 🔷 **Blazor / Razor** | `razor_validate` catches a parameter that compiles but throws at render. |
| 🟣 **WPF, MAUI, WinUI, Avalonia** | `xaml_bindings validate=true` checks every `{Binding}` path. |
| 🟢 **ASP.NET Core** | `list_endpoints` lists every route, `find_registrations` every DI registration. |
| 🟡 **Localization** | Missing translations and placeholder mismatches in `.resx` and `.resw`. |
| 🔁 **Rename** | Carries into XAML and Razor, and warns when Debug and Release would disagree. |

Unity projects work too. VB and F# projects load, but the tools are C#-first.

## 📊 Dashboard

See what TerseSharp does for you, live, on your own machine. Off until you turn it on.

```bash
terse dashboard enable    # start recording
terse dashboard           # open it in your browser
```

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/dashboard-dark.png"/>
    <img src="docs/dashboard-light.png" alt="The dashboard overview with sample data: tokens saved, time saved, tokens in and out, calls, mistakes prevented, sessions and the median call" width="100%"/>
  </picture>
</p>
<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/dashboard-graphs-dark.png"/>
    <img src="docs/dashboard-graphs-light.png" alt="Dashboard graphs with sample data: tokens in and out, calls answered and refused, tools ranked by calls, and time saved by tool" width="100%"/>
  </picture>
  <br/><sub>Sample data</sub>
</p>

It listens on `localhost` only, and nothing is ever sent anywhere. A call counts as a saving only when the built-in cost is known.
A file counts once for each agent, and again after it changed or the conversation was compacted. Which agent made a call is known in
Claude Code after `terse install --guard`; other file reads are left out, and the page says how many.
Time saved counts two things: runs that were not repeated, and round trips that were not made.

Tokens and time saved are estimates. The token count is 4% off on average, and at most 12% off for 95 of 100 texts, against a public
tokenizer (`o200k_base`). Claude's own tokenizer is not public, so its count can differ by more. Each page explains its numbers.

<details>
<summary>Pages, commands and what is stored</summary>

| Page | What it answers |
|---|---|
| **Overview** | How many tokens and how much time did I save? What went in and out? How much memory do the running servers hold now? |
| **Calls** | What did the agent send, and what did it get back? |
| **Sessions** | What did each run of the server do? |
| **Repositories** | Which `.terse.json` files apply, and which rules caught something? How much memory does each repository take now? |
| **Protection** | Which mistakes never landed? |
| **Settings** | How long and how much to keep, and buttons to delete it. |

| Command | What it does |
|---|---|
| `terse dashboard` | Serves it until Ctrl+C. `--port` picks the port, `--no-browser` only prints the address. |
| `terse dashboard enable` | Turns recording on, in running servers too. |
| `terse dashboard disable` | Turns it off. What was recorded stays. |
| `terse dashboard clear` | Deletes what was recorded. |

Memory is read from the operating system when a page loads, for every running server, also with recording off. A server that has several
repositories loaded is split by their loaded files, which is an estimate; the parts add up to the total.

Events live in `~/.terse/dashboard`, by default for 30 days and up to 64 MB, with the first 2,000 characters of each input and
answer; the ids that say which agent made a call stay twice as long. That text can hold source code and secrets: set it to 0 in Settings to keep none of it. Policy findings always keep
their file and message.

</details>

## 📣 Report a problem

A tool answered wrong or wasted your time? Your agent writes the report.

1. **`/terse-report`** in Claude Code reproduces each problem of the last 7 days on invented code, and writes a draft. Nothing is sent.
2. **`terse report submit`** in your terminal shows each draft. **`y`** opens a GitHub issue, **`n`** skips it.

Issues are public. Drafts holding a user path, an email address or a key are refused, but read the text before you answer `y`.

<details>
<summary>First-time setup, and numbers only</summary>

Run `terse install --skill`, install the [GitHub CLI](https://cli.github.com) and run `gh auth login`.

`terse report --days 14` writes only tool names, error names and counts to `~/.terse/reports`, and sends nothing. It reads Claude
Code sessions and terse's own call log, which keeps 30 days and never an argument; `TERSE_CALL_LOG=0` turns that log off.

</details>

## 🧰 All 86 tools

<details>
<summary>Show the list</summary>

| Group | Tools |
|---|---|
| **Workspace** | `load_workspace` · `workspace_status` · `list_workspaces` · `unload_workspace` · `list_projects` |
| **Navigate** — replaces `Read`/`Grep` | `search_symbols` · `get_symbol` · `get_file_outline` · `get_type_outline` · `get_symbol_source` · `find_usages` · `find_implementations` |
| **Beyond grep** | `find_registrations` · `list_endpoints` |
| **Analyze & clean** | `analyze` · `format` · `cleanup` · `gate` · `clean` · `get_diagnostics` |
| **Edit** | `replace_symbol_body` · `replace_symbol` · `add_member` · `delete_symbol` · `rename_symbol` |
| **Refactor** | `extract_interface` · `move_type_to_file` · `move_type_to_namespace` · `change_signature` · `undo_last_change` |
| **Projects & packages** | `solution_projects` · `solution_add_project` · `solution_remove_project` · `project_create` · `project_properties` · `project_set_property` · `project_add_reference` · `project_remove_reference` · `package_list` · `package_add` · `package_remove` |
| **XAML** | `xaml_outline` · `xaml_names` · `xaml_resources` · `xaml_resolve` · `xaml_styles` · `xaml_bindings` · `xaml_validate` · `xaml_find` · `xaml_codebehind` · `xaml_localization` · `xaml_set_property` · `xaml_add_element` · `xaml_remove_element` |
| **Razor / Blazor** | `razor_outline` · `razor_component` · `razor_find` · `razor_bindings` · `razor_codebehind` · `razor_validate` · `razor_set_attribute` · `razor_add_element` · `razor_remove_element` · `razor_set_directive` |
| **Localization** | `resx_files` · `resx_get` · `resx_find` · `resx_usages` · `resx_set` · `resx_remove` · `resx_rename` · `resx_validate` |
| **Files** | `read_text` · `write_text` · `edit_text` · `find_files` · `search_text` · `search_regex` |
| **Git** | `changed_files` · `diff_symbols` · `diff_text` · `history` |
| **Build & test** | `build` · `run_tests` · `rerun_failed` · `list_tests` |

</details>

## ❓ FAQ

- **Will it change code behind my back?** No. Only a writing tool your agent calls does, `dryRun=true` previews it, and
  `--read-only` turns all writes off.
- **Huge solutions, several worktrees?** Yes. Four solutions stay loaded, more on a machine with over 16 GB of memory
  (`--max-workspaces` sets the number), idle ones release their memory, and an ambiguous request lists the candidates.
- **Out of scope?** Databases, debugging and profiling. Git history is read-only.

## 🤝 Contributing

Two rules: **a tool without an E2E test is not done**, and **a tool that does not beat the built-in it replaces does not
ship**. See [CONTRIBUTING.md](CONTRIBUTING.md) and the open backlog in [IMPROVEMENTS.md](IMPROVEMENTS.md).

[CHANGELOG.md](CHANGELOG.md) · [RELEASING.md](RELEASING.md) · [SECURITY.md](SECURITY.md) · MIT licensed, see [LICENSE](LICENSE).

<p align="center">
  <sub>Built on <a href="https://github.com/dotnet/roslyn">Roslyn</a> and the
  <a href="https://github.com/modelcontextprotocol/csharp-sdk">MCP C# SDK</a>.</sub>
</p>
