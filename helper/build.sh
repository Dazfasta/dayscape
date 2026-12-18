#!/bin/sh
# Builds the background helper into the given src folder:  sh helper/build.sh src
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
gcc -O2 -s -o "$1/dayscape-helper-$(uname -m)" "$HERE/dayscape-helper.c" $(pkg-config --cflags --libs gio-2.0)
