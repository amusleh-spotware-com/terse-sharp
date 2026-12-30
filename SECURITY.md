# Security Policy

## Reporting a vulnerability

Report privately through GitHub Security Advisories:
**[Report a vulnerability](https://github.com/amusleh-spotware-com/terse-sharp/security/advisories/new)**.
Please do not open a public issue for a security problem.

Expect an acknowledgement within 5 working days.

## Threat model

TerseSharp runs **locally, as you**, and is driven by an AI agent. It needs no API key and sends no
telemetry. On its own it only asks github.com once a day for the newest release (`TERSE_UPDATE=0` turns that off).
`terse report submit` sends an issue through your own GitHub CLI, only for a text you read and approved in
your terminal. The security-relevant surface is therefore the file system and
the processes it starts.

| Control | Behaviour |
|---|---|
| Path containment | Every path argument is resolved and must sit inside the loaded workspace root, compared by whole path segment. `C:\repo` does **not** contain `C:\repoEvil`. |
| Read-only mode | `terse serve --read-only` makes every mutating tool refuse with `ERROR ReadOnly` and touch nothing. The tools are still listed; hiding them from `tools/list` is planned. |
| Edit safety | Mutations support `dryRun`, return diffs rather than files, and are rolled back when they introduce a new compile error. |
| Process execution | Only `dotnet build` / `dotnet test` against the loaded workspace, with a 10 minute deadline and a kill on timeout. Read-only `git` commands, and `gh` only from `terse report submit`. There is no arbitrary-command tool. |
| Client config | `terse install` writes only the `terse-sharp` entry into an MCP client config, preserving everything else, via a temp file and an atomic rename. `terse uninstall` removes exactly that entry. |
| Secrets | None are looked for or logged; what an answer contains is stored only by the dashboard below, if you turned it on. Logs go to stderr, never stdout, which carries the MCP transport. |
| Call log | `~/.terse/calls` keeps the tool name, result code, version and duration of each call for 30 days. Never an argument, a path or an answer. `TERSE_CALL_LOG=0` turns it off. |
| Dashboard data | Off until `terse dashboard enable`. Then each call and each blocked built-in tool is written to `~/.terse/dashboard`: tool, result, sizes, repository path, policy findings, and the first 2,000 characters of the input and the answer, which can hold source code and secrets (0 in Settings keeps none). The folder is readable by its owner alone; 30 days and 64 MB at most by default. |
| Dashboard server | Runs only while `terse dashboard` runs, never inside the MCP server. It listens on `localhost`, asks every data request for a random key made for that run, refuses another host name or origin, serves only files that ship with the tool, and makes no outgoing request. The key is part of the address it prints and opens, so treat that address as a password. |
| Reports | `terse report` reads your Claude Code sessions and writes to `~/.terse/reports` only. `evidence.md` there points into your sessions and stays private. `submit` refuses to run without a terminal, so an agent's shell call cannot send. |
| Publishing | Releases use NuGet trusted publishing (OIDC). No long-lived API key exists in the repository or in Actions secrets, so there is none to leak. |

## What TerseSharp does not protect you from

The agent driving it decides what to edit. `--read-only` is the control to use when you want
navigation without any possibility of a write. Anything the tool can reach, the agent can reach — so
run it on a workspace you are willing to have modified, and review diffs before committing.
