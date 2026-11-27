# 从原版登陆器 DDTLoader.exe 里抽出多尺寸图标 -> app.ico
import struct
import sys
import pefile

SRC = sys.argv[1] if len(sys.argv) > 1 else r"D:\DDT\DDTLoader.exe"
OUT = r"D:\workspace\DDTDesktop\src\DDTDesktop\app.ico"

pe = pefile.PE(SRC)

icons = {}      # id -> bytes
groups = {}     # group id -> list of entries
for res in pe.DIRECTORY_ENTRY_RESOURCE.entries:
    if res.id == 14:   # RT_GROUP_ICON
        for e in res.directory.entries:
            for lang in e.directory.entries:
                data = lang.data.struct
                blob = pe.get_data(data.OffsetToData, data.Size)
                groups[e.id] = blob
    elif res.id == 3:  # RT_ICON
        for e in res.directory.entries:
            for lang in e.directory.entries:
                data = lang.data.struct
                icons[e.id] = pe.get_data(data.OffsetToData, data.Size)

print("groups:", sorted(groups), "icons:", sorted(icons))
if not groups:
    sys.exit("没有图标资源")


def parse_group(blob):
    _, _, count = struct.unpack_from("<HHH", blob, 0)
    out = []
    off = 6
    for _ in range(count):
        w, h, colors, res, planes, bpp, size, iid = struct.unpack_from("<BBBBHHIH", blob, off)
        off += 14
        out.append((w, h, colors, res, planes, bpp, size, iid))
    return out


# 选尺寸最多的那组
best = max(groups, key=lambda g: len(parse_group(groups[g])))
entries = parse_group(groups[best])
print("选用 group id=%s, %d 个尺寸:" % (best, len(entries)))
for w, h, c, r, p, bpp, size, iid in entries:
    print("   %dx%d bpp=%d id=%d %d bytes" % (w or 256, h or 256, bpp, iid, len(icons.get(iid, b""))))

hdr = struct.pack("<HHH", 0, 1, len(entries))
data_off = 6 + 16 * len(entries)
dir_entries = b""
blobs = b""
for w, h, c, r, p, bpp, size, iid in entries:
    raw = icons.get(iid)
    if raw is None:
        raise SystemExit("缺 RT_ICON %d" % iid)
    dir_entries += struct.pack("<BBBBHHII", w, h, c, r, p, bpp, len(raw), data_off)
    data_off += len(raw)
    blobs += raw

with open(OUT, "wb") as f:
    f.write(hdr + dir_entries + blobs)
print("写出", OUT)
