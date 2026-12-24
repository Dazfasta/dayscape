"""The helper's heavier jobs. dayscape-helper (C, tiny) starts this for one job at a time, then it's gone again:
  start        print the menu texts, remember today's screens
  mode <m>     dynamic / day / night
  refit        screens changed: make the pictures fit (only if they really changed)
  tick         Plasma: show the picture for now, print the seconds until the next one
  today        make the rest of the day's pictures, gently, after the window has shown the first one"""
import json, os, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import core

SHAPE = os.path.join(core.CACHE, "screens.json")


def shape():
    try:
        return [[s["name"], s["x"], s["y"], s["w"], s["h"]] for s in core.screens()]
    except Exception:
        return None


def remember(sh):
    if not sh or sh[0][0] == core.NOWHERE:
        return                                   # not known yet: better the ones from last time
    os.makedirs(core.CACHE, exist_ok=True)
    with open(SHAPE, "w") as f:
        json.dump(sh, f)


def start():
    from i18n import _
    print("\n".join([_("Open Dayscape"), _("Wallpaper"), _("Dynamic – follows the sun"), _("Day"), _("Night"), _("Quit")]),
          flush=True)
    remember(shape())


def mode(m):
    c = core.load()
    if c.get("mode", "dynamic") != m:
        c["mode"] = m
        core.save(c)
        core.apply(c)


def refit():
    import fcntl
    os.makedirs(core.CACHE, exist_ok=True)
    one = open(SHAPE + ".lock", "w")
    try:
        fcntl.flock(one, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except OSError:
        return                                   # another one is waiting for the game already
    core.wait_for_game()                         # a game may change the resolution, and change it back
    one.close()
    new = shape()
    try:
        with open(SHAPE) as f:
            old = json.load(f)
    except (OSError, ValueError):
        old = None
    if new and new[0][0] != core.NOWHERE and new != old:
        remember(new)
        c = core.load()
        if c.get("active"):
            core.apply(c)


def today():
    os.nice(10)
    c = core.load()
    if c.get("active"):
        core.apply(c)


def tick():
    import kde
    plan = kde.load_plan()
    if not plan:
        return
    if core.gaming():                            # never in the middle of a game: look again in a minute
        print(60)
        return
    n = core.sun.now()
    sec = n.hour * 3600 + n.minute * 60 + n.second
    try:
        want, c = kde.wanted(plan, sec), core.load()
        files = kde.files_for(plan, want, c)
        kde.set_images(files)
        lock = kde.lock_for(plan, want, c, files) if plan.get("lock", True) else None
        if lock:
            kde.set_lock(lock)
    except Exception as e:
        print("dayscape:", e, file=sys.stderr)
        print(20)                                # just logged in, Plasma isn't up yet: again soon, not at the next picture
        return
    print(int(kde.next_change(plan, sec) or 0))


if __name__ == "__main__":
    job, args = sys.argv[1], sys.argv[2:]
    {"start": start, "mode": mode, "refit": refit, "tick": tick, "today": today}[job](*args)
