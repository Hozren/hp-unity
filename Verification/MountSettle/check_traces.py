"""Check that the rendered root bone does not jump when a ledge mount ends.

The QA driver emits MTRACE lines only when HP2_MOUNT_TRACE is set.  The rendered
root bone is the last root= (x, y, z) component in each trace line.
"""
import re
import sys

TRACE = re.compile(
    r"f=(\d+).*body=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) grounded=(\w+) mount=(\w+) "
    r"model=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) root=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) "
    r"motion=(\w+) feet=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)")
BEGIN = re.compile(r"^MOUNT begin clip=(\S+) height=([-\d.]+) start=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\) dest=\(([-\d.]+), ([-\d.]+), ([-\d.]+)\)")
MAX_RISE = .2  # metres per rendered frame


def check(path):
    lines = open(path, encoding="utf-8", errors="replace").read().splitlines()
    begin_index = next((i for i, line in enumerate(lines) if BEGIN.match(line)), None)
    if begin_index is None:
        raise SystemExit(f"{path}: no MOUNT begin")
    match = BEGIN.match(lines[begin_index])
    clip = match.group(1)
    dest_y = float(match.group(7))
    traces = []
    for line in lines[begin_index:]:
        if line.startswith("MTRACE"):
            parsed = TRACE.search(line)
            if parsed:
                traces.append(parsed.groups())
    if not traces:
        raise SystemExit(f"{path}: no MTRACE lines (set HP2_MOUNT_TRACE=1 before launching)")
    last_true = max(i for i, trace in enumerate(traces) if trace[5] == "True")
    if not any(trace[5] == "False" for trace in traces[last_true + 1:]):
        raise SystemExit(f"FAIL {path}: mount did not finish before the route stopped")
    first_false = next(i for i, trace in enumerate(traces) if i > last_true and trace[5] == "False")
    first = max(0, last_true - 25)
    window = traces[first:first_false + 15]
    root_rises = [float(window[i][10]) - float(window[i - 1][10]) for i in range(1, len(window))]
    model_rises = [float(window[i][7]) - float(window[i - 1][7]) for i in range(1, len(window))]
    body_rises = [float(window[i][2]) - float(window[i - 1][2]) for i in range(1, len(window))]
    final_root = traces[-1][10]
    final_body = traces[-1][2]
    print(f"{path}")
    print(f"  clip={clip} dest_y={dest_y:.3f} final_body_y={final_body} final_root_y={final_root}")
    print(f"  max_root_rise={max(root_rises):.4f} max_model_rise={max(model_rises):.4f} max_body_rise={max(body_rises):.4f}")
    post = traces[first_false:first_false + 15]
    post_root_rises = [float(post[i][10]) - float(post[i - 1][10]) for i in range(1, len(post))]
    print(f"  post_mount_root_rise={max(post_root_rises) if post_root_rises else 0.0:.4f}")
    locomotion = any(trace[12] != "Idle" for trace in post)
    if locomotion and len(post) > 1:
        print(f"  post_mount_root_step={float(post[1][10]) - float(post[0][10]):.4f} " +
              f"post_mount_max_down={min(post_root_rises):.4f}")
    # The settle frames are the mount frames already playing the Idle pose.
    settle = [trace for trace in traces[:first_false] if trace[5] == "True" and trace[12] == "Idle"]
    settle_change = float(traces[first_false][10]) - float(settle[0][10]) if settle else 0.0
    print(f"  settle_root_shift={settle_change:.4f}")
    grounded_after = next((trace for trace in traces[first_false:] if trace[4] == "True"), None)
    if grounded_after is None:
        raise SystemExit(f"FAIL {path}: player never grounded after the mount")
    grounded_index = traces.index(grounded_after)
    print(f"  grounded_after_mount={grounded_after[0]} motion={grounded_after[12]} " +
          f"body_y={grounded_after[2]} root_y={grounded_after[10]}")
    if grounded_after[12] == "Land":
        raise SystemExit(f"FAIL {path}: landing animation started after the mount")
    for trace in window:
        print("  f=%s mount=%s bodyY=%s modelY=%s rootY=%s feetY=%s motion=%s" %
              (trace[0], trace[5], trace[2], trace[7], trace[10], trace[14], trace[12]))
    # modelY includes the internal feet compensation (it slides during the
    # settle); the skinned mesh follows the root bone, which is the check.
    if max(root_rises) > MAX_RISE:
        raise SystemExit(f"FAIL {path}: rendered character jumps at mount end")
    if locomotion:
        # The player kept walking/running after the mount. The first locomotion
        # pose must blend in rather than replace Idle in a single frame.
        if len(post) > 1 and float(post[1][10]) - float(post[0][10]) < -.02:
            raise SystemExit(f"FAIL {path}: locomotion starts with a downward snap")
        if post_root_rises and min(post_root_rises) < -.06:
            raise SystemExit(f"FAIL {path}: rendered character snaps down after the mount")
    elif post_root_rises and max(post_root_rises) > .02:
        raise SystemExit(f"FAIL {path}: rendered character twitches after the mount")
    if abs(settle_change) > .05:
        raise SystemExit(f"FAIL {path}: rendered character snaps vertically while settling into Idle")
    if not locomotion and abs(float(final_body) - dest_y) > .1:
        raise SystemExit(f"FAIL {path}: player did not finish at the ledge destination")
    print("  PASS")


for arg in sys.argv[1:]:
    check(arg)
