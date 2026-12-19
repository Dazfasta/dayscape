"""Updates from GitHub.
Installed with install.sh (home folder): replaces itself, no password needed.
Installed from the .deb/.rpm: downloads the new package and installs it (asks for the password once)."""
import json, os, shutil, subprocess, tarfile, tempfile, time, urllib.request

REPO = "Dazfasta/dayscape"
# Where the Feedback window sends its text (a form with three fields: message, contact, computer) – empty = GitHub
FEEDBACK_URL = "https://docs.google.com/forms/d/e/1FAIpQLSe7X_HzXuIap6lzgyjodCYf02c7m1qS-5pnpk7knbPGpCjZXg/formResponse"
FEEDBACK_FIELDS = ("entry.508560297", "entry.200887520", "entry.988882601")
DONATE_URL = "https://ko-fi.com/dazfasta"              # the Donate item appears when this is set
CACHE = os.path.expanduser("~/.cache/dayscape/update.json")
DEST = os.path.expanduser("~/.local/lib/dayscape")      # install.sh puts the code here (themes live elsewhere)
BIN = os.path.expanduser("~/.local/bin/dayscape")
HERE = os.path.dirname(os.path.abspath(__file__))


def _ver(v):
    try:
        return tuple(int(x) for x in v.strip().lstrip("v").split(".")[:3])
    except ValueError:
        return (0,)


answered = True             # did GitHub answer the last time we asked?


def newer_version(current, force=False):
    """-> the newest version on GitHub if newer than current, else None.
    Asks GitHub at most every 3 hours (cached) unless force – costs nothing on a slow computer."""
    global answered
    try:
        with open(CACHE) as f:
            c = json.load(f)
    except (OSError, ValueError):
        c = {}
    if force or time.time() - c.get("at", 0) > 3 * 3600:
        try:
            req = urllib.request.Request(f"https://api.github.com/repos/{REPO}/releases/latest",
                                         headers={"User-Agent": "Dayscape", "Accept": "application/vnd.github+json"})
            with urllib.request.urlopen(req, timeout=6) as r:
                c = {"at": time.time(), "latest": json.load(r).get("tag_name", "").lstrip("v")}
            answered = True
        except Exception:
            answered = False
            c = {"at": time.time() - 2 * 3600, "latest": c.get("latest")}  # offline: try again in an hour
        try:
            os.makedirs(os.path.dirname(CACHE), exist_ok=True)
            with open(CACHE, "w") as f:
                json.dump(c, f)
        except OSError:
            pass
    latest = c.get("latest") or ""
    return latest if latest and _ver(latest) > _ver(current) else None


def self_installed():
    """True when this copy came from install.sh (~/.local/lib/dayscape) and can replace itself."""
    return os.path.realpath(HERE).startswith(os.path.realpath(DEST) + os.sep)


PKG_DIR = "/usr/share/dayscape"


def package_kind():
    """'deb' or 'rpm' when this copy came from our package (/usr/share/dayscape), else None."""
    if not os.path.realpath(HERE).startswith(PKG_DIR + os.sep):
        return None
    if shutil.which("dpkg") and subprocess.run(["dpkg", "-S", PKG_DIR], capture_output=True).returncode == 0:
        return "deb"
    if shutil.which("rpm") and subprocess.run(["rpm", "-qf", PKG_DIR], capture_output=True).returncode == 0:
        return "rpm"
    return None


def can_update():
    return self_installed() or package_kind() is not None


def _download(url, dest, progress):
    with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Dayscape"}),
                                timeout=30) as r, open(dest, "wb") as f:
        total, got = int(r.headers.get("Content-Length") or 0), 0
        while chunk := r.read(65536):
            f.write(chunk)
            got += len(chunk)
            progress(got / total if total else None, "download")


def _update_package(kind, ver, progress):
    tmp = tempfile.mkdtemp(prefix="dayscape-update-")
    try:
        name = f"dayscape_{ver}_all.deb" if kind == "deb" else f"dayscape-{ver}-1.noarch.rpm"
        path = os.path.join(tmp, name)
        _download(f"https://github.com/{REPO}/releases/download/v{ver}/{name}", path, progress)
        os.chmod(tmp, 0o755)               # the package tool runs as root but may drop rights (apt's _apt user)
        os.chmod(path, 0o644)
        progress(None, "install")
        if kind == "deb":
            cmd = ["apt-get", "install", "-y", path]
        elif shutil.which("zypper"):
            cmd = ["zypper", "--non-interactive", "install", "--allow-unsigned-rpm", path]
        else:
            cmd = ["dnf", "install", "-y", path]
        return subprocess.run(["pkexec"] + cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                              timeout=600).returncode == 0
    except Exception:
        return False
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def update(ver, progress):
    """Downloads version ver and installs it with its own install.sh. progress(fraction or None, step).
    -> True on success."""
    kind = package_kind()
    if kind:
        return _update_package(kind, ver, progress)
    tmp = tempfile.mkdtemp(prefix="dayscape-update-")
    try:
        url = f"https://github.com/{REPO}/archive/refs/tags/v{ver}.tar.gz"
        tgz = os.path.join(tmp, "src.tar.gz")
        with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "Dayscape"}),
                                    timeout=30) as r, open(tgz, "wb") as f:
            total, got = int(r.headers.get("Content-Length") or 0), 0
            while chunk := r.read(65536):
                f.write(chunk)
                got += len(chunk)
                progress(got / total if total else None, "download")
        with tarfile.open(tgz) as t:
            try:
                t.extractall(tmp, filter="data")
            except TypeError:  # Python without extraction filters
                t.extractall(tmp)
        src = next(os.path.join(tmp, n) for n in os.listdir(tmp) if os.path.isdir(os.path.join(tmp, n)))
        progress(None, "install")
        return subprocess.run(["sh", os.path.join(src, "install.sh")], stdout=subprocess.DEVNULL,
                              stderr=subprocess.DEVNULL, timeout=300).returncode == 0
    except Exception:
        return False
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def restart():
    """Starts the new version a moment after this one has closed."""
    exe = "dayscape" if package_kind() else BIN
    subprocess.Popen(["sh", "-c", f'sleep 1; exec "{exe}"'], start_new_session=True)


def send_feedback(text, contact, info):
    """Posts the text to the form. Raises if it didn't get through."""
    import urllib.parse
    data = urllib.parse.urlencode(dict(zip(FEEDBACK_FIELDS, (text, contact, info)))).encode()
    with urllib.request.urlopen(urllib.request.Request(FEEDBACK_URL, data, {"User-Agent": "Dayscape"}), timeout=20) as r:
        if r.status != 200:
            raise OSError(r.status)
