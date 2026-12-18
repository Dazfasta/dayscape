#!/bin/sh
# Builds windows/heif.exe – the small .heic reader that goes inside Dayscape.exe.
# Runs on Linux with mingw-w64 and cmake (Debian/Ubuntu: g++-mingw-w64-x86-64-posix cmake make curl).
# libheif and libde265 are LGPL-3.0: https://github.com/strukturag
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
OUT=${1:-$HERE/../heif.exe}
DE=1.1.3 HE=1.23.7
DE_SUM=554228bd17788c99a7e63b37ab5634722190e6e2bf60c1dcb01cef328e133905
HE_SUM=f7483e818503ea6224c8863e4a56ac02c7089021a98472c811c12aa19faf2475
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT; cd "$T"
curl -fsSLO https://github.com/strukturag/libde265/releases/download/v$DE/libde265-$DE.tar.gz
curl -fsSLO https://github.com/strukturag/libheif/releases/download/v$HE/libheif-$HE.tar.gz
[ -n "$SHOW" ] && sha256sum ./*.gz
echo "$DE_SUM  libde265-$DE.tar.gz
$HE_SUM  libheif-$HE.tar.gz" | sha256sum -c - >&2
tar xf libde265-$DE.tar.gz; tar xf libheif-$HE.tar.gz
X=x86_64-w64-mingw32
CM="-DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR=x86_64 -DCMAKE_C_COMPILER=$X-gcc-posix -DCMAKE_CXX_COMPILER=$X-g++-posix -DCMAKE_RC_COMPILER=$X-windres
 -DCMAKE_BUILD_TYPE=Release -DBUILD_SHARED_LIBS=OFF -DCMAKE_INSTALL_PREFIX=$T/i -DCMAKE_PREFIX_PATH=$T/i -DCMAKE_FIND_ROOT_PATH=$T/i -DCMAKE_POLICY_VERSION_MINIMUM=3.5"
cmake -S libde265-$DE -B d $CM -DENABLE_SDL=OFF -DENABLE_DECODER=OFF -DENABLE_ENCODER=OFF >&2
cmake --build d -j"$(nproc)" --target install >&2
OFF=""
for o in X265 X264 AOM_DECODER AOM_ENCODER DAV1D RAV1E SvtEnc KVAZAAR JPEG_DECODER JPEG_ENCODER OpenJPEG_DECODER OpenJPEG_ENCODER OPENJPH_ENCODER \
  UVG266 VVDEC VVENC FFMPEG_DECODER OpenH264_DECODER LIBSHARPYUV HEADER_COMPRESSION UNCOMPRESSED_CODEC GDK_PIXBUF EXAMPLES; do OFF="$OFF -DWITH_$o=OFF"; done
cmake -S libheif-$HE -B h $CM $OFF -DWITH_LIBDE265=ON -DWITH_LIBDE265_PLUGIN=OFF -DENABLE_PLUGIN_LOADING=OFF -DBUILD_TESTING=OFF -DBUILD_DOCUMENTATION=OFF \
  -DLIBDE265_INCLUDE_DIR="$T/i/include" -DLIBDE265_LIBRARY="$T/i/lib/libde265.a" -DCMAKE_CXX_FLAGS=-DLIBDE265_STATIC_BUILD >&2
cmake --build h -j"$(nproc)" --target install >&2
$X-gcc-posix -O2 -municode -DLIBHEIF_STATIC_BUILD -I"$T/i/include" -c "$HERE/heif.c" -o m.o
$X-g++-posix -municode -static -s m.o -L"$T/i/lib" -lheif -lde265 -o "$OUT"
ls -l "$OUT" >&2
