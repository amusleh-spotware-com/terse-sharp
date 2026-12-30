"""Runs scan.py over a synthetic corpus whose answers are known. Prints `0 failed` or the failures."""
import json
import os
import re
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
clock = 0


def at():
    global clock
    clock += 10
    return f'2099-01-01T{clock // 3600:02d}:{clock // 60 % 60:02d}:{clock % 60:02d}Z'


def assistant(mid, blocks, output=100, read=1000):
    usage = {'input_tokens': 1, 'output_tokens': output, 'cache_read_input_tokens': read}
    return [{'type': 'assistant', 'timestamp': at(), 'message': {
        'id': mid, 'model': 'claude-test', 'usage': usage, 'content': [block]}} for block in blocks]


def call(use_id, name, **arguments):
    return {'type': 'tool_use', 'id': use_id, 'name': name, 'input': arguments}


def answer(use_id, text, error=False):
    return [{'type': 'user', 'timestamp': at(), 'message': {'content': [
        {'type': 'tool_result', 'tool_use_id': use_id, 'is_error': error, 'content': [{'type': 'text', 'text': text}]}]}}]


def prompt(text):
    return [{'type': 'user', 'timestamp': at(), 'message': {'content': text}}]


def attachment(**body):
    return [{'type': 'attachment', 'timestamp': at(), 'attachment': body}]


BODY = '\n'.join(f'public int MeasuredValue{n} => ComputeTotalAmount({n});' for n in range(10))
TERSE = 'mcp__terse-sharp__'


def transcript():
    records = attachment(type='prompt_snapshot', systemPrompt=['x' * 400], tools=[
        {'name': 'NeverCalled', 'schema': {'name': 'NeverCalled', 'description': 'd' * 4000}}])
    records += attachment(type='instructions', files=[{'path': 'C:\\private\\CLAUDE.md', 'type': 'User', 'content': 'r' * 8000}])
    records += prompt('start')
    records += assistant('m1', [{'type': 'text', 'text': 'reading'}, call('u1', TERSE + 'read_text', path='src/A.cs')])
    records += answer('u1', BODY)
    records += assistant('m2', [call('u2', TERSE + 'read_text', path='src/A.cs', verbose=True)])
    records += answer('u2', BODY)
    records += assistant('m3', [call('u3', 'Bash', command='git status --short')])
    records += answer('u3', "PreToolUse:Bash hook error: TerseSharp guard: 'git status --short' is replaced", True)
    records += attachment(type='hook_additional_context', hookName='PreToolUse:Bash',
                          content=['Call this instead: changed_files'])
    records += assistant('m4', [call('u4', TERSE + 'changed_files')])
    records += answer('u4', '1 files')
    records += assistant('m5', [call('u5', TERSE + 'edit_text', path='src/A.cs', oldText=BODY, newText=BODY + '\n// TODO later')])
    records += answer('u5', 'A.cs  changedLines=1')
    records += prompt('thanks, next task')
    records += assistant('m6', [{'type': 'text', 'text': 'done'}])
    records += prompt('This session is being continued from before. Stop, wrong, try again, use terse')
    records += assistant('m7', [call('u6', TERSE + 'add_member', typeSymbolId='Ledger', declaration='int A;')])
    records += answer('u6', 'A.cs  changedLines=1')
    records += prompt('Base directory for this skill: somewhere')
    records += assistant('m8', [call('u7', TERSE + 'build'), call('u8', 'Push', files={'src/private/Ledger.cs': 'x' * 900})])
    records += answer('u7', 'build ok\nremedy: the compile gate refused it') + answer('u8', 'ok')
    records += assistant('m9', [call('u9', 'Grep', pattern='privateproject')])
    records += answer('u9', "TerseSharp guard: Grep on 'privateproject' is replaced", True)
    records += assistant('m10', [call('u10', TERSE + 'edit_text', edits=[
        {'path': 'README.md', 'newText': 'a\n' * 50}, {'path': 'src/B.cs', 'oldText': 'x', 'newText': 'int b;'}])])
    records += answer('u10', 'ERROR CompileRegression: rolled back')
    records += ODD
    return records


ODD = [['not', 'an', 'object'], {'type': 'attachment', 'attachment': 'text'},
       {'type': 'attachment', 'attachment': {'type': 'prompt_snapshot', 'tools': ['name']}},
       {'type': 'attachment', 'attachment': {'type': 'instructions', 'files': ['name']}},
       {'type': 'attachment', 'attachment': {'type': 'skill_listing', 'isInitial': [], 'content': 'x'}},
       {'type': 'attachment', 'attachment': {'type': 'hook_additional_context', 'content': [{'a': 1}]}},
       {'type': 'attachment', 'attachment': {'type': 'mcp_instructions_delta', 'addedNames': ['a'], 'addedBlocks': [None]}},
       {'type': 'assistant', 'message': {'id': 'odd', 'content': [{'type': 'text', 'text': None},
        {'type': 'tool_use', 'id': 'odd1', 'name': 'edit_text', 'input': {'edits': True}},
        {'type': 'tool_use', 'id': 'odd2', 'name': 'Bash', 'input': 'text'}]}}]


def check(output):
    expected = {
        'usage is billed once per message': 'billed once per message = 10 messages',
        'output tokens are not summed per split record': 'out= 1,000 ',
        'guard denials are classified': "'guard-denied': 2",
        'the denied command is named by its verb': 'git status x1',
        'the suggested call was taken': 'offered=1 taken=100%',
        'an uncalled schema is listed': 'NeverCalled',
        'a rules file is named by its type and base name': 'rules file User CLAUDE.md sessions=1 2,000 tok each',
        'a re-read is text delivered again': 'again=50%',
        'retyped text is echo': 'edit_text.oldText 2x 520 ch echo=98%',
        'only the unverified edit cycle is counted, across harness turns': 'after the last code edit: 1 of 2',
        'a compaction summary is not an intervention': 'interventions=0',
        'two calls of one message are one gap': 'p90=20000ms n=9\n',
        'odd records are skipped and counted': 'unexpected shape, skipped: 5 ',
        'a denied target is never a label': 'other x1',
        'a rejected edit and a README are not code written': 'code lines written=12 ',
        'a placeholder is counted': 'placeholder left behind 1',
    }
    failures = [name for name, text in expected.items() if text not in output]
    if 'remedy -> gate' in output:
        failures.append('the words "compile gate" were read as advice to call gate')
    if 'private' in output:
        failures.append('a path from the corpus was printed')
    return failures


CHECKS = 'Assert.Equal(1, total);\n' * 3
EDIT = ('edit_text', {'path': 'src/A.cs', 'oldText': 'int a;', 'newText': 'int b;'})
ADD = ('add_member', {'typeSymbolId': 'Ledger', 'declaration': 'int c;'})
RUN = ('run_tests', {'project': 'UnitTests'})
CYCLES = [[[EDIT], [ADD], [RUN]]] * 3 + [[[EDIT, RUN]]]
LISTABLE = (('workspace_status', 'guard'), ('gate', 'path'), ('xaml_validate', 'path'), ('resx_set', 'key'),
            ('delete_symbol', 'symbolId'))
SINGLES = [[(tool, {})] for tool in ('rerun_failed', 'workspace_status', 'gate') for _ in range(2)]
SINGLES += [[(tool, {key: f'item{n}'})] for tool, key in LISTABLE for n in range(2)]
WEAKENING = ('edit_text', {'path': 'tests/LedgerTests.cs', 'oldText': CHECKS, 'newText': 'CheckLedger();'})
ASSERTIONS = [[WEAKENING], [('add_member', {'typeSymbolId': 'LedgerTests', 'declaration': CHECKS})],
              [WEAKENING], [('replace_symbol', {'symbolId': 'LedgerTests.Other', 'declaration': CHECKS})]]


def session(name, turns):
    """turns: one list of messages per user turn, one list of (tool, arguments) per message."""
    records = []
    for t, messages in enumerate(turns):
        records += prompt('next')
        for m, uses in enumerate(messages):
            mid = f'{name}-{t}-{m}'
            records += assistant(mid, [call(f'{mid}-{n}', TERSE + tool, **arguments) for n, (tool, arguments) in enumerate(uses)])
            for n in range(len(uses)):
                records += answer(f'{mid}-{n}', 'A.cs  changedLines=1')
    return records


def check_habits(output):
    expected = {
        'an edit and its verification share one message': r'x add_member -> run_tests .*\[same message\]',
        'two edits stay ordered': r'x edit_text -> add_member .*\[ordered\]',
        'both forms of edit then verification are counted': r'two messages=15 one message=5\n',
        'only assertions never re-added are lost': r'removing more assertions than they add=2 never re-added later=1 ',
        'guards= is a missed list': r' workspace_status 2 calls guards= unused',
        'gate paths= is a missed list': r' gate 2 calls paths= unused',
        'xaml_validate paths= is a missed list': r' xaml_validate 2 calls paths= unused',
        'resx_set files= is a missed list': r' resx_set 2 calls files= unused',
        'delete_symbol symbolIds= is a missed list': r' delete_symbol 2 calls symbolIds= unused',
    }
    failures = [name for name, pattern in expected.items() if not re.search(pattern, output)]
    if re.search(r' rerun_failed \d+ calls', output):
        failures.append('a replay of the failure list was read as a missed tests=')
    return failures


def counters():
    records = prompt('counters')
    for n in range(2):
        records += assistant(f'k-cf{n}', [call(f'k-cf{n}-0', TERSE + 'changed_files')]) + answer(f'k-cf{n}-0', '1 files')
    records += assistant('k-edit', [call('k-edit-0', TERSE + 'edit_text', path='src/A.cs', oldText='int a;', newText='int b;')])
    records += answer('k-edit-0', 'A.cs  changedLines=1')
    records += assistant('k-cf2', [call('k-cf2-0', TERSE + 'changed_files')]) + answer('k-cf2-0', '1 files')
    records += attachment(type='edited_text_file', filename='src/A.cs')
    records += assistant('k-cf3', [call('k-cf3-0', TERSE + 'changed_files')]) + answer('k-cf3-0', '1 files')
    records += assistant('k-find', [call(f'k-find-{n}', TERSE + 'find_files', glob=f'*.{n}') for n in range(3)])
    for n in range(3):
        records += answer(f'k-find-{n}', '1 files')
    for n, project in enumerate(('UnitTests', 'E2ETests', 'E2ETests')):
        records += assistant(f'k-run{n}', [call(f'k-run{n}-0', TERSE + 'run_tests', project=project)])
        records += answer(f'k-run{n}-0', 'run_tests PASSED')
    records += assistant('k-ask', [call('k-ask-0', 'AskUserQuestion', questions=['which one?'])])
    records += answer('k-ask-0', 'the first one')
    return records


def check_counters(output):
    expected = {
        'a call repeated after a write or a watcher event is no duplicate': r'\n  changed_files +4x [^\n]*dup=1(?!\d)',
        'concurrent calls of one message cost the longest of them': r'\n  find_files +3x [^\n]*tot= +0\.5m',
        'a verification re-run is split by its arguments': r'same arguments n=1 [^\n]*different arguments n=1(?!\d)',
    }
    failures = [name for name, pattern in expected.items() if not re.search(pattern, output)]
    ranked = output.partition('== tools ranked by TOTAL WALL TIME')[2].split('\n==')[0]
    if 'find_files' not in ranked or 'AskUserQuestion' in ranked:
        failures.append('a human answer was ranked as tool wall time')
    return failures


EARLIER_WINDOW = {'at': '2000-01-02T03:04:05', 'weeks': 1.0, 'calls': 1.0}


def lines_of(path):
    if not os.path.isfile(path):
        return []
    with open(path, encoding='utf-8') as handle:
        return handle.readlines()


def shells(base):
    """Shell text calls into a .NET tree, another tree and a removed folder; ranged reads; row moves; lift lines."""
    dotnet = os.path.join(base, 'dotnet')
    os.makedirs(os.path.join(dotnet, 'src'))
    os.makedirs(os.path.join(base, 'web'))
    open(os.path.join(dotnet, 'App.slnx'), 'w', encoding='utf-8').close()
    commands = (f'cd "{os.path.join(dotnet, "src")}" && grep -rn Ledger .',
                f'cd "{os.path.join(base, "web")}" && cat package.json',
                f'cd "{os.path.join(base, "gone")}" && ls', 'tail -n 5 notes.txt')
    records = prompt('shells')
    for n, command in enumerate(commands):
        records += assistant(f'sh{n}', [call(f'sh{n}-0', 'Bash', command=command)]) + answer(f'sh{n}-0', 'ok')
    records += assistant('lift0', [call('lift0-0', TERSE + 'search_text', query='Ledger')])
    records += answer('lift0-0', 'src/A.cs:1 Ledger\nsrc/B.cs:2 Ledger\npaths=["src/A.cs","src/B.cs"]')
    records += assistant('lift1', [call('lift1-0', TERSE + 'read_text', paths=['src/A.cs', 'src/B.cs'])]) + answer('lift1-0', 'ok')
    records += assistant('lift2', [call('lift2-0', TERSE + 'get_file_outline', path='src/A.cs')])
    records += answer('lift2-0', 'class A\nsymbolIds=["A.One","A.Two"]')
    records += assistant('lift3', [call('lift3-0', TERSE + 'get_symbol_source', symbolId='A.One')]) + answer('lift3-0', 'ok')
    records += assistant('lift4', [call('lift4-0', TERSE + 'find_files', glob='*.cs')]) + answer('lift4-0', 'ok')
    moves = {'path': 'IMPROVEMENTS.md', 'toPath': 'IMPROVEMENTS-ARCHIVE.md'}
    uses = [('read_text', {'path': 'src/A.cs', 'lines': '1-5'}), ('read_text', {'path': 'src/A.cs', 'lines': '40-45'}),
            ('find_files', {'glob': '*.md'}),
            ('read_text', {'path': 'src/A.cs', 'lines': '1-5'}), ('read_text', {'path': 'src/B.cs', 'lines': '1-5'}),
            ('find_files', {'glob': '*.txt'}),
            ('edit_text', dict(moves, row='I1')), ('edit_text', dict(moves, row='I2')),
            ('find_files', {'glob': '*.json'}),
            ('edit_text', dict(moves, rows=[{'row': 'I3'}])), ('edit_text', dict(moves, rows=[{'row': 'I4'}]))]
    records += session('rows', [[[use] for use in uses]])
    return [dict(record, cwd=dotnet) for record in records]


def call_log(home):
    """Fast reads, slow edits in the newest version, one developer build and one broken line."""
    folder = os.path.join(home, '.terse', 'calls')
    os.makedirs(folder)
    rows = [('1.0.0', 'read_text', 4, 40)] * 25 + [('1.0.0', 'edit_text', 100, 2000)] * 25 + [('1.1.0', 'edit_text', 400, 1000)] * 24
    rows += [('1.1.0', 'edit_text', 9000, 1000), ('1.1.0', 'run_tests', 500000, 5)] + [('1.2.0-alpha.0.1', 'find_usages', 9, 9)] * 7
    with open(os.path.join(folder, 'one.jsonl'), 'w', encoding='utf-8') as handle:
        for version, tool, ms, kb in rows:
            handle.write(json.dumps({'At': '2099-01-01T00:00:00.1234567+00:00', 'Version': version, 'Tool': tool, 'Outcome': 'ok',
                                     'Milliseconds': ms, 'Exact': ms + 0.25, 'AllocatedKb': kb}) + '\n')
        handle.write('{"At": "broken\n')
    budgets = os.path.join(home, 'budgets.json')
    with open(budgets, 'w', encoding='utf-8') as handle:
        json.dump([{'tool': 'read_text'}, {'tool': 'find_files'}], handle)
    return budgets


def check_perf(output):
    expected = {
        'a developer build is left out': 'calls=76 skipped pre-release calls=7 unreadable lines=1',
        'a child process is marked': 'run_tests n=1 share=1% tot=8.3m p50=500000ms p90=500000ms p99=500000ms kb p50=5 p90=5 total=0.0GB child',
        'the time is ranked in total': 'edit_text n=50 share=66% tot=0.4m p50=400ms p90=400ms p99=9000ms kb p50=2,000 p90=2,000 total=0.1GB',
        'a cold path is named': 'edit_text n=50 p50=400ms p99=9000ms x22',
        'a slower version is named': 'SLOWER edit_text p50 ms 100 -> 400 (1.0.0 -> 1.1.0)',
        'a lighter version is named': 'BETTER edit_text p50 KB 2000 -> 1000 (1.0.0 -> 1.1.0)',
        'a used tool without a budget is named': 'ADD edit_text',
        'a budget nobody uses is named': 'not called in this window: find_files',
    }
    failures = [name for name, text in expected.items() if text not in output]
    if 'ADD run_tests' in output:
        failures.append('a budget was asked for a child process')
    return failures


def solution_above(folder):
    """The first folder at or above this one holding a solution or project - a stray one under %TEMP% makes every temp tree .NET."""
    parent = os.path.dirname(folder)
    if any(re.search(r'\.(?:sln|slnx|slnf|csproj)$', name, re.I) for name in os.listdir(folder)):
        return folder
    return None if parent == folder else solution_above(parent)


def check_shells(output, base):
    polluted = solution_above(base)
    if polluted:
        print('NOTE not hermetic: a solution sits in', polluted, '- the other-tree call is judged .NET, as the guard judges it')
    expected = {
        'a shell text call is placed by its leading cd, else by the session folder': r"'shell text \.NET tree': " + ('3' if polluted else '2'),
        'a cd into another tree is not .NET work': r"'shell text other tree': 1" if not polluted else r"^(?![\s\S]*'shell text other tree')",
        'a cd into a removed folder is its own bucket': r"'shell text dir gone': 1",
        'ranged reads of one file are a missed ranges=': r'\n  read_text 2 calls paths\|ranges= unused',
        'row moves are a missed rows=, a rows= batch is none': r'\n  edit_text 2 calls edits\|rows= unused',
        'a lift line taken whole is followed': r'\n  lift search_text paths=\[\.\.\.\] 1x ~\d+ tok followed=100%',
        'a lift line not taken is not followed': r'\n  lift get_file_outline symbolIds=\[\.\.\.\] 1x ~\d+ tok followed=0%',
    }
    return [name for name, pattern in expected.items() if not re.search(pattern, output)]


with tempfile.TemporaryDirectory() as root:
    folder = os.path.join(root, 'projects', 'sample')
    os.makedirs(folder)
    with open(os.path.join(folder, 'one.jsonl'), 'w', encoding='utf-8') as handle:
        handle.writelines(json.dumps(record) + '\n' for record in transcript())
    command = [sys.executable, '-B', os.path.join(HERE, 'scan.py'), '1', '--root', os.path.join(root, 'projects')]
    first = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', timeout=60)
    store = os.path.join(root, 'mine-sessions-history.jsonl')
    written = lines_of(store)
    with open(store, 'w', encoding='utf-8') as handle:
        handle.writelines([json.dumps(EARLIER_WINDOW) + '\n'] + written)
    second = subprocess.run(command, capture_output=True, text=True, encoding='utf-8', timeout=60)
    broken = check(first.stdout) if first.returncode == 0 else [first.stderr[-1500:]]
    if '== TREND against' in first.stdout or f'== TREND against {EARLIER_WINDOW["at"]}' not in second.stdout:
        broken.append('the second run compares itself with the first')
    if len(written) != 1 or len(lines_of(store)) != 2:
        broken.append('a second scan over the same window appended a second history line')
    habits = os.path.join(root, 'habits')
    os.makedirs(os.path.join(habits, 'sample'))
    for n in range(5):
        with open(os.path.join(habits, 'sample', f'{n}.jsonl'), 'w', encoding='utf-8') as handle:
            handle.writelines(json.dumps(record) + '\n'
                              for record in session(f's{n}', CYCLES + ([SINGLES, ASSERTIONS] if n == 0 else [])))
    third = subprocess.run(command[:-1] + [habits, '--no-history'], capture_output=True, text=True, encoding='utf-8', timeout=60)
    broken += check_habits(third.stdout) if third.returncode == 0 else [third.stderr[-1500:]]
    counted = os.path.join(root, 'counters')
    os.makedirs(os.path.join(counted, 'sample'))
    with open(os.path.join(counted, 'sample', 'one.jsonl'), 'w', encoding='utf-8') as handle:
        handle.writelines(json.dumps(record) + '\n' for record in counters())
    fourth = subprocess.run(command[:-1] + [counted, '--no-history'], capture_output=True, text=True, encoding='utf-8', timeout=60)
    broken += check_counters(fourth.stdout) if fourth.returncode == 0 else [fourth.stderr[-1500:]]
    shelled = os.path.join(root, 'shells')
    os.makedirs(os.path.join(shelled, 'sample'))
    with open(os.path.join(shelled, 'sample', 'one.jsonl'), 'w', encoding='utf-8') as handle:
        handle.writelines(json.dumps(record) + '\n' for record in shells(os.path.join(root, 'trees')))
    fifth = subprocess.run(command[:-1] + [shelled, '--no-history'], capture_output=True, text=True, encoding='utf-8', timeout=60)
    broken += check_shells(fifth.stdout, os.path.join(root, 'trees')) if fifth.returncode == 0 else [fifth.stderr[-1500:]]
    budgets = call_log(root)
    sixth = subprocess.run([sys.executable, '-B', os.path.join(HERE, 'perf.py'), '1', '--home', root, '--budgets', budgets],
                           capture_output=True, text=True, encoding='utf-8', timeout=60)
    broken += check_perf(sixth.stdout) if sixth.returncode == 0 else [sixth.stderr[-1500:]]
    for name in broken:
        print('FAILED', name)
    print(f'{len(broken)} failed')
    if broken and '--show' in sys.argv:
        print(first.stdout)
sys.exit(bool(broken))
