# SPDX-License-Identifier: GPL-3.0-or-later
"""Big downloads: several pieces at a time, carries on where it stopped (also after a restart), and never hangs in silence."""
import errno, json, os, threading, time, urllib.error, urllib.request

PIECE = 1 << 20          # bytes in one piece
AT_ONCE = 5              # pieces at a time
QUIET = 20               # seconds without a single byte: that connection is dead, start a new one
GIVE_UP = 180            # seconds without anything at all, from anyone: say so
HOPELESS = (errno.ENOSPC, errno.EDQUOT, errno.EROFS, errno.EACCES)


def _note(path):
    return path + ".json"


def so_far(path):
    """(bytes here, bytes in all) of a download under way, also one another program is doing. None = not started."""
    try:
        with open(_note(path), encoding="utf-8") as f:
            n = json.load(f)
        return sum(n["got"]), n["size"]
    except (OSError, ValueError, KeyError, TypeError):
        return None


def forget(path):
    for p in (path, _note(path), _note(path) + ".new"):
        try:
            os.remove(p)
        except OSError:
            pass


class Fetch:
    def __init__(self, url, path, agent, step=None, hold=None, lead=None):
        self.lead, self.only = lead, None         # what is wanted before the rest, see need()
        self.url, self.path, self.agent, self.step = url, path, agent, step or (lambda *_a: None)
        self.hold, self.held = hold or (lambda: False), False      # somebody waits for another download: let that one go first
        self.lock, self.stop, self.err = threading.Lock(), threading.Event(), None
        self.direct = None                       # where GitHub sent us: saves asking again for every piece
        self.moved = time.monotonic()            # when the last byte came
        self.trouble = False

    def ask(self, rng):
        r = urllib.request.Request(self.direct or self.url, headers={"User-Agent": self.agent, "Range": f"bytes={rng}"})
        try:
            return urllib.request.urlopen(r, timeout=QUIET)
        except Exception:
            self.direct = None                   # that address only lives for a while
            raise

    def again(self, e, n):
        """Something went wrong: is it worth another try? Waits a little if so."""
        if isinstance(e, urllib.error.HTTPError):
            if e.code < 500 and e.code not in (401, 403, 408, 416, 429):
                raise e
        elif getattr(e, "errno", None) in HOPELESS:
            raise e
        self.trouble = True
        if time.monotonic() - self.moved > GIVE_UP:
            raise e
        self.stop.wait(min(10, 0.5 * 2 ** min(n, 5)))

    def look(self):
        """How big is it, and can it be had in pieces?"""
        n = 0
        while True:
            try:
                with self.ask("0-0") as r:
                    self.direct = r.geturl()
                    tag = r.headers.get("ETag") or r.headers.get("Last-Modified") or ""
                    if r.status == 206:
                        return int(r.headers["Content-Range"].rsplit("/", 1)[1]), tag
                    return 0, tag                # no pieces here
            except Exception as e:
                self.again(e, n)
                n += 1
                self.step(0, 0, "retry")

    def run(self):
        self.step(0, 0, "connect")
        size, tag = self.look()
        if not size:
            return self.whole()
        count = (size + PIECE - 1) // PIECE
        self.got = [0] * count
        try:
            with open(_note(self.path), encoding="utf-8") as f:
                n = json.load(f)
            if (n["url"], n["size"], n["tag"], len(n["got"])) == (self.url, size, tag, count) and os.path.getsize(self.path) == size:
                self.got = [int(x) for x in n["got"]]
        except (OSError, ValueError, KeyError, TypeError):
            pass
        self.size, self.tag = size, tag
        if not sum(self.got):
            with open(self.path, "wb") as f:
                f.truncate(size)
        self.f = os.open(self.path, os.O_WRONLY)
        self.taken = [self.got[i] == self.length(i) for i in range(count)]
        try:
            if self.lead:
                self.lead(self.need, size)
                self.only = None
            self.go()
        finally:
            self.keep()
            os.close(self.f)
        self.step(size, size, "load")

    def need(self, spans):
        """Fetches these stretches [(from, to)] before anything else, and comes back when they are here."""
        self.only = {i for a, b in spans for i in range(max(0, a) // PIECE, (min(b, self.size) - 1) // PIECE + 1)}
        self.go()

    def go(self):
        mine = sorted(self.only) if self.only is not None else range(len(self.got))
        size = sum(self.length(i) for i in mine)
        team = [threading.Thread(target=self.work, daemon=True) for _ in range(min(AT_ONCE, sum(not self.taken[i] for i in mine)))]
        try:
            for t in team:
                t.start()
            kept = time.monotonic()
            while any(t.is_alive() for t in team):
                time.sleep(0.2)
                self.held = self.hold()
                self.step(sum(self.got[i] for i in mine), size, "wait" if self.held else "retry" if self.trouble and time.monotonic() - self.moved > 3 else "load")
                if time.monotonic() - kept > 1:
                    kept = time.monotonic()
                    self.keep()
        except BaseException:
            self.stop.set()
            raise
        finally:
            for t in team:
                if t.ident:
                    t.join(QUIET + 5)
        if self.err:
            raise self.err

    def free(self, i):
        return not self.taken[i] and (self.only is None or i in self.only)

    def length(self, i):
        return min(PIECE, self.size - i * PIECE)

    def keep(self):
        """What is here so far. The bytes first, then the note about them."""
        got = list(self.got)
        try:
            with open(_note(self.path) + ".new", "w", encoding="utf-8") as f:
                json.dump({"url": self.url, "size": self.size, "tag": self.tag, "got": got}, f)
            os.replace(_note(self.path) + ".new", _note(self.path))
        except OSError:
            pass

    def pick(self):
        """The longest stretch nobody is fetching: from its start, or from its middle if somebody is on their way into it."""
        best, i, n = None, 0, len(self.taken)
        while i < n:
            if not self.free(i):
                i += 1
                continue
            j = i + 1
            while j < n and self.free(j) and not self.got[j]:
                j += 1
            if not best or j - i > best[1] - best[0]:
                best = (i, j)
            i = j
        if not best:
            return None
        a, b = best
        if a and self.got[a - 1] < self.length(a - 1) and self.taken[a - 1]:
            a += (b - a) // 2
        self.taken[a] = True
        return a, b

    def work(self):
        try:
            while not self.stop.is_set():
                with self.lock:
                    run = self.pick()
                if not run:
                    return
                self.stretch(*run)
        except Exception as e:
            self.err = self.err or e
            self.stop.set()

    def stretch(self, i, last):
        """Pieces i … last - 1 over one connection, until somebody else has taken the next one."""
        n = 0
        while not self.stop.is_set():
            if self.held:
                self.moved = time.monotonic()
                self.stop.wait(0.3)
                continue
            at, end = i * PIECE + self.got[i], (last - 1) * PIECE + self.length(last - 1)
            try:
                with self.ask(f"{at}-{end - 1}") as r:
                    if r.status != 206 or not (r.headers.get("Content-Range") or "").startswith(f"bytes {at}-"):
                        raise OSError("not the piece we asked for")
                    self.direct = r.geturl()
                    while not self.stop.is_set() and not self.held:
                        b = r.read1(min(1 << 17, self.length(i) - self.got[i]))
                        if not b:
                            raise OSError("cut off")
                        os.pwrite(self.f, b, i * PIECE + self.got[i])
                        self.got[i] += len(b)
                        self.moved, self.trouble, n = time.monotonic(), False, 0
                        if self.got[i] == self.length(i):
                            with self.lock:
                                if i + 1 >= last or self.taken[i + 1]:
                                    return
                                i += 1
                                self.taken[i] = True
            except Exception as e:
                if self.stop.is_set():
                    return
                self.again(e, n)
                n += 1

    def whole(self):
        """A server (or something in between) that only gives all of it at once."""
        n = 0
        while True:
            try:
                r = urllib.request.Request(self.url, headers={"User-Agent": self.agent})
                with urllib.request.urlopen(r, timeout=QUIET) as r, open(self.path, "wb") as f:
                    size, got = int(r.headers.get("Content-Length") or 0), 0
                    while b := r.read1(1 << 17):
                        f.write(b)
                        got += len(b)
                        self.moved = time.monotonic()
                        self.step(got, size, "load")
                    if got < size:
                        raise OSError("cut off")
                    return
            except Exception as e:
                n += 1
                if n > 5:
                    raise
                self.again(e, n)
                self.step(0, 0, "retry")


def fetch(url, path, agent, step=None, hold=None, lead=None):
    """step(bytes here, bytes in all, "connect" | "load" | "retry" | "wait"); hold() = pause for now?
    lead(need, size): called first; need([(from, to)]) fetches just those bytes into the file."""
    Fetch(url, path, agent, step, hold, lead).run()
