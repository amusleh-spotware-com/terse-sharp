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
  <a href="#-save-tokens">Save tokens</a> ·
  <a href="#-go-faster">Go faster</a> ·
  <a href="#-ship-better-code">Ship better code</a> ·
  <a href="#-your-stack">Your stack</a> ·
  <a href="#-install">Install</a> ·
  <a href="#-dashboard">Dashboard</a> ·
  <a href="#-report-a-problem">Report a problem</a> ·
  <a href="#-all-86-tools">All tools</a>
</p>

---

## What it is

Coding agents read C# the hard way. They open whole files, grep for names, and guess at line numbers.
TerseSharp gives them the compiler's view instead. It loads your solution into Roslyn once and answers
by meaning, not by text.

> **Without it:** grep `Submit` → 40 hits → read a 2,000-line file → read three callers → edit by line number.
> **With it:** `find_usages` → the 6 real references, ~200 tokens, one call.

| | | |
|:---:|:---:|:---:|
| 💸 **Save tokens** | ⚡ **Go faster** | 🧪 **Ship better code** |
| **4.56M tokens** not spent in one measured week, **2.9×** the whole bill | every round trip it removes saves **6.1 s** of model wait | every edit is **compile-gated** and checked against your **code health** bar |

---

## 💸 Save tokens

We replayed **508 real Claude Code sessions** on a 31,000-file solution. Each of the **6,045** TerseSharp
calls was re-priced against the built-in tool it replaced, run for real.

| | Tokens |
|---|---:|
| What TerseSharp actually cost | **2.41M** |
| What `Read`, `Grep` and the shell would have cost | **6.97M** |
| **Saved** | **4.56M (2.9× the bill)** |

The saving compounds. Each token in context was re-read 33 times from cache, so 4.56M tokens not sent
means about **150M tokens never re-read**.

| You ask | Built-in tools | TerseSharp | Saving |
|---|---|---|:---:|
| What is on this 2,000-line type? | read it all, ~6,000 tokens | `get_type_outline`, ~450 | **13×** |
| Who calls this method? | grep and follow-ups, ~4,000 | `find_usages`, ~200 | **20×** |
| Rename it everywhere | ~5,000, and it misses the interface | `rename_symbol`, ~150, correct | **30×** |
| Why is the build red? | ~8,000 tokens of MSBuild log | `build`, ~600 | **13×** |
| What did I just change? | the whole patch | `diff_symbols`, the changed declarations | **10×** |

**Success is quiet.** A successful edit answers in one line. The diff is there only when you ask for it
with `verbose=true`. Failures, rollbacks and warnings always print in full.

<details>
<summary>Per-tool breakdown and the pessimistic floor</summary>

| Call | Built-in cost | TerseSharp cost | |
|---|---:|---:|---:|
| `find_implementations` × 72 | 192k | 4k | **44.9×** |
| `find_usages` × 274 | 1.26M | 111k | **11.4×** |
| ranged `read_text` × 446 | 1.59M | 308k | **5.2×** |
| `get_file_outline` × 162 | 402k | 112k | **3.6×** |
| `search_symbols` × 520 | 860k | 272k | **3.2×** |
| `get_symbol_source` × 630 | 1.26M | 405k | **3.1×** |

Priced with every assumption pushed *against* TerseSharp, the saving is still **2.09M tokens, 1.9×**.
Two tools, `diff_symbols` and `list_tests`, cost more than the raw command in that week. That is logged
in the backlog, not hidden.
</details>

---

## ⚡ Go faster

An agent task is a loop: call a tool, wait, read, call again. Measured over 36,075 real tool calls,
**every turn of that loop costs 6.1 seconds** before the tool even runs. The fastest call is the one
the agent never needs to make.

- **One call instead of a chain.** `get_symbol usages=true` answers what a symbol is, who uses it and what implements it.
- **Batches everywhere.** Read 10 files, apply 25 edits, or search 10 terms in one call.
- **Edits that land together.** Change a signature and its callers in one compile-gated step.
- **Fast tests.** `run_tests` builds once and runs test projects in parallel, **38% faster**. A repeat
  with nothing changed answers instantly.
- **No polling.** A long run notifies the agent when it finishes.
- **Parallel-safe reads.** Read tools are marked read-only, so clients run them side by side.

---

## 🧪 Ship better code

TerseSharp holds the compilation, so it checks the work *before* it reports success.

### Every edit is compile-gated

An edit that adds a compile error is **rolled back**, in the changed project and in every project that
depends on it. `undo_last_change` reverses the last edit. Every result is tagged `EXACT` (proven by
Roslyn) or `HEURISTIC` (a text match), and the server never guesses: when it cannot prove an answer, it
says so.

### Code health, scored on every edit

Every edited file gets a **code health score from 1 to 10**, in the style of
[CodeScene's Code Health](https://codescene.io/docs/guides/technical/code-health.html). A file starts at
10, and each code smell takes points off:

| Smell | Triggers when a method… | Penalty |
|---|---|:---:|
| Brain Method | is complex **and** large (on top of the two below, so 2.5 in all) | 1.5 |
| Deep Nested Complexity | nests 4 or more levels of `if`, loops or `switch` | 0.75 |
| Complex Method | has a cyclomatic complexity of 10 or more | 0.5 |
| Large Method | has more than 70 lines | 0.5 |
| Bumpy Road | has 2 or more separate blocks of nested logic | 0.5 |
| Excess Function Arguments | takes more than 4 parameters | 0.25 |
| Complex Conditional | joins 3 or more conditions with `&&` / `\|\|` | 0.25 |
| Code Duplication | repeats another method of the file with only names and literals changed | 0.5 |
| Low Cohesion | *(a type)* splits into 3 or more groups of members that share no state and never call each other | 1.0 |
| Large File | *(the file)* is over 1,000 lines | 1.0 |

The default bar is **9**. An edit that creates a file below it, takes a file below it, or makes an
unhealthy file worse, is reported as `TERSE114`, with each smell and the method that carries it:

```
WARNING policy  TERSE114  src/Orders.cs:1  <file>  code health 7.5 (Brain Method Orders.Classify, Complex Method Orders.Classify, Large Method Orders.Classify) is below 9
```

Like every policy rule, it **warns by default**. Turn it into a hard stop, move the bar, or switch it
off in `.terse.json`:

```json
{ "policy": { "rules": { "codeHealth": { "limit": 9, "action": "reject" } } } }
```

### 80 policy rules, your standards

Tell the agent once how your team writes C#. Every edit is judged before it lands, and each finding carries the
replacement to write:

```
WARNING policy  TERSE124  src/Orders.cs:5  Orders.Load  blocks on client.GetStringAsync("/orders").Result
  fix: make Load async and await client.GetStringAsync("/orders")
```

| Topic | What it catches | Rules |
|---|---|:---:|
| structure | Long methods, deep nesting, too many parameters, vague names, comments, poor code health | 22 |
| `strings` | Comparisons and sorts that silently follow the machine's culture | 2 |
| `async` | Blocked threads, lost tasks, cancellation tokens that are not passed on | 5 |
| `exceptions` | Swallowed failures, lost causes, `try` around a `Parse` | 3 |
| `lifetime` | Leaked handlers, timers and disposables, locks that do not lock | 4 |
| `values` | Dropped results, swapped arguments, findings silenced instead of fixed, saved numbers that move | 5 |
| `dates` | Wrong calendar math, mixed time zones, formats that say something else | 3 |
| `patternMatching` | `if` ladders and nested conditionals that are one `switch` expression | 1 |
| `performance` | Needless copies, LINQ that works twice, objects rebuilt on every call | 4 |
| `modernApi` | Old calls where every target framework has the newer one | 1 |
| `security` | Injection, unchecked request input, constant keys, removed limits | 3 |
| `types` | Classes left open by accident, hierarchies the compiler cannot check | 3 |
| `frameworks` | Mistakes in ASP.NET Core, EF Core, Blazor, WPF, WinForms, Avalonia, MAUI, Unity, XAML, native AOT and tests | 10 |
| `generators` | Source generators that run again on every edit | 1 |
| `functional` *(off)* | Mutable data, side effects in your core, exceptions used as results | 3 |
| `bans` *(off)* | The APIs, constructs, events, text and files you list | 5 |
| `conventions` *(off)* | Your own house rules: calls that come in pairs, member order, what a kind of type must carry | 5 |

Set it up in `.terse.json`:

```json
{ "policy": {
    "groups":    { "async": "reject", "dates": "off" },
    "rules":     { "codeHealth": { "action": "reject", "limit": 9 }, "blockingWait": "warn" },
    "analyzers": { "CA1822": "reject" },
    "bans":      { "apis": { "T:System.Collections.ArrayList": "use List<T>" }, "presets": ["syncOverAsync"] },
    "overrides": [ { "paths": ["UnitTests/"], "rules": { "codeHealth": "warn" } } ] } }
```

| Setting | What it does |
|---|---|
| `groups` | Sets a whole topic: `reject`, `warn` or `off`. |
| `rules` | Sets one rule and its limit. It beats the rule's group. |
| `analyzers` | Judges the edit with any analyzer id your projects reference, even one the build hides. |
| `bans` | Names the APIs, constructs and text (a regular expression, in any file) your team does not use, and the files nobody edits by hand. `paths` and `except` limit an entry to a part of the tree. It reads a `BannedSymbols.txt` too. |
| `overrides` | Changes rules for part of the tree. The most specific path wins. |

- **Only what the edit introduces counts.** Old findings never block a clean change, and a rename is judged for the new name alone.
- **It never asks for code you cannot compile.** A newer syntax or API is offered only where every target framework has it.
- **It warns until you say otherwise.** Without a `policy` section, only the two comment rules run.
- **It holds on every C# and XAML write**, `force=true` and `allowErrors=true` included; banned text and protected files hold
  on every other file too. `allowPolicy=true` lets one edit through and names each rule it skipped; `"allowOverride": false`
  closes that door.
- **It cascades like `.editorconfig`**, from your home file down to the repository root, and a linked git worktree inherits it.
  Below the root use `overrides`; a `.terse.json` there is not read. `terse install` writes the home file.

#### 🤖 Let your agent write the config

Your standards are already written down: in `CLAUDE.md`, `AGENTS.md`, `CONTRIBUTING.md` or on a wiki page. You do not have to
learn the settings. Give your agent the guidelines and let it turn them into policies.

| Your guideline says | Your agent writes |
|---|---|
| Never block on async code | `"groups": { "async": "reject" }` |
| Keep methods under 15 statements | `"rules": { "methodStatements": { "limit": 15 } }` |
| No `Thread.Sleep` in tests | `"bans": { "apis": { "M:System.Threading.Thread.Sleep(*)": { "message": "await the signal", "paths": ["tests/"] } } }` |
| Unsubscribe from what you subscribe to | `"rules": { "pairedCalls": { "pairs": ["+= -> -="] } }` |
| Do not edit generated files | `"bans": { "paths": { "**/*.g.cs": { "message": "run the generator" } } }` |

**In Claude Code**, `terse install --skill` adds a skill for this. Say `/terse-policy CLAUDE.md docs/coding-standards.md`, or just
*"turn our coding guidelines into terse policies"*. **In any other agent:**

**1. Copy this prompt.** Name your own files, or paste the rules under it:

```text
Read our coding guidelines in CLAUDE.md and docs/coding-standards.md.
Turn every rule that can be checked on an edit into TerseSharp policies, in .terse.json beside the solution.
Reference: https://github.com/amusleh-spotware-com/terse-sharp#80-policy-rules-your-standards

- Keep what .terse.json already holds.
- Prefer a built-in rule or group. Use bans, conventions, naming or an analyzer id for the rest.
- Set every rule to "warn". Give each ban a message that says what to write instead.
- Where a guideline holds for one folder only, limit the rule with paths and except. Paths start at the solution's folder.
- Prove each rule with write_text dryRun=true: code that breaks it is reported, code that follows it is not.
- Run analyze and tell me how many findings each C# rule has in our code today, so I can see what is too strict.
- List the guidelines that cannot be a policy, and why.
```

**2. Read the result.** Drop the rules that are too strict, and commit `.terse.json` so the whole team and every agent follow it.

**3. Raise the ones you trust** from `warn` to `reject`. From then on an edit that breaks them does not land.

When a guideline changes, say so: *"we now allow X in tests, update `.terse.json`"*.

> **Your agent follows the rules, it does not bounce off them.** The installed `terse-sharp` skill tells it to read the policy
> before its first edit and to write code that fits, so a refusal is the exception. `workspace_status` names the files in force. For another agent, add one line to its
> instructions: *"Read the policy section of .terse.json before you edit, and follow it."*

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

`gate` runs `analyze` → `format` → `cleanup` → `analyze` again on the files you changed and answers
one line: `clean analyzed=42 fixed=3 remaining=0`. `analyze` reaches the info-level rules a build never
prints, and `.resx` and `.xaml` files in the scope go through their own validators. `cleanup verify=true fix=ci` checks both CI format commands in one call. `get_diagnostics` finds
the consumer you broke elsewhere in the solution.

---

## 🛡️ Stays on the rails

- **The guard.** `terse install --guard` adds a hook that blocks `Read`, `Grep`, `cat` and
  `dotnet build` on C# - in `Bash` and `PowerShell` alike - and hands the agent the exact TerseSharp call to make instead.
- **Folder rules.** Nested `CLAUDE.md` files reach the agent the first time it touches that folder -
  a long one as a digest of its rules - and a path a tool merely mentions does not count.
- **Read-only mode.** `terse serve --read-only` makes every write refuse.
- **The right solution.** With several in one folder, the one named for your OS loads first
  (`App.sln` over `App.Mac.slnx` on Windows), a directory path too; `.terse.json` `workspace.path` pins it per OS.
- **A smaller surface.** A solution with no XAML, Razor or `.resx` advertises **55 tools, ≤25,700 tokens**.
  The full list stays under a **31,100-token ceiling**, checked on every push. `--tools core` narrows
  it further, and `.terse.json` can hide any group or tool.

<details>
<summary>What exactly the guard blocks and allows</summary>

It blocks built-in reads and edits of `.cs`, `.razor`, `.xaml`, `.axaml`, `.resx`, `.csproj`, `.sln`
and friends; an edit or a new file with no .NET project at or above it runs. It blocks shell text tools (`grep`, `cat`, `sed`, `ls`…) inside a .NET tree. It blocks
`dotnet build`, `test`, `format`, `clean` and `list package` unless the project lies outside every .NET tree, a `sleep` longer than two seconds, and `git status`, `diff`,
`log`, `ls-files`, tag listings and `ls-remote --tags`. Each denial names the replacing call with your own
arguments filled in, and the `ToolSearch select:` string that loads its schema. A compound command keeps running with only the replaced part removed, when that
is provably safe, and its output opens with a stderr line naming what was removed. `dotnet restore`/`pack`/`publish`/`run`, `git blame` and every git command that
changes history still run. A `cd`, and a variable assigned a literal in the same command, decide which directory a path is judged in.
While no TerseSharp server is connected the guard lets built-in tools through and says to reconnect with `/mcp`. `terse uninstall` removes it, and `TERSE_GUARD_LOG=<path>` logs each
decision.
</details>

---

## 🧩 Your stack

| | What you get |
|---|---|
| 🔷 **Blazor / Razor** | Components, parameters and `@bind` as structure. `razor_validate` catches a parameter that compiles but throws at render. |
| 🟣 **XAML** — MAUI, WPF, WinUI, Avalonia | Visual tree, resources and code-behind. `xaml_bindings validate=true` checks every `{Binding}` path, which WPF itself never does. |
| 🟢 **ASP.NET Core** | `list_endpoints` lists every `Map*` route and `@page`. `find_registrations` finds where a type is registered in DI. |
| 🟡 **Localization** | `.resx` / `.resw` families, missing translations and placeholder mismatches. |
| 🔁 **Rename** | `rename_symbol` carries into XAML and Razor where the link can be proven, and lists what it did not touch. It warns when a changed line would reach another member in the other of Debug and Release. |

Unity projects work too. VB and F# projects load, but the tools are C#-first.

---

## 🚀 Install

```bash
dotnet tool install -g TerseSharp
terse install --skill --guard
```

Restart your agent and ask it about your code. TerseSharp finds your `.sln`, `.slnx` or `.csproj` on its
own. It works with Claude Code, Cursor, VS Code, Windsurf and any MCP client over stdio. No IDE, no
licence, no API key. It runs on the .NET 11 runtime; a solution pinned to the .NET 10 SDK still loads.
`terse doctor` checks the setup.

<details>
<summary>Manual MCP setup, building from source, updates</summary>

```json
{ "mcpServers": { "terse-sharp": { "command": "terse", "args": ["serve", "--workspace", "C:/path/to/App.slnx"] } } }
```

Build from source with `dotnet pack src/TerseSharp.Server -c Release -o artifacts/nupkg`, then, from a
directory outside the repository (its `nuget.config` maps package sources, which `--add-source` refuses),
`dotnet tool install -g TerseSharp --add-source <repo>/artifacts/nupkg --prerelease`. TerseSharp checks for a
new release at most once a day; `TERSE_UPDATE=0` turns that off. On Windows a running server locks the tool's files:
`terse update` lists every running server and the command to run, and a server older than the installed version says so
in `workspace_status`. While your client cannot connect, `terse call batch` runs up to 25 tool calls from the shell after
one load.
</details>

---

## 📊 Dashboard

**See what TerseSharp does for you, live, on your own machine.** Off until you turn it on.

```bash
terse dashboard enable    # start recording, in every running server too
terse dashboard           # open the dashboard in your browser
```

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/dashboard-dark.png"/>
    <img src="docs/dashboard-light.png" alt="The dashboard overview with sample data: tokens saved, tokens in and out, calls, mistakes prevented, and the cost of the same work with and without TerseSharp" width="100%"/>
  </picture>
</p>
<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/dashboard-graphs-dark.png"/>
    <img src="docs/dashboard-graphs-light.png" alt="Dashboard graphs with sample data: tokens in and out, calls answered and refused, tools ranked by calls, and a heat map of calls by weekday and hour" width="100%"/>
  </picture>
  <br/><sub>Sample data</sub>
</p>

| Page | What it answers |
|---|---|
| **Overview** | How many tokens did I save? What went in and out, which tools cost most, when does my agent work? |
| **Calls** | What did the agent send, and what did it get back? Every call with its tokens, time and result. |
| **Sessions** | What did each run of the server do, in which client, and is it still running? |
| **Repositories** | Which `.terse.json` files apply here, what does the policy enforce, and which rules caught something? |
| **Protection** | Which mistakes never landed? Edits rolled back, edits rejected by policy, security findings, blocked built-in tools. |
| **Settings** | How long and how much to keep, how much text to store, and buttons to delete it all or one repository. |

- **Live.** A new call shows up within a second. Filter by period and repository, hover any chart, or read it as a table.
- **Honest numbers.** A call counts as a saving only when the built-in cost is known: a file, counted once per session, or
  the raw text `dotnet` printed. Everything else is shown as *not measured*, never guessed.
- **Local and private.** It listens on `localhost` only, each run has its own key, and nothing is ever sent anywhere.
- **Light.** A 2.4 MB Blazor WebAssembly app that ships inside the tool, for Windows, macOS and Linux. Your MCP server opens no port
  for it, and while recording is off it writes nothing.

<details>
<summary>Options, limits and what is stored</summary>

| Command | What it does |
|---|---|
| `terse dashboard` | Serves the dashboard until you press Ctrl+C. `--port` picks the port, `--no-browser` only prints the address. |
| `terse dashboard enable` | Turns recording on. Running servers follow with their next call. |
| `terse dashboard disable` | Turns it off. What was recorded stays. |
| `terse dashboard clear` | Deletes everything that was recorded. |

Events live in `~/.terse/dashboard`, readable by you alone. By default they are kept for 30 days, up to 64 MB, with the first 2,000
characters of each input and answer. That text can hold source code and secrets from your files: set it to 0 in Settings to keep
none of it. Policy findings always keep their file and message. Tokens are estimated as characters divided by four.
</details>

---

## 📣 Report a problem

**A tool answered wrong, crashed or wasted your time? Your own agent finds it and writes the report.**

| | Run this | What happens |
|:---:|---|---|
| **1** | **`/terse-report`** in Claude Code | Your agent checks your last 7 days, reproduces each problem on a made-up sample and writes a draft. **Nothing is sent.** |
| **2** | **`terse report submit`** in your terminal | You read each draft. **`y`** opens it as a GitHub issue, **`n`** skips it. |

**First time only:** run `terse install --skill`, install the [GitHub CLI](https://cli.github.com) and run `gh auth login`.

🔒 **Your code stays yours.** Issues are public, so drafts use invented code. A draft holding a user-folder path,
an email address or something shaped like a key is refused, and one naming your project warns you first. These checks
can miss something, so read the text before you answer `y`.

<details>
<summary>Only the numbers, other days, or no Claude Code</summary>

`terse report --days 14` writes a summary of tool names, error names and counts to `~/.terse/reports` and sends nothing.
It reads Claude Code sessions and terse's own call log, which works with every client. That log keeps the tool, result,
version and time of each call for 30 days, never an argument; `TERSE_CALL_LOG=0` turns it off. Claude Code deletes
sessions after 30 days by default.
</details>

---

## 🧰 All 86 tools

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

Each tool's parameters are in its own description, and the shipped agent skill teaches when to use which.

---

## ❓ FAQ

<details>
<summary>Will it change my code behind my back?</summary>

Only when your agent calls a writing tool. Every writer takes `dryRun=true` for a preview, C# edits roll
back on a compile error, and `--read-only` turns all writes off.
</details>

<details>
<summary>Does it handle huge solutions and several worktrees?</summary>

Yes. Up to four solutions stay loaded (`--max-workspaces`), idle ones release their memory after an
hour, a long session's garbage is handed back without dropping anything warm, and every answer names
its worktree and branch. An ambiguous request lists the candidates instead
of guessing.
</details>

<details>
<summary>What is out of scope?</summary>

Databases, debugging and profiling. Git history is read-only.
</details>

---

## 🤝 Contributing

Two rules: **a tool without an E2E test is not done**, and **a tool that does not beat the built-in it
replaces does not ship**. See [CONTRIBUTING.md](CONTRIBUTING.md).

The easiest way to help is to [report a problem](#-report-a-problem). With this repository checked out, `/mine-sessions`
in Claude Code goes further: it measures where the tools cost you calls, minutes or tokens, and adds the findings to [IMPROVEMENTS.md](IMPROVEMENTS.md) (closed ones live in
[IMPROVEMENTS-ARCHIVE.md](IMPROVEMENTS-ARCHIVE.md)). Open a PR with that file.

[CHANGELOG.md](CHANGELOG.md) · [RELEASING.md](RELEASING.md) · [SECURITY.md](SECURITY.md) · MIT licensed, see [LICENSE](LICENSE).

<p align="center">
  <sub>Built on <a href="https://github.com/dotnet/roslyn">Roslyn</a> and the
  <a href="https://github.com/modelcontextprotocol/csharp-sdk">MCP C# SDK</a>.</sub>
</p>
