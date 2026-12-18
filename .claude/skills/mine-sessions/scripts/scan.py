"""The mine-sessions scan: one pass over every Claude Code transcript in the window.

usage: python scan.py [weeks] [--root DIR] [--no-history]
Sections A (payload), B (speed) and C (emitted code and interventions) are here; D (economy) and
E (fusion and quality) are in economy.py and fed from the same pass. references/measure.md says why
each counter is defined the way it is. Run test_scan.py after any change.
"""
import argparse, collections, datetime, functools, json, os, re, sys

from economy import Economy, classify, step_name, say as print

sys.stdout.reconfigure(encoding='utf-8')
parser = argparse.ArgumentParser()
parser.add_argument('weeks', nargs='?', default='1')
parser.add_argument('--root')
parser.add_argument('--no-history', action='store_true')
options = parser.parse_args()
try:
    WEEKS = float(options.weeks)
except ValueError:
    WEEKS = 1.0
WEEKS = WEEKS if WEEKS > 0 else 1.0
CUTOFF = datetime.datetime.now().timestamp() - WEEKS * 7 * 86400

BUILTIN = {'Read', 'Write', 'Edit', 'NotebookEdit', 'Grep', 'Glob', 'Bash',
           'WebFetch', 'WebSearch', 'Agent', 'Task', 'TodoWrite', 'Skill', 'ToolSearch'}
MUTATE = {'replace_symbol', 'replace_symbol_body', 'add_member', 'delete_symbol', 'edit_text',
          'write_text', 'rename_symbol', 'move_type_to_file', 'change_signature', 'Edit', 'Write'}
VERIFY = {'run_tests', 'rerun_failed', 'build', 'analyze', 'cleanup', 'format', 'get_diagnostics',
          'gate', 'list_tests', 'clean'}
EDIT = MUTATE | {'NotebookEdit', 'extract_interface', 'move_type_to_namespace'}
BATCH = {'read_text': ('paths', 'ranges'), 'get_file_outline': ('paths',), 'get_symbol_source': ('symbolIds',),
         'get_symbol': ('symbolIds',), 'get_type_outline': ('symbolIds',), 'find_usages': ('symbolIds',),
         'search_symbols': ('queries',), 'search_text': ('queries',), 'search_regex': ('queries',),
         'find_files': ('globs',), 'analyze': ('paths',), 'format': ('paths',), 'cleanup': ('paths',),
         'edit_text': ('edits', 'rows'), 'write_text': ('files',), 'replace_symbol': ('symbolIds',),
         'add_member': ('typeSymbolIds',), 'run_tests': ('projects', 'tests'), 'build': ('projects',),
         'changed_files': ('paths',), 'diff_text': ('paths',), 'diff_symbols': ('paths',),
         'delete_symbol': ('symbolIds',), 'gate': ('paths',), 'resx_set': ('files',),
         'workspace_status': ('guards',), 'xaml_validate': ('paths',)}
ONE_ITEM = {'workspace_status': 'guard', 'gate': 'path', 'xaml_validate': 'path'}
SCOPE_FILES = ('glob', 'path', 'paths', 'root', 'exclude')
SAME_SCOPE = {'search_text': SCOPE_FILES, 'search_regex': SCOPE_FILES,
              'search_symbols': ('kind', 'scope', 'path'), 'get_symbol_source': ('path',),
              'get_symbol': ('path', 'usages'), 'get_type_outline': ('path',),
              'find_usages': ('impact', 'scope'),
              'analyze': ('minSeverity', 'severity', 'ids', 'baseRef', 'changed'),
              'format': ('verify', 'dryRun', 'changed'),
              'cleanup': ('fix', 'verify', 'dryRun', 'changed', 'ids'),
              'build': ('configuration', 'targetFramework', 'properties'),
              'run_tests': ('configuration', 'targetFramework', 'filter', 'properties'),
              'delete_symbol': ('dryRun', 'force', 'allowErrors'), 'resx_set': ('dryRun',),
              'gate': ('dryRun', 'baseRef', 'solution', 'changed'), 'xaml_validate': ('scope', 'includeUnused'),
              'changed_files': ('baseRef', 'staged', 'root'), 'diff_symbols': ('baseRef', 'staged'),
              'diff_text': ('baseRef', 'staged', 'root', 'unified', 'workspace', 'skipLines')}
READONLY = {'read_text', 'get_file_outline', 'get_symbol', 'get_symbol_source', 'get_type_outline',
            'search_symbols', 'search_text', 'search_regex', 'find_usages', 'find_implementations',
            'find_files', 'find_registrations', 'list_endpoints', 'explore_symbol', 'impact_of',
            'changed_files', 'diff_symbols', 'diff_text', 'history', 'workspace_status',
            'list_workspaces', 'list_projects', 'solution_projects', 'package_list',
            'project_properties', 'xaml_outline', 'xaml_find', 'xaml_names', 'xaml_bindings',
            'xaml_resources', 'xaml_resolve', 'xaml_codebehind', 'xaml_styles', 'xaml_localization',
            'resx_files', 'resx_find', 'resx_get', 'resx_usages', 'razor_outline', 'razor_find',
            'razor_component', 'razor_bindings', 'razor_codebehind'}
NARROW = ('project', 'filter', 'projects', 'test', 'path', 'paths', 'changed', 'baseRef')
CODE_KEYS = ('newText', 'new_string', 'content', 'body', 'source', 'code', 'members', 'declaration')
CODE_LISTS = ('declarations',)
RANGED = ('startLine', 'endLine', 'lines', 'ranges', 'section', 'tail', 'ref')
LINE_RANGE = ('startLine', 'endLine', 'lines')
RANGE_BATCH = {'read_text'}
PATH_KEYS = ('path', 'file_path', 'filePath', 'file', 'symbolId', 'symbol')
TARGET_KEYS = ('path', 'file', 'filePath', 'symbolId', 'symbol', 'query', 'pattern', 'name', 'command')
SHAPE_KEYS = ('symbolId', 'symbol', 'path', 'file', 'filePath', 'name')

SHELL_TEXT = re.compile(r'\b(grep|rg|cat|head|tail|sed|awk|ls|find|type)\b')
LEADING_CD = re.compile(r'^\s*cd\s+(?:"([^"]+)"|\'([^\']+)\'|([^\s;&|"\']+))\s*(?:&&|;|$)')
DOTNET_ROOT = re.compile(r'\.(?:sln|slnx|slnf|csproj)$', re.I)
SHELL_GIT = re.compile(r'\bgit\s+(status|diff)\b')
SHELL_DOTNET = re.compile(r'\bdotnet\s+(build|test|clean|format)\b')
SLEEP = re.compile(r'\bsleep\s+(\d+)')
PS_SLEEP = re.compile(r'\b(?:Start-)?Sleep(?:\s+-(Seconds|Milliseconds|ms|s)\b)?\s+(\d+(?:\.\d+)?)', re.I)
WAITLOOP = re.compile(r'\b(while|until|for)\b')
ABSPATH = re.compile(r'[A-Za-z]:\\[\w.\-\\]+|/(?:Users|home|mnt|var|opt)/[\w.\-/]+')
PADRUN = re.compile(r'(?<=\S) {2,}')
INDENT = re.compile(r'^ {2,}')
ERRCODE = re.compile(r'\bERROR\s+([A-Za-z][A-Za-z0-9_]*)')
CONSTANT = ('(truncated=false', 'errors=0 warnings=0', 'EXACT', 'remedy:')
CSHARP = re.compile(r'\b(?:namespace|class|record|struct|interface|readonly|static|public|private|'
                    r'internal|sealed|var|await)\b')
AWAITED = re.compile(r'\bawait\s')
CONFIGURED = re.compile(r'ConfigureAwait\(')
RULE = re.compile(r'\b((?:CA|IDE|CS|SYSLIB|RS)\d{4})\b')
NOOP = re.compile(r'\b0 files changed\b|changedLines=0')
CHANGED = re.compile(r'changedLines=(\d+)')
GATE_RED = re.compile(r'FAILED|ERROR |\berrors=[1-9]')
INSERTS = {'add_member', 'xaml_add_element', 'razor_add_element'}
REPLACERS = {'replace_symbol', 'replace_symbol_body', 'edit_text', 'xaml_set_property',
             'resx_set', 'razor_set_attribute', 'project_set_property'}
WRITES = EDIT | INSERTS | REPLACERS | {'Bash'}
WATCHED = {'edited_text_file', 'edited_image_file'}
HUMAN = {'AskUserQuestion'}

LEGACY = (
    ('collection expression [] (IDE0300/IDE0301)',
     re.compile(r'new\s+(?:List|Dictionary|HashSet|Queue|Stack|Collection)\s*<[^>\n]{0,80}>\s*\(\s*\)'
                r'|\b(?:Array|Enumerable)\.Empty\s*<')),
    ('is null / is not null (IDE0041)', re.compile(r'[!=]=\s*null\b')),
    ('file-scoped namespace (IDE0161)', re.compile(r'(?m)^namespace\s+[\w.]+\s*\r?\n\{')),
    ('field keyword / primary ctor (IDE0032)',
     re.compile(r'(?m)^\s*(?:private|protected)\s+(?:readonly\s+)?[\w<>,.\[\]?]+\s+_\w+\s*;')),
    ('target-typed new (IDE0090)',
     re.compile(r'\b([A-Z][\w<>,.\[\]?]*)\s+\w+\s*=\s*new\s+\1\s*[(<]')),
    ('switch expression over else-if (IDE0066)', re.compile(r'(?m)^\s*else\s+if\b')),
    ('expression body (IDE0022, CI-breaking here)',
     re.compile(r'(?m)^\s*(?:public|private|internal|protected)[^\n{;]*\)\s*\r?\n\s*\{\s*\r?\n\s*return\b')),
    ('explicit IFormatProvider (CA1305)', re.compile(r'\.ToString\(\s*\)|\bstring\.Format\s*\(')),
    ('interpolation as a value converter', re.compile(r'\$"\{\s*[\w.]+\s*\}"')),
)

SLOW = (
    ('sync over async (.Result/.Wait)',
     re.compile(r'\.Result\b|\.Wait\(\)|GetAwaiter\(\)\.GetResult\(\)')),
    ('sync file I/O on the request path',
     re.compile(r'\bFile\.(?:ReadAll|WriteAll|AppendAll|ReadLines|Open)\w*(?<!Async)\s*\('
                r'|\bXDocument\.Load\s*\(|new\s+StreamReader\s*\(')),
    ('materializing LINQ (.ToList/.ToArray)', re.compile(r'\.To(?:List|Array)\(\)')),
    ('Substring/Split where a span slices', re.compile(r'\.Substring\s*\(|\.Split\s*\(')),
    ('ToLower/ToUpper to compare (CA1862)', re.compile(r'\.To(?:Lower|Upper)(?:Invariant)?\(\)')),
    ('string += in a loop', re.compile(r'(?m)^\s*\w+\s*\+=\s*[$"]')),
    ('interpreted Regex (SYSLIB1045)',
     re.compile(r'new\s+Regex\s*\(|\bRegex\.(?:Match|Matches|Replace|IsMatch)\s*\(')),
    ('LINQ chain per element',
     re.compile(r'\.Where\([^\n)]{0,80}\)\s*\.\s*(?:Select|First|FirstOrDefault|Any|Count)\s*\(')),
)

TRAPS = (('compile-gate rollback', 'CompileRegression'),
         ('hand-written documentation id', 'SymbolNotFound'),
         ('anchor matched nothing', 'matched 0 times'),
         ('anchor not unique', 'is not unique'),
         ('more than one member', 'not exactly one member'),
         ('workspace ambiguous', 'AmbiguousWorkspace'),
         ('symbol ambiguous', 'AmbiguousSymbol'),
         ('server not built', 'build TerseSharp.Server first'),
         ('format gate red', 'VERIFY_FAILED'),
         ('edit landed nothing', '0 files changed'))

CUES = (('correction',
         re.compile(r'\b(?:no,|nope|wrong|incorrect|not what i|revert|undo|you broke|regress)', re.I)),
        ('gate reminder',
         re.compile(r'\b(?:hard gate|use terse|terse-sharp|you (?:used|ran) (?:grep|read|bash|glob)'
                    r'|built-?in|forbidden)', re.I)),
        ('redo', re.compile(r'\b(?:try again|re-?run|retry|still (?:red|failing|broken))', re.I)),
        ('re-scope', re.compile(r"\b(?:don'?t|do not|stop|only|instead)\b", re.I)),
        ('unblock', re.compile(r'\b(?:continue|proceed|keep going|go ahead)\b', re.I)))

HARNESS_TURNS = ('Base directory for this skill:', 'This session is being continued')


def short(name):
    return name.split('__')[-1] if name.startswith('mcp__') else name


def lists_one(call):
    """False for a call that names no item, so no list could have carried it: a bare gate or workspace_status."""
    return call[0] not in ONE_ITEM or bool(call[1].get(ONE_ITEM[call[0]]))


def scope(call):
    return lists_one(call), *(json.dumps(call[1].get(key), sort_keys=True) for key in SAME_SCOPE.get(call[0], ()))


def one_file_ranges(run):
    """A run of line-ranged reads of ONE file: one ranges= call answers all of it."""
    files = {arguments.get('path') for _, arguments, _ in run}
    return run[0][0] in RANGE_BATCH and len(files) == 1 and None not in files and all(
        any(arguments.get(field) for field in LINE_RANGE)
        and not any(arguments.get(field) for field in RANGED if field not in LINE_RANGE) for _, arguments, _ in run)


@functools.lru_cache(maxsize=None)
def holds_solution(folder):
    try:
        return any(DOTNET_ROOT.search(name) for name in os.listdir(folder))
    except OSError:
        return False


@functools.lru_cache(maxsize=None)
def tree_of(folder):
    """'.NET tree' when a .sln, .slnx, .slnf or .csproj sits at or above the folder - the guard's own test."""
    if not os.path.isdir(folder):
        return 'dir gone'
    parent = os.path.dirname(folder)
    return '.NET tree' if holds_solution(folder) else 'other tree' if parent == folder else tree_of(parent)


def shell_kind(command, cwd):
    """A shell text call is placed by its literal leading cd target, else by the session working directory."""
    found = LEADING_CD.match(command)
    target = os.path.expanduser(next(group for group in found.groups() if group)) if found else cwd
    drive = re.match(r'/([A-Za-z])(?=/|$)', target or '')
    if drive and os.name == 'nt':
        target = f'{drive.group(1)}:{target[2:] or "/"}'
    if not target or not (cwd or os.path.isabs(target)):
        return 'shell text no dir'
    return f'shell text {tree_of(os.path.normpath(os.path.join(cwd or "", target)))}'


def pick(arguments, keys):
    for key in keys:
        value = arguments.get(key)
        if isinstance(value, str) and value:
            return value[:200]
    return ''


def flatten(content):
    if isinstance(content, str):
        return content
    if isinstance(content, list):
        return '\n'.join(b.get('text') or '' if isinstance(b, dict) and b.get('type') == 'text'
                         else '' if isinstance(b, dict) else str(b) for b in content)
    return json.dumps(content or '')


def leaf(target):
    text = target.split('(')[0].strip('`" ')
    if len(text) > 2 and text[1] == ':':
        text = text[2:]
    text = text.split('.')[-1]
    return text.split('`')[0].lower()


def stamp(record):
    raw = record.get('timestamp')
    if not isinstance(raw, str):
        return None
    try:
        return datetime.datetime.fromisoformat(raw.replace('Z', '+00:00')).timestamp()
    except ValueError:
        return None


def q(values, fraction):
    if not values:
        return 0.0
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(len(ordered) * fraction))]


def strings(node, out, cap=40):
    if len(out) >= cap:
        return
    if isinstance(node, dict):
        for value in node.values():
            strings(value, out, cap)
    elif isinstance(node, list):
        for value in node:
            strings(value, out, cap)
    elif isinstance(node, str) and len(node) >= 4:
        out.append(node[:200])


def harvest(node, out):
    if isinstance(node, dict):
        for key, value in node.items():
            if key in CODE_KEYS and isinstance(value, str):
                out.append(value)
            elif key in CODE_LISTS and isinstance(value, list):
                out.extend(item for item in value if isinstance(item, str))
            else:
                harvest(value, out)
    elif isinstance(node, list):
        for item in node:
            harvest(item, out)


def edit_entries(arguments):
    edits = arguments.get('edits')
    return [arguments] + [entry for entry in edits if isinstance(entry, dict)] if isinstance(edits, list) else [arguments]


def removed_texts(arguments):
    return [entry['oldText'] for entry in edit_entries(arguments) if isinstance(entry.get('oldText'), str)]


def replaced_everywhere(arguments):
    return any(entry.get('replaceAll') is True for entry in edit_entries(arguments))


roots, seen = [], set()
for candidate in ((options.root,) if options.root else
                  (os.path.expanduser('~/.claude/projects'),
                   os.path.join(os.environ.get('CLAUDE_CONFIG_DIR', ''), 'projects'))):
    if candidate and os.path.isdir(candidate):
        real = os.path.realpath(candidate).lower()
        if real not in seen:
            seen.add(real)
            roots.append(candidate)


def walk():
    files = set()
    for root in roots:
        for folder, _, names in os.walk(root):
            if os.path.basename(folder) == 'tool-results':
                yield folder, None, names
                continue
            for name in names:
                if not name.endswith('.jsonl'):
                    continue
                path = os.path.join(folder, name)
                key = os.path.realpath(path).lower()
                if key in files:
                    continue
                try:
                    if os.path.getmtime(path) >= CUTOFF:
                        files.add(key)
                        yield path, os.path.relpath(path, root).split(os.sep)[0], None
                except OSError:
                    pass


types = collections.Counter()
calls = collections.Counter(); errors = collections.Counter(); error_codes = collections.Counter()
result_chars = collections.Counter(); input_chars = collections.Counter()
steers = collections.Counter(); structured_trunc = collections.Counter()
durations = collections.defaultdict(list); dupes = collections.Counter(); wall = collections.Counter()
per_project = collections.defaultdict(collections.Counter)
bash_kind = collections.Counter()
attach = collections.Counter(); attach_n = collections.Counter()
attribution = collections.Counter(); attributed_tokens = collections.Counter()
denials = collections.Counter(); queue = collections.Counter(); stops = collections.Counter()
by_model = collections.defaultdict(collections.Counter)
trim = collections.Counter(); placebo = collections.Counter()
line_freq = collections.Counter(); line_projects = collections.defaultdict(set)
chains = collections.Counter(); same_target = collections.Counter(); refetch = collections.Counter()
runs = collections.Counter(); longest = collections.Counter(); parallel = collections.Counter()
unspent = collections.Counter(); unspent_gap = []; batch_missed = collections.Counter()
single_read = collections.Counter(); single_read_multi = collections.Counter()
tools_per_session = []
verify_ms = collections.Counter(); verify_n = collections.Counter(); scoped = collections.Counter()
repeat_gap = []; repeat_changed = 0; agent_ms = []; gaps = []; first_call = []
cycles_s = []; cycles_c = []; tail_s = []; tail_c = []; body_s = []; body_c = []; lead_s = []; lead_c = []
billed = set(); usage_records = 0
economy = Economy(short, READONLY | EDIT | VERIFY, EDIT, VERIFY)
legacy = collections.Counter(); slow = collections.Counter()
legacy_tools = collections.defaultdict(collections.Counter)
legacy_sessions = collections.defaultdict(set); slow_sessions = collections.defaultdict(set)
edit_calls = collections.Counter(); edit_rejects = collections.Counter()
wasted_input = collections.Counter(); traps = collections.Counter(); trap_input = collections.Counter()
rules = collections.Counter(); gate_red = collections.Counter(); after_edit = collections.Counter()
cues = collections.Counter(); before = collections.Counter(); rework = collections.Counter()
collateral = collections.Counter(); collateral_lines = collections.Counter()
bounded = collections.Counter(); excess = collections.Counter()
code_by_tool = collections.defaultdict(collections.Counter)
recovery = collections.Counter(); recovery_builtin = collections.Counter()
reshaped = collections.Counter(); shaped_ms = []
per_session = []; payloads = []; turns = []; compactions = []; api_errors = collections.Counter()
sessions = set(); slept = interrupted = think_chars = think_n = think_sealed = 0
sleep_bare = sleep_bare_s = 0; sleep_ms = 0.0; serial_ms = 0.0
ps_slept = ps_sleep_bare = ps_sleep_bare_s = 0; ps_sleep_ms = 0.0
persisted_n = persisted_bytes = spill_files = spill_bytes = 0
delegations = delegated_tokens = 0; delegated_ms = 0
mcp_structured = mcp_structured_chars = 0
records = with_message = cycles = 0
replayed_records = replayed_uses = repeated_uses = anonymous_uses = 0
counted_use = set()
emitted_lines = emitted_chars = edits_scanned = 0
prompts = interventions = expanded_prompts = 0
cache_read_total = cache_write_total = cache_churn = 0


def prune():
    if len(line_freq) > 300_000:
        for text, count in list(line_freq.items()):
            if count < 2:
                del line_freq[text]
                line_projects.pop(text, None)


def audit(text, project):
    local = collections.Counter()
    blank = trail = 0
    for raw in text.split('\n'):
        body = raw.rstrip()
        trail += len(raw) - len(body)
        if not body:
            blank += len(raw) + 1
            continue
        if INDENT.match(body):
            trim['indent (1 token/line)'] += 1
        trim['column padding (1 token/run)'] += len(PADRUN.findall(body))
        local[body] += 1
        if len(body) >= 12:
            line_freq[body] += 1
            group = line_projects[body]
            if len(group) < 6:
                group.add(project)
    placebo['blank lines'] += blank
    placebo['trailing whitespace'] += trail
    trim['repeated lines'] += sum((c - 1) * (len(s) + 1) // 4 for s, c in local.items() if c > 1)
    trim['absolute path text'] += sum(len(m) for m in ABSPATH.findall(text)) * 61 // 400
    for token in CONSTANT:
        trim['constant tags'] += text.count(token) * len(token) // 4
    prune()


for path, project, spilled in walk():
    if spilled is not None:
        for name in spilled:
            try:
                if os.path.getmtime(os.path.join(path, name)) >= CUTOFF:
                    spill_files += 1
                    spill_bytes += os.path.getsize(os.path.join(path, name))
            except OSError:
                pass
        continue
    sessions.add(path)
    economy.open(path)
    ledger, message_gap = {}, {}
    pending, seen_calls, order, events, marks = {}, collections.Counter(), [], [], []
    failed_calls, call_at, full_names = {}, {}, {}
    by_message = collections.Counter(); ms_by_message = collections.defaultdict(float); tool_wall = {}
    msg_order = []; msg_calls = {}; arg_order = []; result_text = {}; result_at = {}; session_tools = set()
    edited = collections.Counter(); last_tool = None
    user_turns = assistant_turns = session_edits = session_gates = session_steers = session_writes = 0
    last_result_at = None
    seq = prev_read = 0
    for line in open(path, encoding='utf-8', errors='replace'):
        try:
            record = json.loads(line)
        except ValueError:
            continue
        if not isinstance(record, dict):
            continue
        records += 1
        seq += 1
        kind = record.get('type', 'none')
        types[kind] += 1
        if kind in ('api-request', 'api-request-blob'):
            replayed_records += 1
            if kind == 'api-request':
                economy.request(record)
            body = record.get('message')
            if isinstance(body, dict) and isinstance(body.get('content'), list):
                replayed_uses += sum(1 for b in body['content'] if isinstance(b, dict) and b.get('type') == 'tool_use')
            continue
        at = stamp(record)
        economy.stamp(at)
        if record.get('interruptedMessageId'):
            interrupted += 1
        if record.get('toolDenialKind'):
            denials[record['toolDenialKind']] += 1
        for key in ('attributionSkill', 'attributionMcpServer', 'attributionAgent', 'attributionPlugin'):
            if record.get(key):
                attribution[(key, record[key])] += 1
        if kind == 'system':
            subtype = record.get('subtype', 'none')
            if subtype == 'turn_duration' and isinstance(record.get('durationMs'), (int, float)):
                turns.append(record['durationMs'])
            elif subtype == 'compact_boundary':
                economy.compacted()
                meta = record.get('compactMetadata') or {}
                compactions.append((meta.get('preTokens') or 0, meta.get('postTokens') or 0,
                                    meta.get('trigger'), meta.get('durationMs') or 0))
            elif subtype == 'api_error':
                api_errors[str((record.get('error') or {}).get('status'))] += 1
        elif kind == 'queue-operation':
            queue[record.get('operation', 'none')] += 1
        elif kind == 'attachment':
            body = record.get('attachment')
            body = body if isinstance(body, dict) else {}
            label = body.get('type', 'none')
            attach_n[label] += 1
            attach[label] += len(json.dumps(body))
            economy.attachment(body)
            if label in WATCHED:
                session_writes += 1
        meta = record.get('mcpMeta')
        if isinstance(meta, dict) and meta.get('structuredContent') is not None:
            mcp_structured += 1
            mcp_structured_chars += len(json.dumps(meta['structuredContent']))
        outcome = record.get('toolUseResult')
        if isinstance(outcome, dict):
            if outcome.get('persistedOutputPath'):
                persisted_n += 1
                persisted_bytes += outcome.get('persistedOutputSize') or 0
            if outcome.get('truncated') or (outcome.get('file') or {}).get('truncatedByTokenCap'):
                structured_trunc['harness'] += 1
            if outcome.get('toolStats'):
                delegations += 1
                delegated_tokens += outcome.get('totalTokens') or 0
                delegated_ms += outcome.get('totalDurationMs') or 0
        message = record.get('message')
        if not isinstance(message, dict):
            continue
        with_message += 1
        model = message.get('model') or 'unknown'
        if message.get('stop_reason'):
            stops[message['stop_reason']] += 1
        stats = message.get('usage')
        if isinstance(stats, dict):
            usage_records += 1
            bill = message.get('id') or f'{path}:{seq}'
            if bill not in ledger:
                economy.message(bill)
                economy.billed(stats.get('cache_creation_input_tokens') or 0)
            if bill not in ledger or (stats.get('output_tokens') or 0) >= (ledger[bill][0].get('output_tokens') or 0):
                ledger[bill] = (stats, model, seq, record)
        blocks = message.get('content')
        if isinstance(blocks, str):
            blocks = [{'type': 'text', 'text': blocks}]
        if not isinstance(blocks, list):
            continue
        if record.get('type') == 'assistant':
            assistant_turns += 1
        spoken = ''.join(b.get('text') or '' for b in blocks
                         if isinstance(b, dict) and b.get('type') == 'text')
        if record.get('type') == 'assistant':
            economy.said(spoken)
        if record.get('type') == 'user' and at:
            is_result = any(isinstance(b, dict) and b.get('type') == 'tool_result' for b in blocks)
            if spoken.strip() and not is_result:
                marks.append(at)
                last_result_at = at
                if not record.get('isMeta') and assistant_turns:
                    user_turns += 1
                    prompts += 1
                    steered = False
                    expanded = ('<command-name>' in spoken or '<command-message>' in spoken
                                or spoken.lstrip().startswith(HARNESS_TURNS)
                                or '<task-notification>' in spoken
                                or '<agent-message' in spoken)
                    expanded_prompts += expanded
                    if ('<task-notification>' not in spoken and '<agent-message' not in spoken
                            and not spoken.lstrip().startswith(HARNESS_TURNS)):
                        economy.prompt()
                    for label, pattern in CUES:
                        if not expanded and pattern.search(spoken):
                            cues[label] += 1
                            steered = True
                    if steered:
                        interventions += 1
                        session_steers += 1
                        before[last_tool or 'none'] += 1
        mid = message.get('id')
        fanout = sum(1 for b in blocks if isinstance(b, dict) and b.get('type') == 'tool_use'
                     and b.get('id') not in counted_use)
        if fanout:
            by_message[mid] += fanout
            if mid not in msg_calls:
                msg_calls[mid] = [at, [], len(marks)]
                msg_order.append(mid)
        for block in blocks:
            if not isinstance(block, dict):
                continue
            shape = block.get('type')
            if shape == 'thinking':
                think_n += 1
                body = block.get('thinking') or ''
                think_chars += len(body)
                if not body:
                    think_sealed += 1
            elif shape == 'tool_use':
                use_id = block.get('id')
                if use_id is not None and use_id in counted_use:
                    repeated_uses += 1
                    continue
                if use_id is None:
                    anonymous_uses += 1
                else:
                    counted_use.add(use_id)
                tool = short(block.get('name') or 'none')
                arguments = block.get('input')
                arguments = arguments if isinstance(arguments, dict) else {}
                last_tool = tool
                calls[tool] += 1
                session_tools.add(tool)
                per_project[project][tool] += 1
                pending[block.get('id')] = (tool, at, mid, arguments)
                encoded = json.dumps(arguments, sort_keys=True)
                input_chars[tool] += len(encoded)
                seen_calls[(tool, encoded[:4000], -1 if tool in WRITES else session_writes)] += 1
                if tool in WRITES:
                    session_writes += 1
                order.append((tool, pick(arguments, TARGET_KEYS)))
                arg_order.append((tool, arguments, block.get('id')))
                call_at[block.get('id')] = at
                if mid in msg_calls:
                    msg_calls[mid][1].append((tool, arguments, block.get('id'),
                                              (block.get('name') or '').startswith('mcp__terse')))
                waited = (at - last_result_at) * 1000 if last_result_at and at and at >= last_result_at else None
                if waited is not None:
                    message_gap[mid] = max(waited, message_gap.get(mid, 0))
                full_names[block.get('id')] = block.get('name') or 'none'
                economy.use(block.get('name') or 'none', arguments, mid, waited)
                if tool == 'Bash':
                    command = arguments.get('command', '') or ''
                    found = SLEEP.findall(command)
                    if found:
                        total = sum(int(v) for v in found)
                        slept += total
                        if not WAITLOOP.search(command):
                            sleep_bare += 1
                            sleep_bare_s += total
                        bash_kind['sleep/wait'] += 1
                    elif SHELL_GIT.search(command):
                        bash_kind['git status/diff'] += 1
                    elif SHELL_DOTNET.search(command):
                        bash_kind['dotnet build/test/format'] += 1
                    elif SHELL_TEXT.search(command):
                        bash_kind[shell_kind(command, record.get('cwd'))] += 1
                    else:
                        bash_kind['other'] += 1
                elif tool == 'PowerShell':
                    command = arguments.get('command', '') or ''
                    found = PS_SLEEP.findall(command)
                    if found:
                        total = round(sum(float(value) / (1000 if unit.lower() in ('milliseconds', 'ms') else 1)
                                          for unit, value in found))
                        ps_slept += total
                        if not WAITLOOP.search(command):
                            ps_sleep_bare += 1
                            ps_sleep_bare_s += total
                if tool in EDIT:
                    session_edits += 1
                    spot = pick(arguments, PATH_KEYS)
                    if spot:
                        edited[spot] += 1
                    chunks = []
                    harvest(arguments, chunks)
                    emitted = '\n'.join(chunks)
                    if emitted and (CSHARP.search(emitted) or spot.endswith('.cs')):
                        edits_scanned += 1
                        emitted_lines += emitted.count('\n') + 1
                        emitted_chars += len(emitted)
                        for label, pattern in LEGACY:
                            hits = len(pattern.findall(emitted))
                            if hits:
                                legacy[label] += hits
                                legacy_tools[label][tool] += hits
                                legacy_sessions[label].add(path)
                        for label, pattern in SLOW:
                            hits = len(pattern.findall(emitted))
                            if hits:
                                slow[label] += hits
                                slow_sessions[label].add(path)
                        gap = len(AWAITED.findall(emitted)) - len(CONFIGURED.findall(emitted))
                        if gap > 0:
                            slow['await without ConfigureAwait(false)'] += gap
                            slow_sessions['await without ConfigureAwait(false)'].add(path)
                if tool in VERIFY:
                    session_gates += 1
            elif shape == 'tool_result':
                tool, started, mid_of, arguments = pending.pop(block.get('tool_use_id'),
                                                               (None, None, None, {}))
                text = flatten(block.get('content'))
                if at:
                    last_result_at = at
                if not tool:
                    continue
                result_chars[tool] += len(text)
                payloads.append((len(text), tool, project))
                audit(text, project)
                result_text[block.get('tool_use_id')] = text[:20000]
                economy.result(full_names.get(block.get('tool_use_id'), tool), arguments, text,
                               bool(block.get('is_error')) or text.lstrip().startswith('ERROR '))
                result_at[block.get('tool_use_id')] = at
                bad = bool(block.get('is_error')) or text.lstrip().startswith('ERROR ')
                if bad:
                    errors[tool] += 1
                    found = ERRCODE.search(text)
                    code = found.group(1) if found else classify(text)
                    error_codes[code] += 1
                    code_by_tool[code][tool] += 1
                    failed_calls[block.get('tool_use_id')] = code
                    for label, needle in TRAPS:
                        if needle in text:
                            traps[label] += 1
                            trap_input[label] += len(json.dumps(arguments, sort_keys=True))
                if 'narrow with' in text or '(truncated=true' in text:
                    steers[tool] += 1
                    structured_trunc['tool steer'] += 1
                if tool in EDIT:
                    edit_calls[tool] += 1
                    if bad or NOOP.search(text):
                        edit_rejects[tool] += 1
                        wasted_input[tool] += len(json.dumps(arguments, sort_keys=True))
                        if not bad:
                            for label, needle in TRAPS:
                                if needle in text:
                                    traps[label] += 1
                                    trap_input[label] += len(json.dumps(arguments, sort_keys=True))
                    elif CHANGED.search(text) and (tool in INSERTS or tool in REPLACERS) and not arguments.get('retryWith') and not replaced_everywhere(arguments):
                        chunks = []
                        harvest(arguments, chunks)
                        asked = sum(chunk.count('\n') + 1 for chunk in chunks)
                        asked_helpers = arguments.get('add') or []
                        asked_usings = arguments.get('usings') or []
                        asked_helpers = [asked_helpers] if isinstance(asked_helpers, str) else asked_helpers
                        asked_usings = [asked_usings] if isinstance(asked_usings, str) else asked_usings
                        asked += sum(str(helper).count('\n') + 2 for helper in asked_helpers)
                        asked += len(asked_usings) + 1 if asked_usings else 0
                        asked += sum(old.count('\n') + 1 for old in removed_texts(arguments))
                        if asked:
                            files = len(CHANGED.findall(text))
                            reported = sum(int(value) for value in CHANGED.findall(text))
                            separators = len(arguments['declarations']) if isinstance(arguments.get('declarations'), list) else 0
                            allowed = asked + separators + files if tool in INSERTS else asked * 2 + 2 * files
                            bounded[tool] += 1
                            excess[min(max(reported - allowed, -1), 9)] += 1
                            if reported > allowed:
                                collateral[tool] += 1
                                collateral_lines[tool] += reported - allowed
                if tool in VERIFY:
                    for rule in RULE.findall(text):
                        rules[rule] += 1
                    if GATE_RED.search(text):
                        gate_red[tool] += 1
                        if session_edits:
                            after_edit[tool] += 1
                if not started or not at or at < started:
                    continue
                ms = (at - started) * 1000
                events.append((started, tool, tool in MUTATE, ms,
                               json.dumps(arguments, sort_keys=True) if tool in VERIFY else ''))
                if tool in HUMAN:
                    continue
                durations[tool].append(ms)
                tool_wall[(mid_of, tool)] = max(tool_wall.get((mid_of, tool), 0.0), ms)
                ms_by_message[mid_of] += ms
                if tool in VERIFY:
                    verify_ms[tool] += ms
                    verify_n[tool] += 1
                    scoped[(tool, 'scoped' if any(arguments.get(k) for k in NARROW) else 'whole')] += 1
                if tool == 'Agent':
                    agent_ms.append(ms)
                if tool == 'Bash' and SLEEP.search(arguments.get('command', '') or ''):
                    sleep_ms += ms
                if tool == 'PowerShell' and PS_SLEEP.search(arguments.get('command', '') or ''):
                    ps_sleep_ms += ms
    for bill, (stats, model, position, record) in ledger.items():
        if bill in billed:
            continue
        billed.add(bill)
        economy.output(bill, stats.get('output_tokens') or 0)
        for key in ('input_tokens', 'output_tokens', 'cache_read_input_tokens'):
            by_model[model][key] += stats.get(key) or 0
        cached = stats.get('cache_read_input_tokens') or 0
        cache_read_total += cached
        written = 0
        split = stats.get('cache_creation')
        if isinstance(split, dict):
            for key, value in split.items():
                if isinstance(value, (int, float)):
                    by_model[model][key] += value
                    written += value
        else:
            written = stats.get('cache_creation_input_tokens') or 0
            by_model[model]['cache_creation_input_tokens'] += written
        cache_write_total += written
        if written and position > 6 and cached < prev_read:
            cache_churn += written
        prev_read = cached
        for key in ('attributionSkill', 'attributionMcpServer', 'attributionAgent'):
            if record.get(key):
                attributed_tokens[(key, record[key])] += stats.get('output_tokens') or 0
    tools_per_session.append(len(session_tools))
    for count in by_message.values():
        parallel[min(count, 8)] += 1
    for message_id, spent in ms_by_message.items():
        if by_message.get(message_id, 0) == 1:
            serial_ms += spent
    for (tool, _, _), count in seen_calls.items():
        if count > 1:
            dupes[tool] += count - 1
    for (_, tool), ms in tool_wall.items():
        wall[tool] += ms
    steps, produced = [], ''
    for message_id in msg_order:
        _, uses, turn_of = msg_calls[message_id]
        wanted = []
        strings([{k: v for k, v in use[1].items() if k != 'workspace'} for use in uses], wanted)
        steps.append(([step_name(use[0], use[1]) for use in uses], turn_of, bool(produced) and any(value in produced for value in wanted)))
        produced = '\n'.join(result_text.get(use[2], '') for use in uses)
    economy.sequence(steps)
    for i in range(len(msg_order) - 1):
        first, second = msg_calls[msg_order[i]], msg_calls[msg_order[i + 1]]
        if len(first[1]) != 1 or len(second[1]) != 1 or first[2] != second[2]:
            continue
        produced = result_text.get(first[1][0][2], '')
        wanted = []
        strings(second[1][0][1], wanted)
        leading, trailing = first[1][0][0], second[1][0][0]
        if leading in WRITES or trailing in VERIFY or (leading in VERIFY and trailing in WRITES):
            continue
        if not wanted or not produced or any(value in produced for value in wanted):
            continue
        unspent[(leading, trailing)] += 1
        done = result_at.get(first[1][0][2])
        if done and second[0] and second[0] >= done:
            unspent_gap.append((second[0] - done) * 1000)
    for i, message_id in enumerate(msg_order):
        at_of, uses, turn_of = msg_calls[message_id]
        if len(uses) != 1 or not uses[0][3] or uses[0][0] not in READONLY or not at_of:
            continue
        year, week, _ = datetime.datetime.fromtimestamp(at_of, datetime.timezone.utc).isocalendar()
        bucket = f'{year}-W{week:02d}'
        single_read[bucket] += 1
        if i + 1 < len(msg_order):
            nxt = msg_calls[msg_order[i + 1]]
            single_read_multi[bucket] += nxt[2] == turn_of and len(nxt[1]) >= 2
    for i in range(len(order) - 1):
        pair = (order[i][0], order[i + 1][0])
        if pair[0] != pair[1]:
            chains[pair] += 1
            if order[i][1] and order[i][1] == order[i + 1][1]:
                same_target[pair] += 1
    i = 0
    while i < len(order):
        j = i
        while j + 1 < len(order) and order[j + 1][0] == order[i][0]:
            j += 1
        span = j - i + 1
        if span >= 3:
            runs[order[i][0]] += span
            longest[order[i][0]] = max(longest[order[i][0]], span)
        i = j + 1
    i = 0
    while i < len(arg_order):
        j = i
        while j + 1 < len(arg_order) and arg_order[j + 1][0] == arg_order[i][0] \
                and scope(arg_order[j + 1]) == scope(arg_order[i]):
            j += 1
        keys = BATCH.get(arg_order[i][0], ())
        if keys and j > i and lists_one(arg_order[i]) and not any(arg_order[k][1].get(key) for k in range(i, j + 1) for key in keys) \
                and (not any(arg_order[k][1].get(field) for k in range(i, j + 1) for field in RANGED)
                     or one_file_ranges(arg_order[i:j + 1])):
            batch_missed[arg_order[i][0]] += j - i + 1
        i = j + 1
    for i in range(len(arg_order) - 1):
        code = failed_calls.get(arg_order[i][2])
        if not code:
            continue
        tool, arguments, call_id = arg_order[i]
        nxt_tool, nxt_args, nxt_id = arg_order[i + 1]
        recovery[(tool, code, nxt_tool)] += 1
        if nxt_tool in BUILTIN:
            recovery_builtin[tool] += 1
        was, now = pick(arguments, SHAPE_KEYS), pick(nxt_args, SHAPE_KEYS)
        if was and now and was != now and leaf(was) == leaf(now):
            reshaped[(tool, code, nxt_tool)] += 1
            if call_at.get(call_id) and call_at.get(nxt_id):
                shaped_ms.append((call_at[nxt_id] - call_at[call_id]) * 1000)
    touched = collections.defaultdict(set)
    for tool, spot in order:
        if spot:
            touched[spot].add(tool)
    for group in touched.values():
        if 2 <= len(group) <= 4:
            refetch[tuple(sorted(group))] += 1
    events.sort()
    last = {}
    for when, tool, _, _, spelled in events:
        if tool in WRITES:
            last.clear()
        elif tool in VERIFY:
            if tool in last and last[tool][1] == spelled:
                repeat_gap.append(when - last[tool][0])
            elif tool in last:
                repeat_changed += 1
            last[tool] = (when, spelled)
    for index, start in enumerate(marks):
        end = marks[index + 1] if index + 1 < len(marks) else (events[-1][0] if events else start)
        span = [e for e in events if start <= e[0] <= end]
        if len(span) < 4:
            continue
        cycles += 1
        first_call.append((span[0][0] - start) * 1000)
        cycles_s.append((span[-1][0] + span[-1][3] / 1000) - span[0][0])
        cycles_c.append(len(span))
        opening = next((k for k, event in enumerate(span) if event[2]), None)
        if opening:
            lead_c.append(opening)
            lead_s.append(span[opening][0] - start)
        cut = None
        for k in range(len(span) - 1, -1, -1):
            if span[k][2]:
                cut = k
                break
        if cut is None:
            continue
        tail, body = span[cut + 1:], span[:cut + 1]
        if tail:
            tail_s.append((tail[-1][0] + tail[-1][3] / 1000) - tail[0][0]); tail_c.append(len(tail))
        if body:
            body_s.append((body[-1][0] + body[-1][3] / 1000) - body[0][0]); body_c.append(len(body))
    for count in edited.values():
        if count > 1:
            rework[min(count, 6)] += 1
    gaps.extend(message_gap.values())
    economy.close()
    per_session.append((session_steers, user_turns, assistant_turns,
                        session_edits, session_gates, str(project)))

if not sessions:
    newest = max((os.path.getmtime(os.path.join(folder, name)) for root in roots
                  for folder, _, names in os.walk(root) for name in names if name.endswith('.jsonl')), default=0)
    print(f'no transcripts in the window of {WEEKS} week(s); roots searched={len(roots)}; newest outside it: '
          + (datetime.datetime.fromtimestamp(newest).isoformat(timespec='minutes') if newest else 'none'))
    sys.exit(0)

payloads.sort(reverse=True)
total_calls = sum(calls.values())
assert total_calls == len(counted_use) + anonymous_uses, (
    f'a tool_use id was counted twice: calls={total_calls} ids={len(counted_use)} anonymous={anonymous_uses}')
total_chars = sum(result_chars.values())
builtin = sum(c for t, c in calls.items() if t in BUILTIN)
tool_ms = sum(sum(v) for v in durations.values())
wall_ms = sum(wall.values())
turn_ms = sum(turns); gap_ms = sum(gaps); gp50 = q(gaps, .5)
msgs = sum(parallel.values())
multi = sum(v for k, v in parallel.items() if k > 1)


def show(label, value):
    print(f'{label:<32}{value}')


print(f'== SECTION A  PAYLOAD  window {WEEKS} week(s)  transcripts={len(sessions)}  roots={len(roots)}')
show('records', f'{records:,} ({with_message:,} carry a message, '
                f'{(records - with_message) * 100 // max(records, 1)}% do not)')
show('replayed (skipped)', f'{replayed_records:,} api-request records carrying {replayed_uses:,} tool_use blocks, '
                           f'{repeated_uses:,} repeated tool_use ids dropped')
show('record types', dict(types.most_common(8)))
show('tool calls', f'{total_calls:,}  builtin={builtin * 100 // max(total_calls, 1)}%')
show('tool-result chars', f'{total_chars:,} (~{total_chars // 4:,} tok)')
show('tool-input chars', f'{sum(input_chars.values()):,}')
show('spilled tool results', f'{persisted_n} records / {persisted_bytes:,} B  '
                            f'(sidecar dir: {spill_files} files / {spill_bytes:,} B)')
show('attachment records', f'{sum(attach_n.values()):,} / {sum(attach.values()):,} B LOGGED, not all sent; '
                           f'what was sent is the fixed-prefix ledger in section D')
show('thinking', f'{think_n:,} blocks, {think_sealed:,} sealed; {think_chars:,} chars readable '
                 f'- the cost is already inside output_tokens')
show('usage', f'{usage_records:,} records billed once per message = {len(billed):,} messages')
show('mcp structuredContent', f'{mcp_structured:,} records / {mcp_structured_chars:,} chars')
show('cache', f'read={cache_read_total:,} write={cache_write_total:,} '
              f'hit={cache_read_total * 100 // max(cache_read_total + cache_write_total, 1)}%  '
              f'mid-session re-prime={cache_churn:,} tok')
show('distinct tools per session', f'p50={q(tools_per_session, .5):.0f} p90={q(tools_per_session, .9):.0f} '
                                   f'max={max(tools_per_session or [0])}')

print('\n== token ledger per model (base-input-equivalent: read 0.1x, 5m write 1.25x, 1h write 2.0x)')
for model, counter in sorted(by_model.items(), key=lambda kv: -sum(kv[1].values())):
    bie = (counter['input_tokens']
           + counter['cache_read_input_tokens'] * 0.1
           + counter['ephemeral_5m_input_tokens'] * 1.25
           + counter['ephemeral_1h_input_tokens'] * 2.0
           + counter['cache_creation_input_tokens'] * 1.25)
    print(f'  {model:<30}in={counter["input_tokens"]:>12,}  read={counter["cache_read_input_tokens"]:>14,}  '
          f'1h={counter["ephemeral_1h_input_tokens"]:>12,}  5m={counter["ephemeral_5m_input_tokens"]:>11,}  '
          f'out={counter["output_tokens"]:>11,}  BIE={bie:>15,.0f}')

print('\n== tools: payload, latency, failure rate')
for tool, chars in result_chars.most_common(25):
    spent = durations[tool]
    n = max(calls[tool], 1)
    print(f'  {tool:<40}{calls[tool]:>5}x  {chars:>10,} ch  {chars // n:>7,} ch/call  '
          f'in={input_chars[tool] // n:>5} ch/call  p50={q(spent, .5):>7.0f}ms  '
          f'p90={q(spent, .9):>8.0f}ms  p99={q(spent, .99):>9.0f}ms  '
          f'tot={wall[tool] / 60000:>6.1f}m  err={errors[tool] * 100 / n:>5.1f}%  '
          f'steer={steers[tool]}  dup={dupes[tool]}')

print('\n== trim ledger: tokens that carried no information (estimates, see M3 for the tokenizer)')
for label, tokens in trim.most_common():
    print(f'  {label:<34}~{tokens:>9,} tok  {tokens * 100 / max(total_chars // 4, 1):>5.2f}% of output')
print('  -- measured placebo, DO NOT log as a saving (<=0.1% of tokens on real payloads) --')
for label, chars in placebo.most_common():
    print(f'  {label:<34} {chars:>9,} chars, ~0 tokens')

print('\n== boilerplate lines (>=5 uses, >=3 projects, no path text)')
shown = 0
for text, count in line_freq.most_common(400):
    if count >= 5 and len(line_projects[text]) >= 3 and not ABSPATH.search(text):
        print(f'  {count:>6}x  ~{len(text) * count // 4:>8,} tok  {text[:60]!r}')
        shown += 1
        if shown == 20:
            break

print('\n== attribution: who spent it')
for (key, name), count in attribution.most_common(15):
    print(f'  {key[11:]:<14}{name[:34]:<36}{count:>7} records  '
          f'~{attributed_tokens[(key, name)]:>9,} output tok')
print(f'  delegations={delegations}  self-reported tokens={delegated_tokens:,}  '
      f'wall={delegated_ms / 3.6e6:.1f} h')

print('\n== friction')
show('error codes', dict(error_codes.most_common(10)))
show('api errors', dict(api_errors.most_common(6)))
show('permission denials', dict(denials))
show('queue enqueue/remove', f'{queue.get("enqueue", 0)}/{queue.get("remove", 0)}')
show('interruptions', interrupted)
show('truncated (max_tokens)', stops.get('max_tokens', 0))
show('truncation signals', dict(structured_trunc))
show('bash breakdown', dict(bash_kind.most_common()))
if compactions:
    show('compactions', f'{len(compactions)}  before p50={q([c[0] for c in compactions], .5):,} tok  '
                        f'after p50={q([c[1] for c in compactions], .5):,} tok  '
                        f'total {sum(c[3] for c in compactions) / 60000:.0f} min')

print('\n== 15 largest single tool results')
for size, tool, project in payloads[:15]:
    print(f'  {size:>9,} ch  {tool:<34}{project}')

print('\n== per project')
for project, counter in sorted(per_project.items(), key=lambda kv: -sum(kv[1].values())):
    top = ', '.join(f'{t}x{c}' for t, c in counter.most_common(6))
    print(f'  {sum(counter.values()):>6}  {str(project)[:44]:<46}{top}')

print(f'\n== SECTION B  SPEED  cycles={cycles}')
show('turn wall time', f'{turn_ms / 3.6e6:.1f} h over {len(turns):,} turns  p50={q(turns, .5) / 1000:.0f}s')
show('tool wall time', f'{tool_ms / 3.6e6:.1f} h  serial={serial_ms * 100 / max(tool_ms, 1):.0f}%')
show('model gap (result->next call)', f'{gap_ms / 3.6e6:.1f} h  p50={gp50:.0f}ms '
                                      f'p90={q(gaps, .9):.0f}ms  n={len(gaps):,}')
show('ROUND-TRIP COST', f'{gp50:.0f}ms of model gap before any tool runs')
show('gap share of active time', f'{gap_ms * 100 / max(gap_ms + tool_ms, 1):.0f}% '
                                 f'(PASTE breakeven for speculative execution is >5%)')
show('time to first call in cycle', f'p50={q(first_call, .5) / 1000:.1f}s p90={q(first_call, .9) / 1000:.1f}s')
show('PARALLELISM calls/message', f'{sum(k * v for k, v in parallel.items()) / max(msgs, 1):.3f}  '
                                  f'multi={multi:,} of {msgs:,} = {multi * 100 / max(msgs, 1):.1f}%  '
                                  f'round trips already deleted={sum((k - 1) * v for k, v in parallel.items() if k > 1):,}')
show('  histogram', '  '.join(f'{n}:{c}' for n, c in sorted(parallel.items())))
show('REDUNDANT call share', f'{sum(dupes.values()) * 100 / max(total_calls, 1):.1f}% '
                             f'({sum(dupes.values()):,} of {total_calls:,}; MCP-Bench top mark is <10%)')
show('TASK CYCLE wall', f'p50={q(cycles_s, .5) / 60:.1f} min  p90={q(cycles_s, .9) / 60:.1f} min  '
                        f'mean={sum(cycles_s) / max(len(cycles_s), 1) / 60:.1f} min')
show('TASK CYCLE calls', f'p50={q(cycles_c, .5):.0f}  p90={q(cycles_c, .9):.0f}  '
                         f'mean={sum(cycles_c) / max(len(cycles_c), 1):.1f}')
show('  LEAD (prompt to first edit)', f'{sum(lead_s) / 3600:.1f} h  calls p50={q(lead_c, .5):.0f} '
                                    f'p90={q(lead_c, .9):.0f}  wall p50={q(lead_s, .5) / 60:.1f} min')
show('  body (to last edit)', f'{sum(body_s) / 3600:.1f} h  calls mean={sum(body_c) / max(len(body_c), 1):.1f}')
show('  TAIL (after last edit)', f'{sum(tail_s) / 3600:.1f} h = '
                                 f'{sum(tail_s) * 100 / max(sum(tail_s) + sum(body_s), 1):.0f}%  '
                                 f'calls mean={sum(tail_c) / max(len(tail_c), 1):.1f}')

print('\n== UNSPENT PARALLELISM: adjacent single-call messages, second call provably independent')
print(f'  {sum(unspent.values()):,} pairs  ~{sum(unspent_gap) / 3.6e6:.2f} h of gap  '
      f'(HEURISTIC: a shared literal counts as a dependency, so this UNDER-reports)')
for (first, second), count in unspent.most_common(12):
    print(f'  {count:>6}x  {first} + {second}')

print('\n== UNUSED BATCH PARAMETER: consecutive calls of a tool that already takes a list')
for tool, count in batch_missed.most_common():
    keys = '|'.join(BATCH.get(tool, ('?',)))
    print(f'  {tool:<34}{count:>6} calls  {keys}=  unused  ~{count * gp50 / 3.6e6:>5.2f} h of gap')

print('\n== SINGLE-READ next message multi-call, per ISO week (M4.2; next tool message, same turn)')
for bucket in sorted(single_read):
    n = single_read[bucket]
    print(f'  {bucket}  single-read next message multi-call {single_read_multi[bucket] * 100 / n:.1f}%  '
          f'n={n:,}  baseline 26.2%')

print('\n== tools ranked by TOTAL WALL TIME (the speed lever, not the token lever)')
for tool in sorted(wall, key=lambda name: -wall[name])[:25]:
    spent = durations[tool]
    n = max(calls[tool], 1)
    print(f'  {tool:<34}{calls[tool]:>6}x  tot={wall[tool] / 3.6e6:>6.2f}h  sum={sum(spent) / 3.6e6:>6.2f}h  '
          f'{wall[tool] * 100 / max(wall_ms, 1):>5.1f}%  p50={q(spent, .5):>7.0f}  '
          f'p90={q(spent, .9):>8.0f}  p99={q(spent, .99):>9.0f}  '
          f'err={errors[tool] * 100 / n:>4.1f}%  dup={dupes[tool]}')

print('\n== verification: the gate tax')
verify_total = sum(verify_ms.values())
for tool, ms in verify_ms.most_common():
    print(f'  {tool:<18}{verify_n[tool]:>6}x  {ms / 3.6e6:>6.2f}h  {ms * 100 / max(verify_total, 1):>5.1f}%  '
          f'mean={ms / max(verify_n[tool], 1) / 1000:>7.1f}s')
print(f'  TOTAL {sum(verify_n.values())}x {verify_total / 3.6e6:.2f}h = '
      f'{verify_total * 100 / max(tool_ms, 1):.0f}% of tool time, '
      f'{sum(verify_n.values()) / max(cycles, 1):.1f} verification calls per task cycle')
print(f'  scoped vs whole: {dict(sorted(scoped.items()))}')
print(f'  verification re-run with no write or Bash between: same arguments n={len(repeat_gap):,}  '
      f'median gap={q(repeat_gap, .5) / 60:.1f} min  under 5 min apart={sum(1 for g in repeat_gap if g < 300):,}  '
      f'different arguments n={repeat_changed:,}')

print('\n== duplicate calls (identical args, one session) = pure wasted round trips')
dup_calls = sum(dupes.values())
dup_ms = sum(dupes[t] * q(durations[t], .5) for t in dupes)
print(f'  {dup_calls:,} calls  {dup_ms / 3.6e6:.2f}h of tool time + {dup_calls * gp50 / 3.6e6:.2f}h of model gap')
for tool, count in dupes.most_common(10):
    print(f'  {tool:<34}{count:>6} dup  p50={q(durations[tool], .5):>7.0f}ms  '
          f'~{count * (q(durations[tool], .5) + gp50) / 3.6e6:>5.2f}h')

print('\n== blind waits and delegation')
print(f'  sleep-bearing Bash declared {slept:,}s = {slept / 3600:.1f}h, actual wall {sleep_ms / 3.6e6:.1f}h')
print(f'  BARE sleeps (no while/until/for guard): {sleep_bare} calls, {sleep_bare_s:,}s = {sleep_bare_s / 3600:.1f}h')
print(f'  PowerShell Start-Sleep declared {ps_slept:,}s = {ps_slept / 3600:.1f}h, actual wall '
      f'{ps_sleep_ms / 3.6e6:.1f}h; BARE {ps_sleep_bare} calls, {ps_sleep_bare_s:,}s')
if agent_ms:
    print(f'  Agent launch call (its run is in section E, subagent transcripts): {len(agent_ms)}x  {sum(agent_ms) / 3.6e6:.2f}h  '
          f'p90={q(agent_ms, .9) / 1000:.0f}s p99={q(agent_ms, .99) / 1000:.0f}s max={max(agent_ms) / 1000:.0f}s')

print('\n== chains: each fused pair deletes ONE round trip = one model gap + one tool call')
for (first, second), count in chains.most_common(24):
    if count < 8:
        break
    bridge = result_chars[first] // max(calls[first], 1)
    print(f'  {count:>6}x  {first} -> {second}  same-target={same_target[(first, second)] * 100 // max(count, 1)}%  '
          f'intermediate={bridge // 4:>7,} tok/call  '
          f'~{count * (gp50 + q(durations[first], .5)) / 3.6e6:>5.2f}h if fused')

print('\n== same-tool runs >=3 consecutive (batch or parallelise: each deletes a model gap)')
for tool, count in runs.most_common(12):
    framing = input_chars[tool] // max(calls[tool], 1)
    print(f'  {tool:<34}{count:>6} calls in runs  longest={longest[tool]:>3}  in={framing:>5} ch/call  '
          f'~{count * gp50 / 3.6e6:>5.2f}h of gap  ~{count * framing // 4:>8,} tok of repeated framing')

print('\n== one target touched by several tools in one session (re-fetch / fusion candidates)')
for group, count in refetch.most_common(12):
    print(f'  {count:>6}x  {" + ".join(group)}')

print(f'\n== SECTION C  EMITTED CODE AND INTERVENTIONS')
show('edit calls scanned', f'{sum(edit_calls.values()):,} ({edits_scanned:,} carried C#-shaped text)')
show('emitted C# volume', f'{emitted_lines:,} lines / {emitted_chars:,} chars')
show('POSITIVE CONTROL', f'lines>scanned={emitted_lines > edits_scanned} '
                         f'- False means the regexes are dead, NOT that the code is clean')
show('user turns after turn 1', f'{prompts:,} interventions={interventions:,} expanded-prompts={expanded_prompts:,} '
                                f'({interventions * 100 // max(prompts, 1)}% of prompts, '
                                f'{interventions / max(len(sessions), 1):.2f}/session)')
show('edits per user turn', f'{sum(edit_calls.values()) / max(prompts, 1):.2f}')

print('\n== legacy syntax the agent WROTE (per 1000 emitted lines, HEURISTIC until confirmed)')
for label, hits in legacy.most_common():
    rate = hits * 1000 / max(emitted_lines, 1)
    top = ', '.join(f'{t}x{c}' for t, c in legacy_tools[label].most_common(3))
    print(f'  {label:<46}{hits:>6} {rate:>7.2f}/kloc sessions={len(legacy_sessions[label]):>3} {top}')

print('\n== slow constructs the agent WROTE (same units, same caveat)')
for label, hits in slow.most_common():
    rate = hits * 1000 / max(emitted_lines, 1)
    print(f'  {label:<46}{hits:>6} {rate:>7.2f}/kloc sessions={len(slow_sessions[label]):>3}')

print('\n== edit rejection ledger (input re-paid on every retry)')
for tool, count in edit_calls.most_common():
    bad = edit_rejects[tool]
    print(f'  {tool:<44}{count:>5}x rejected={bad:>4} = {bad * 100 / max(count, 1):>5.1f}% '
          f'wasted-in={wasted_input[tool]:>9,} ch ~{wasted_input[tool] // 4:>7,} tok')

print('\n== trap ledger (each one is an extra call nobody asked for)')
for label, count in traps.most_common():
    print(f'  {label:<40}{count:>5}x re-paid input {trap_input[label]:>9,} ch ~{trap_input[label] // 4:>7,} tok')

print('\n== COLLATERAL: a SUCCESSFUL edit that changed more lines than the call asked for')
print(f'  bound: an insert may change asked+declarations+files lines, a replace asked*2+2 per file with every oldText in asked, replaceAll skipped; '
      f'whole-file and cross-file tools are excluded, so this UNDER-reports')
for tool, count in collateral.most_common():
    n = max(bounded[tool], 1)
    print(f'  {tool:<30}{count:>5} of {bounded[tool]:>5} bounded edits = {count * 100 / n:>5.1f}%  '
          f'{collateral_lines[tool]:>7,} lines nobody asked for')
print('  excess over the bound, histogram (-1 = inside it): '
      + '  '.join(f'{k}:{v}' for k, v in sorted(excess.items())))

print('\n== REFUSALS by tool, and what the agent called NEXT (the fallback ledger)')
for code, tools in sorted(code_by_tool.items(), key=lambda kv: -sum(kv[1].values()))[:12]:
    print(f'  {code:<22}{sum(tools.values()):>5}  '
          + ', '.join(f'{t}={n}' for t, n in tools.most_common(5)))
print(f'  recovery calls={sum(recovery.values()):,}  '
      f'to a built-in={sum(recovery_builtin.values()):,} '
      f'({sum(recovery_builtin.values()) * 100 // max(sum(recovery.values()), 1)}%)  '
      f'~{sum(recovery.values()) * gp50 / 3.6e6:.2f}h of gap re-paid')
for (tool, code, nxt), count in recovery.most_common(12):
    print(f'  {count:>5}x  {tool} [{code}] -> {nxt}')

print('\n== RESHAPED RETRY: the same target re-spelled after a refusal (same leaf, new spelling)')
print(f'  {sum(reshaped.values()):,} retries  ~{sum(shaped_ms) / 3.6e6:.2f}h of gap  '
      f'- each one is the resolver refusing a name the caller already had right')
for (tool, code, nxt), count in reshaped.most_common(10):
    print(f'  {count:>5}x  {tool} [{code}] -> {nxt}')

print('\n== intervention cues (labels only - no prompt text ever leaves this script)')
for label, count in cues.most_common():
    print(f'  {label:<24}{count:>6}')
print('  -- tool called immediately before an intervention --')
for tool, count in before.most_common(12):
    print(f'  {tool:<44}{count:>6}')

print('\n== gates red AFTER an edit in the same session (rework the agent caused)')
for tool, count in after_edit.most_common():
    print(f'  {tool:<44}{count:>6} red of {gate_red[tool]} red overall')
print('  -- rule ids named in gate output --')
print('  ' + ', '.join(f'{r}x{c}' for r, c in rules.most_common(15)))

print('\n== same target edited N times in one session (rework distribution)')
print('  ' + '  '.join(f'{n}:{c}' for n, c in sorted(rework.items())))

print('\n== sessions ranked by interventions')
for row in sorted(per_session, reverse=True)[:10]:
    steers, user_turns, assistant_turns, edits, gates, project = row
    print(f'  {steers:>3} interventions user={user_turns:>3} asst={assistant_turns:>4} '
          f'edits={edits:>4} gates={gates:>3} {project[:44]}')

economy_line = economy.report(gp50, cache_read_total)
summary = []


def conclude(line):
    summary.append(line)
    print(line)


conclude(f'\n== CORPUS weeks={WEEKS} transcripts={len(sessions)} records={records} skipped={replayed_uses + repeated_uses} calls={total_calls} '
      f'builtin={builtin * 100 // max(total_calls, 1)}% resulttok={total_chars // 4} '
      f'attachtok={sum(attach.values()) // 4} trimtok={sum(trim.values())} '
      f'chains={sum(chains.values())} runcalls={sum(runs.values())}')
conclude(f'== SPEEDLINE cycles={cycles} callspercycle={sum(cycles_c) / max(len(cycles_c), 1):.1f} '
      f'cyclemin={sum(cycles_s) / max(len(cycles_s), 1) / 60:.1f} turnh={turn_ms / 3.6e6:.1f} '
      f'toolh={tool_ms / 3.6e6:.1f} gaph={gap_ms / 3.6e6:.1f} gapp50={gp50:.0f} '
      f'callspermsg={sum(k * v for k, v in parallel.items()) / max(msgs, 1):.3f} '
      f'multipct={multi * 100 / max(msgs, 1):.1f} unspent={sum(unspent.values())} '
      f'batchmissed={sum(batch_missed.values())} redundantpct={dup_calls * 100 / max(total_calls, 1):.1f} '
      f'verifyh={verify_total / 3.6e6:.1f} duph={(dup_ms + dup_calls * gp50) / 3.6e6:.1f} '
      f'baresleeps={sleep_bare} psbaresleeps={ps_sleep_bare}')
conclude(f'== EMITTED editcalls={sum(edit_calls.values())} rejects={sum(edit_rejects.values())} '
      f'lines={emitted_lines} legacy={sum(legacy.values())} slow={sum(slow.values())} '
      f'prompts={prompts} interventions={interventions} expanded={expanded_prompts} traps={sum(traps.values())}')
conclude(f'== CORRECTNESS collateral={sum(collateral.values())} '
      f'collaterallines={sum(collateral_lines.values())} bounded={sum(bounded.values())} '
      f'refusals={sum(sum(t.values()) for t in code_by_tool.values())} '
      f'recovery={sum(recovery.values())} builtinrecovery={sum(recovery_builtin.values())} '
      f'reshaped={sum(reshaped.values())}')
conclude(economy_line)
if not options.no_history and roots:
    store = os.path.join(os.path.dirname(os.path.abspath(roots[0])), 'mine-sessions-history.jsonl')
    end = datetime.date.today().isoformat()
    now = {'at': datetime.datetime.now().isoformat(timespec='seconds'), 'end': end, 'weeks': WEEKS}
    for line in summary:
        now.update({key: float(value) for key, value in re.findall(r'(\w+)=(-?\d+(?:\.\d+)?)', line)})
    kept = []
    if os.path.isfile(store):
        with open(store, encoding='utf-8') as handle:
            kept = [entry for entry in map(json.loads, filter(str.strip, handle))
                    if entry.get('weeks') != WEEKS or entry.get('end', str(entry.get('at', ''))[:10]) != end]
    earlier = [entry for entry in kept if entry.get('weeks') == WEEKS]
    if earlier:
        before_run = earlier[-1]
        print(f'\n== TREND against {before_run["at"]} (an earlier window end, same length; only counters that moved 10% or more)')
        for key, value in now.items():
            old = before_run.get(key)
            if key not in ('at', 'weeks') and isinstance(old, (int, float)) and old and abs(value - old) >= abs(old) * .1:
                print(f'  {key} {old:g} -> {value:g} ({(value - old) * 100 / old:+.0f}%)')
    with open(store + '.tmp', 'w', encoding='utf-8') as handle:
        handle.writelines(json.dumps(entry) + '\n' for entry in kept + [now])
    os.replace(store + '.tmp', store)
