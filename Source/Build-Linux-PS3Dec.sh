#!/usr/bin/env bash
# Build the pinned PS3Dec r5 companion on a Linux host for its own architecture.
set -euo pipefail

if [[ $# -ne 2 ]]; then
    echo "Usage: bash Build-Linux-PS3Dec.sh <linux-x64|linux-arm64> <output-directory>" >&2
    exit 2
fi

rid=$1
case "$(uname -s):$(uname -m):$rid" in
    Linux:x86_64:linux-x64|Linux:aarch64:linux-arm64) ;;
    *)
        echo "Build $rid on a Linux host of the matching architecture." >&2
        exit 2
        ;;
esac

for tool in git cmake gcc; do
    command -v "$tool" >/dev/null || { echo "Required build tool: $tool" >&2; exit 1; }
done

output=$2
revision=7d1d27f028aa86cd961a89795d0d19a9b3771446
scratch=$(mktemp -d)
trap 'rm -rf -- "$scratch"' EXIT
source="$scratch/PS3Dec"
build="$scratch/build"

git init -q "$source"
git -C "$source" remote add origin https://github.com/al3xtjames/PS3Dec.git
git -C "$source" fetch --quiet --depth=1 origin "$revision"
git -C "$source" checkout --quiet --detach FETCH_HEAD
git -C "$source" submodule update --init --depth=1

# Link the bundled crypto library and GCC's OpenMP runtime so users need no
# separate mbedTLS or libgomp installation.
openmp=$(gcc -print-file-name=libgomp.a)
if [[ ! -f "$openmp" ]]; then
    echo "GCC's static OpenMP library (libgomp.a) is required." >&2
    exit 1
fi

cmake -S "$source" -B "$build" -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_C_COMPILER=gcc -DCMAKE_POLICY_VERSION_MINIMUM=3.5 \
    -DCMAKE_DISABLE_FIND_PACKAGE_MbedTLS=TRUE -DOpenMP_gomp_LIBRARY="$openmp" \
    -DUSE_SHARED_MBEDTLS_LIBRARY=OFF -DUSE_STATIC_MBEDTLS_LIBRARY=ON
cmake --build "$build" --parallel

notices="$output/PS3Dec-NOTICES"
mkdir -p "$notices"
install -m 755 "$build/Release/PS3Dec" "$output/ps3dec"
sed -n '1,17p' "$source/src/PS3Dec.c" > "$notices/PS3Dec-LICENSE.txt"
install -m 644 "$source/external/mbedtls/LICENSE" "$notices/mbedTLS-LICENSE.txt"
install -m 644 "$source/external/mbedtls/apache-2.0.txt" "$notices/Apache-2.0.txt"
mbedtls_revision=$(git -C "$source/external/mbedtls" rev-parse HEAD)
printf 'PS3Dec r5, originally written by red_meryl\nSource: https://github.com/al3xtjames/PS3Dec/tree/%s\n\nMbed TLS\nSource: https://github.com/Mbed-TLS/mbedtls/tree/%s\n' \
    "$revision" "$mbedtls_revision" > "$notices/SOURCES.txt"
printf '\nGCC OpenMP runtime (libgomp) %s\nSource: https://gcc.gnu.org/git.html\nGCC Runtime Library Exception: https://www.gnu.org/licenses/gcc-exception-3.1.html\n' \
    "$(gcc -dumpfullversion)" >> "$notices/SOURCES.txt"
