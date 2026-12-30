# TerseSharp

**Roslyn for your coding agent — 86 tools over MCP.**
Fewer tokens. Fewer turns of the loop. Only code you would merge.

Coding agents read C# the hard way. They open whole files, grep for names, and guess at line numbers.
TerseSharp gives them the compiler's view instead. It loads your solution into Roslyn once and answers
by meaning, not by text.

> **Without it:** grep `Submit` → 40 hits → read a 2,000-line file → read three callers → edit by line number.
> **With it:** `find_usages` → the 6 real references, ~200 tokens, one call.

| 💸 Save tokens | ⚡ Go faster | 🧪 Ship better code |
|---|---|---|
| **4.56M tokens** not spent in one measured week, **2.9×** the whole bill | every round trip it removes saves **6.1 s** of model wait | every edit is **compile-gated** and checked against your **code health** bar |

## Install

```bash
dotnet tool install -g TerseSharp
terse install --skill --guard
```

Restart your agent and ask it about your code. TerseSharp finds your `.sln`, `.slnx` or `.csproj` on its
own. It works with Claude Code, Cursor, VS Code, Windsurf and any MCP client over stdio. No IDE, no
licence, no API key. It runs on the .NET 11 runtime; a solution pinned to the .NET 10 SDK still loads.
`terse doctor` checks the setup.

## 📊 Dashboard

**See what TerseSharp does for you, live, on your own machine.** Off until you turn it on.

```bash
terse dashboard enable    # start recording, in every running server too
terse dashboard           # open the dashboard in your browser
```

![The dashboard overview with sample data](https://raw.githubusercontent.com/amusleh-spotware-com/terse-sharp/main/docs/dashboard-light.png)

![Dashboard graphs with sample data](https://raw.githubusercontent.com/amusleh-spotware-com/terse-sharp/main/docs/dashboard-graphs-light.png)

| Page | What it answers |
|---|---|
| **Overview** | How many tokens did I save, and what went in and out? |
| **Calls** | What did the agent send, and what did it get back? |
| **Sessions** | What did each run of the server do, and is it still running? |
| **Repositories** | Which `.terse.json` files apply, and which policy rules caught something? |
| **Protection** | Which mistakes never landed: rolled-back edits, policy rejections, security findings, blocked built-in tools? |
| **Settings** | How long and how much to keep, and buttons to delete it. |

It is a small Blazor WebAssembly app inside the tool, for Windows, macOS and Linux. It listens on `localhost` only, each run has its
own key, and nothing is sent anywhere. A call counts as a saving only when the built-in cost is known; the rest is shown as not
measured. Events live in `~/.terse/dashboard`, 30 days and 64 MB at most, with the first 2,000 characters of each input and answer -
set that to 0 in Settings to keep none of it. `--port` picks the port and `--no-browser` only prints the address;
`terse dashboard disable` stops recording and `terse dashboard clear` deletes what was recorded.

## 📣 Report a problem

**A tool answered wrong, crashed or wasted your time? Your own agent finds it and writes the report.**

| | Run this | What happens |
|---|---|---|
| **1** | **`/terse-report`** in Claude Code | Your agent checks your last 7 days, reproduces each problem on a made-up sample and writes a draft. **Nothing is sent.** |
| **2** | **`terse report submit`** in your terminal | You read each draft. **`y`** opens it as a GitHub issue, **`n`** skips it. |

**First time only:** run `terse install --skill`, install the [GitHub CLI](https://cli.github.com) and run `gh auth login`.

🔒 **Your code stays yours.** Issues are public, so drafts use invented code. A draft holding a user-folder path, an email
address or something shaped like a key is refused, but the checks can miss something, so read the text first. `terse report` alone writes only counts and sends nothing; terse's own call log
never holds an argument, and `TERSE_CALL_LOG=0` turns it off.

## 💸 Save tokens

We replayed **508 real Claude Code sessions** on a 31,000-file solution. Each of the **6,045** TerseSharp
calls was re-priced against the built-in tool it replaced, run for real.

| | Tokens |
|---|---:|
| What TerseSharp actually cost | **2.41M** |
| What `Read`, `Grep` and the shell would have cost | **6.97M** |
| **Saved** | **4.56M (2.9× the bill)** |

| You ask | Built-in tools | TerseSharp | Saving |
|---|---|---|:---:|
| What is on this 2,000-line type? | read it all, ~6,000 tokens | `get_type_outline`, ~450 | **13×** |
| Who calls this method? | grep and follow-ups, ~4,000 | `find_usages`, ~200 | **20×** |
| Rename it everywhere | ~5,000, and it misses the interface | `rename_symbol`, ~150, correct | **30×** |
| Why is the build red? | ~8,000 tokens of MSBuild log | `build`, ~600 | **13×** |
| What did I just change? | the whole patch | `diff_symbols`, the changed declarations | **10×** |

With every assumption pushed against TerseSharp, the saving is still **2.09M tokens, 1.9×**. A successful
edit answers in one line; failures, rollbacks and warnings always print in full.

## ⚡ Go faster

Measured over 36,075 real tool calls, **every turn of the agent's loop costs 6.1 seconds** before the
tool even runs. The fastest call is the one the agent never needs to make.

- **One call instead of a chain.** `get_symbol usages=true` answers what a symbol is, who uses it and what implements it.
- **Batches everywhere.** Read 10 files, apply 25 edits, or search 10 terms in one call.
- **Edits that land together.** Change a signature and its callers in one compile-gated step.
- **Fast tests.** `run_tests` builds once and runs test projects in parallel, **38% faster**. A repeat
  with nothing changed answers instantly.
- **Parallel-safe reads.** Read tools are marked read-only, so clients run them side by side.

## 🧪 Ship better code

**Every edit is compile-gated.** An edit that adds a compile error is rolled back, in the changed project
and in every project that depends on it. Results are tagged `EXACT` or `HEURISTIC`, and the server never
guesses.

**Code health, scored on every edit.** Every edited file gets a score from 1 to 10, in the style of
CodeScene's Code Health. A file starts at 10 and each smell takes points off:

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
unhealthy file worse, is reported as `TERSE114`, naming each smell and the method that carries it. `analyze` alone adds developer congestion and change coupling from the last 200 commits as `HEURISTIC` `TERSE114` lines; an edit never runs git. Like every policy rule it
**warns by default**. Make it a hard stop, move the bar or switch it off in `.terse.json`:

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

Your standards are already written down, in `CLAUDE.md`, `AGENTS.md` or `CONTRIBUTING.md`. In Claude Code, `terse install --skill`
adds a skill that turns them into policies: say `/terse-policy CLAUDE.md`. For any other agent, use this prompt:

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

Read the result, drop what is too strict, and commit `.terse.json` so the whole team and every agent follow it. Then raise the
rules you trust from `warn` to `reject`: an edit that breaks them no longer lands. The installed `terse-sharp` skill tells the agent
to read `.terse.json` before its first edit and to write code that fits, so a refusal is the exception.

**House rules: what your `CLAUDE.md` asks for, checked on every edit.** Off until you name them; each entry takes `paths` and
`except`:

```json
{ "policy": {
    "bans": {
      "apis":  { "T:System.IO.File": { "message": "use the injected file service", "action": "reject", "paths": ["src/"], "except": ["src/Files/"] } },
      "text":  { "^\\s*#if\\b.*\\bMACOS\\b": { "message": "put the difference behind an interface", "paths": ["src/Shared/"] } },
      "paths": { "**/*.g.cs": { "message": "run the generator", "action": "reject" } } },
    "rules": {
      "pairedCalls":   { "pairs": ["AddListener -> RemoveListener", "+= -> -="] },
      "baseCalls":     { "methods": ["OnDispose"] },
      "typeContracts": { "require": ["class *ViewModel => INotifyPropertyChanged", "enum => [ProtoContract] in src/Wire/"] },
      "memberOrder":   { "order": ["constants", "fields", "[SetUp]", "methods", "tests"], "paths": ["tests/"] },
      "memberSpacing": { "paths": ["tests/"] } } } }
```

`stableNumbers` is on by default: it names a `[ProtoMember]`, `[Key]` or `[Id]` number, or a public enum value, that an edit
changes although saved data knows it.

[All 80 rules, one line each](https://github.com/amusleh-spotware-com/terse-sharp#80-policy-rules-your-standards)

**One call for the whole quality gate.** `gate` runs `analyze` → `format` → `cleanup` → `analyze` on
the files you changed and answers one line. `cleanup verify=true fix=ci` checks both CI format commands
in one call.

## 🛡️ Stays on the rails

- **The guard.** `terse install --guard` blocks `Read`, `Grep`, `cat` and `dotnet build` on C# - in `Bash` and `PowerShell` alike - and
  hands the agent the exact TerseSharp call to make instead, with the `ToolSearch select:` that loads its schema.
  A build of a project outside every .NET tree runs. A `sleep` longer than two seconds is blocked too. While no server is connected, built-in tools go through with a note to reconnect with `/mcp`,
  and `terse call batch` runs up to 25 tool calls from the shell after one load.
- **Updates.** `terse update` lists the running servers that lock the tool's files on Windows, and the command to run.
- **Folder rules.** Nested `CLAUDE.md` files reach the agent the first time it touches that folder -
  a long one as a digest of its rules - and a path a tool merely mentions does not count.
- **Read-only mode.** `terse serve --read-only` makes every write refuse.
- **The right solution.** With several in one folder, the one named for your OS loads first;
  `.terse.json` `workspace.path` pins it per OS. A rewritten compound command names what the guard removed on stderr.
- **A smaller surface.** A solution with no XAML, Razor or `.resx` advertises **55 tools, ≤25,700 tokens**.
  The full list stays under a **31,100-token ceiling**, checked on every push.

## 🧩 Your stack

| | What you get |
|---|---|
| **Blazor / Razor** | `razor_validate` catches a parameter that compiles but throws at render. |
| **XAML** — MAUI, WPF, WinUI, Avalonia | `xaml_bindings validate=true` checks every `{Binding}` path, which WPF never does. |
| **ASP.NET Core** | `list_endpoints` lists every route; `find_registrations` finds DI registrations. |
| **Localization** | `.resx` / `.resw` families, missing translations, placeholder mismatches. |

## 🧰 All 86 tools

| Group | Tools |
|---|---|
| **Workspace** | `load_workspace` · `workspace_status` · `list_workspaces` · `unload_workspace` · `list_projects` |
| **Navigate** | `search_symbols` · `get_symbol` · `get_file_outline` · `get_type_outline` · `get_symbol_source` · `find_usages` · `find_implementations` |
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

## Links

- Source, docs and issues: https://github.com/amusleh-spotware-com/terse-sharp
- Changelog: https://github.com/amusleh-spotware-com/terse-sharp/blob/main/CHANGELOG.md

MIT licensed. Built on Roslyn and the MCP C# SDK.
