"""Reads the call log every terse server writes and says which tools cost the user time and memory.

    python -B perf.py [weeks] [--home <folder holding .terse>] [--budgets benchmarks/budgets.json] [--dev]

The log is <home>/.terse/calls/*.jsonl: one line per call with the tool, the version, the time and the allocations.
Calls of a pre-release build are a developer's own loops, so they are counted and left out; --dev keeps them.
"""
import argparse, collections, datetime, glob, json, os, re

CHILD = {'build', 'run_tests', 'rerun_failed', 'list_tests', 'clean'}
NOT_BUDGETED = CHILD | {'load_workspace', 'gate', 'get_diagnostics', 'workspace_status'}
FEW = 20


def read(home, weeks):
    since = datetime.datetime.now(datetime.timezone.utc) - datetime.timedelta(weeks=weeks)
    calls, broken = [], 0
    for path in glob.glob(os.path.join(home, '.terse', 'calls', '*.jsonl')):
        with open(path, encoding='utf-8', errors='replace') as lines:
            for line in lines:
                try:
                    call = json.loads(line)
                    at = datetime.datetime.fromisoformat(re.sub(r'\.(\d{1,6})\d*', r'.\1', call['At']).replace('Z', '+00:00'))
                    call['ms'] = call.get('Exact') or call['Milliseconds']
                    call['kb'] = call.get('AllocatedKb') or 0
                    call['Tool'], call['Version']
                except (ValueError, KeyError, TypeError):
                    broken += 1
                    continue
                if at >= since:
                    calls.append(call)
    return calls, broken


def at_rank(values, share):
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(len(ordered) * share))]


def release(version):
    return tuple(int(part) for part in version.split('+')[0].split('-')[0].split('.') if part.isdigit())


def figures(calls):
    times, sizes = [call['ms'] for call in calls], [call['kb'] for call in calls if call['kb'] > 0]
    row = {'n': len(calls), 'total': sum(times), 'p50': at_rank(times, 0.5), 'p90': at_rank(times, 0.9), 'p99': at_rank(times, 0.99)}
    row.update({'kb50': at_rank(sizes, 0.5), 'kb90': at_rank(sizes, 0.9), 'gb': sum(sizes) / 1048576} if sizes else {'kb50': None, 'kb90': None, 'gb': 0})
    return row


def grouped(calls, key):
    groups = collections.defaultdict(list)
    for call in calls:
        groups[key(call)].append(call)
    return groups


def memory(row):
    return 'memory=not measured' if row['kb50'] is None else f"kb p50={row['kb50']:,} p90={row['kb90']:,} total={row['gb']:.1f}GB"


def ranked(tools, key):
    return sorted(tools.items(), key=lambda entry: -entry[1][key])


def show_tools(tools, count):
    print('\n== TOOLS BY TOTAL TIME (child: the time is a dotnet or git child process, not this server)')
    for name, row in ranked(tools, 'total')[:20]:
        kind = ' child' if name in CHILD else ''
        print(f"  {name} n={row['n']} share={100 * row['n'] / count:.0f}% tot={row['total'] / 60000:.1f}m p50={row['p50']:.0f}ms p90={row['p90']:.0f}ms p99={row['p99']:.0f}ms {memory(row)}{kind}")
    heavy = [entry for entry in ranked(tools, 'gb') if entry[1]['gb'] > 0][:12]
    print('\n== TOOLS BY TOTAL ALLOCATION' if heavy else '\n== TOOLS BY TOTAL ALLOCATION: not measured, every call is from a version before 0.94')
    for name, row in heavy:
        print(f"  {name} n={row['n']} {memory(row)}")
    print('\n== COLD PATHS (p99 over 5x p50 and over a second: name the trigger)')
    for name, row in ranked(tools, 'p99'):
        if name not in CHILD and row['n'] >= FEW and row['p99'] > max(5 * row['p50'], 1000):
            print(f"  {name} n={row['n']} p50={row['p50']:.0f}ms p99={row['p99']:.0f}ms x{row['p99'] / max(row['p50'], 0.1):.0f}")


def show_versions(calls):
    print(f'\n== NEWEST VERSION AGAINST THE ONE BEFORE (n>={FEW} in both, 1.5x or more; other solutions move it too, so bench.py decides)')
    for name, group in sorted(grouped(calls, lambda call: call['Tool']).items()):
        versions = {version: figures(rows) for version, rows in grouped(group, lambda call: call['Version'].split('+')[0]).items() if len(rows) >= FEW}
        newest = sorted(versions, key=release)[-2:]
        if name in CHILD or len(newest) < 2:
            continue
        old, new = versions[newest[0]], versions[newest[1]]
        for label, key in (('p50 ms', 'p50'), ('p90 ms', 'p90'), ('p50 KB', 'kb50')):
            if not old[key] or not new[key]:
                continue
            ratio = new[key] / old[key]
            if ratio >= 1.5 or ratio <= 1 / 1.5:
                print(f"  {'SLOWER' if ratio > 1 else 'BETTER'} {name} {label} {old[key]:.0f} -> {new[key]:.0f} ({newest[0]} -> {newest[1]})")


def most_used(tools, key, share=0.9):
    own = {name: row for name, row in tools.items() if name not in NOT_BUDGETED}
    whole, reached, chosen = sum(row[key] for row in own.values()), 0, []
    for name, row in ranked(own, key):
        if reached >= share * whole:
            break
        reached += row[key]
        chosen.append(name)
    return chosen


def show_budgets(tools, path):
    print('\n== BUDGETS (benchmarks/budgets.json holds the most used tools)')
    if not os.path.isfile(path):
        print('  no budget file at the given path')
        return
    with open(path, encoding='utf-8') as file:
        budgeted = {step['tool'] for step in json.load(file)}
    wanted = {name: reason for key, reason in (('n', 'calls'), ('total', 'time'), ('gb', 'memory')) for name in most_used(tools, key)}
    for name in sorted(wanted):
        if name not in budgeted:
            print(f"  ADD {name}: among the tools making 90% of {wanted[name]} n={tools[name]['n']}")
    print('  not called in this window:', ', '.join(sorted(budgeted - set(tools))) or 'none')


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('weeks', nargs='?', type=float, default=1)
    parser.add_argument('--home', default=os.environ.get('TERSE_HOME') or os.path.expanduser('~'))
    parser.add_argument('--budgets', default=os.path.join('benchmarks', 'budgets.json'))
    parser.add_argument('--dev', action='store_true')
    chosen = parser.parse_args()
    logged, broken = read(chosen.home, chosen.weeks)
    calls = logged if chosen.dev else [call for call in logged if '-' not in call['Version']]
    print(f'== PERF calls={len(calls)} skipped pre-release calls={len(logged) - len(calls)} unreadable lines={broken} weeks={chosen.weeks:g}')
    if not calls:
        print('no calls of a released version in the window')
        return
    tools = {name: figures(group) for name, group in grouped(calls, lambda call: call['Tool']).items()}
    show_tools(tools, len(calls))
    show_versions(calls)
    show_budgets(tools, chosen.budgets)


if __name__ == '__main__':
    main()
