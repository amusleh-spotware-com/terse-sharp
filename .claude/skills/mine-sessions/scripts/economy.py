"""Sections D and E of the mine-sessions scan.

D prices what the context carried: the fixed prefix, schemas nobody called, results nobody used,
text delivered twice and text the agent typed again. E finds the call sequences worth fusing and
the quality signals a green build cannot show. scan.py drives it, so the corpus is walked once.
Only tool names, parameter names, labels and numbers are ever printed.
"""
import builtins
import collections
import json
import re

READ_RATE = 0.1
MIN_LINE = 12
WINDOW = 6
MAX_TEXT = 60_000

DISTINCT = re.compile(r'\b(?:[A-Za-z]+[a-z0-9][A-Z]\w*|[A-Za-z]\w*_\w+|[A-Za-z]{9,})\b')
GUTTER = re.compile(r'^\s*\d+(?::|\t|→)\s?')
SNAKE = re.compile(r'\b[a-z]+(?:_[a-z]+)*\b')
ADVICE = re.compile(r'(?m)^(next|remedy|outline): ?([^\n]{0,400})')
LIFT = re.compile(r'(?m)^(paths|symbolIds)=(\[[^\n]*\])[ \t\r]*$')
INSTEAD = re.compile(r'Call this instead: ([a-z_]+)')
DENIED = re.compile(r"TerseSharp guard:[^']*'\s*([a-z][a-z-]*)(?=[\s'])(?:\s+([a-z][a-z-]*)(?=[\s']))?")
COMMANDS = set('git dotnet gh grep rg cat head tail sed awk ls dir tree find fd type wc nl findstr sleep msbuild'.split())
VERBS = set('status diff log show add commit push pull fetch checkout switch branch merge rebase stash tag describe '
            'restore reset revert worktree rev-parse ls-files ls-remote blame clean build test run format publish pack '
            'tool nuget sln list pr api issue release repo workflow auth'.split())
VERB = re.compile(r'\b(git|dotnet|gh)\s+(?:-C\s+\S+\s+)?([a-z][a-z-]*)\b|\b(python|node|curl|npm|docker)\b')
NESTED = {'oldText', 'newText', 'old_string', 'new_string', 'content', 'path'}
CODE_KEYS = {'newText', 'new_string', 'content', 'declaration', 'declarations', 'body', 'add', 'members', 'code', 'source'}
NO_VERDICT = {'clean', 'list_tests', 'format'}
INSERTING = {'add_member', 'edit_text'}
KNOWN_RULES = {'CLAUDE.md', 'MEMORY.md'}
CALLED = re.compile(r'\s+\w+=|\(')
CODE_FILE = re.compile(r'\.(?:cs|razor|cshtml|xaml|csproj|props|targets|ts|tsx|js|py|go|rs|java)$', re.I)
TEST_FILE = re.compile(r'tests?[\\/.]|Tests?\.cs$|_test\.|\.spec\.', re.I)
ASSERTS = re.compile(r'\bAssert\.|\.Should\(|\bexpect\(|\bassert\b')
SHELL_VERIFY = re.compile(r'\b(?:dotnet\s+(?:build|test)|pytest|npm\s+(?:test|run)|cargo\s+test|go\s+test)\b')
SHELL_REVERT = re.compile(r'\bgit\s+(?:checkout\s+--|restore|reset\s+--hard|revert)\b')
IDLE_SECONDS = 600
SKIP_STEP = {'AskUserQuestion', 'TodoWrite', 'TaskCreate', 'TaskUpdate', 'ToolSearch', 'Skill'}

ERROR_CLASSES = (
    ('nonzero-exit', re.compile(r'^Exit code \d+')),
    ('guard-denied', re.compile(r'TerseSharp guard')),
    ('folder-rules-hold', re.compile(r'This write lands be')),
    ('hook-denied', re.compile(r'hook error')),
    ('automode-denied', re.compile(r'auto mode|denied by the Claude Code')),
    ('schema-not-loaded', re.compile(r'InputValidationError[\s\S]{0,400}(?:ToolSearch|schema)')),
    ('bad-input', re.compile(r'InputValidationError')),
    ('user-rejected', re.compile(r"user doesn't want|rejected by the user|tool use was rejected")),
    ('cancelled-sibling', re.compile(r'[Cc]ancelled.{0,40}(?:parallel|sibling)')),
    ('not-found', re.compile(r'does not exist|No such file|not recognized|command not found')),
    ('timeout', re.compile(r'timed out|Timeout')),
    ('tool-crash', re.compile(r'An error occurred invoking')),
)

HATCHES = (
    ('warning suppressed (#pragma / SuppressMessage)', re.compile(r'#pragma warning disable|SuppressMessage\(')),
    ('swallowed exception (empty catch)', re.compile(r'catch\s*(?:\([^)]*\))?\s*\{\s*\}')),
    ('test skipped', re.compile(r'\bSkip\s*=\s*"|\[Ignore\b')),
    ('fixed delay in code', re.compile(r'\bThread\.Sleep\(|\bawait Task\.Delay\(\d')),
    ('null-forgiving operator', re.compile(r'\w!\.|\w!;|null!')),
    ('placeholder left behind', re.compile(r'\bTODO\b|NotImplementedException')),
)
OVERRIDES = ('allowErrors', 'allowPolicy', 'overwrite')
SIZES = ((200, '<200'), (1000, '<1k'), (4000, '<4k'), (16000, '<16k'), (float('inf'), '16k+'))


def say(text=''):
    """Print with padding collapsed: a run of spaces costs the reader one token however wide it is."""
    builtins.print(re.sub(r'(?<=\S) {2,}', ' ', str(text)))


print = say


def classify(text):
    head = text.lstrip()[:2000]
    for label, pattern in ERROR_CLASSES:
        if pattern.search(head):
            return label
    return 'unlabelled'


def quantile(values, fraction):
    if not values:
        return 0.0
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(len(ordered) * fraction))]


def leaves(node, key=''):
    if isinstance(node, str):
        yield key, node
    elif isinstance(node, dict):
        for name, value in node.items():
            yield from leaves(value, name)
    elif isinstance(node, list):
        for item in node:
            yield from leaves(item, key)


def step_name(tool, arguments):
    if tool not in ('Bash', 'PowerShell'):
        return tool
    found = VERB.search(str(arguments.get('command') or ''))
    words = [word for word in found.groups() if word in VERBS or word in COMMANDS or word == found.group(3)] if found else []
    return f"{tool}({' '.join(filter(None, words)) or 'other'})"


def guarded(method):
    """The harness owns these record shapes: an odd one is counted, never fatal."""
    def run(self, *arguments):
        try:
            return method(self, *arguments)
        except (AttributeError, TypeError, ValueError, KeyError):
            self.odd += 1
    return run


def keys_of(text, minimum=MIN_LINE):
    for raw in text.split('\n'):
        line = GUTTER.sub('', raw).strip()
        if len(line) >= minimum:
            yield hash(line), len(line)


def size(value):
    return len(json.dumps(value, ensure_ascii=False)) // 4


class Economy:
    def __init__(self, short, known, edit_tools, verify_tools):
        self.short, self.known = short, known
        self.edit_tools, self.verify_tools = edit_tools, verify_tools
        self.verdicts = verify_tools - NO_VERDICT
        self.apart = self.beside = self.never_restored = 0
        counter = collections.Counter
        self.sessions = self.turns_total = self.odd = 0
        self.prefix = counter(); self.prefix_tokens = counter(); self.prefix_sessions = counter()
        self.schema_unused = counter(); self.schema_sessions = counter(); self.schema_called = counter()
        self.schema_tokens = {}
        self.result_tokens = counter(); self.carried = counter(); self.delivered = counter()
        self.again = counter(); self.unused = counter(); self.judged = counter(); self.after_last = counter()
        self.param_chars = counter(); self.param_calls = counter(); self.param_echo = counter()
        self.gap_by_size = collections.defaultdict(list); self.output_carried = 0
        self.advice = counter(); self.advice_tokens = counter(); self.followed = counter()
        self.lift = counter(); self.lift_tokens = counter(); self.lift_followed = counter()
        self.denials = counter(); self.denial_chars = 0; self.suggested = self.took = 0
        self.grams = counter(); self.gram_sessions = collections.defaultdict(set)
        self.linked = counter(); self.sources = counter()
        self.shape_changes = self.requests = 0; self.shape_writes = []; self.other_writes = []
        self.code_lines = self.churned = self.duplicated = 0
        self.hatches = counter(); self.overrides = counter(); self.weakened = self.reverts = 0
        self.edit_cycles = self.unverified = 0
        self.agent_wall = []

    def open(self, path):
        self.path = path
        self.is_agent = 'subagents' in path.replace('\\', '/').split('/')
        self.sessions += 1
        self.turn = 0
        self.seen_mids, self.typed = set(), {}
        self.standing, self.schemas, self.called = {}, {}, set()
        self.live, self.shown, self.wrote = [], set(), set()
        self.events, self.pending, self.lifts = [], [], []
        self.code, self.windows = set(), {}
        self.shape = None; self.shape_moved = False
        self.edited = self.verified = False
        self.owed = []
        self.last_at = None; self.active = 0.0
        self.turn_of, self.cuts = {}, []
        self.session_tokens = collections.Counter()

    def stamp(self, at):
        if at:
            if self.last_at and 0 < at - self.last_at < IDLE_SECONDS:
                self.active += at - self.last_at
            self.last_at = at

    def message(self, mid):
        if mid not in self.seen_mids:
            self.seen_mids.add(mid)
            self.turn += 1
            self.turn_of[mid] = self.turn

    def output(self, mid, tokens):
        start = self.turn_of.get(mid, self.turn)
        end = next((cut for cut in self.cuts if cut >= start), self.turn)
        self.output_carried += tokens * (end - start)

    @guarded
    def request(self, record):
        self.requests += 1
        self.sources[str(record.get('querySource') or 'unknown').split(':')[0]] += 1
        shape = record.get('shapeHash')
        self.shape_moved = bool(self.shape and shape and shape != self.shape)
        self.shape_changes += self.shape_moved
        self.shape = shape or self.shape

    def billed(self, written):
        (self.shape_writes if self.shape_moved else self.other_writes).append(written)
        self.shape_moved = False

    def stand(self, key, label, tokens):
        held = self.standing.get(key)
        if held and held[1] == tokens:
            return
        if held:
            self.settle_standing(held)
        self.standing[key] = (label, tokens, self.turn)

    def settle_standing(self, held):
        label, tokens, start = held
        self.prefix[label] += tokens * (self.turn - start)
        self.session_tokens[label] = max(self.session_tokens[label], tokens)

    def schema(self, definition, name):
        if name and name not in self.schemas:
            self.schemas[name] = (size(definition), self.turn)

    @guarded
    def attachment(self, body):
        kind = body.get('type')
        if kind == 'prompt_snapshot':
            self.stand('system', 'system prompt', size(body.get('systemPrompt') or ''))
            for tool in body.get('tools') or []:
                self.schema(tool.get('schema') or tool, tool.get('name'))
        elif kind == 'instructions':
            for item in body.get('files') or []:
                place = str(item.get('path') or '')
                name = re.split(r'[\\/]', place)[-1]
                name = name if name in KNOWN_RULES else 'other'
                self.stand(place, f"rules file {item.get('type')} {name}", len(item.get('content') or '') // 4)
        elif kind == 'skill_listing':
            self.stand(('skills', body.get('isInitial')), 'skill listing', len(body.get('content') or '') // 4)
        elif kind == 'mcp_instructions_delta':
            for name, block in zip(body.get('addedNames') or [], body.get('addedBlocks') or []):
                self.stand(('mcp', name), f'mcp instructions {name}', len(block) // 4)
        elif kind == 'deferred_tools_delta':
            added = body.get('addedLines') or []
            if added:
                self.stand(('deferred', self.turn), 'deferred tool names', size(added))
            for item in body.get('surfacedDefinitions') or []:
                self.schema(item.get('definition') or item, item.get('name'))
        elif kind == 'agent_listing_delta':
            self.stand(('agents', self.turn), 'agent listing', size({k: v for k, v in body.items() if k != 'type'}))
        elif kind == 'hook_additional_context':
            content = body.get('content') or []
            text = '\n'.join(content) if isinstance(content, list) else str(content)
            self.live.append((f"hook context {str(body.get('hookName')).split('__')[-1]}", len(text) // 4, self.turn))
            found = INSTEAD.search(text)
            if found:
                self.suggested += 1
                self.pending.append(['guard', found.group(1), 2])

    def compacted(self):
        self.settle_live()
        self.cuts.append(self.turn)
        for key in [k for k in self.standing if isinstance(k, tuple) and k[0] in ('deferred', 'agents')]:
            self.settle_standing(self.standing.pop(key))
        self.shown.clear()

    def settle_live(self):
        for tool, tokens, start in self.live:
            self.carried[tool] += tokens * (self.turn - start)
        self.live.clear()

    def prompt(self):
        if self.edited and not self.is_agent:
            self.edit_cycles += 1
            self.unverified += not self.verified
        self.edited = self.verified = False

    def said(self, text):
        if text:
            self.events.append((None, text[:MAX_TEXT]))

    @guarded
    def use(self, full_name, arguments, mid, gap_ms):
        tool = self.short(full_name)
        self.called.add(full_name)
        encoded = json.dumps(arguments, ensure_ascii=False)
        self.events.append((None, encoded[:MAX_TEXT]))
        typed = self.typed.setdefault(mid, [0, None])
        typed[0] += len(encoded)
        typed[1] = max(gap_ms, typed[1] or 0) if gap_ms is not None else typed[1]
        self.follow(tool)
        self.reach(encoded)
        self.spell(tool, arguments)
        for name in OVERRIDES:
            self.overrides[name] += arguments.get(name) is True

    def follow(self, tool):
        kept = []
        for key, target, left in self.pending:
            if tool == target:
                if key == 'guard':
                    self.took += 1
                else:
                    self.followed[key] += 1
            elif left > 1:
                kept.append([key, target, left - 1])
        self.pending = kept

    def reach(self, encoded):
        """An I217 lift line is taken when two or more of its entries reach the next two calls' arguments."""
        kept = []
        for key, entries, reached, left in self.lifts:
            reached |= {entry for entry in entries if entry in encoded}
            if len(reached) >= 2:
                self.lift_followed[key] += 1
            elif left > 1:
                kept.append([key, entries, reached, left - 1])
        self.lifts = kept

    def spell(self, tool, arguments):
        fresh = set()
        for key, value in ((key if key in NESTED else top, text) for top, item in arguments.items()
                           for key, text in leaves(item, top)):
            name = f'{tool}.{key}'
            self.param_chars[name] += len(value)
            self.param_calls[name] += 1
            if '\n' not in value:
                continue
            for line, width in keys_of(value):
                if line in self.shown or line in self.wrote:
                    self.param_echo[name] += width
                fresh.add(line)
        self.wrote |= fresh

    def judge(self, tool, arguments, bad):
        command = str(arguments.get('command') or '')
        if tool in self.verdicts or SHELL_VERIFY.search(command):
            self.verified = True
        if tool == 'undo_last_change' or SHELL_REVERT.search(command) or tool == 'write_text' and arguments.get('ref'):
            self.reverts += 1
        if tool not in self.edit_tools or bad or arguments.get('dryRun'):
            return
        where = str(arguments.get('path') or arguments.get('file_path') or '')
        semantic = any('symbol' in key.lower() or key == 'retryWith' for key in arguments)
        entries = [entry for entry in [arguments] + [e for key in ('edits', 'files') for e in arguments.get(key) or []
                                                     if isinstance(e, dict)]
                   if semantic or CODE_FILE.search(str(entry.get('path') or where))]
        if not entries:
            return
        self.edited, self.verified = True, False
        lost = 0
        for entry in entries:
            spot = str(entry.get('path') or where)
            old = str(entry.get('oldText') or entry.get('old_string') or '')
            new = '\n'.join(value for key, value in leaves({k: v for k, v in entry.items() if k in CODE_KEYS}))
            kept = {line for line, _ in keys_of(new, 16)}
            self.churned += sum(line in self.code and line not in kept for line, _ in keys_of(old, 16))
            if TEST_FILE.search(spot) and old:
                lost += len(ASSERTS.findall(old)) - len(ASSERTS.findall(new))
            elif not old and (semantic or TEST_FILE.search(spot)):
                lost -= len(ASSERTS.findall(self.inserted(tool, arguments, entry, new)))
            self.measure(new, spot, kept)
        self.weakened += lost > 0
        self.owe(lost)

    def inserted(self, tool, arguments, entry, new):
        """The text a call surely adds: a replaced declaration or file also holds what was there before."""
        if tool in INSERTING or tool == 'write_text' and (entry.get('force') or arguments.get('force')):
            return new
        return '\n'.join(text for _, text in leaves(entry.get('add') or ''))

    def owe(self, lost):
        """Assertions added later pay back the newest removal first: a helper is extracted right after the edit."""
        while lost < 0 and self.owed:
            lost += self.owed.pop()
        if lost > 0:
            self.owed.append(lost)

    def measure(self, new, spot, kept):
        lines = [line for line, _ in keys_of(new, 8)]
        self.code_lines += new.count('\n') + 1 if new else 0
        self.code |= kept
        for label, pattern in HATCHES:
            self.hatches[label] += len(pattern.findall(new))
        for i in range(0, len(lines) - WINDOW + 1, WINDOW):
            block = hash(tuple(lines[i:i + WINDOW]))
            if self.windows.setdefault(block, spot) != spot:
                self.duplicated += WINDOW

    @guarded
    def result(self, full_name, arguments, text, bad):
        tool = self.short(full_name)
        self.judge(tool, arguments, bad)
        tokens = len(text) // 4
        self.result_tokens[tool] += tokens
        self.live.append((tool, tokens, self.turn))
        self.events.append((tool, '' if bad else text[:MAX_TEXT]))
        fresh = set()
        for line, width in keys_of(text):
            if width >= 24:
                self.delivered[tool] += width
                if line in self.shown:
                    self.again[tool] += width
            fresh.add(line)
        self.shown |= fresh
        if bad:
            self.deny(arguments, text)
        for kind, rest in ADVICE.findall(text):
            target = next((found.group() for found in SNAKE.finditer(rest) if found.group() in self.known and (
                '_' in found.group() or found.start() == 0 or CALLED.match(rest, found.end())
                or rest[:found.start()].endswith(('`', 'call ')))), None)
            if target:
                key = f'{kind} -> {target}'
                self.advice[key] += 1
                self.advice_tokens[key] += (len(kind) + len(rest)) // 4
                self.pending.append([key, target, 2])
        for kind, listed in LIFT.findall(text):
            try:
                entries = {entry for entry in json.loads(listed) if isinstance(entry, str) and entry}
            except ValueError:
                continue
            if len(entries) >= 2:
                key = f'{tool} {kind}=[...]'
                self.lift[key] += 1
                self.lift_tokens[key] += (len(kind) + len(listed)) // 4
                self.lifts.append([key, {json.dumps(entry, ensure_ascii=False)[1:-1] for entry in entries}, set(), 2])

    def deny(self, arguments, text):
        if 'TerseSharp guard' not in text:
            return
        found = DENIED.search(text)
        head = found.group(1) if found and found.group(1) in COMMANDS else 'other'
        if head in ('git', 'dotnet', 'gh') and found.group(2) in VERBS:
            head += ' ' + found.group(2)
        self.denials[head] += 1
        self.denial_chars += len(json.dumps(arguments))

    def sequence(self, steps):
        """steps: (tool names of one message, user-turn index, does it use the previous result?)"""
        run, turn = [], None
        for names, index, linked in steps:
            label = '+'.join(sorted(set(names)))
            if index != turn or set(names) & SKIP_STEP:
                run, turn = [], index
            if set(names) & SKIP_STEP:
                continue
            run = (run + [label])[-4:]
            first = next((i for i, name in enumerate(names) if name in self.edit_tools), len(names))
            self.beside += any(name in self.verdicts for name in names[first:])
            self.apart += self.one_message(run)
            for n in range(1, len(run) + 1):
                gram = tuple(run[-n:])
                self.grams[gram] += 1
                if n > 1 and len(self.gram_sessions[gram]) < 50:
                    self.gram_sessions[gram].add(self.path)
                if n > 1 and linked:
                    self.linked[gram] += 1

    def close(self):
        self.prompt()
        self.never_restored += len(self.owed)
        self.settle_live()
        for held in self.standing.values():
            self.settle_standing(held)
        for typed, gap_ms in self.typed.values():
            if gap_ms is not None:
                self.gap_by_size[next(label for limit, label in SIZES if typed < limit)].append(gap_ms)
        for label, tokens in self.session_tokens.items():
            self.prefix_sessions[label] += 1
            self.prefix_tokens[label] += tokens
        for name, (tokens, start) in self.schemas.items():
            self.schema_sessions[name] += 1
            self.schema_tokens[name] = tokens
            if name in self.called:
                self.schema_called[name] += 1
            else:
                self.schema_unused[name] += tokens * (self.turn - start)
        self.turns_total += self.turn
        later = set()
        for tool, text in reversed(self.events):
            if tool is None:
                later.update(DISTINCT.findall(text))
                continue
            tail = 0
            for line in reversed(text.split('\n')):
                words = DISTINCT.findall(line)
                if not words:
                    continue
                self.judged[tool] += len(line)
                if later.isdisjoint(words):
                    self.unused[tool] += len(line)
                    if tail is not None:
                        tail += len(line)
                elif tail is not None:
                    self.after_last[tool] += tail
                    tail = None
            if tail:
                self.after_last[tool] += tail
        if self.is_agent and self.active:
            self.agent_wall.append(self.active)

    def report(self, gap_ms, cache_read):
        self.report_prefix(cache_read)
        self.report_results()
        self.report_inputs()
        self.report_advice(gap_ms)
        self.report_sequences(gap_ms)
        self.report_quality()
        carried = sum(self.carried.values()) * READ_RATE
        return (f'== ECONOMY prefixbie={sum(self.prefix.values()) * READ_RATE:.0f} '
                f'unusedschemabie={sum(self.schema_unused.values()) * READ_RATE:.0f} carriedbie={carried:.0f} '
                f'againpct={sum(self.again.values()) * 100 / max(sum(self.delivered.values()), 1):.1f} '
                f'unusedpct={sum(self.unused.values()) * 100 / max(sum(self.judged.values()), 1):.1f} '
                f'echopct={sum(self.param_echo.values()) * 100 / max(sum(self.param_chars.values()), 1):.1f} '
                f'guarddenials={sum(self.denials.values())} churnpct={self.churned * 100 / max(self.code_lines, 1):.1f} '
                f'unverifiedpct={self.unverified * 100 / max(self.edit_cycles, 1):.1f}')

    def report_prefix(self, cache_read):
        print(f'\n== SECTION D  ECONOMY  sessions={self.sessions}  model turns={self.turns_total:,}  '
              f'api requests={dict(self.sources.most_common(5))}')
        if self.odd:
            print(f'records of an unexpected shape, skipped: {self.odd:,} (a large number means the harness format moved)')
        print('BIE = base-input-equivalent tokens at the 0.1x cache-read rate: one token carried for ten turns costs one')
        print(f'prefix shape changed mid-session {self.shape_changes:,}x in {self.requests:,} requests  '
              f'cache write on the request after: mean {sum(self.shape_writes) / max(len(self.shape_writes), 1):,.0f} tok '
              f'against {sum(self.other_writes) / max(len(self.other_writes), 1):,.0f}')
        parts = {'prefix': sum(self.prefix.values()), 'schemas never called': sum(self.schema_unused.values()),
                 'tool results and hook text': sum(self.carried.values()), 'agent output with thinking': self.output_carried}
        print('POSITIVE CONTROL: share of the billed cache reads this ledger explains = '
              f'{sum(parts.values()) * 100 / max(cache_read, 1):.0f}%  ('
              + ', '.join(f'{name} {value * 100 / max(cache_read, 1):.0f}%' for name, value in parts.items())
              + '); over 130% or under 40% means a counter is wrong')
        print('\n== FIXED PREFIX: input re-sent on every turn whether anybody uses it')
        for label, total in self.prefix.most_common(18):
            n = max(self.prefix_sessions[label], 1)
            print(f'  {label}  sessions={n}  {self.prefix_tokens[label] // n:,} tok each  {total * READ_RATE:,.0f} BIE')
        print('\n== SCHEMA LOADED, NEVER CALLED in that session')
        print(f'  total {sum(self.schema_unused.values()) * READ_RATE:,.0f} BIE over {len(self.schema_unused)} tools')
        for name, total in self.schema_unused.most_common(18):
            print(f'  {name}  {self.schema_tokens[name]:,} tok  called in {self.schema_called[name]} of '
                  f'{self.schema_sessions[name]} sessions  {total * READ_RATE:,.0f} BIE')

    def report_results(self):
        print('\n== RESULT LIFETIME: paid once, then re-read every turn until compaction')
        print('  again = text already delivered since the last compaction; unused = lines sharing no distinctive word with')
        print('  anything the agent wrote later, an UPPER BOUND because reasoning is sealed; tail = unused after the last used line')
        for tool, total in self.carried.most_common(20):
            tokens = self.result_tokens[tool]
            print(f'  {tool}  once={tokens:,} tok  carried={total * READ_RATE:,.0f} BIE'
                  + (f'  again={self.again[tool] * 100 / max(self.delivered[tool], 1):.0f}%'
                     f'  unused={self.unused[tool] * 100 / max(self.judged[tool], 1):.0f}%'
                     f'  tail={self.after_last[tool] * 100 / max(self.judged[tool], 1):.0f}%' if tokens else ''))

    def report_inputs(self):
        print('\n== TYPED BY THE AGENT: output tokens per parameter (the dearest tokens there are, and the slowest)')
        print('  echo = lines already shown to the agent or already typed by it in this session')
        for name, chars in self.param_chars.most_common(20):
            print(f'  {name}  {self.param_calls[name]:,}x  {chars:,} ch  echo={self.param_echo[name] * 100 / max(chars, 1):.0f}%')
        print('  model gap by size of the call the agent typed: '
              + '; '.join(f'{label} ch p50={quantile(self.gap_by_size[label], .5) / 1000:.1f}s '
                          f'total={sum(self.gap_by_size[label]) / 3.6e6:.1f}h n={len(self.gap_by_size[label]):,}'
                          for _, label in SIZES if self.gap_by_size[label]))

    def report_advice(self, gap_ms):
        print('\n== STEERING TEXT: was the advice taken within two calls? (unfollowed advice is dead text)')
        for kind, count in self.advice.most_common(10):
            print(f'  {kind}  {count:,}x  ~{self.advice_tokens[kind]:,} tok  followed={self.followed[kind] * 100 / count:.0f}%')
        for key, count in sorted(self.lift.items(), key=lambda item: -item[1]):
            print(f'  lift {key}  {count:,}x  ~{self.lift_tokens[key]:,} tok  '
                  f'followed={self.lift_followed[key] * 100 / count:.0f}% (two or more entries in the next two calls)')
        denied = sum(self.denials.values())
        print(f'  guard denials={denied:,}  ~{denied * gap_ms / 3.6e6:.2f}h of gap  {self.denial_chars:,} ch retyped  '
              f'"Call this instead" offered={self.suggested:,} taken={self.took * 100 / max(self.suggested, 1):.0f}%')
        print('  denied most: ' + ', '.join(f'{name} x{count}' for name, count in self.denials.most_common(14)))

    def one_message(self, gram):
        """True for an edit and the run that checks it: the client runs both in order inside ONE message."""
        return len(gram) > 1 and set(gram[-2].split('+')) <= self.edit_tools and set(gram[-1].split('+')) <= self.verdicts

    def order(self, gram):
        """Names the order the pair keeps through what it leaves on disk, which shared text cannot show."""
        if self.one_message(gram):
            return ' [same message]'

        def kinds(label):
            names = label.split('+')
            shell = any(name.startswith(('Bash', 'PowerShell')) for name in names)
            return shell or any(name in self.edit_tools for name in names), any(name in self.verify_tools for name in names)
        writes, (writes_next, verifies_next) = kinds(gram[-2])[0], kinds(gram[-1])
        return ' [ordered]' if writes or writes_next or verifies_next else ''

    def report_sequences(self, gap_ms):
        print('\n== SECTION E  FUSION AND QUALITY')
        print('== SEQUENCES: p = chance the last call follows, linked = it used the result before it')
        print('  linked high -> FUSE (one call can feed the next); linked low -> PARALLELISE, never when marked [ordered]')
        print('  [ordered] = one of the two writes or the second verifies, so they depend through the disk, not through text')
        print('  [same message] = an edit and the run that checks it: send both in ONE message, edit first, they run in that order')
        print(f'  edit then its verification: two messages={self.apart:,}  one message={self.beside:,}')
        ranked = []
        for gram, count in self.grams.items():
            if len(gram) < 2 or len(set(gram)) == 1 or count < 15 or len(self.gram_sessions[gram]) < 5:
                continue
            ranked.append((count * (len(gram) - 1) * gap_ms / 3.6e6, gram, count))
        ranked.sort(reverse=True)
        shown = [row for length, cap in ((2, 18), (3, 12), (4, 6)) for row in [r for r in ranked if len(r[1]) == length][:cap]]
        strong = [row for row in ranked if row[2] * 2 > self.grams[row[1][:-1]] and row not in shown][:8]
        for hours, gram, count in shown + strong:
            reach = len(self.gram_sessions[gram])
            print(f'  {count:,}x  {" -> ".join(gram)}  sessions={reach}{"+" if reach == 50 else ""}'
                  f'  p={count * 100 / max(self.grams[gram[:-1]], 1):.0f}%'
                  f'  linked={self.linked[gram] * 100 / count:.0f}%{self.order(gram)}  ~{hours:.2f}h')

    def report_quality(self):
        kilo = max(self.code_lines / 1000, 0.001)
        print('\n== QUALITY SIGNALS a green build does not show (HEURISTIC: confirm before logging)')
        print(f'  code lines written={self.code_lines:,}  rewritten by the same session={self.churned:,} '
              f'({self.churned * 100 / max(self.code_lines, 1):.1f}%)  '
              f'pasted into a second file={self.duplicated:,} lines')
        print(f'  edit cycles that ended with NO build, test or analyzer run after the last code edit: '
              f'{self.unverified} of {self.edit_cycles}')
        print(f'  edits removing more assertions than they add={self.weakened}  never re-added later={self.never_restored}  reverts and undos={self.reverts}  '
              f'gate overrides={dict(+self.overrides)}')
        for label, count in (+self.hatches).most_common():
            print(f'  {label}  {count:,}  {count / kilo:.2f}/kloc')
        if self.agent_wall:
            print(f'  subagent transcripts={len(self.agent_wall)}  active p50={quantile(self.agent_wall, .5) / 60:.1f}min '
                  f'p90={quantile(self.agent_wall, .9) / 60:.1f}min  max={max(self.agent_wall) / 60:.0f}min  '
                  f'total={sum(self.agent_wall) / 3600:.1f}h')
