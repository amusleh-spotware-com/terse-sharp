"""Checks what bench.py calls a regression, and its lock, on made-up figures. Prints `0 failed` or the failures."""
import os, subprocess, sys, tempfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bench


def step(ms, kb):
    return {"bestMs": ms, "leastKb": kb}


def run(steps, failed=()):
    return {"steps": steps, "failed": list(failed)}


def found(old, new):
    return bench.regressions(run({"read_text": old}), run({"read_text": new}))


EXPECTED = {
    "a 1 ms step that takes 10 ms fails": (len(found(step(1, 40), step(10, 40))), 1),
    "a 1 ms step that takes 6 ms is noise": (len(found(step(1, 40), step(6, 40))), 0),
    "a step that allocates twice as much fails": (len(found(step(1, 40), step(1, 80))), 1),
    "a tenth more memory passes": (len(found(step(1, 400), step(1, 440))), 0),
    "an old build without a memory figure is judged by time alone": (len(found(step(1, 0), step(1, 900))), 0),
    "a step the old build does not know passes": (len(bench.regressions(run({}, ["new_tool"]), run({"new_tool": step(90, 90)}))), 0),
    "a step that answers an error now fails": (bench.regressions(run({"gate": step(1, 1)}), run({}, ["gate"])), ["gate answers an error"]),
    "a step that vanished fails": (bench.regressions(run({"gate": step(1, 1)}), run({})), ["gate was not measured"]),
}


def lock_of(owner):
    with tempfile.NamedTemporaryFile("w", delete=False) as file:
        file.write(owner)
    try:
        return bench.running(file.name)
    finally:
        os.remove(file.name)


ended = subprocess.Popen([sys.executable, "-c", ""])
ended.wait()
EXPECTED["a lock being written is held"] = (lock_of(""), True)
EXPECTED["the lock of a live process is held"] = (lock_of(str(os.getpid())), True)
EXPECTED["the lock of an ended process is free"] = (lock_of(str(ended.pid)), False)

broken = [f"{name}: {got} instead of {wanted}" for name, (got, wanted) in EXPECTED.items() if got != wanted]
for name in broken:
    print("FAILED", name)
print(f"{len(broken)} failed")
sys.exit(bool(broken))
