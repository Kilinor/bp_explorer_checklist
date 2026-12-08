#!/usr/bin/env python3
"""Lists a class's field names from the game's IL2CPP metadata, without starting the game.

For checking the names the in-game timer reader depends on after a game update (DEVELOPMENT.md, "After a game update"):

    python3 -I tools/list_fields.py "<game folder>/BLUE PRINCE_Data/il2cpp_data/Metadata/global-metadata.dat" StatsLogger

The class name must be exact. Reads the file only. Handles metadata versions 29 and 31.
"""
import struct, sys

if len(sys.argv) != 3:
    sys.exit(__doc__)
with open(sys.argv[1], "rb") as handle:
    data = handle.read()
wanted = sys.argv[2]

if len(data) < 8 or struct.unpack_from("<I", data, 0)[0] != 0xFAB11BAF:
    sys.exit("Not an unencrypted global-metadata.dat.")
version = struct.unpack_from("<I", data, 4)[0]
if version not in (29, 31):
    sys.exit("Metadata version %d is not supported (29 and 31 are). Use Il2CppDumper or Cpp2IL instead." % version)


def table(index):
    """(offset, size in bytes) of one table listed in the header."""
    return struct.unpack_from("<II", data, 8 + index * 8)


strings, fields = table(2)[0], table(11)[0]
types, types_size = table(19)


def text(index):
    start = strings + index
    return data[start:data.index(b"\0", start)].decode("utf-8", "replace")


found = 0
for entry in range(types, types + types_size, 88):          # one 88-byte record per type
    if text(struct.unpack_from("<i", data, entry)[0]) != wanted:
        continue
    found += 1
    first = struct.unpack_from("<i", data, entry + 32)[0]
    count = struct.unpack_from("<H", data, entry + 68)[0]
    print("%s: %d field(s)" % (wanted, count))
    for field in range(first, first + count):
        print("  " + text(struct.unpack_from("<i", data, fields + field * 12)[0]))

if not found:
    sys.exit('No class named "%s": renamed? A full dump (Il2CppDumper, Cpp2IL) will show the new name.' % wanted)
