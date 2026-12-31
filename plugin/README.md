# TerseSharp for Claude Code

Connects Claude Code to [TerseSharp](https://github.com/amusleh-spotware-com/terse-sharp), a Roslyn server for C# and .NET
solutions. Claude finds usages, renames, edits, builds and tests by symbol instead of by text search. An edit that adds a compile
error is rolled back.

## Setup

1. Install the .NET 11 runtime and the tool: `dotnet tool install -g TerseSharp`
2. Run `/plugin marketplace add amusleh-spotware-com/terse-sharp`, then `/plugin install terse-sharp@tersesharp`, and restart Claude
   Code.
3. Optional: `terse install --skill --guard` adds the skill that teaches Claude the tools, and the hook that keeps it on them. It
   also registers the server itself, so with it you do not need this plugin.

## What it runs

The plugin starts one local process, `terse serve`, over stdio. It reads and edits the solution in your working folder, and runs
`dotnet build`, `dotnet test` and `git` there when a tool asks for it. Your code is not sent anywhere. Once a day the server asks
github.com for a newer version; `TERSE_UPDATE=0` turns that off.
