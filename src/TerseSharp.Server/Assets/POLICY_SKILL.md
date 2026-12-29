---
name: terse-policy
description: Turn a team's coding guidelines (CLAUDE.md, AGENTS.md, a wiki page, pasted rules) into TerseSharp policies in .terse.json, or change, tune or debug that file. Use when the user asks for coding rules an agent cannot break, a ban on an API, a text or a file, naming, member order, or asks why an edit was refused by a policy.
argument-hint: "[guideline files or rules]"
---

# Write a TerseSharp policy from coding guidelines

Guidelines: $ARGUMENTS, or the files the user names, or `CLAUDE.md` and `AGENTS.md` - **every nested one too**: a rule
from `tests/CLAUDE.md` holds for `tests/` only.

## Steps

1. **Read** the guidelines and every file on the `policy=` line of `workspace_status workspace=<name>`. Keep what they hold. They are
   read from the home folder, then from the repository root down to the solution's folder, and the last one wins per key. A file
   below the solution's folder is not read.
2. **List every rule** and sort it: a built-in rule
   ([all of them](https://github.com/amusleh-spotware-com/terse-sharp#80-policy-rules-your-standards)), a setting below, or not
   checkable on an edit.
3. **Check each API id** with `get_symbol` or `get_type_outline ids=full` before you write it. A wrong id bans nothing.
4. **Write `.terse.json`** beside the solution, everything at `warn`. One file at the repository root can serve several solutions, but
   each matches paths from its own folder: write them as `**/tests/**` there.
5. **Prove each rule both ways** with `write_text dryRun=true allowErrors=true`, in a folder it covers: code that breaks it is
   reported, code that follows it is not. It answers the policy without the compile gate, so when a rule stays silent, repeat without
   `allowErrors` to see that the sample compiles. Try the exempt folder too. Use a path a loaded project compiles: API and type rules judge no other file.
6. **Read the notices** on those answers. `WARNING terse: policy ignored <key>` is a key or value it cannot read (or a server
   older than the key): fix it. It prints once until the file changes, and `workspace_status` lists every known key.
   `NOTE policy  not judged: <ids>` names analyzer ids this project has no analyzer for. `NOTE policy ... resolves to nothing in <project>` is a wrong id, or a project without that
   library: check the id. It is checked once, on the first edit inside the entry's `paths`.
7. **Count today's findings** with `analyze ids=TERSE163,TERSE175`. It counts C# files only, and never `bans.paths` or
   `stableNumbers`. Hundreds of findings mean the rule is too wide or the team does not follow it: add `except`, or keep `warn`,
   and say so.
8. **Report**: each guideline and its policy, the counts, and the guidelines that cannot be a policy, with the reason.
   Propose `reject` for the exact rules with few findings; the user decides.

**Following a policy** needs none of this: read the files on the `policy=` line before the first edit and write code that fits. Never
loosen a rule to get your own edit through.

## Which setting

| The guideline | Setting |
|---|---|
| a size: statements, nesting, parameters, fields | `rules`: `"methodStatements": { "limit": 15 }` |
| a topic: async, disposal, culture, security, tests | `groups`: `strings`, `async`, `exceptions`, `lifetime`, `values`, `dates`, `patternMatching`, `performance`, `modernApi`, `security`, `types`, `frameworks`, `generators`; off until named: `functional`, `bans`, `conventions` |
| do not call X, use Y | `bans.apis` |
| no `#if`, no magic text, a form with no symbol | `bans.text` |
| do not touch this file | `bans.paths` |
| no `region`, `dynamic`, `goto`, tuples as results | `bans.constructs` |
| no new events | `rules`: `"events": "warn"` |
| names look like this | `naming`, `meaninglessSuffixes` |
| X always comes with Y | `pairedCalls`, `baseCalls` |
| every ViewModel, enum or handler must have Z | `typeContracts` |
| member order, blank lines | `memberOrder`, `memberSpacing` |
| serializer numbers stay | `stableNumbers` (on by default) |
| an analyzer already checks it | `analyzers`: `"CA1822": "reject"` |
| the build treats warnings as errors | `analyzers`: the ids that failed your last builds, such as `CA1859`, `CA1861`, `CA1870`, so an edit names them first. Keep the list short: an edit gives analyzers 3 s |

Not a policy: which skill or tool to use, git and review steps, "run the tests", anything that needs a second file or a run.

## Actions and scope

- An action is `reject`, `warn` or `off`. Order: top-level `action`, then `groups`, then `rules`.
- **A `policy` section turns every default rule on at `warn`.** For your own rules alone, start with `"action": "off"`; `naming`
  and `meaninglessSuffixes` then also need `"rules": { "naming": "warn", "meaninglessSuffix": "warn" }`.
- `paths` and `except` limit one entry of `bans.apis`, `bans.text` or `bans.paths`, or one convention. `presets` and `constructs`
  hold everywhere. `overrides` (`[{ "paths": [...], "rules": {...} }]`) changes any key of `rules` in a folder, `bannedConstructs`
  and `bannedApis` included. One override wins, the most specific; they do not add up. A home file with
  `"allowOverride": false` bars them.
- Paths start at the folder of the loaded solution: `src/` is a folder, `src/A.cs` or `Directory.Build.props` that one file,
  `docs/*.md` that folder alone, `{Core,Common}/**` a choice. A wildcard without a slash, such as `*.md`, matches at any depth, and
  so does what follows `**/`.
- A scoped entry leaves a wider ban in force elsewhere. In `bans.paths` the closest entry wins, so `"off"` opens one file.
- Off until named under `rules`: `acceptToken`, `explicitNoToken`, `catchAll`, `nullForgiving`, `inheritance`. `chainedReferences` is
  off too, but a top-level `action` turns it on.
- `enabled` set to `false` turns the policy off; `allowOverride` set to `false` refuses `allowPolicy=true`. `cognitiveComplexity`
  is a percentage of `cognitiveThreshold`: 150 of 10 is a score of 15.

## API ids for `bans.apis`

| Ban | Id |
|---|---|
| every place that names a type | `T:System.IO.File`; enough for a static class. A call on a `var` does not name the type: add `M:` ids |
| every overload, one overload | `M:System.Math.Round(*)`, `M:System.Math.Round(System.Double)` |
| a constructor | `M:System.Random.#ctor`, `M:System.Random.#ctor(*)` |
| a property; only writing it | `P:System.DateTime.Now`; `M:System.Globalization.CultureInfo.set_CurrentCulture(*)` |
| a generic type or its method | ``T:System.Threading.AsyncLocal`1``, ``M:System.Threading.Tasks.Task`1.WaitAsync(*)`` |
| a namespace | `N:Newtonsoft.Json` |
| an extension method | the id on its static class |

A value of `apis`, `text` or `paths` is a message, an action, or `{ "message", "action", "paths", "except" }`. **The message is the fix the agent reads**:
name what to write instead. `file` adds a `BannedSymbols.txt`. `presets` and `constructs` are `{ "name": "action" }` or a list,
`["name"]`, at `warn`. `presets`: `syncOverAsync`, `ambientClock`, `cultureTraps`,
`legacyCollections`, `legacyNetworking`, `legacyThreading`, `insecureSerialization`, `newtonsoftJson`, `weakCrypto`,
`consoleOutput`, `processControl`, `serviceLocator`, `legacyData`, `deadTypes`, `obsolete`. `constructs`: `region`, `dynamic`,
`goto`, `unsafe`, `finalizer`, `publicField`, `staticMutableField`, `publicSetter`, `outParameter`, `optionalParameter`,
`boolParameter`, `tupleReturn`, `multipleTypesPerFile`, `memberHiding`.

## Text, conventions, names

- **`bans.text`**: a .NET regex in JSON, so `\\b`. Case-sensitive (`(?i)` turns that off), `^` and `$` per line. It sees comments
  and strings too, and must not match empty text. A lookahead allows the good form: `"\\[Ignore\\((?!\"[A-Z]+-\\d+)"`.
- **`pairedCalls`** `pairs`: `"Open -> Close"` or `"+= -> -="`; same file, receiver and first argument.
- **`baseCalls`** `methods`: method names, no `()`.
- **`typeContracts`** `require`: `kind Name* : Base => [Attribute]`, or `=> Type` for an interface or a base class, ending in ` in folder/, other/` to limit it.
  Kinds: `type`, `class`, `struct`, `interface`, `enum`, `enumMember`. An enum can only be asked for an attribute.
- **`memberOrder`** `order`: slots of `constants`, `staticFields`, `fields`, `constructors`, `properties`, `events`, `methods`,
  `nestedTypes`, `tests`, `[Attribute]` or a method name such as `Create*`; `a | b` shares one slot.
- **`memberSpacing`** `compact`: field types that may stand together, without type arguments: `Mock`.
- **`stableNumbers`** `attributes`: more attribute names that carry a number.
- Others: `stringEquality` `comparison`; `inheritance` `allowedBases`; `sealedByDefault` `public`, `openTypes`; `closedByDefault`
  `openTypes`; `errorsAsResults` `resultTypes`, `boundaryPaths`.
- **`naming`** is one regex per kind: `namespace`, `type`, `interface`, `typeParameter`, `method`, `property`, `event`, `field`,
  `constant`, `parameter`, `local`, `enumMember`, `testMethod`. A negative lookahead forbids a word: `^(?!Test)[A-Z]\\w*$`.

## A full example

Production code, a deterministic simulation folder, a wire contract folder and a test tree, each with its own rules:

```json
{ "policy": {
    "allowOverride": false,
    "groups": { "async": "reject", "lifetime": "reject", "dates": "warn" },
    "rules": {
      "methodStatements": { "limit": 15 },
      "stableNumbers": "reject",
      "pairedCalls": { "action": "reject", "pairs": ["AddListener -> RemoveListener", "+= -> -="], "paths": ["src/"] },
      "baseCalls": { "methods": ["OnDispose"], "paths": ["src/"] },
      "typeContracts": { "action": "reject", "require": [
        "class *ViewModel => System.ComponentModel.INotifyPropertyChanged",
        "class : IValueConverter => [Obfuscation]",
        "enum => [ProtoContract] in src/Wire/",
        "enumMember => [ProtoEnum] in src/Wire/" ] },
      "memberOrder": { "order": ["constants | staticFields", "fields", "[SetUp] | [TearDown]", "Create*", "methods", "tests"], "paths": ["tests/"] },
      "memberSpacing": { "compact": ["Mock"], "paths": ["tests/"] } },
    "bans": {
      "presets": { "syncOverAsync": "reject", "ambientClock": "warn" },
      "constructs": { "region": "reject", "tupleReturn": "warn" },
      "apis": {
        "T:System.IO.File": { "message": "inject IFileService", "action": "reject", "paths": ["src/"], "except": ["src/Files/"] },
        "M:System.Random.#ctor": { "message": "take the seeded source", "action": "reject", "paths": ["src/**/Simulation/**"] },
        "M:System.Threading.Tasks.Task.Delay(*)": { "message": "drive the fake clock", "action": "reject", "paths": ["tests/"] },
        "M:System.Globalization.CultureInfo.set_CurrentCulture(*)": { "message": "put [SetCulture] on the test", "paths": ["tests/"] } },
      "text": {
        "^\\s*#\\s*(?:if|elif)\\b.*\\bMACOS\\b": { "message": "put the difference behind an interface", "action": "reject", "paths": ["src/**/*.cs"], "except": ["src/Platform/"] },
        "<PackageReference[^>]*\\bVersion=": { "message": "set the version in Directory.Packages.props", "action": "reject", "paths": ["**/*.csproj"] } },
      "paths": {
        "**/*.g.cs": { "message": "run the generator", "action": "reject" },
        "Directory.Build.props": { "message": "ask before a build setting moves" } } },
    "naming": { "testMethod": "^(?!Test)[A-Z][A-Za-z0-9]*$" } } }
```
