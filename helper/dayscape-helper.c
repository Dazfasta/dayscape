/* Dayscape's little helper while it's on, in C so it stays tiny (about 7 MB, nearly all of it shared with the
 * desktop). It only waits: for its top-bar icon (StatusNotifierItem + dbusmenu over D-Bus), for the settings
 * file, for screens being plugged in or out and, on Plasma, for the next picture. Anything heavier is done by
 * helper_do.py, which starts, does its job and is gone again.
 *
 *   dayscape-helper /path/to/src        (src holds helper_do.py and app.py)
 * Where this can't be built or run, tray.py does the same job. */
#include <errno.h>
#include <gio/gio.h>
#include <glib-unix.h>
#include <stdlib.h>
#include <string.h>
#include <sys/timerfd.h>
#include <unistd.h>

#define APP "io.github.dazfasta.Dayscape"
#define N_LABELS 6

static GMainLoop *loop;
static GDBusConnection *bus;
static char *src, *conf, *plan, *name;
static char *mode;
static gboolean visible = TRUE, kde = FALSE;
static guint rev = 1, sync_id, plug_id, plan_id;
static int clock_fd = -1;
static gboolean kde_busy = FALSE, kde_again = FALSE;
static const char *labels[N_LABELS] = { "Open Dayscape", "Wallpaper", "Dynamic – follows the sun", "Day", "Night", "Quit" };

static const char XML[] =
"<node><interface name='org.kde.StatusNotifierItem'>"
"<property name='Category' type='s' access='read'/><property name='Id' type='s' access='read'/>"
"<property name='Title' type='s' access='read'/><property name='Status' type='s' access='read'/>"
"<property name='IconName' type='s' access='read'/><property name='ToolTip' type='(sa(iiay)ss)' access='read'/>"
"<property name='ItemIsMenu' type='b' access='read'/><property name='Menu' type='o' access='read'/>"
"<method name='Activate'><arg type='i' direction='in'/><arg type='i' direction='in'/></method>"
"<method name='SecondaryActivate'><arg type='i' direction='in'/><arg type='i' direction='in'/></method>"
"<method name='ContextMenu'><arg type='i' direction='in'/><arg type='i' direction='in'/></method>"
"<method name='Scroll'><arg type='i' direction='in'/><arg type='s' direction='in'/></method>"
"<signal name='NewIcon'/><signal name='NewStatus'><arg type='s'/></signal><signal name='NewToolTip'/>"
"</interface><interface name='com.canonical.dbusmenu'>"
"<property name='Version' type='u' access='read'/><property name='Status' type='s' access='read'/>"
"<property name='TextDirection' type='s' access='read'/><property name='IconThemePath' type='as' access='read'/>"
"<method name='GetLayout'><arg type='i' direction='in'/><arg type='i' direction='in'/><arg type='as' direction='in'/>"
"<arg type='u' direction='out'/><arg type='(ia{sv}av)' direction='out'/></method>"
"<method name='GetGroupProperties'><arg type='ai' direction='in'/><arg type='as' direction='in'/>"
"<arg type='a(ia{sv})' direction='out'/></method>"
"<method name='GetProperty'><arg type='i' direction='in'/><arg type='s' direction='in'/><arg type='v' direction='out'/></method>"
"<method name='Event'><arg type='i' direction='in'/><arg type='s' direction='in'/><arg type='v' direction='in'/>"
"<arg type='u' direction='in'/></method>"
"<method name='EventGroup'><arg type='a(isvu)' direction='in'/><arg type='ai' direction='out'/></method>"
"<method name='AboutToShow'><arg type='i' direction='in'/><arg type='b' direction='out'/></method>"
"<method name='AboutToShowGroup'><arg type='ai' direction='in'/><arg type='ai' direction='out'/><arg type='ai' direction='out'/></method>"
"<signal name='LayoutUpdated'><arg type='u'/><arg type='i'/></signal>"
"<signal name='ItemsPropertiesUpdated'><arg type='a(ia{sv})'/><arg type='a(ias)'/></signal>"
"</interface></node>";

/* ---------- starting the Python parts ---------- */
static GSubprocess *run(GSubprocessFlags flags, const char *script, const char *a, const char *b)
{
    g_autofree char *path = g_build_filename(src, script, NULL);
    g_autoptr(GError) err = NULL;
    GSubprocess *p = g_subprocess_new(flags, &err, "/usr/bin/python3", "-I", path, a, b, NULL);
    if (!p) g_printerr("dayscape: %s\n", err->message);
    return p;
}

static void act(const char *what, const char *arg)
{
    g_autoptr(GSubprocess) p = run(G_SUBPROCESS_FLAGS_NONE, "helper_do.py", what, arg);
}

static void open_app(void)
{
    g_autoptr(GSubprocess) p = run(G_SUBPROCESS_FLAGS_NONE, "app.py", NULL, NULL);
}

/* ---------- settings: Dayscape writes one top-level setting per line, indented by one space ---------- */
static char *setting(const char *text, const char *key)
{
    g_autofree char *want = g_strdup_printf("\n \"%s\": ", key);
    const char *p = strstr(text, want);
    if (!p) return NULL;
    p += strlen(want);
    char *v = g_strndup(p, strcspn(p, ",\n"));
    g_strstrip(v);
    size_t n = strlen(v);
    if (n >= 2 && v[0] == '"' && v[n - 1] == '"') { v[n - 1] = 0; memmove(v, v + 1, n - 1); }
    return v;
}

static gboolean is_radio(int id) { return id >= 4 && id <= 6; }
static gboolean checked(int id) { return !strcmp(mode, id == 4 ? "dynamic" : id == 5 ? "day" : "night"); }
static const char *icon(void)
{
    return !strcmp(mode, "dynamic") ? "weather-few-clouds-symbolic"
         : !strcmp(mode, "night") ? "weather-clear-night-symbolic" : "weather-clear-symbolic";
}

static void refresh_icon(void)
{
    const char *o = "/StatusNotifierItem", *i = "org.kde.StatusNotifierItem";
    rev++;
    g_dbus_connection_emit_signal(bus, NULL, o, i, "NewIcon", NULL, NULL);
    g_dbus_connection_emit_signal(bus, NULL, o, i, "NewStatus", g_variant_new("(s)", visible ? "Active" : "Passive"), NULL);
    g_dbus_connection_emit_signal(bus, NULL, o, i, "NewToolTip", NULL, NULL);
    g_dbus_connection_emit_signal(bus, NULL, "/MenuBar", "com.canonical.dbusmenu", "LayoutUpdated",
                                  g_variant_new("(ui)", rev, 0), NULL);
}

/* Follow the settings. FALSE = Dayscape is off. */
static gboolean read_settings(void)
{
    g_autofree char *text = NULL;
    if (!g_file_get_contents(conf, &text, NULL, NULL)) return FALSE;
    g_autofree char *on = setting(text, "active"), *tr = setting(text, "tray");
    char *m = setting(text, "mode");
    if (g_strcmp0(on, "true")) { g_free(m); return FALSE; }
    g_free(mode);
    mode = m ? m : g_strdup("dynamic");
    visible = g_strcmp0(tr, "false") != 0;
    return TRUE;
}

static gboolean sync_now(gpointer u)
{
    g_autofree char *was = g_strdup(mode);
    gboolean vis = visible;
    sync_id = 0;
    if (!read_settings()) g_main_loop_quit(loop);
    else if (strcmp(was, mode) || vis != visible) refresh_icon();
    return G_SOURCE_REMOVE;
}

static void on_conf(GFileMonitor *m, GFile *f, GFile *o, GFileMonitorEvent e, gpointer u)
{
    if (sync_id) g_source_remove(sync_id);
    sync_id = g_timeout_add(200, sync_now, NULL);
}

/* ---------- the menu ---------- */
static void clicked(int id)
{
    if (id == 1) open_app();
    else if (is_radio(id) && !checked(id)) act("mode", id == 4 ? "dynamic" : id == 5 ? "day" : "night");
    else if (id == 8) g_main_loop_quit(loop);     /* Quit: only the icon goes, the wallpaper stays */
}

static GVariant *props(int id)
{
    GVariantBuilder b;
    g_variant_builder_init(&b, G_VARIANT_TYPE_VARDICT);
    if (id == 0) g_variant_builder_add(&b, "{sv}", "children-display", g_variant_new_string("submenu"));
    else if (id == 2 || id == 7) g_variant_builder_add(&b, "{sv}", "type", g_variant_new_string("separator"));
    else {
        static const int at[] = { 0, 0, 0, 1, 2, 3, 4, 0, 5 };
        g_variant_builder_add(&b, "{sv}", "label", g_variant_new_string(labels[at[id]]));
        g_variant_builder_add(&b, "{sv}", "enabled", g_variant_new_boolean(id != 3));
        g_variant_builder_add(&b, "{sv}", "visible", g_variant_new_boolean(TRUE));
        if (is_radio(id)) {
            g_variant_builder_add(&b, "{sv}", "toggle-type", g_variant_new_string("radio"));
            g_variant_builder_add(&b, "{sv}", "toggle-state", g_variant_new_int32(checked(id)));
        }
    }
    return g_variant_builder_end(&b);
}

static void on_call(GDBusConnection *c, const char *s, const char *path, const char *iface, const char *m,
                    GVariant *args, GDBusMethodInvocation *inv, gpointer u)
{
    GVariant *out = NULL;
    GVariantBuilder b;
    if (!strcmp(m, "Activate") || !strcmp(m, "SecondaryActivate")) open_app();
    else if (!strcmp(m, "GetLayout")) {
        int parent;
        g_variant_get_child(args, 0, "i", &parent);
        if (parent < 0 || parent > 8) parent = 0;
        g_variant_builder_init(&b, G_VARIANT_TYPE("av"));
        if (parent == 0)
            for (int i = 1; i <= 8; i++)
                g_variant_builder_add(&b, "v", g_variant_new("(i@a{sv}@av)", i, props(i),
                                                             g_variant_new_array(G_VARIANT_TYPE_VARIANT, NULL, 0)));
        out = g_variant_new("(u(i@a{sv}av))", rev, parent, props(parent), &b);
    } else if (!strcmp(m, "GetGroupProperties")) {
        g_autoptr(GVariant) ids = g_variant_get_child_value(args, 0);
        gsize n = g_variant_n_children(ids);
        g_variant_builder_init(&b, G_VARIANT_TYPE("a(ia{sv})"));
        for (int i = 0; i <= 8; i++) {
            gboolean want = n == 0;
            for (gsize k = 0; k < n && !want; k++) { int id; g_variant_get_child(ids, k, "i", &id); want = id == i; }
            if (want) g_variant_builder_add(&b, "(i@a{sv})", i, props(i));
        }
        out = g_variant_new("(a(ia{sv}))", &b);
    } else if (!strcmp(m, "GetProperty")) {
        int id; const char *key;
        g_variant_get(args, "(i&s)", &id, &key);
        g_autoptr(GVariant) p = g_variant_ref_sink(props(id >= 0 && id <= 8 ? id : 0));
        GVariant *v = g_variant_lookup_value(p, key, NULL);
        out = g_variant_new("(v)", v ? v : g_variant_new_string(""));
        if (v) g_variant_unref(v);
    } else if (!strcmp(m, "Event")) {
        int id; const char *ev;
        g_variant_get_child(args, 0, "i", &id);
        g_variant_get_child(args, 1, "&s", &ev);
        if (!strcmp(ev, "clicked")) clicked(id);
    } else if (!strcmp(m, "EventGroup")) {
        g_autoptr(GVariant) evs = g_variant_get_child_value(args, 0);
        for (gsize k = 0; k < g_variant_n_children(evs); k++) {
            g_autoptr(GVariant) e = g_variant_get_child_value(evs, k);
            int id; const char *ev;
            g_variant_get_child(e, 0, "i", &id);
            g_variant_get_child(e, 1, "&s", &ev);
            if (!strcmp(ev, "clicked")) clicked(id);
        }
        out = g_variant_new("(ai)", NULL);
    } else if (!strcmp(m, "AboutToShow")) out = g_variant_new("(b)", FALSE);
    else if (!strcmp(m, "AboutToShowGroup")) out = g_variant_new("(aiai)", NULL, NULL);
    g_dbus_method_invocation_return_value(inv, out);
}

static GVariant *on_get(GDBusConnection *c, const char *s, const char *path, const char *iface, const char *p,
                        GError **err, gpointer u)
{
    gboolean menu = !strcmp(iface, "com.canonical.dbusmenu");
    if (!strcmp(p, "Version")) return g_variant_new_uint32(3);
    if (!strcmp(p, "TextDirection")) return g_variant_new_string("ltr");
    if (!strcmp(p, "IconThemePath")) return g_variant_new_strv(NULL, 0);
    if (!strcmp(p, "Status")) return g_variant_new_string(menu ? "normal" : visible ? "Active" : "Passive");
    if (!strcmp(p, "Category")) return g_variant_new_string("ApplicationStatus");
    if (!strcmp(p, "Id")) return g_variant_new_string("dayscape");
    if (!strcmp(p, "Title")) return g_variant_new_string("Dayscape");
    if (!strcmp(p, "IconName")) return g_variant_new_string(icon());
    if (!strcmp(p, "ItemIsMenu")) return g_variant_new_boolean(TRUE);
    if (!strcmp(p, "Menu")) return g_variant_new_object_path("/MenuBar");
    return g_variant_new("(sa(iiay)ss)", icon(), NULL, "Dayscape", "");      /* ToolTip */
}

static void on_watcher(GDBusConnection *c, const char *n, const char *owner, gpointer u)
{
    g_dbus_connection_call(bus, "org.kde.StatusNotifierWatcher", "/StatusNotifierWatcher", "org.kde.StatusNotifierWatcher",
                           "RegisterStatusNotifierItem", g_variant_new("(s)", name), NULL, 0, -1, NULL, NULL, NULL);
}

/* ---------- screens plugged in or out ---------- */
static gboolean refit(gpointer u)
{
    plug_id = 0;
    act("refit", NULL);
    return G_SOURCE_REMOVE;
}

static void on_outputs(GFileMonitor *m, GFile *f, GFile *o, GFileMonitorEvent e, gpointer u)
{
    if (plug_id) g_source_remove(plug_id);
    plug_id = g_timeout_add(2000, refit, NULL);
}

static void on_monitors(GDBusConnection *c, const char *s, const char *o, const char *i, const char *n, GVariant *v, gpointer u)
{
    if (plug_id) g_source_remove(plug_id);
    plug_id = g_timeout_add(2000, refit, NULL);           /* wait until the screens have settled */
}

/* ---------- Plasma: show the picture for now, then sleep for as long as helper_do.py says ---------- */
static gboolean kde_tick(gpointer u);

/* An alarm by the clock on the wall. An ordinary timer stands still while the computer sleeps, and then the evening's picture
 * would still be there in the morning. This one rings as soon as the computer wakes up, and also when the clock is changed. */
static gboolean rang(int fd, GIOCondition c, gpointer u)
{
    guint64 n;
    if (read(fd, &n, sizeof n) < 0 && errno != ECANCELED) return G_SOURCE_CONTINUE;
    kde_tick(NULL);
    return G_SOURCE_CONTINUE;
}

static void alarm_in(int seconds)                          /* 0 = none */
{
    if (clock_fd < 0) {
        if (!seconds) return;
        clock_fd = timerfd_create(CLOCK_REALTIME, TFD_NONBLOCK | TFD_CLOEXEC);
        if (clock_fd < 0) return;
        g_unix_fd_add(clock_fd, G_IO_IN, rang, NULL);
    }
    struct itimerspec t = { { 0, 0 }, { 0, 0 } };
    if (seconds) { clock_gettime(CLOCK_REALTIME, &t.it_value); t.it_value.tv_sec += seconds; }
    timerfd_settime(clock_fd, seconds ? TFD_TIMER_ABSTIME | TFD_TIMER_CANCEL_ON_SET : 0, &t, NULL);
}

static void kde_done(GObject *p, GAsyncResult *r, gpointer u)
{
    g_autofree char *out = NULL;
    g_subprocess_communicate_utf8_finish(G_SUBPROCESS(p), r, &out, NULL, NULL);
    kde_busy = FALSE;
    int wait = out ? atoi(out) : 0;
    if (kde_again) { kde_again = FALSE; kde_tick(NULL); }
    else if (wait > 0) alarm_in(MAX(5, wait));
}

static gboolean kde_tick(gpointer u)
{
    alarm_in(0);
    if (kde_busy) { kde_again = TRUE; return G_SOURCE_REMOVE; }
    g_autoptr(GSubprocess) p = run(G_SUBPROCESS_FLAGS_STDOUT_PIPE, "helper_do.py", "tick", NULL);
    if (p) { kde_busy = TRUE; g_subprocess_communicate_utf8_async(p, NULL, NULL, kde_done, NULL); }
    return G_SOURCE_REMOVE;
}

static gboolean plan_changed(gpointer u)
{
    plan_id = 0;
    kde_tick(NULL);
    return G_SOURCE_REMOVE;
}

static void on_plan(GFileMonitor *m, GFile *f, GFile *o, GFileMonitorEvent e, gpointer u)
{
    if (plan_id) g_source_remove(plan_id);
    plan_id = g_timeout_add(300, plan_changed, NULL);
}

/* Menu texts in your language; also notes which screens there are now. */
static void get_labels(void)
{
    g_autoptr(GSubprocess) p = run(G_SUBPROCESS_FLAGS_STDOUT_PIPE, "helper_do.py", "start", NULL);
    g_autofree char *out = NULL;
    if (!p || !g_subprocess_communicate_utf8(p, NULL, NULL, &out, NULL, NULL) || !out) return;
    char **l = g_strsplit(out, "\n", -1);                 /* kept for as long as the helper runs */
    if (g_strv_length(l) >= N_LABELS)
        for (int i = 0; i < N_LABELS; i++) labels[i] = l[i];
}

static void on_name_lost(GDBusConnection *c, const char *n, gpointer u)
{
    g_main_loop_quit(loop);                                /* one helper is enough */
}

static GFileMonitor *watch(const char *path, GCallback cb)
{
    g_autoptr(GFile) f = g_file_new_for_path(path);
    GFileMonitor *m = g_file_monitor_file(f, G_FILE_MONITOR_NONE, NULL, NULL);
    if (m) g_signal_connect(m, "changed", cb, NULL);
    return m;
}

int main(int argc, char **argv)
{
    if (argc == 2 && !strcmp(argv[1], "--check")) return 0;        /* "can this run here?" */
    if (argc != 2) { g_printerr("usage: dayscape-helper SRC\n"); return 2; }
    src = argv[1];
    conf = g_build_filename(g_get_user_config_dir(), "dayscape", "config.json", NULL);
    plan = g_build_filename(g_get_user_data_dir(), "dayscape", "kde-plan.json", NULL);
    mode = g_strdup("dynamic");
    if (!read_settings()) return 0;
    g_autoptr(GError) err = NULL;
    bus = g_bus_get_sync(G_BUS_TYPE_SESSION, NULL, &err);
    if (!bus) { g_printerr("dayscape: %s\n", err->message); return 1; }
    loop = g_main_loop_new(NULL, FALSE);
    get_labels();

    static const GDBusInterfaceVTable vt = { on_call, on_get, NULL, { 0 } };
    GDBusNodeInfo *node = g_dbus_node_info_new_for_xml(XML, &err);
    if (!node) { g_printerr("dayscape: %s\n", err->message); return 1; }
    g_dbus_connection_register_object(bus, "/StatusNotifierItem", node->interfaces[0], &vt, NULL, NULL, NULL);
    g_dbus_connection_register_object(bus, "/MenuBar", node->interfaces[1], &vt, NULL, NULL, NULL);
    g_bus_own_name_on_connection(bus, APP ".Tray", G_BUS_NAME_OWNER_FLAGS_DO_NOT_QUEUE, NULL, on_name_lost, NULL, NULL);
    name = g_strdup_printf("org.kde.StatusNotifierItem-%d-1", (int)getpid());
    g_bus_own_name_on_connection(bus, name, G_BUS_NAME_OWNER_FLAGS_NONE, NULL, NULL, NULL, NULL);
    /* (re)register whenever a top bar that shows such icons appears - e.g. after the shell restarts */
    g_bus_watch_name_on_connection(bus, "org.kde.StatusNotifierWatcher", G_BUS_NAME_WATCHER_FLAGS_NONE, on_watcher, NULL, NULL, NULL);
    g_dbus_connection_signal_subscribe(bus, NULL, "org.gnome.Mutter.DisplayConfig", "MonitorsChanged", NULL, NULL, 0, on_monitors, NULL, NULL);
    g_dbus_connection_signal_subscribe(bus, NULL, "org.kde.kscreen.Backend", "configChanged", NULL, NULL, 0, on_monitors, NULL, NULL);

    GFileMonitor *m1 = watch(conf, G_CALLBACK(on_conf)), *m2 = NULL, *m3 = NULL;
    g_autofree char *desk = g_ascii_strup(g_getenv("XDG_CURRENT_DESKTOP") ? g_getenv("XDG_CURRENT_DESKTOP") : "", -1);
    kde = strstr(desk, "KDE") != NULL;
    if (kde) {
        m2 = watch(plan, G_CALLBACK(on_plan));
        /* Plasma 6 sends no signal about screens, but KWin writes every change to this file */
        g_autofree char *outputs = g_build_filename(g_get_user_config_dir(), "kwinoutputconfig.json", NULL);
        m3 = watch(outputs, G_CALLBACK(on_outputs));
        kde_tick(NULL);
    }
    g_main_loop_run(loop);
    g_clear_object(&m1);
    g_clear_object(&m2);
    g_clear_object(&m3);
    g_dbus_connection_flush_sync(bus, NULL, NULL);
    return 0;
}
