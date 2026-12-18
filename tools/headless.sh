#!/bin/sh
# run "$@" inside a private, invisible GNOME (mutter) screen

mutter --headless --wayland --no-x11 --virtual-monitor 1100x1000 --wayland-display=demo-wl >/dev/null 2>&1 &
M=$!
for i in $(seq 50); do [ -S "$XDG_RUNTIME_DIR/demo-wl" ] && break; sleep 0.1; done
WAYLAND_DISPLAY=demo-wl GDK_BACKEND=wayland DISPLAY= "$@"
rc=$?
kill $M; wait $M 2>/dev/null
exit $rc
