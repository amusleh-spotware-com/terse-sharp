"""Measures time and allocations per call of a terse build, over real MCP stdio, on any solution.

    python benchmarks/bench.py --terse <folder of terse.dll> --solution <path.sln> --scenario benchmarks/<name>.json --out base.json
    python benchmarks/bench.py --compare base.json new.json

A scenario is a list of steps {"tool", "variants": [arguments, ...], "rounds": n}. Every variant runs `rounds` times;
the first call of a step is its cold figure. Edits must be dry runs: the solution is never written.
--limit makes the comparison fail when a step got slower or heavier than noise explains.
--only "search_text,find_files" keeps the steps whose name starts with one of these. Runs wait for each other machine-wide:
two at once measure each other, and a large solution takes several gigabytes.
"""
import argparse, collections, glob, json, os, subprocess, sys, tempfile, time


class Server:
    def __init__(self, folder, solution, home):
        environment = dict(os.environ, TERSE_HOME=home, TERSE_UPDATE="0", TERSE_CALL_LOG="1", TERSE_OFFERS="always")
        self.process = subprocess.Popen(
            ["dotnet", os.path.join(os.path.abspath(folder), "terse.dll"), "serve", "--tools", "all", "--workspace", solution],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, env=environment, cwd=os.path.dirname(os.path.abspath(solution)))
        self.next = 0
        self.request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "bench", "version": "1"}})
        self.send({"jsonrpc": "2.0", "method": "notifications/initialized"})

    def send(self, message):
        self.process.stdin.write((json.dumps(message) + "\n").encode())
        self.process.stdin.flush()

    def request(self, method, parameters):
        self.next += 1
        self.send({"jsonrpc": "2.0", "id": self.next, "method": method, "params": parameters})
        while True:
            line = self.process.stdout.readline()
            if not line:
                raise SystemExit("the server exited with " + str(self.process.wait()))
            answer = json.loads(line)
            if answer.get("id") == self.next and ("result" in answer or "error" in answer):
                return answer

    def call(self, tool, arguments):
        answer = self.request("tools/call", {"name": tool, "arguments": arguments})
        content = answer.get("result", {}).get("content") or [{}]
        return content[0].get("text", json.dumps(answer.get("error")))

    def megabytes(self):
        if os.name != "nt":
            return int(open(f"/proc/{self.process.pid}/status").read().split("VmRSS:")[1].split()[0]) // 1024
        shown = subprocess.run(["tasklist", "/fi", f"PID eq {self.process.pid}", "/fo", "csv", "/nh"], capture_output=True, text=True).stdout
        return int("".join(filter(str.isdigit, shown.strip().rstrip('"').split('","')[-1]))) // 1024

    def stop(self):
        self.process.stdin.close()
        try:
            self.process.wait(20)
        except subprocess.TimeoutExpired:
            self.process.kill()


def logged(home):
    calls = []
    for path in glob.glob(os.path.join(home, ".terse", "calls", "*.jsonl")):
        with open(path, encoding="utf-8") as lines:
            calls += [json.loads(line) for line in lines]
    return sorted(calls, key=lambda call: call["At"])


def median(values):
    ordered = sorted(values)
    return ordered[len(ordered) // 2] if ordered else 0


def alone():
    path = os.path.join(tempfile.gettempdir(), "terse-bench.lock")
    while True:
        try:
            handle = os.open(path, os.O_CREAT | os.O_EXCL | os.O_RDWR)
            os.write(handle, str(os.getpid()).encode())
            os.close(handle)
            return path
        except FileExistsError:
            if not running(path):
                try:
                    os.remove(path)
                except OSError:
                    pass
            time.sleep(0.5)


def running(path):
    try:
        with open(path, encoding="utf-8") as file:
            owner = int(file.read() or 0)
    except (OSError, ValueError):
        return os.path.exists(path) and time.time() - os.path.getmtime(path) < 5
    if os.name == "nt":
        return str(owner) in subprocess.run(["tasklist", "/fi", f"PID eq {owner}", "/fo", "csv", "/nh"], capture_output=True, text=True).stdout
    return os.path.exists(f"/proc/{owner}")


def measure(options):
    lock = alone()
    try:
        measured(options)
    finally:
        os.remove(lock)


def measured(options):
    home = tempfile.mkdtemp(prefix="terse-bench-")
    with open(options.scenario, encoding="utf-8") as file:
        steps = json.load(file)
    if options.only:
        wanted = tuple(name.strip() for name in options.only.split(","))
        steps = [step for step in steps if step.get("name", step["tool"]).startswith(wanted)]
    server = Server(options.terse, options.solution, home)
    labels, failed = ["load"], []
    started = time.perf_counter()
    print(server.call("load_workspace", {"path": os.path.abspath(options.solution)}).split("\n")[1], file=sys.stderr, flush=True)
    load = time.perf_counter() - started
    for step in steps:
        label = step.get("name", step["tool"])
        for _ in range(step.get("rounds", 1)):
            for arguments in step["variants"]:
                text = server.call(step["tool"], arguments)
                labels.append(label)
                if text.startswith("ERROR"):
                    failed.append((label, json.dumps(arguments)[:120], text[:200]))
        print(f"  {label}: {len(step['variants']) * step.get('rounds', 1)} calls", file=sys.stderr, flush=True)
    resident = server.megabytes()
    server.stop()
    calls = logged(home)
    if len(calls) != len(labels):
        print(f"warning: {len(calls)} calls logged, {len(labels)} made", file=sys.stderr)
    table = collections.OrderedDict()
    for label, call in zip(labels, calls):
        table.setdefault(label, []).append((call.get("Exact") or call["Milliseconds"], call.get("AllocatedKb", 0)))
    result = {"solution": options.solution, "loadSeconds": round(load, 1), "residentMb": resident, "steps": {}}
    for label, rows in table.items():
        warm = rows[1:] or rows
        slowest = sorted(row[0] for row in warm)
        result["steps"][label] = {
            "calls": len(rows), "coldMs": rows[0][0], "coldKb": rows[0][1],
            "p50Ms": median([row[0] for row in warm]), "p90Ms": slowest[min(len(slowest) - 1, int(len(slowest) * 0.9))],
            "p50Kb": median([row[1] for row in warm]), "totalMs": round(sum(row[0] for row in rows), 1), "totalMb": sum(row[1] for row in rows) // 1024}
    for label, arguments, text in failed[:10]:
        print(f"FAILED {label} {arguments}\n    {text}", file=sys.stderr)
    if options.out:
        with open(options.out, "w", encoding="utf-8") as file:
            json.dump(result, file, indent=1)
    show(result)


def show(result):
    print(f"{result['solution']}  load={result['loadSeconds']}s resident={result['residentMb']}MB")
    print(f"{'step':34}{'n':>4}{'cold ms':>10}{'cold KB':>11}{'p50 ms':>10}{'p90 ms':>10}{'p50 KB':>11}")
    for label, row in result["steps"].items():
        print(f"{label:34}{row['calls']:4}{row['coldMs']:10.1f}{row['coldKb']:11}{row['p50Ms']:10.2f}{row['p90Ms']:10.2f}{row['p50Kb']:11}")


def worse(label, old, new):
    if old["p50Kb"] and new["p50Kb"] > old["p50Kb"] * 1.25 + 64:
        yield f"{label} allocates {old['p50Kb']} KB -> {new['p50Kb']} KB, more than 1.25x"
    if new["p50Ms"] > old["p50Ms"] * 2 + 20:
        yield f"{label} takes {old['p50Ms']} ms -> {new['p50Ms']} ms, more than 2x"


def compare(paths, limited):
    before, after = (json.load(open(path, encoding="utf-8")) for path in paths)
    print(f"load {before['loadSeconds']}s -> {after['loadSeconds']}s   resident {before['residentMb']}MB -> {after['residentMb']}MB")
    print(f"{'step':34}{'cold ms':>20}{'p50 ms':>22}{'x':>6}{'p50 KB':>22}{'x':>7}")
    regressions = []
    for label, old in before["steps"].items():
        new = after["steps"].get(label)
        if new is None:
            continue
        faster = old["p50Ms"] / new["p50Ms"] if new["p50Ms"] else 0
        lighter = old["p50Kb"] / max(new["p50Kb"], 1)
        print(f"{label:34}{old['coldMs']:9.0f} -> {new['coldMs']:7.0f}{old['p50Ms']:10.2f} -> {new['p50Ms']:8.2f}{faster:6.1f}{old['p50Kb']:10} -> {new['p50Kb']:8}{lighter:7.1f}")
        regressions += worse(label, old, new)
    if limited and regressions:
        raise SystemExit("REGRESSION\n" + "\n".join(regressions))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--terse")
    parser.add_argument("--solution")
    parser.add_argument("--scenario")
    parser.add_argument("--out")
    parser.add_argument("--only")
    parser.add_argument("--compare", nargs=2)
    parser.add_argument("--limit", action="store_true")
    chosen = parser.parse_args()
    compare(chosen.compare, chosen.limit) if chosen.compare else measure(chosen)
