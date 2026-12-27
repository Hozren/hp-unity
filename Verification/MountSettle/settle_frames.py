import re
import sys

TRACE = re.compile(
    r"f=(\d+).*body=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) grounded=(\w+) mount=(\w+) "
    r"model=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) root=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) "
    r"motion=(\w+) feet=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)")

for path in sys.argv[1:]:
    lines = open(path, encoding="utf-8", errors="replace").read().splitlines()
    begin = next((i for i, line in enumerate(lines) if line.startswith("MOUNT begin")), None)
    if begin is None:
        continue
    print("===", path)
    print(lines[begin])
    traces = []
    for line in lines[begin:]:
        if line.startswith("MTRACE"):
            m = TRACE.search(line)
            if m:
                traces.append(m.groups())
    last_true = max(i for i, t in enumerate(traces) if t[5] == "True")
    first_false = next(i for i, t in enumerate(traces) if i > last_true and t[5] == "False")
    for t in traces[max(0, first_false - 6):first_false + 16]:
        print("f=%s bodyY=%s gr=%s mount=%s modelY=%s rootY=%s motion=%s feetY=%s" %
              (t[0], t[2], t[4], t[5], t[7], t[10], t[12], t[14]))
