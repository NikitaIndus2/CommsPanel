"""Generate the application's multi-resolution icon using only Python's standard library."""
import math, struct, zlib
from pathlib import Path

def inside_round(x, y, l, t, r, b, rad):
    cx = min(max(x, l + rad), r - rad)
    cy = min(max(y, t + rad), b - rad)
    return (x - cx) ** 2 + (y - cy) ** 2 <= rad ** 2

def pixel(x, y):
    if not inside_round(x, y, 4, 4, 252, 252, 54): return (0, 0, 0, 0)
    c = (24, 32, 44, 255)
    if inside_round(x, y, 46, 52, 209, 157, 26) or (68 <= x <= 100 and 147 <= y <= 181 and x + y < 247):
        c = (77, 211, 191, 255)
    if inside_round(x, y, 75, 156, 224, 204, 19): c = (65, 157, 177, 255)
    for dx in (91, 126, 161):
        if (x-dx)**2 + (y-105)**2 < 9**2: c = (24, 32, 44, 255)
    return c

def png(n):
    raw = bytearray()
    for y in range(n):
        raw.append(0)
        for x in range(n):
            samples = [pixel((x+(a+.5)/3)*256/n, (y+(b+.5)/3)*256/n) for a in range(3) for b in range(3)]
            alpha = sum(c[3] for c in samples)
            raw.extend([round(sum(c[i]*c[3] for c in samples)/alpha) if alpha else 0 for i in range(3)] + [round(alpha/9)])
    def chunk(tag, data): return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data)&0xffffffff)
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>2I5B',n,n,8,6,0,0,0))+chunk(b'IDAT',zlib.compress(raw,9))+chunk(b'IEND',b'')

sizes = (32, 48, 64, 128, 256)
images = [png(n) for n in sizes]
offset = 6 + 16 * len(sizes)
entries = bytearray()
for n, data in zip(sizes, images):
    entries.extend(struct.pack('<4B2H2I', n % 256, n % 256, 0, 0, 1, 32, len(data), offset))
    offset += len(data)
Path(__file__).with_name('app.ico').write_bytes(struct.pack('<3H',0,1,len(sizes))+entries+b''.join(images))
