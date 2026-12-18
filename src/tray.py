#!/usr/bin/env python3
"""Dayscape's little helper while it's on. It only waits – for clicks on its top-bar icon (Open · Dynamic /
Day / Night · Quit) and for screens being plugged in or out, so the wallpaper fits the new screens at once.
The wallpaper itself is GNOME's job, so this costs nothing while it sits there."""
import os, subprocess, sys, threading

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import core
from i18n import _

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gdk, Gio, GLib, Gtk
try:
    gi.require_version("AyatanaAppIndicator3", "0.1")
    from gi.repository import AyatanaAppIndicator3 as AI
except (ValueError, ImportError):
    gi.require_version("AppIndicator3", "0.1")
    from gi.repository import AppIndicator3 as AI

ICONS = {"dynamic": "weather-few-clouds-symbolic", "day": "weather-clear-symbolic", "night": "weather-clear-night-symbolic"}
HERE = os.path.dirname(os.path.abspath(__file__))


class Tray(Gtk.Application):
    def __init__(self):
        super().__init__(application_id=core.APP_ID + ".Tray")
        self.hold_ = False

    def do_activate(self):
        if self.hold_:
            return
        self.hold()                       # no window – stay alive for the icon
        self.hold_ = True
        c = core.load()
        self.ind = AI.Indicator.new("dayscape", ICONS.get(c.get("mode", "dynamic")), AI.IndicatorCategory.APPLICATION_STATUS)

        self.ind.set_title("Dayscape")
        m = Gtk.Menu()
        o = Gtk.MenuItem(label=_("Open Dayscape"))
        o.connect("activate", lambda *_a: subprocess.Popen([sys.executable, "-I", os.path.join(HERE, "app.py")]))
        m.append(o)
        self.ind.set_secondary_activate_target(o)       # middle/double click opens too
        m.append(Gtk.SeparatorMenuItem())
        head = Gtk.MenuItem(label=_("Wallpaper"), sensitive=False)
        m.append(head)
        self.radios, group = {}, None
        for key, label in (("dynamic", _("Dynamic – follows the sun")), ("day", _("Day")), ("night", _("Night"))):
            r = Gtk.RadioMenuItem.new_with_label_from_widget(group, label)
            group = group or r
            r.connect("toggled", lambda w, k=key: w.get_active() and self.set_mode(k))
            self.radios[key] = r
            m.append(r)
        m.append(Gtk.SeparatorMenuItem())
        q = Gtk.MenuItem(label=_("Quit"))
        q.connect("activate", lambda *_a: self.quit_all())
        m.append(q)
        m.show_all()
        self.ind.set_menu(m)
        if not core.load().get("active"):
            self.quit()
            return
        self.sync()
        # the window may change things too: follow the settings file (no polling)
        self.mon = Gio.File.new_for_path(core.CONF).monitor_file(Gio.FileMonitorFlags.NONE, None)
        self.mon.connect("changed", lambda *_a: GLib.timeout_add(200, self.sync))
        # screens plugged in or out: Mutter tells us (no polling)
        self.layout = self.shape()
        self._plug = None
        Gio.bus_get_sync(Gio.BusType.SESSION).signal_subscribe(
            "org.gnome.Mutter.DisplayConfig", "org.gnome.Mutter.DisplayConfig", "MonitorsChanged",
            "/org/gnome/Mutter/DisplayConfig", None, Gio.DBusSignalFlags.NONE, self.on_monitors)
        Gdk.Screen.get_default().connect("monitors-changed", self.on_monitors)     # any desktop (Plasma too)
        if core.desktop() == "kde":
            import kde
            self.kde, self._kde_timer, self._shown = kde, None, None
            self.pmon = Gio.File.new_for_path(kde.PLAN).monitor_file(Gio.FileMonitorFlags.NONE, None)
            self.pmon.connect("changed", lambda *_a: GLib.timeout_add(300, self.kde_tick))
            self.kde_tick()

    def kde_tick(self):
        """Plasma: show the picture for right now, then sleep until the next change."""
        k = self.kde
        if self._kde_timer:
            GLib.source_remove(self._kde_timer)
            self._kde_timer = None
        plan = k.load_plan()
        if not plan:
            return False
        n = core.sun.now()
        sec = n.hour * 3600 + n.minute * 60 + n.second
        want = k.wanted(plan, sec)
        if want != self._shown:
            try:
                c = core.load()
                files = k.files_for(plan, want, c)
                k.set_images(files)
                if plan.get("lock", True):
                    k.set_lock(next(iter(files.values())))
                self._shown = want
            except Exception as e:
                print("dayscape:", e, file=sys.stderr)
        wait = k.next_change(plan, sec)
        if wait:
            self._kde_timer = GLib.timeout_add_seconds(max(5, int(wait)), self.kde_tick)
        return False

    @staticmethod
    def shape():
        try:
            return [(s["name"], s["x"], s["y"], s["w"], s["h"]) for s in core.screens()]
        except Exception:
            return None

    def on_monitors(self, *_a):
        if self._plug:
            GLib.source_remove(self._plug)
        self._plug = GLib.timeout_add(2000, self.refit)      # wait until the screens have settled

    def refit(self):
        self._plug = None
        new = self.shape()
        if new and new != self.layout:
            self.layout = new
            c = core.load()
            if c.get("active"):
                threading.Thread(target=core.apply, args=(c,), daemon=True).start()
        return False

    def sync(self):
        c = core.load()
        if not c.get("active"):
            self.quit()                   # Dayscape turned off
            return False
        self.ind.set_status(AI.IndicatorStatus.ACTIVE if c.get("tray", True) else AI.IndicatorStatus.PASSIVE)
        mode = c.get("mode", "dynamic")
        self._syncing = True
        if mode in self.radios:
            self.radios[mode].set_active(True)
        self._syncing = False
        self.ind.set_icon_full(ICONS.get(mode, ICONS["day"]), "Dayscape")
        return False

    def set_mode(self, mode):
        if getattr(self, "_syncing", False):
            return
        c = core.load()
        if c.get("mode", "dynamic") == mode:
            return
        c["mode"] = mode
        core.save(c)
        threading.Thread(target=core.apply, args=(c,), daemon=True).start()

    def quit_all(self):
        """Quit = Dayscape off: your old wallpaper back, no icon, nothing at login."""
        core.turn_off()
        self.quit()


if __name__ == "__main__":
    sys.exit(Tray().run([]))
