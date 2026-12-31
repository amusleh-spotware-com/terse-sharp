# TerseSharp

**Roslyn for your coding agent — 86 tools over MCP.**
Fewer tokens. Fewer turns of the loop. Only code you would merge.

Coding agents read C# as text: whole files, grep hits, line numbers. TerseSharp loads your solution into Roslyn once and
answers by meaning.

> **Without it:** grep `Submit` → 40 hits → read a 2,000-line file → read three callers.
>
> **With it:** `find_usages` → the 6 real references, ~200 tokens, one call.

## Install

```bash
dotnet tool install -g TerseSharp
terse install --skill --guard
```

Restart your agent and ask it about your code. Works with Claude Code, Cursor, VS Code, Windsurf and any MCP client.
No IDE, no licence, no API key. It needs the .NET 11 runtime. `terse doctor` checks the setup, `terse update` helps with
updates.

## 💸 Save tokens

| You ask | Built-in tools | TerseSharp | Saving |
|---|---:|---:|:---:|
| What is on this 2,000-line type? | ~6,000 tokens | ~450 | **13×** |
| Who calls this method? | ~4,000 | ~200 | **20×** |
| Rename it everywhere | ~5,000 | ~150 | **30×** |
| Why is the build red? | ~8,000 | ~600 | **13×** |

Measured over 508 real Claude Code sessions: **4.56M tokens saved, 2.9× the bill**.

## ⚡ Go faster

Every tool call costs the agent about **6.1 seconds** before the tool even runs. TerseSharp needs fewer of them.

- **One call, not a chain.** `get_symbol usages=true` says what a symbol is, who uses it and what implements it.
- **Batches.** 10 files, 25 edits or 10 searches in one call.
- **Edits that land together.** A new signature and all its callers, in one step.
- **Milliseconds at any size.** With 161 projects and 36,000 files loaded on Windows, a warm `find_usages` takes 11 ms and a text search 15 ms.
- **Fast tests.** Built once, run in parallel, **38% faster**.

## 🧪 Ship better code

- **Every edit is compile-gated.** An edit that adds a compile error is rolled back, in dependent projects too.
- **Every edited file gets a code health score** from 1 to 10. An edit that takes it below 9 is reported.
- **One call for the whole quality gate.** `gate` analyzes, formats and cleans up what you changed, and answers one line.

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

In Claude Code, `/terse-policy CLAUDE.md` turns your coding guidelines into policies.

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
| `frameworks` | ASP.NET Core, EF Core, Blazor, XAML, Unity, AOT and test mistakes | 10 |
| `generators` | Source generators that run again on every edit | 1 |
| `functional` *(off)* | Mutable data, side effects in your core | 3 |
| `bans` *(off)* | The APIs, constructs, text and files you list | 5 |
| `conventions` *(off)* | Your house rules: paired calls, member order, type contracts | 5 |

[Every rule and setting](https://github.com/amusleh-spotware-com/terse-sharp#80-policy-rules-your-standards)

## 🛡️ Stays on the rails

- **The guard.** A hook blocks `Read`, `Grep`, `cat` and `dotnet build` on C#, and hands the agent the exact call to make instead.
- **Folder rules.** Nested `CLAUDE.md` files reach the agent when it first touches that folder.
- **Read-only mode.** `terse serve --read-only` refuses every write.
- **A small surface.** A solution with no XAML, Razor or `.resx` advertises **55 tools, ≤25,700 tokens**. The full list stays under
  a **31,100-token ceiling**.

## 📊 Dashboard

See the tokens and the time TerseSharp saves you, live, on your own machine. Off until you turn it on.

```bash
terse dashboard enable    # start recording
terse dashboard           # open it in your browser
```

![The dashboard overview with sample data](https://raw.githubusercontent.com/amusleh-spotware-com/terse-sharp/main/docs/dashboard-light.png)

Pages: **Overview**, **Calls**, **Sessions**, **Repositories**, **Protection** and **Settings**. It listens on `localhost` only, and nothing is
sent anywhere. It keeps up to 30 days, with the first 2,000 characters of each input and answer, which can hold source code;
change both in Settings. The ids that say which agent made a call stay twice as long.

A call counts as a saving only when the built-in cost is known, and a file once for each agent. Which agent made a call is known in
Claude Code after `terse install --guard`; other file reads are left out, and the page says how many. Tokens and time saved are estimates: the token count is 4% off on
average against a public tokenizer (`o200k_base`), and Claude's own count can differ by more. Each page explains its numbers.

**Overview** and **Repositories** also show the memory all running servers hold now and how much of it each repository takes, with
recording off too. A server that has several repositories loaded is split by their loaded files, which is an estimate.

`terse dashboard disable` stops recording and `terse dashboard clear` deletes what was recorded. `--port` picks the port,
`--no-browser` only prints the address.

## 📣 Report a problem

1. **`/terse-report`** in Claude Code reproduces each problem of the last 7 days on invented code, and writes a draft. Nothing is sent.
2. **`terse report submit`** in your terminal shows each draft. **`y`** opens a GitHub issue, **`n`** skips it.

Issues are public, so read the text before you answer `y`. It needs the [GitHub CLI](https://cli.github.com).

## 🧩 Your stack

| | What you get |
|---|---|
| **Blazor / Razor** | `razor_validate` catches a parameter that compiles but throws at render. |
| **WPF, MAUI, WinUI, Avalonia** | `xaml_bindings validate=true` checks every `{Binding}` path. |
| **ASP.NET Core** | `list_endpoints` lists every route, `find_registrations` every DI registration. |
| **Localization** | Missing translations and placeholder mismatches in `.resx` and `.resw`. |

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
