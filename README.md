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

### 72 policy rules, your standards

A `policy` section in `.terse.json` checks every edit against your team's rules. It cascades like
`.editorconfig` from your home file down to the repository root: your home file sets your defaults,
and a project overrides only what it changes. A `.terse.json` below the repository root is not read;
scope a rule to part of the tree with `overrides` instead:

```json
{ "policy": {
    "rules": { "codeHealth": { "action": "reject", "limit": 9 } },
    "overrides": [ { "paths": ["UnitTests/", "/*.Tests/**"], "rules": { "codeHealth": { "action": "warn" } } } ] } }
```

Paths are globs relative to the workspace root. One entry applies to a file - the most specific match,
the later one on a tie - and it changes only the rules it names. The nearest file that declares
`overrides` replaces the list, and `allowOverride: false` in your home `.terse.json` stops every other
file from declaring one. A finding an override relaxed is tagged `override=<glob>`, and one it removed is named in a
`NOTE policy override` line. An unknown policy key is named back in a `WARNING`, never dropped.
A linked git worktree also inherits the main checkout's policy, so a local, untracked policy covers every worktree.
`terse install` writes the home file for you.

**22 rules watch the structure:**

| Rule | Default |
|---|---|
| `TERSE100` cognitive complexity | 150% of 10 |
| `TERSE101` statements per method | 10 |
| `TERSE102` methods per type | 10 |
| `TERSE103` constructor dependencies | 5 |
| `TERSE104` parameters | 5 |
| `TERSE105` method name length | 3 |
| `TERSE106` meaningless suffix (`Manager`, `Helper`…) | on |
| `TERSE107` naming per declaration kind | on |
| `TERSE108` `async void` | on |
| `TERSE109` operands in one condition | 3 |
| `TERSE110` chained references | off |
| `TERSE111` nesting depth | 3 |
| `TERSE112` comments | on, even with no `.terse.json` |
| `TERSE113` XML doc comments | on, even with no `.terse.json` |
| `TERSE114` code health (`analyze` adds history: congestion, change coupling) | 9 |
| `TERSE115` `duplicatedLiterals`: a repeated string literal (5+ characters, attribute arguments skipped); in a test project only where `overrides` names the rule | 3 uses |
| `TERSE116` fields per type (constants and static readonly skipped) | 15 |
| `TERSE117` locals per method | 15 |
| `TERSE118` `delegateReturn`: a method that returns a lambda as a delegate | on |
| `TERSE119` `constantLambda`: `() => 5`, `() => SomeConst` - a constant wrapped in a parameterless lambda | on |
| `TERSE120` `lambdaLocal`: a lambda kept in a local only to be subscribed or passed on | on |
| `TERSE121` `localFunctions`: a local function | on |

A lambda passed straight to a call - LINQ, a binding, a mock setup - is never `TERSE118` or `TERSE120`. Where tests need
`Returns(() => 5)`, turn `constantLambda` off for that folder with `overrides`.

**50 rules in 15 groups name the newer, safer or cheaper form** - only syntax and members every target of your project
compiles, with the exact replacement in the `fix:` line. One line sets a whole topic, and a rule's own entry beats its group:

```json
{ "policy": {
    "groups": { "async": "reject", "dates": "off" },
    "rules": { "blockingWait": "warn" },
    "analyzers": { "CA1822": "reject" },
    "bans": { "apis": { "T:System.Collections.ArrayList": "use List<T>" }, "presets": ["syncOverAsync"], "constructs": { "region": true } } } }
```

`analyzers` judges the edit with any analyzer your projects reference, also one the build hides or turns off; an id that only a group
brings stays silent where your `.editorconfig` or `NoWarn` turns it off. `bans` names
the APIs and constructs your team does not use; it reads an existing `BannedSymbols.txt` too.

<details>
<summary>All 50 topic rules</summary>

| Group | Rule | Default |
|---|---|---|
| `strings` | `TERSE122` `stringEquality`: two strings compared with `==`, `!=` or `Equals` and no `StringComparison` | on |
| `strings` | `TERSE123` `cultureDefault`: a text search, comparison or sort that follows the machine's culture without saying so | on |
| `async` | `TERSE124` `blockingWait`: a thread that waits for a task, or a synchronous call in an `async` body that has an async form | on |
| `async` | `TERSE125` `asyncShape`: async code that loses its work or its exception, such as an `async` lambda given to an `Action`, a dropped task or a null task | on |
| `async` | `TERSE126` `cancellationToken`: a call that could take the cancellation token in reach and does not get it | on |
| `async` | `TERSE127` `acceptToken`: an `async` method that calls cancellable work and takes no token | off |
| `async` | `TERSE128` `explicitNoToken`: `CancellationToken.None` or `default` while a token is in reach | off |
| `exceptions` | `TERSE129` `exceptionShape`: an empty catch-all, a caught exception not passed on, an exception never thrown, a vague exception type, a swallowed cancellation | on |
| `exceptions` | `TERSE130` `catchAll`: a `catch (Exception)` with no `when` filter that neither rethrows nor hands the exception on | off |
| `exceptions` | `TERSE131` `exceptionFlow`: a `try` where a `TryX` form exists, a throw caught in the same method, a catch-all that answers a fixed value, a `finally` that only disposes | on |
| `lifetime` | `TERSE132` `lifetimeAndLocks`: an `HttpClient` per call, a timer nothing keeps, a lock on the wrong object, a release outside `finally` | on |
| `lifetime` | `TERSE133` `keptAlive`: an event handler, registration, timer, meter or static list that keeps objects alive | on |
| `lifetime` | `TERSE134` `undisposed`: a disposable local, field or native block that is never released, or not on every path | on |
| `lifetime` | `TERSE135` `eventLambda`: `-=` with a lambda, which removes nothing, and `+=` with a lambda nothing can unsubscribe (warns only) | on |
| `values` | `TERSE136` `ignoredOrWrongValue`: a dropped result of a text, date or immutable call, an integer division used as a fraction, a collection changed in its own `foreach`, `IndexOf(...) > 0`, a rooted `Path.Combine` part, span `==` string, `OrderBy` twice | on |
| `values` | `TERSE137` `suspiciousCode`: a null test that cannot help, a static table entry removed and added without a lock, a loop bound that wraps, the same expression on both sides, `Equals` and `GetHashCode` that disagree, swapped arguments, a broken format text, a logged `Task` | on |
| `values` | `TERSE138` `suppressions`: `#pragma warning disable`, `#nullable disable`, or `[SuppressMessage]` without a `Justification` | on |
| `values` | `TERSE139` `nullForgiving`: the null-forgiving `!`, except `= null!` on a member, in an expression tree and in tests | off |
| `dates` | `TERSE140` `calendarMath`: years or months counted in days, a year moved through a constructor, month steps that cut the day twice | on |
| `dates` | `TERSE141` `dateEqualityAndZones`: local time mixed with UTC, a kind that is lost or mislabelled, one part of a time difference read as the whole | on |
| `dates` | `TERSE142` `dateText`: a date format that says something else than it looks like, or date text without a culture or style | on |
| `patternMatching` | `TERSE143` `branchShape`: three or more `if` arms on one value, a conditional in a conditional, `if (c) return true; return false;`, a null test or a range written as two tests | on |
| `performance` | `TERSE144` `copyToLook`: a `Substring`, `Trim`, `Split` or `ToString` whose result is only read | on |
| `performance` | `TERSE145` `extraCopy`: a string or buffer built only to be copied again - `+=` in a loop, `Append(a + b)`, `GetString(x.ToArray())` | on |
| `performance` | `TERSE146` `linqWaste`: a LINQ chain with one pass or copy too many - `ToList().Count`, `OrderBy(..).Where(..)`, `GroupBy` only to count | on |
| `performance` | `TERSE147` `perCallFactory`: an object meant to be built once - `SearchValues`, a frozen set, a compiled `Regex` - built on every call | on |
| `modernApi` | `TERSE148` `modernApi`: an old call or form where every target has the newer one, such as `new Random()`, a guard written by hand or a left join built from `GroupJoin` | on |
| `security` | `TERSE149` `securityBasics`: the unsafe form of a call that has a safe one, such as a value joined into SQL or a shell command, a constant key, or a certificate check that accepts everything | on |
| `security` | `TERSE168` `webSecurity`: request input that reaches a redirect, a path, a page, a script or another server unchecked, and settings that open the application, such as `RequireSignedTokens = false` | on |
| `security` | `TERSE169` `resourceLimits`: a request size, form length or JSON depth limit removed, or an uploaded archive unpacked with no limit | on |
| `types` | `TERSE150` `inheritance`: a base class the solution itself declares, a new `virtual` or `protected` member; `allowedBases` names the exceptions | off |
| `types` | `TERSE151` `sealedByDefault`: a new class or record that is not `sealed`, `static`, `abstract` or `closed` and that nothing derives from; `public` and `openTypes` narrow it | on |
| `types` | `TERSE152` `closedByDefault`: an `abstract` base that could be `closed`, a catch-all arm over a `closed` type or a `union`, a `Kind` enum beside nullable members; `openTypes` names the exceptions | on |
| `frameworks` | `TERSE156` `frameworkMisuse`: a framework call that compiles and fails later, such as a log without its exception, two calls on one `DbContext` at once or `WaitForExit` before the output is read | on |
| `frameworks` | `TERSE157` `blazor`: `StateHasChanged` off the renderer's thread or after every render, `Dispose` nobody calls, `[Authorize]` without a route, a key that is new on every render; warns about early JavaScript, a component that writes its own parameter, raw `MarkupString` and more | on |
| `frameworks` | `TERSE158` `aspNetCore`: ASP.NET Core code that starts and then does the wrong thing, such as a result nobody returns, `UseAuthorization` before `UseAuthentication` or a `DbContext` kept by a hosted service | on |
| `frameworks` | `TERSE159` `efCore`: an EF Core query or model that compiles and then throws, loses data or reads the whole table, such as a query filter that keeps the first tenant, a value inside SQL quotes or a filter passed as a delegate | on |
| `frameworks` | `TERSE160` `unity`: Unity calls that run too early, off the main thread or on every frame, null tests that skip the destroyed check, fields Unity does not serialize, job structs with references, hidden lifecycle methods | on |
| `frameworks` | `TERSE161` `aotSafety`: code that a native AOT, trimmed or single-file publish breaks, only in a project that publishes that way | on |
| `frameworks` | `TERSE166` `testStrength`: a test that cannot fail, such as an async assertion nobody awaits, an assertion whose failure a `catch` swallows, or `Assert.True(true)` | on |
| `frameworks` | `TERSE167` `libraryMisuse`: a library call without its effect, such as a Polly circuit breaker built for every call, `Validate` on a validator with async rules or a `BeginScope` nobody closes | on |
| `frameworks` | `TERSE170` `uiCode`: desktop UI code that breaks the rules of WPF, WinForms, Avalonia or MAUI - a UI property set off the UI thread, a half-awaited dispatcher call, `BitmapImage` and `Freezable` misuse, a shared property default, an override without its base call | on |
| `frameworks` | `TERSE171` `xamlRules`: XAML that builds and then throws, stays empty or ignores a value (`xaml_validate` ids `XAML006` to `XAML018`), judged when an edit introduces it | on |
| `generators` | `TERSE162` `sourceGenerator`: a source generator whose values never compare equal, so it runs again on every edit, or whose output collides, changes or never runs | on |
| `functional` | `TERSE153` `immutableData`: a data class that could be a record, `set` where `init` works, a struct or record field that is not `readonly`, changing static state, a mutable collection in a public signature, an assigned parameter, `Add` on an argument | off |
| `functional` | `TERSE154` `functionalCore`: for folders named in `overrides`, a direct file, network, console, clock, random, environment or process call, changing static state, `void` or bare `Task`, a write to an argument or instance member, an event, inherited behaviour, a local assigned in several places | off |
| `functional` | `TERSE155` `errorsAsResults`: your own exception type thrown for an outcome, a dropped or untested result (`resultTypes`), a `catch` outside `boundaryPaths` | off |
| `bans` | `TERSE163` `bannedApis`: an API named in `bans.apis`, `bans.file` or a preset in `bans.presets`, in every type position | off until you list one |
| `bans` | `TERSE164` `bannedConstructs`: a construct switched on in `bans.constructs`, such as `region`, `dynamic`, `publicSetter` or `boolParameter` | off until you switch one on |
| `bans` | `TERSE165` `events`: a new `event` member that no interface or base class asks for | off |

</details>

Every rule can be `reject`, `warn` or `off`, and every rule that is on by default warns rather than rejects. Only what an edit
**introduces** counts, so an old file never blocks a clean change. The rules hold on every C# write, including a
`force=true` write to a file no project compiles and an `allowErrors=true` text edit. `allowPolicy=true` pushes one edit
through and names each rule it skipped. Most limits copy ReSharper's own defaults.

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
`dotnet build`, `test`, `format`, `clean` and `list package`, a `sleep` longer than two seconds, and `git status`, `diff`,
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
| 🔁 **Rename** | `rename_symbol` carries into XAML and Razor where the link can be proven, and lists what it did not touch. |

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
