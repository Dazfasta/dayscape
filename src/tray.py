#!/usr/bin/env python3
"""Dayscape's little helper while it's on. It only waits – for clicks on its top-bar icon (Open · Dynamic /
Day / Night · Quit) and for screens being plugged in or out, so the wallpaper fits the new screens at once.
On GNOME the wallpaper itself is GNOME's job; on Plasma this helper sets each picture at the right moment.

No GTK: the icon talks to the top bar straight over D-Bus (StatusNotifierItem + dbusmenu), so the helper
stays tiny and sleeps between events – no timers, no polling."""
import os, platform, subprocess, sys, threading

if __name__ == "__main__":
    # the same helper in C (about 7 MB instead of 36): use it where it runs, otherwise carry on here
    _src = os.path.dirname(os.path.abspath(__file__))
    _bin = os.path.join(_src, "dayscape-helper-" + platform.machine())
    try:
        if subprocess.run([_bin, "--check"], capture_output=True, timeout=5).returncode == 0:
            os.execv(_bin, [_bin, _src])
    except (OSError, subprocess.SubprocessError):
        pass

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import core
from i18n import _

from gi.repository import Gio, GLib

ICONS = {"dynamic": "weather-few-clouds-symbolic", "day": "weather-clear-symbolic", "night": "weather-clear-night-symbolic"}
HERE = os.path.dirname(os.path.abspath(__file__))

SNI_XML = """<node><interface name="org.kde.StatusNotifierItem">
<property name="Category" type="s" access="read"/><property name="Id" type="s" access="read"/>
<property name="Title" type="s" access="read"/><property name="Status" type="s" access="read"/>
<property name="IconName" type="s" access="read"/><property name="ToolTip" type="(sa(iiay)ss)" access="read"/>
<property name="ItemIsMenu" type="b" access="read"/><property name="Menu" type="o" access="read"/>
<method name="Activate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
<method name="SecondaryActivate"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
<method name="ContextMenu"><arg type="i" direction="in"/><arg type="i" direction="in"/></method>
<method name="Scroll"><arg type="i" direction="in"/><arg type="s" direction="in"/></method>
<signal name="NewIcon"/><signal name="NewStatus"><arg type="s"/></signal><signal name="NewToolTip"/>
</interface></node>"""

MENU_XML = """<node><interface name="com.canonical.dbusmenu">
<property name="Version" type="u" access="read"/><property name="Status" type="s" access="read"/>
<property name="TextDirection" type="s" access="read"/><property name="IconThemePath" type="as" access="read"/>
<method name="GetLayout"><arg type="i" direction="in"/><arg type="i" direction="in"/><arg type="as" direction="in"/>
<arg type="u" direction="out"/><arg type="(ia{sv}av)" direction="out"/></method>
<method name="GetGroupProperties"><arg type="ai" direction="in"/><arg type="as" direction="in"/>
<arg type="a(ia{sv})" direction="out"/></method>
<method name="GetProperty"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="out"/></method>
<method name="Event"><arg type="i" direction="in"/><arg type="s" direction="in"/><arg type="v" direction="in"/>
<arg type="u" direction="in"/></method>
<method name="EventGroup"><arg type="a(isvu)" direction="in"/><arg type="ai" direction="out"/></method>
<method name="AboutToShow"><arg type="i" direction="in"/><arg type="b" direction="out"/></method>
<method name="AboutToShowGroup"><arg type="ai" direction="in"/><arg type="ai" direction="out"/><arg type="ai" direction="out"/></method>
<signal name="LayoutUpdated"><arg type="u"/><arg type="i"/></signal>
<signal name="ItemsPropertiesUpdated"><arg type="a(ia{sv})"/><arg type="a(ias)"/></signal>
</interface></node>"""


class Helper(Gio.Application):
    def __init__(self):
        super().__init__(application_id=core.APP_ID + ".Tray", flags=Gio.ApplicationFlags.DEFAULT_FLAGS)
        self.started = False
        self.mode, self.visible, self.rev = "dynamic", True, 1

    def do_activate(self):
        if self.started:
            return
        self.started = True
        self.hold()                                   # no window – stay alive for the icon
        c = core.load()
        if not c.get("active"):
            self.quit()
            return
        self.bus = Gio.bus_get_sync(Gio.BusType.SESSION)
        self.start_icon()
        self.sync()
        # the window may change things too: follow the settings file (no polling)
        self.mon = Gio.File.new_for_path(core.CONF).monitor_file(Gio.FileMonitorFlags.NONE, None)
        self.mon.connect("changed", lambda *_a: GLib.timeout_add(200, self.sync))
        # screens plugged in or out: the desktop tells us
        self.layout = self.shape()
        self._plug = None
        self.bus.signal_subscribe(None, "org.gnome.Mutter.DisplayConfig", "MonitorsChanged",
                                  None, None, Gio.DBusSignalFlags.NONE, self.on_monitors)
        self.bus.signal_subscribe(None, "org.kde.kscreen.Backend", "configChanged",
                                  None, None, Gio.DBusSignalFlags.NONE, self.on_monitors)
        if core.desktop() == "kde":
            import kde
            self.kde, self._kde_timer, self._shown = kde, None, None
            self.pmon = Gio.File.new_for_path(kde.PLAN).monitor_file(Gio.FileMonitorFlags.NONE, None)
            self.pmon.connect("changed", lambda *_a: GLib.timeout_add(300, self.kde_tick))
            # Plasma 6 sends no signal about screens, but KWin writes every change to this file
            self.omon = Gio.File.new_for_path(os.path.join(os.path.dirname(core.CONF_DIR), "kwinoutputconfig.json")
                                              ).monitor_file(Gio.FileMonitorFlags.NONE, None)
            self.omon.connect("changed", self.on_monitors)
            try:                                  # timers stand still while the computer sleeps: look again when it wakes up
                self.system = Gio.bus_get_sync(Gio.BusType.SYSTEM)
                self.system.signal_subscribe("org.freedesktop.login1", "org.freedesktop.login1.Manager", "PrepareForSleep", None, None,
                                             Gio.DBusSignalFlags.NONE, lambda *a: None if a[5].unpack()[0] else self.kde_tick())
            except GLib.Error:
                pass
            self.kde_tick()

    # ---------- the top-bar icon (StatusNotifierItem) ----------
    def start_icon(self):
        sni = Gio.DBusNodeInfo.new_for_xml(SNI_XML).interfaces[0]
        menu = Gio.DBusNodeInfo.new_for_xml(MENU_XML).interfaces[0]
        self.bus.register_object("/StatusNotifierItem", sni, self.sni_call, self.sni_prop, None)
        self.bus.register_object("/MenuBar", menu, self.menu_call, self.menu_prop, None)
        self.name = f"org.kde.StatusNotifierItem-{os.getpid()}-1"
        Gio.bus_own_name_on_connection(self.bus, self.name, Gio.BusNameOwnerFlags.NONE, None, None)
        # (re)register whenever a top bar that shows such icons appears – e.g. after the shell restarts
        Gio.bus_watch_name_on_connection(self.bus, "org.kde.StatusNotifierWatcher", Gio.BusNameWatcherFlags.NONE,
                                         lambda *_a: self.register(), None)

    def register(self):
        self.bus.call("org.kde.StatusNotifierWatcher", "/StatusNotifierWatcher", "org.kde.StatusNotifierWatcher",
                      "RegisterStatusNotifierItem", GLib.Variant("(s)", (self.name,)), None,
                      Gio.DBusCallFlags.NONE, -1, None, None, None)

    def sni_prop(self, _c, _s, _p, _i, prop):
        icon = ICONS.get(self.mode, ICONS["day"])
        return {"Category": GLib.Variant("s", "ApplicationStatus"), "Id": GLib.Variant("s", "dayscape"),
                "Title": GLib.Variant("s", "Dayscape"),
                "Status": GLib.Variant("s", "Active" if self.visible else "Passive"),
                "IconName": GLib.Variant("s", icon),
                "ToolTip": GLib.Variant("(sa(iiay)ss)", (icon, [], "Dayscape", "")),
                "ItemIsMenu": GLib.Variant("b", True), "Menu": GLib.Variant("o", "/MenuBar")}.get(prop)

    def sni_call(self, _c, _s, _p, _i, method, _args, inv):
        if method in ("Activate", "SecondaryActivate"):
            self.open_app()
        inv.return_value(None)

    def items(self):
        """(id, label, kind, enabled, checked) – kind: '' normal, 'sep', 'radio'."""
        return [(1, _("Open Dayscape"), "", True, False), (2, "", "sep", True, False),
                (3, _("Wallpaper"), "", False, False),
                (4, _("Dynamic – follows the sun"), "radio", True, self.mode == "dynamic"),
                (5, _("Day"), "radio", True, self.mode == "day"),
                (6, _("Night"), "radio", True, self.mode == "night"),
                (7, "", "sep", True, False), (8, _("Quit"), "", True, False)]

    @staticmethod
    def props(item):
        _id, label, kind, enabled, checked = item
        if kind == "sep":
            return {"type": GLib.Variant("s", "separator")}
        p = {"label": GLib.Variant("s", label), "enabled": GLib.Variant("b", enabled), "visible": GLib.Variant("b", True)}
        if kind == "radio":
            p["toggle-type"] = GLib.Variant("s", "radio")
            p["toggle-state"] = GLib.Variant("i", 1 if checked else 0)
        return p

    def menu_prop(self, _c, _s, _p, _i, prop):
        return {"Version": GLib.Variant("u", 3), "Status": GLib.Variant("s", "normal"),
                "TextDirection": GLib.Variant("s", "ltr"), "IconThemePath": GLib.Variant("as", [])}.get(prop)

    def menu_call(self, _c, _s, _p, _i, method, args, inv):
        items = self.items()
        if method == "GetLayout":
            kids = [GLib.Variant("(ia{sv}av)", (i[0], self.props(i), [])) for i in items]
            inv.return_value(GLib.Variant("(u(ia{sv}av))", (self.rev, (0, {"children-display": GLib.Variant("s", "submenu")}, kids))))
        elif method == "GetGroupProperties":
            ids = args[0]
            inv.return_value(GLib.Variant("(a(ia{sv}))", ([(i[0], self.props(i)) for i in items if not ids or i[0] in ids],)))
        elif method == "GetProperty":
            p = next((self.props(i) for i in items if i[0] == args[0]), {})
            inv.return_value(GLib.Variant("(v)", (p.get(args[1], GLib.Variant("s", "")),)))
        elif method == "Event":
            if args[1] == "clicked":
                GLib.idle_add(self.clicked, args[0])
            inv.return_value(None)
        elif method == "EventGroup":
            for ident, ev, _d, _t in args[0]:
                if ev == "clicked":
                    GLib.idle_add(self.clicked, ident)
            inv.return_value(GLib.Variant("(ai)", ([],)))
        elif method == "AboutToShow":
            inv.return_value(GLib.Variant("(b)", (False,)))
        elif method == "AboutToShowGroup":
            inv.return_value(GLib.Variant("(aiai)", ([], [])))
        else:
            inv.return_value(None)

    def clicked(self, ident):
        if ident == 1:
            self.open_app()
        elif ident in (4, 5, 6):
            self.set_mode({4: "dynamic", 5: "day", 6: "night"}[ident])
        elif ident == 8:
            self.quit_all()
        return False

    def refresh_icon(self):
        self.rev += 1
        for sig, args in (("NewIcon", None), ("NewStatus", GLib.Variant("(s)", ("Active" if self.visible else "Passive",))),
                          ("NewToolTip", None)):
            self.bus.emit_signal(None, "/StatusNotifierItem", "org.kde.StatusNotifierItem", sig, args)
        self.bus.emit_signal(None, "/MenuBar", "com.canonical.dbusmenu", "LayoutUpdated", GLib.Variant("(ui)", (self.rev, 0)))

    def open_app(self):
        subprocess.Popen([sys.executable, "-I", os.path.join(HERE, "app.py")], start_new_session=True)

    # ---------- Plasma: set each picture at the right moment ----------
    def kde_tick(self):
        """Show the picture for right now, then sleep until the next change."""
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
                lock = k.lock_for(plan, want, c, files) if plan.get("lock", True) else None
                if lock:
                    k.set_lock(lock)
                self._shown = want
                k.drop_old_steps([*files.values(), lock])
            except Exception as e:
                print("dayscape:", e, file=sys.stderr)
        wait = k.next_change(plan, sec) if self._shown == want else 20      # Plasma wasn't ready: again soon
        if wait:
            self._kde_timer = GLib.timeout_add_seconds(max(5, min(600, int(wait))), self.kde_tick)      # never longer: it stands still while the computer sleeps
        return False

    # ---------- screens plugged in or out ----------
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

    # ---------- settings ----------
    def sync(self):
        c = core.load()
        if not c.get("active"):
            self.quit()                   # Dayscape turned off
            return False
        mode, vis = c.get("mode", "dynamic"), c.get("tray", True)
        if (mode, vis) != (self.mode, self.visible) or self.rev == 1:
            self.mode, self.visible = mode, vis
            self.refresh_icon()
        return False

    def set_mode(self, mode):
        c = core.load()
        if c.get("mode", "dynamic") == mode:
            return
        c["mode"] = mode
        core.save(c)
        self.mode = mode
        self.refresh_icon()
        threading.Thread(target=core.apply, args=(c,), daemon=True).start()

    def quit_all(self):
        """Window and icon close, the wallpaper stays. Dayscape itself is turned off in the window's settings."""
        try:                                        # only if the window is running: this must not start it
            bus = Gio.bus_get_sync(Gio.BusType.SESSION, None)
            bus.call_sync(core.APP_ID, "/" + core.APP_ID.replace(".", "/"), "org.gtk.Actions", "Activate",
                          GLib.Variant("(sava{sv})", ("quit", [], {})), None, Gio.DBusCallFlags.NO_AUTO_START, 2000, None)
        except GLib.Error:
            pass
        self.quit()


if __name__ == "__main__":
    sys.exit(Helper().run([]))
