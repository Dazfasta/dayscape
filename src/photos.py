"""Your own pictures: drop them in, then let Dayscape spread them over the day or choose a time for each."""
import os, re, threading
import gi
gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
from gi.repository import Adw, Gdk, GdkPixbuf, GLib, GObject, Gio, Gtk
import core
from i18n import _

PARTS = ("sunrise", "day", "sunset", "night")


def is_photo(path):
    return path.lower().endswith(core.PHOTO_EXT)


def parse(text):
    """"7", "730", "7:30", "07.30" -> seconds after midnight, None = not a time."""
    m = re.fullmatch(r"(\d{1,2})(?:[:. ]?(\d\d))?", text.strip())
    if not m or int(m[1]) > 23 or int(m[2] or 0) > 59:
        return None
    return int(m[1]) * 3600 + int(m[2] or 0) * 60


def clock(sec):
    return f"{int(sec) // 3600:02d}:{int(sec) % 3600 // 60:02d}"


class PhotoDialog(Adw.Dialog):
    """done(name, paths, times or None) is called with the choice."""
    def __init__(self, paths, done, choose):
        super().__init__(title=_("Your own pictures"), content_width=760, content_height=600)
        self.done, self.own, self.items = done, False, []
        tv = Adw.ToolbarView()
        hb = Adw.HeaderBar(show_end_title_buttons=False, show_start_title_buttons=False)
        cancel = Gtk.Button(label=_("Cancel"))
        cancel.connect("clicked", lambda *_a: self.close())
        hb.pack_start(cancel)
        self.make = Gtk.Button(label=_("Create theme"), css_classes=["suggested-action"])
        self.make.connect("clicked", lambda *_a: self.create())
        hb.pack_end(self.make)
        tv.add_top_bar(hb)
        box = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12, margin_top=12, margin_bottom=18, margin_start=18, margin_end=18)
        top = Gtk.Box(spacing=12)
        self.name = Gtk.Entry(text=_("My pictures"), max_length=40, hexpand=True, tooltip_text=_("What your landscape is called in the list"))
        top.append(self.name)
        seg = Gtk.Box(css_classes=["linked"])
        a = Gtk.ToggleButton(label=_("Automatic"), active=True,
                             tooltip_text=_("Dayscape spreads the pictures from sunrise to night, and follows the sun all year"))
        self.own_btn = Gtk.ToggleButton(label=_("My own times"), group=a, tooltip_text=_("You choose when each picture comes on"))
        self.own_btn.connect("toggled", lambda b: self.mode(b.get_active()))
        seg.append(a)
        seg.append(self.own_btn)
        top.append(seg)
        more = Gtk.Button(label=_("Add pictures…"))
        more.connect("clicked", lambda *_a: choose(self.add))
        top.append(more)
        box.append(top)
        self.help = Gtk.Label(xalign=0, wrap=True, css_classes=["dim-label"])
        box.append(self.help)
        self.flow = Gtk.FlowBox(selection_mode=Gtk.SelectionMode.NONE, homogeneous=True, min_children_per_line=4, max_children_per_line=4,
                                column_spacing=8, row_spacing=8, valign=Gtk.Align.START)
        box.append(Gtk.ScrolledWindow(child=self.flow, vexpand=True, hscrollbar_policy=Gtk.PolicyType.NEVER))
        tv.set_content(box)
        self.set_child(tv)
        drop = Gtk.DropTarget.new(Gdk.FileList, Gdk.DragAction.COPY)
        drop.connect("drop", lambda _t, v, _x, _y: self.add([f.get_path() for f in v.get_files() if f.get_path()]) or True)
        self.add_controller(drop)
        self.add(paths)

    def add(self, paths):
        have = {c.path for c in self.items}
        fresh = []
        for p in sorted((p for p in paths if is_photo(p) and p not in have), key=str.lower):
            c = self.card(p)
            self.items.append(c)
            self.flow.append(c)
            fresh.append(c)
        if self.own:
            self.fill()
        self.refresh()

        def load():
            for c in fresh:
                try:
                    pb = GdkPixbuf.Pixbuf.new_from_file_at_scale(c.path, 400, 400, True)
                    tex = Gdk.Texture.new_for_pixbuf(pb.apply_embedded_orientation())
                except GLib.Error:
                    tex = None                   # a kind this computer can't preview: the theme may still work
                GLib.idle_add(show, c, tex, core._taken(c.path))

        def show(c, tex, taken):
            if tex:
                c.pic.set_paintable(tex)
            c.taken = taken
            return False
        threading.Thread(target=load, daemon=True).start()

    def card(self, path):
        c = Gtk.FlowBoxChild(focusable=False)
        c.path, c.taken = path, None
        c.pic = Gtk.Picture(content_fit=Gtk.ContentFit.COVER, css_classes=["ds-thumb"], overflow=Gtk.Overflow.HIDDEN,
                            width_request=150, height_request=90, can_shrink=True)
        ov = Gtk.Overlay(child=c.pic)
        x = Gtk.Button(icon_name="window-close-symbolic", css_classes=["osd", "circular"], halign=Gtk.Align.END, valign=Gtk.Align.START,
                       margin_top=6, margin_end=6, tooltip_text=_("Leave this picture out"))
        x.connect("clicked", lambda *_a: self.remove(c))
        ov.add_overlay(x)
        c.caption = Gtk.Label(css_classes=["dim-label"])
        c.time = Gtk.Entry(max_length=5, max_width_chars=5, width_chars=5, xalign=0.5, halign=Gtk.Align.CENTER, visible=False)
        c.time.connect("changed", lambda e: e.remove_css_class("error"))
        v = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
        for w in (ov, c.caption, c.time):
            v.append(w)
        c.set_child(v)
        src = Gtk.DragSource(actions=Gdk.DragAction.MOVE)
        src.connect("prepare", lambda *_a: Gdk.ContentProvider.new_for_value(GObject.Value(GObject.TYPE_STRING, path)))
        src.connect("drag-begin", lambda s, _d: s.set_icon(Gtk.WidgetPaintable(widget=c.pic), 80, 45))
        c.pic.add_controller(src)
        tgt = Gtk.DropTarget.new(GObject.TYPE_STRING, Gdk.DragAction.MOVE)
        tgt.connect("drop", lambda _t, v_, _x, _y: self.move(v_, c))
        c.add_controller(tgt)
        return c

    def move(self, path, to):
        c = next((i for i in self.items if i.path == path), None)
        if not c or c is to:
            return False
        at = self.items.index(to)
        self.items.remove(c)
        self.items.insert(at, c)
        self.flow.remove(c)
        self.flow.insert(c, at)
        self.refresh()
        return True

    def remove(self, c):
        self.items.remove(c)
        self.flow.remove(c)
        self.refresh()

    def mode(self, own):
        self.own = own
        if own:
            self.fill()
        self.refresh()

    def fill(self):
        """Times to start from: the photo's own if every photo has one, else evenly from 06:00 to 22:00."""
        taken = [c.taken for c in self.items]
        known = all(t is not None for t in taken) and len({t // 60 for t in taken}) == len(taken)
        for i, c in enumerate(self.items):
            if not c.time.get_text():
                c.time.set_text(clock(taken[i] if known else (360 + 960 * i // max(1, len(taken) - 1) // 15 * 15) * 60))

    def refresh(self):
        words = {"sunrise": _("Sunrise"), "day": _("Day"), "sunset": _("Sunset"), "night": _("Night")}
        n = len(self.items)
        for i, c in enumerate(self.items):
            c.caption.set_label(words[PARTS[core.part_of_day(i, n)]])
            c.caption.set_visible(not self.own)
            c.time.set_visible(self.own)
        self.help.set_label(_("Drop at least two pictures here") if n < 2
                            else _("Type when each picture comes on, for example 07:30") if self.own
                            else _("Drag the pictures into the order you want, from sunrise to night"))
        self.make.set_sensitive(n >= 2)

    def create(self):
        times = None
        if self.own:
            times, bad = [], None
            for c in self.items:
                t = parse(c.time.get_text())
                if t is None or t in times:
                    c.time.add_css_class("error")
                    bad = bad or c
                times.append(t)
            if bad:
                self.help.set_label(_("Each picture needs its own time, for example 07:30"))
                bad.time.grab_focus()
                return
        self.close()
        self.done(self.name.get_text().strip() or _("My pictures"), [c.path for c in self.items], times)
