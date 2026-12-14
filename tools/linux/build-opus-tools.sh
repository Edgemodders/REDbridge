#!/bin/sh
# Builds opus-tools' opusenc and opusdec for Linux into <out>/opus-tools, the Xiph libraries linked
# in, so they need only the system's C library (as libdxtshim.so), for
# sound.importWavs (BridgeApi.SoundImport.cs).
#   tools/linux/build-opus-tools.sh <work dir> <REDbridge linux-x64 publish dir>
# Needs curl, make and gcc. The versions follow the Windows opusenc.exe WolvenKit ships (opus-tools
# 0.2 on libopus 1.3-rc2): opus-tools 0.2 on libopus 1.3. opusenc, opusdec and the libraries are
# BSD licensed (Xiph.Org); opusinfo (GPL-2.0) is not built. Each COPYING goes beside the tools.
set -eu
work=$(mkdir -p "$1" && cd "$1" && pwd)
out=$(cd "$2" && pwd)/opus-tools
prefix="$work/prefix"
mkdir -p "$out" "$prefix"

# name sha256 (the opus ones as in https://downloads.xiph.org/releases/opus/SHA256SUMS.txt)
cat > "$work/sources.txt" <<'EOF'
ogg/libogg-1.3.5.tar.gz 0eb4b4b9420a0f51db142ba3f9c64b333f826532dc0f48c6410ae51f4799b664
opus/opus-1.3.tar.gz 4f3d69aefdf2dbaf9825408e452a8a414ffc60494c70633560700398820dc550
opus/libopusenc-0.2.1.tar.gz 8298db61a8d3d63e41c1a80705baa8ce9ff3f50452ea7ec1c19a564fe106cbb9
opus/opusfile-0.12.tar.gz 118d8601c12dd6a44f52423e68ca9083cc9f2bfe72da7a8c1acb22a80ae3550b
opus/opus-tools-0.2.tar.gz b4e56cb00d3e509acfba9a9b627ffd8273b876b4e2408642259f6da28fa0ff86
EOF

export PKG_CONFIG_PATH="$prefix/lib/pkgconfig"
export CFLAGS="-O2"
while read -r path sum; do
  file=${path#*/}
  dir=${file%.tar.gz}
  cd "$work"
  [ -f "$file" ] || curl -fsSLO "https://downloads.xiph.org/releases/$path"
  echo "$sum  $file" | sha256sum -c --quiet
  rm -rf "$dir" && tar xzf "$file"
  cd "$dir"
  case $dir in
    opusfile-*) extra="--disable-http --disable-examples --disable-doc" ;;
    opus-tools-*) extra="--without-flac" ;;
    opus-*) extra="--disable-doc --disable-extra-programs" ;;
    libopusenc-*) extra="--disable-examples --disable-doc" ;;
    *) extra="" ;;
  esac
  if [ "${dir#opus-tools-}" != "$dir" ]; then
    # Only the static libraries are in the prefix, so the tools link them in.
    ./configure --quiet $extra > /dev/null
    make -s opusenc opusdec > /dev/null
    cp opusenc opusdec "$out/"
    cp COPYING "$out/COPYING.opus-tools"
  else
    ./configure --quiet --prefix="$prefix" --disable-shared --enable-static $extra > /dev/null
    make -s > /dev/null && make -s install > /dev/null
    cp COPYING "$out/COPYING.${dir%-*}"
  fi
done < "$work/sources.txt"
strip "$out/opusenc" "$out/opusdec"
"$out/opusenc" --version | head -1
echo "opus-tools built into $out"
