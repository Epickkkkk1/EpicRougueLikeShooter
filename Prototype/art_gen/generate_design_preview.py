import os
import struct
import zlib

# =============================================================================
# Minimal zero-dependency RGBA PNG writer + Pixel Canvas
# =============================================================================

def write_png(path, width, height, rgba_bytes):
    os.makedirs(os.path.dirname(path), exist_ok=True)

    def chunk(tag, data):
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)  # filter type 0 (None)
        raw.extend(rgba_bytes[y * stride : (y + 1) * stride])

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    png = (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", ihdr)
        + chunk(b"IDAT", zlib.compress(bytes(raw), 9))
        + chunk(b"IEND", b"")
    )
    with open(path, "wb") as f:
        f.write(png)


class Canvas:
    def __init__(self, w, h, bg=(0, 0, 0, 0)):
        self.w = w
        self.h = h
        self.px = bytearray(w * h * 4)
        if bg != (0, 0, 0, 0):
            self.fill(bg)

    def fill(self, color):
        r, g, b, a = color
        row = bytes([r, g, b, a]) * self.w
        for y in range(self.h):
            self.px[y * self.w * 4 : (y + 1) * self.w * 4] = row

    def set(self, x, y, color):
        if 0 <= x < self.w and 0 <= y < self.h:
            r, g, b, a = color
            if a == 0:
                return
            i = (y * self.w + x) * 4
            if a == 255:
                self.px[i] = r
                self.px[i + 1] = g
                self.px[i + 2] = b
                self.px[i + 3] = 255
            else:
                # alpha blend
                da = self.px[i + 3] / 255.0
                sa = a / 255.0
                oa = sa + da * (1.0 - sa)
                if oa > 0:
                    self.px[i] = int((r * sa + self.px[i] * da * (1.0 - sa)) / oa)
                    self.px[i + 1] = int((g * sa + self.px[i + 1] * da * (1.0 - sa)) / oa)
                    self.px[i + 2] = int((b * sa + self.px[i + 2] * da * (1.0 - sa)) / oa)
                    self.px[i + 3] = int(oa * 255)

    def get(self, x, y):
        if 0 <= x < self.w and 0 <= y < self.h:
            i = (y * self.w + x) * 4
            return (self.px[i], self.px[i + 1], self.px[i + 2], self.px[i + 3])
        return (0, 0, 0, 0)

    def rect(self, x0, y0, w, h, color):
        for y in range(y0, y0 + h):
            for x in range(x0, x0 + w):
                self.set(x, y, color)

    def hline(self, x0, x1, y, color):
        for x in range(min(x0, x1), max(x0, x1) + 1):
            self.set(x, y, color)

    def vline(self, x, y0, y1, color):
        for y in range(min(y0, y1), max(y0, y1) + 1):
            self.set(x, y, color)

    def line(self, x0, y0, x1, y1, color):
        dx, dy = abs(x1 - x0), abs(y1 - y0)
        sx = 1 if x0 < x1 else -1
        sy = 1 if y0 < y1 else -1
        err = dx - dy
        while True:
            self.set(x0, y0, color)
            if x0 == x1 and y0 == y1:
                break
            e2 = 2 * err
            if e2 > -dy:
                err -= dy
                x0 += sx
            if e2 < dx:
                err += dx
                y0 += sy

    def circle(self, cx, cy, r, color):
        r2 = r * r
        for y in range(int(cy - r) - 1, int(cy + r) + 2):
            for x in range(int(cx - r) - 1, int(cx + r) + 2):
                if (x - cx) ** 2 + (y - cy) ** 2 <= r2:
                    self.set(x, y, color)

    def ellipse(self, cx, cy, rx, ry, color):
        for y in range(int(cy - ry) - 1, int(cy + ry) + 2):
            for x in range(int(cx - rx) - 1, int(cx + rx) + 2):
                if ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2 <= 1.0:
                    self.set(x, y, color)

    def mirror_x(self):
        """Mirror left half onto right half."""
        for y in range(self.h):
            for x in range(self.w // 2):
                c = self.get(x, y)
                if c[3] > 0:
                    self.set(self.w - 1 - x, y, c)

    def add_outline(self, outline_color):
        """Add 1px dark outline around non-transparent pixels."""
        src = bytes(self.px)
        w, h = self.w, self.h

        def alpha(x, y):
            if 0 <= x < w and 0 <= y < h:
                return src[(y * w + x) * 4 + 3]
            return 0

        for y in range(h):
            for x in range(w):
                if alpha(x, y) == 0:
                    if (
                        alpha(x - 1, y) > 0
                        or alpha(x + 1, y) > 0
                        or alpha(x, y - 1) > 0
                        or alpha(x, y + 1) > 0
                    ):
                        self.set(x, y, outline_color)

    def blit_scaled(self, src, dx, dy, scale):
        for sy in range(src.h):
            for sx in range(src.w):
                c = src.get(sx, sy)
                if c[3] > 0:
                    self.rect(dx + sx * scale, dy + sy * scale, scale, scale, c)

    def save(self, path):
        write_png(path, self.w, self.h, self.px)


# =============================================================================
# Tiny 3x5 / 4x5 Bitmap Font for Preview Labels
# =============================================================================

FONT = {
    "A": ["010", "101", "111", "101", "101"],
    "B": ["110", "101", "110", "101", "110"],
    "C": ["011", "100", "100", "100", "011"],
    "D": ["110", "101", "101", "101", "110"],
    "E": ["111", "100", "110", "100", "111"],
    "F": ["111", "100", "110", "100", "100"],
    "G": ["011", "100", "101", "101", "011"],
    "H": ["101", "101", "111", "101", "101"],
    "I": ["111", "010", "010", "010", "111"],
    "J": ["001", "001", "001", "101", "010"],
    "K": ["101", "101", "110", "101", "101"],
    "L": ["100", "100", "100", "100", "111"],
    "M": ["101", "111", "111", "101", "101"],
    "N": ["111", "101", "101", "101", "101"],
    "O": ["010", "101", "101", "101", "010"],
    "P": ["110", "101", "110", "100", "100"],
    "Q": ["010", "101", "101", "011", "001"],
    "R": ["110", "101", "110", "101", "101"],
    "S": ["011", "100", "010", "001", "110"],
    "T": ["111", "010", "010", "010", "010"],
    "U": ["101", "101", "101", "101", "111"],
    "V": ["101", "101", "101", "101", "010"],
    "W": ["101", "101", "111", "111", "101"],
    "X": ["101", "101", "010", "101", "101"],
    "Y": ["101", "101", "010", "010", "010"],
    "Z": ["111", "001", "010", "100", "111"],
    "0": ["111", "101", "101", "101", "111"],
    "1": ["010", "110", "010", "010", "111"],
    "2": ["110", "001", "010", "100", "111"],
    "3": ["110", "001", "010", "001", "110"],
    "4": ["101", "101", "111", "001", "001"],
    "5": ["111", "100", "110", "001", "110"],
    "6": ["011", "100", "111", "101", "111"],
    "7": ["111", "001", "010", "010", "010"],
    "8": ["111", "101", "111", "101", "111"],
    "9": ["111", "101", "111", "001", "110"],
    "-": ["000", "000", "111", "000", "000"],
    ":": ["000", "010", "000", "010", "000"],
    "/": ["001", "001", "010", "100", "100"],
    "(": ["010", "100", "100", "100", "010"],
    ")": ["010", "001", "001", "001", "010"],
    " ": ["000", "000", "000", "000", "000"],
}


def draw_text(canvas, x, y, text, color, scale=2):
    cx = x
    for ch in text.upper():
        glyph = FONT.get(ch, FONT[" "])
        for ry, row in enumerate(glyph):
            for rx, bit in enumerate(row):
                if bit == "1":
                    canvas.rect(cx + rx * scale, y + ry * scale, scale, scale, color)
        cx += 4 * scale


# =============================================================================
# Muted Tactical Color Palettes (No Bright/Neon Colors)
# =============================================================================

OUTLINE = (14, 15, 20, 255)

# Mech & Weapons: weathered gunmetal, steel-slate, muted olive-steel, subdued amber/ice-steel
M_DARK   = (38, 43, 52, 255)
M_MID    = (64, 73, 86, 255)
M_LIGHT  = (98, 110, 126, 255)
M_HI     = (138, 150, 166, 255)
M_JOINT  = (28, 31, 38, 255)
M_VISOR  = (146, 114, 62, 255)   # muted tactical amber visor
M_VIS_HI = (186, 150, 88, 255)
M_STEELB = (86, 112, 134, 255)   # subdued steel-blue accent
M_BRASS  = (136, 108, 66, 255)
M_RUST   = (124, 62, 54, 255)

# Enemies & Boss: black, deep crimson red, dark purple
E_BLK    = (22, 18, 26, 255)     # obsidian black
E_BLK2   = (36, 28, 42, 255)     # charcoal-violet black
E_PURP_D = (56, 32, 68, 255)     # dark plum purple
E_PURP_M = (84, 46, 102, 255)    # muted dark purple
E_PURP_L = (112, 66, 132, 255)   # dusty purple highlight
E_RED_D  = (92, 22, 30, 255)     # dried blood red
E_RED_M  = (138, 30, 40, 255)    # deep crimson
E_RED_L  = (176, 48, 56, 255)    # muted crimson highlight
E_EYE    = (196, 62, 54, 255)    # ominous dark ember red

# =============================================================================
# 1. MECH (32x32)
# =============================================================================

def make_mech():
    """Sleek striker: small canopy, swept pauldrons, narrow waist, long legs.

    Drawn on the left half, then mirrored. The body never rotates in game, so the
    silhouette has to read from the front while the weapon pods spin around it.
    """
    c = Canvas(32, 32)

    # Rear stabilizer fins, behind the shoulders.
    c.line(5, 3, 8, 12, M_DARK)
    c.line(4, 4, 7, 12, M_MID)
    c.line(4, 4, 6, 8, M_LIGHT)
    c.set(4, 4, M_HI)

    # Helmet sunk between the shoulders. One canopy slit, no face.
    c.set(15, 2, M_HI)
    c.rect(14, 3, 2, 2, M_LIGHT)
    c.rect(13, 4, 3, 4, M_MID)
    c.hline(14, 15, 4, M_HI)
    c.rect(13, 6, 3, 2, M_DARK)
    c.hline(14, 15, 6, M_VISOR)
    c.set(15, 6, M_VIS_HI)
    c.rect(14, 8, 2, 1, M_JOINT)

    # Collar and chest. Left half only; mirror completes it.
    c.rect(12, 9, 4, 2, M_MID)
    c.hline(12, 15, 9, M_LIGHT)
    c.rect(11, 11, 5, 5, M_MID)
    c.hline(12, 15, 11, M_HI)
    c.hline(12, 15, 12, M_LIGHT)
    c.rect(14, 13, 2, 3, M_JOINT)     # recessed power slit
    c.vline(15, 13, 15, M_VISOR)
    c.set(15, 13, M_VIS_HI)
    c.hline(12, 14, 16, M_DARK)       # plate break
    c.rect(12, 17, 4, 2, M_MID)
    c.hline(12, 15, 17, M_LIGHT)
    c.rect(13, 19, 3, 2, M_JOINT)     # narrow pelvis

    # Arm, tucked under the pauldron.
    c.rect(6, 14, 4, 3, M_DARK)
    c.rect(7, 14, 2, 2, M_MID)
    c.rect(5, 16, 5, 2, M_JOINT)     # elbow actuator
    c.hline(6, 9, 16, M_MID)
    c.set(7, 16, M_STEELB)
    c.rect(6, 18, 4, 5, M_DARK)
    c.rect(7, 18, 2, 3, M_MID)
    c.hline(6, 9, 18, M_LIGHT)
    c.rect(4, 19, 2, 3, M_JOINT)      # forearm hardpoint
    c.set(4, 20, M_STEELB)

    # Swept pauldron over the arm and fin.
    pauldron = {
        5: range(5, 8),
        6: range(4, 10),
        7: range(3, 12),
        8: range(2, 13),
        9: range(3, 14),
        10: range(4, 14),
        11: range(5, 13),
        12: range(6, 12),
        13: range(7, 11),
    }
    for y, xs in pauldron.items():
        for x in xs:
            c.set(x, y, M_MID)
    for y, xs in ((5, range(5, 8)), (6, range(4, 9)), (7, range(3, 8))):
        for x in xs:
            c.set(x, y, M_LIGHT)
    c.set(5, 5, M_HI)
    c.set(4, 6, M_HI)
    for x in range(7, 11):
        c.set(x, 13, M_DARK)
    c.hline(6, 10, 10, M_JOINT)       # vent
    c.hline(4, 8, 8, M_STEELB)        # sensor strip

    # Hip skirt, thruster, and a longer leg.
    c.rect(8, 20, 4, 3, M_DARK)
    c.rect(9, 20, 3, 2, M_MID)
    c.hline(9, 11, 20, M_LIGHT)
    c.rect(5, 21, 3, 3, M_JOINT)      # hip thruster
    c.rect(6, 22, 1, 2, M_STEELB)
    # Legs stay at x<=12 so the mirrored pair keeps a real gap.
    c.rect(9, 21, 4, 5, M_MID)        # thigh
    c.hline(9, 12, 21, M_LIGHT)
    c.vline(12, 22, 25, M_DARK)
    c.rect(8, 25, 5, 3, M_DARK)       # knee guard
    c.rect(9, 25, 3, 2, M_MID)
    c.hline(9, 11, 25, M_HI)
    c.set(8, 26, M_JOINT)
    c.rect(9, 27, 3, 3, M_DARK)       # shin
    c.vline(9, 27, 29, M_MID)
    c.vline(11, 27, 29, M_JOINT)      # piston
    c.rect(8, 29, 5, 2, M_JOINT)      # boot
    c.hline(8, 12, 29, M_MID)
    c.hline(9, 12, 30, M_DARK)

    c.mirror_x()
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# 2. WEAPON PODS (24x12, pointing +X)
# =============================================================================

def make_weapon_cannon():
    """Belt-fed autocannon, barrel toward +x. Receiver, ammo box, vented shroud, muzzle brake."""
    c = Canvas(50, 16)

    # Top ammo box and a short belt of shells.
    c.rect(5, 1, 12, 4, M_DARK)
    c.rect(6, 1, 10, 2, M_MID)
    c.hline(6, 15, 1, M_LIGHT)
    for x in (7, 10, 13):
        c.set(x, 3, M_BRASS)
        c.set(x + 1, 3, M_BRASS)

    # Receiver.
    c.rect(2, 5, 16, 8, M_MID)
    c.hline(2, 17, 5, M_HI)
    c.hline(2, 17, 6, M_LIGHT)
    c.rect(2, 11, 16, 2, M_DARK)
    c.rect(8, 8, 5, 2, M_JOINT)      # ejection port
    c.hline(3, 6, 12, M_JOINT)        # charging handle

    # Barrel support, then a long vented shroud.
    c.rect(17, 6, 3, 6, M_DARK)
    c.rect(20, 7, 16, 4, M_MID)
    c.hline(20, 35, 7, M_LIGHT)
    c.hline(20, 35, 10, M_DARK)
    for x in range(22, 35, 3):
        c.vline(x, 7, 8, M_JOINT)
        c.set(x, 10, M_JOINT)
    c.hline(21, 35, 8, M_DARK)        # bore
    c.hline(21, 34, 9, M_HI)

    # Gas block, then three brake baffles. Ports are 3px so the outline cannot seal them.
    c.rect(31, 6, 4, 6, M_DARK)
    c.hline(31, 34, 6, M_LIGHT)
    c.rect(35, 6, 3, 6, M_JOINT)
    c.hline(35, 37, 6, M_HI)
    c.rect(41, 6, 2, 6, M_MID)
    c.hline(41, 42, 6, M_LIGHT)
    c.rect(46, 6, 2, 6, M_JOINT)
    c.hline(46, 47, 6, M_HI)

    c.add_outline(OUTLINE)
    return c


def make_weapon_minigun():
    """Rotary cannon, barrel toward +x. Motor, belt feed, three barrels held by clamp rings."""
    c = Canvas(54, 22)

    # Belt feed on top of the motor housing.
    c.rect(4, 1, 14, 3, M_DARK)
    c.hline(5, 16, 1, M_LIGHT)
    for x in (6, 9, 12, 15):
        c.set(x, 2, M_BRASS)
        c.set(x + 1, 2, M_BRASS)

    # Motor housing and drive.
    c.rect(2, 4, 16, 14, M_MID)
    c.hline(2, 17, 4, M_HI)
    c.hline(3, 16, 5, M_LIGHT)
    c.rect(2, 15, 16, 3, M_DARK)
    for x in (5, 8, 11):
        c.vline(x, 7, 13, M_JOINT)
    c.rect(5, 17, 9, 3, M_JOINT)      # drive motor
    c.hline(6, 12, 18, M_BRASS)

    # Three barrels. The gaps are 3px so the outline cannot fuse them.
    c.rect(16, 4, 28, 3, M_MID)
    c.hline(16, 43, 4, M_LIGHT)
    c.hline(18, 42, 5, M_DARK)
    c.rect(16, 10, 28, 3, M_MID)
    c.hline(16, 43, 10, M_HI)
    c.hline(18, 42, 11, M_DARK)
    c.rect(16, 16, 28, 3, M_DARK)
    c.hline(16, 43, 16, M_MID)
    c.hline(18, 42, 17, M_JOINT)

    # Clamp rings tie the barrels into one gun.
    c.rect(26, 3, 3, 17, M_JOINT)
    c.vline(26, 3, 19, M_LIGHT)
    c.rect(36, 3, 3, 17, M_DARK)
    c.vline(36, 3, 19, M_MID)

    # Muzzle crown stays on each barrel's rows so the three muzzles stay separate.
    c.rect(44, 4, 4, 3, M_DARK)
    c.rect(46, 5, 2, 1, M_JOINT)
    c.rect(44, 10, 4, 3, M_MID)
    c.rect(46, 11, 2, 1, M_JOINT)
    c.rect(44, 16, 4, 3, M_DARK)
    c.rect(46, 17, 2, 1, M_JOINT)

    c.add_outline(OUTLINE)
    return c


def make_weapon_sniper():
    """Rail anti-materiel rifle, barrel toward +x. Scope, power cell, coil barrel, bipod, brake."""
    c = Canvas(64, 20)

    # Stock, cheek riser, buttpad, grip.
    c.rect(2, 8, 11, 5, M_DARK)
    c.rect(3, 8, 9, 2, M_MID)
    c.hline(3, 11, 8, M_LIGHT)
    c.rect(5, 6, 7, 2, M_MID)
    c.hline(5, 11, 6, M_LIGHT)
    c.rect(1, 7, 2, 7, M_JOINT)
    c.rect(9, 13, 3, 4, M_DARK)
    c.rect(10, 14, 2, 2, M_JOINT)

    # Receiver.
    c.rect(13, 8, 14, 6, M_MID)
    c.hline(13, 26, 8, M_HI)
    c.hline(13, 26, 9, M_LIGHT)
    c.rect(13, 12, 14, 2, M_DARK)
    c.rect(18, 10, 6, 2, M_JOINT)    # bolt cover

    # Long optic. Objective lens is steel, not a glow.
    c.rect(15, 2, 16, 6, M_DARK)
    c.rect(16, 3, 14, 4, M_MID)
    c.hline(16, 29, 3, M_LIGHT)
    c.rect(14, 3, 2, 4, M_JOINT)      # eyepiece
    c.rect(29, 3, 3, 4, M_STEELB)     # objective
    c.rect(30, 4, 2, 2, M_LIGHT)
    c.rect(20, 1, 2, 2, M_MID)      # elevation turret
    c.rect(24, 1, 2, 2, M_MID)

    # Muted power cell under the receiver.
    c.rect(17, 14, 8, 3, M_DARK)
    c.rect(18, 15, 6, 1, M_STEELB)
    c.hline(18, 23, 14, M_LIGHT)

    # Handguard and bipod.
    c.rect(27, 9, 8, 4, M_MID)
    c.hline(27, 34, 9, M_LIGHT)
    c.hline(27, 34, 12, M_DARK)
    c.vline(29, 13, 17, M_JOINT)
    c.vline(32, 13, 17, M_JOINT)
    c.hline(28, 30, 17, M_DARK)
    c.hline(31, 33, 17, M_DARK)

    # Coil barrel: smooth bore, ribs that stay inside the barrel, ticks on the top rail.
    c.rect(35, 9, 20, 3, M_DARK)
    c.hline(35, 54, 9, M_LIGHT)
    c.hline(35, 54, 10, M_STEELB)
    c.hline(36, 53, 8, M_MID)
    for x in range(38, 53, 4):
        c.vline(x, 8, 11, M_JOINT)
        c.set(x, 10, M_STEELB)

    # Muzzle brake. The port is 3px so the outline leaves a hole.
    c.rect(55, 8, 2, 5, M_JOINT)
    c.hline(55, 56, 8, M_HI)
    c.rect(60, 8, 2, 5, M_MID)
    c.hline(60, 61, 8, M_LIGHT)

    c.add_outline(OUTLINE)
    return c


def make_weapon_rocket():
    """Armored four-rail pod in profile: three visible tubes, fins, and seeker noses. Faces +x."""
    c = Canvas(52, 24)

    c.rect(6, 1, 20, 2, M_DARK)       # mount rail
    c.hline(6, 25, 1, M_LIGHT)
    c.rect(3, 3, 28, 18, M_MID)
    c.hline(3, 30, 3, M_HI)
    c.hline(4, 29, 4, M_LIGHT)
    c.rect(3, 19, 28, 2, M_DARK)
    c.vline(14, 4, 19, M_JOINT)       # panel break
    c.rect(3, 6, 3, 12, M_JOINT)      # rear bulkhead

    # Bodies sit on y, y+1. Fin tips stay 3px apart so the outline cannot bridge the rounds.
    for y in (4, 11, 18):
        c.rect(7, y, 20, 3, M_JOINT)
        c.rect(8, y, 14, 2, M_DARK)
        c.hline(8, 20, y, M_MID)
        c.rect(29, y, 12, 2, M_DARK)  # round outside the pod
        c.hline(29, 38, y, M_MID)
        c.set(32, y - 1, M_JOINT)     # stub fin
        c.set(32, y + 2, M_JOINT)
        c.set(36, y - 1, M_DARK)
        c.set(36, y + 2, M_DARK)
        c.rect(41, y, 5, 2, M_RUST)   # seeker
        c.set(45, y, M_BRASS)
        c.set(45, y + 1, M_BRASS)

    c.add_outline(OUTLINE)
    return c


# =============================================================================
# 3. WEAPON PROJECTILES (16x16, facing +X)
# =============================================================================

def make_proj_cannon():
    c = Canvas(16, 16)
    c.rect(3, 7, 5, 2, (92, 74, 46, 200))
    c.rect(6, 6, 6, 4, M_BRASS)
    c.rect(8, 7, 5, 2, M_VIS_HI)
    c.set(13, 7, (210, 188, 140, 255))
    c.set(13, 8, (210, 188, 140, 255))
    c.add_outline(OUTLINE)
    return c


def make_proj_minigun():
    c = Canvas(16, 16)
    c.rect(4, 7, 5, 2, (110, 88, 52, 210))
    c.rect(8, 7, 4, 2, M_VIS_HI)
    c.add_outline(OUTLINE)
    return c


def make_proj_sniper():
    c = Canvas(16, 16)
    c.hline(2, 13, 7, M_STEELB)
    c.hline(2, 13, 8, M_STEELB)
    c.hline(6, 14, 7, (148, 174, 194, 255))
    c.hline(8, 14, 8, (148, 174, 194, 255))
    c.add_outline(OUTLINE)
    return c


def make_proj_rocket():
    c = Canvas(16, 16)
    # Smoke/ember tail
    c.rect(2, 7, 3, 2, (146, 78, 48, 220))
    c.set(4, 7, M_VIS_HI)
    # Rocket body + fins
    c.rect(5, 6, 6, 4, M_MID)
    c.rect(5, 5, 2, 6, M_DARK)
    c.rect(6, 6, 4, 1, M_LIGHT)
    # Warhead nose
    c.rect(11, 6, 2, 4, M_RUST)
    c.rect(13, 7, 2, 2, M_RUST)
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# 4. NORMAL ENEMY - Horned Crawler (32x32, Red / Black / Dark Purple)
# =============================================================================

def make_enemy_normal():
    c = Canvas(32, 32)
    # Left half, then mirror_x

    # Swept dark-purple/black horns
    c.rect(6, 4, 2, 4, E_BLK2)
    c.rect(7, 6, 3, 3, E_PURP_D)
    c.rect(8, 8, 3, 3, E_PURP_M)

    # Main Carapace (broad, hunched)
    c.ellipse(16, 15, 9, 8, E_BLK)
    c.ellipse(16, 14, 7, 6, E_BLK2)
    # Deep crimson dorsal ridge plates
    c.rect(11, 9, 5, 4, E_RED_D)
    c.rect(12, 10, 4, 3, E_RED_M)
    c.rect(13, 10, 3, 1, E_RED_L)
    c.rect(12, 14, 4, 3, E_RED_D)
    c.rect(13, 14, 3, 2, E_RED_M)

    # Dark purple side chitin
    c.rect(8, 12, 3, 5, E_PURP_D)
    c.rect(9, 13, 2, 3, E_PURP_M)

    # Ominous dark-red eyes & mandibles
    c.rect(11, 17, 3, 2, E_EYE)
    c.set(12, 17, E_RED_L)
    # Mandibles
    c.rect(11, 21, 2, 3, E_PURP_L)
    c.rect(12, 23, 2, 2, E_RED_D)

    # 4 Scuttling Legs (2 on left side)
    # Front-left leg
    c.rect(4, 15, 4, 2, E_BLK2)
    c.rect(3, 17, 2, 4, E_PURP_D)
    c.set(2, 20, E_RED_D)
    # Rear-left leg
    c.rect(6, 21, 4, 2, E_BLK2)
    c.rect(5, 23, 2, 4, E_PURP_D)
    c.set(4, 26, E_RED_D)

    c.mirror_x()
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# 5. ELITE ENEMY - Armored Stalker (32x32, Heavy Black / Dark Purple / Crimson)
# =============================================================================

def make_enemy_elite():
    c = Canvas(32, 32)
    # Left half, then mirror_x

    # Heavy spiked shoulder armor
    c.rect(4, 6, 7, 8, E_PURP_D)
    c.rect(5, 7, 5, 5, E_PURP_M)
    c.rect(6, 7, 3, 2, E_PURP_L)
    c.rect(3, 5, 2, 3, E_RED_M)    # crimson shoulder spike

    # Armored Obsidian Torso
    c.rect(10, 6, 6, 14, E_BLK)
    c.rect(11, 7, 5, 11, E_BLK2)
    # Crimson chest ribs / vents
    c.rect(12, 9, 4, 2, E_RED_D)
    c.rect(13, 9, 3, 1, E_RED_M)
    c.rect(12, 13, 4, 2, E_RED_M)
    c.rect(13, 13, 3, 1, E_RED_L)

    # Horned skull/visor head
    c.rect(12, 4, 4, 4, E_PURP_D)
    c.rect(13, 5, 3, 2, E_EYE)     # crimson slit eye

    # Heavy clawed forelimbs / legs
    c.rect(4, 15, 5, 4, E_BLK2)
    c.rect(3, 18, 3, 5, E_PURP_D)
    c.rect(3, 22, 2, 3, E_RED_M)   # claw

    # Rear legs
    c.rect(9, 20, 4, 6, E_BLK2)
    c.rect(10, 21, 2, 4, E_PURP_M)
    c.rect(8, 26, 5, 3, E_BLK)
    c.rect(9, 27, 3, 2, E_RED_D)

    c.mirror_x()
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# 6. ENEMY PROJECTILES (16x16, Red / Black / Dark Purple)
# =============================================================================

def make_enemy_proj_orb():
    c = Canvas(16, 16)
    c.circle(8, 8, 5.2, E_BLK)
    c.circle(8, 8, 4.2, E_PURP_D)
    c.circle(8, 8, 3.0, E_RED_D)
    c.circle(8, 8, 1.8, E_RED_M)
    c.set(8, 8, E_EYE)
    c.set(7, 7, E_RED_L)
    c.add_outline(OUTLINE)
    return c


def make_enemy_proj_shard():
    c = Canvas(16, 16)
    # Jagged dark-purple & crimson spike facing +X
    c.rect(3, 6, 4, 4, E_PURP_D)
    c.rect(5, 5, 5, 6, E_PURP_M)
    c.rect(8, 6, 4, 4, E_RED_D)
    c.rect(10, 7, 4, 2, E_RED_M)
    c.set(13, 7, E_EYE)
    c.set(13, 8, E_EYE)
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# 7. BOSS - Siege Juggernaut (64x64, Black / Deep Crimson / Dark Purple)
# =============================================================================

def make_boss():
    c = Canvas(64, 64)
    # Left half (0..31), then mirror_x

    # Heavy Rear/Shoulder Siege Cannon Turret
    c.rect(5, 10, 9, 18, E_BLK)
    c.rect(6, 11, 7, 15, E_BLK2)
    c.rect(7, 12, 5, 6, E_PURP_D)
    c.rect(8, 12, 3, 2, E_PURP_M)
    # Twin dark cannon barrels pointing down/forward
    c.rect(6, 28, 3, 9, E_BLK2)
    c.rect(10, 28, 3, 9, E_BLK2)
    c.vline(7, 29, 36, E_RED_D)
    c.vline(11, 29, 36, E_RED_D)
    c.rect(6, 36, 3, 2, E_RED_M)
    c.rect(10, 36, 3, 2, E_RED_M)

    # Massive Layered Shoulder Pauldron
    c.rect(12, 8, 11, 16, E_PURP_D)
    c.rect(13, 9, 9, 13, E_PURP_M)
    c.rect(14, 9, 7, 3, E_PURP_L)
    # Crimson armor trim on pauldron
    c.rect(13, 16, 9, 5, E_RED_D)
    c.rect(14, 17, 7, 3, E_RED_M)
    c.hline(14, 20, 17, E_RED_L)

    # Armored Crown / Horned Head
    c.rect(24, 5, 8, 10, E_BLK)
    c.rect(25, 6, 7, 8, E_BLK2)
    c.rect(22, 3, 3, 5, E_PURP_M)   # crown horn
    c.rect(26, 9, 6, 3, E_RED_D)
    c.rect(27, 10, 5, 2, E_EYE)      # ominous crimson visor

    # Central Hull / Torso
    c.rect(19, 15, 13, 25, E_BLK)
    c.rect(20, 16, 12, 22, E_BLK2)
    # Layered Crimson Rib Plates
    c.rect(21, 18, 11, 4, E_RED_D)
    c.rect(22, 18, 10, 2, E_RED_M)
    c.rect(22, 33, 10, 4, E_RED_D)
    c.rect(23, 34, 9, 2, E_PURP_D)

    # Exposed Central Molten-Red Reactor Core
    c.circle(31.5, 26.5, 6.2, E_BLK)
    c.circle(31.5, 26.5, 5.0, E_RED_D)
    c.circle(31.5, 26.5, 3.4, E_RED_M)
    c.circle(31.5, 26.5, 1.8, E_EYE)

    # Heavy Armored Waist / Hip Pistons
    c.rect(18, 40, 14, 6, E_BLK)
    c.rect(20, 41, 12, 4, E_PURP_D)
    c.rect(24, 42, 8, 2, E_RED_D)

    # Massive Siege Legs / Treads
    c.rect(13, 44, 11, 11, E_BLK2)
    c.rect(14, 45, 9, 8, E_PURP_D)
    c.rect(15, 46, 7, 3, E_RED_D)
    c.rect(16, 46, 5, 1, E_RED_M)
    # Heavy Foot / Tread Base
    c.rect(11, 54, 13, 6, E_BLK)
    c.rect(12, 55, 11, 4, E_BLK2)
    for tx in (13, 16, 19, 22):
        c.vline(tx, 55, 58, E_PURP_M)

    c.mirror_x()
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# TURNAROUNDS - front, side (facing +x), back
# =============================================================================

def make_mech_side():
    """Same striker in profile, facing +x. Backpack and canopy are the readable parts."""
    c = Canvas(40, 32)

    # Leg and boot first, toe toward the front.
    c.rect(14, 20, 8, 6, M_MID)
    c.hline(14, 21, 20, M_LIGHT)
    c.rect(13, 25, 9, 3, M_DARK)
    c.rect(14, 25, 6, 2, M_MID)
    c.hline(14, 19, 25, M_HI)
    c.rect(15, 27, 6, 3, M_DARK)
    c.vline(15, 27, 29, M_MID)
    c.rect(14, 29, 16, 2, M_JOINT)
    c.hline(14, 28, 29, M_MID)

    # Rear pack and two nozzles.
    c.rect(4, 7, 12, 12, M_DARK)
    c.hline(5, 14, 7, M_LIGHT)
    c.rect(6, 9, 7, 4, M_MID)
    c.rect(1, 8, 5, 4, M_JOINT)
    c.rect(2, 9, 2, 2, M_STEELB)
    c.rect(1, 14, 5, 4, M_JOINT)
    c.rect(2, 15, 2, 2, M_STEELB)

    # Chest and the small power slit.
    c.rect(16, 12, 12, 8, M_MID)
    c.hline(16, 27, 12, M_HI)
    c.hline(17, 26, 13, M_LIGHT)
    c.rect(22, 14, 3, 4, M_JOINT)
    c.vline(23, 15, 17, M_VISOR)
    c.set(23, 15, M_VIS_HI)

    # Arm and forward hardpoint.
    c.rect(20, 15, 7, 4, M_DARK)
    c.rect(24, 18, 6, 3, M_JOINT)
    c.set(26, 19, M_STEELB)
    c.rect(22, 20, 6, 6, M_DARK)
    c.hline(22, 27, 20, M_LIGHT)
    c.rect(28, 21, 5, 3, M_MID)
    c.set(31, 22, M_STEELB)

    # Swept pauldron over the shoulder.
    c.rect(12, 6, 14, 2, M_LIGHT)
    c.rect(10, 8, 16, 4, M_MID)
    c.hline(11, 24, 8, M_HI)
    c.hline(12, 22, 11, M_DARK)
    c.hline(12, 20, 10, M_STEELB)

    # Canopy, in front of the pauldron.
    c.rect(20, 4, 8, 8, M_MID)
    c.hline(21, 26, 4, M_HI)
    c.rect(25, 6, 4, 4, M_DARK)
    c.rect(26, 7, 3, 2, M_VISOR)
    c.set(28, 7, M_VIS_HI)
    c.rect(22, 11, 5, 2, M_JOINT)

    c.add_outline(OUTLINE)
    return c


def make_mech_back():
    """Rear of the same striker: closed helmet, twin pack nozzles, same shoulders and legs."""
    c = Canvas(32, 32)

    c.line(5, 3, 8, 12, M_DARK)
    c.line(4, 4, 7, 12, M_MID)
    c.line(4, 4, 6, 8, M_LIGHT)
    c.set(4, 4, M_HI)

    # Closed helmet. A seam instead of the canopy.
    c.set(15, 2, M_HI)
    c.rect(14, 3, 2, 2, M_LIGHT)
    c.rect(13, 4, 3, 5, M_MID)
    c.hline(14, 15, 4, M_HI)
    c.hline(13, 15, 7, M_JOINT)
    c.rect(14, 8, 2, 1, M_DARK)

    c.rect(12, 9, 4, 2, M_MID)
    c.hline(12, 15, 9, M_LIGHT)

    # Thruster pack. Bores are dark paint, so the outline cannot open a hole between them.
    c.rect(10, 11, 6, 8, M_DARK)
    c.hline(10, 15, 11, M_LIGHT)
    c.rect(11, 13, 3, 4, M_JOINT)
    c.rect(12, 14, 1, 2, M_STEELB)
    c.hline(11, 15, 18, M_JOINT)

    c.rect(12, 19, 4, 2, M_JOINT)

    c.rect(6, 14, 4, 3, M_DARK)
    c.rect(7, 14, 2, 2, M_MID)
    c.rect(5, 16, 5, 2, M_JOINT)
    c.hline(6, 9, 16, M_MID)
    c.rect(6, 18, 4, 4, M_DARK)
    c.hline(6, 9, 18, M_LIGHT)

    pauldron = {
        5: range(5, 8),
        6: range(4, 10),
        7: range(3, 12),
        8: range(2, 13),
        9: range(3, 14),
        10: range(4, 14),
        11: range(5, 13),
        12: range(6, 12),
        13: range(7, 11),
    }
    for y, xs in pauldron.items():
        for x in xs:
            c.set(x, y, M_MID)
    for y, xs in ((5, range(5, 8)), (6, range(4, 9)), (7, range(3, 8))):
        for x in xs:
            c.set(x, y, M_LIGHT)
    c.hline(6, 10, 10, M_JOINT)
    for x in range(7, 11):
        c.set(x, 13, M_DARK)

    c.rect(8, 20, 4, 3, M_DARK)
    c.hline(9, 11, 20, M_LIGHT)
    c.rect(5, 21, 3, 3, M_JOINT)
    c.rect(6, 22, 1, 2, M_STEELB)
    c.rect(9, 21, 4, 5, M_MID)
    c.hline(9, 12, 21, M_LIGHT)
    c.rect(8, 25, 5, 3, M_DARK)
    c.rect(9, 25, 3, 2, M_MID)
    c.hline(9, 11, 25, M_HI)
    c.rect(9, 27, 3, 3, M_DARK)
    c.vline(9, 27, 29, M_MID)
    c.rect(8, 29, 5, 2, M_JOINT)
    c.hline(8, 12, 29, M_DARK)

    c.mirror_x()
    c.vline(15, 12, 17, M_JOINT)
    c.vline(16, 12, 17, M_JOINT)
    c.add_outline(OUTLINE)
    return c


def _bore(c, x, y, r, wall, hole):
    c.circle(x, y, r, wall)
    c.circle(x, y, max(0.6, r - 1.4), hole)


def make_autocannon_front():
    c = Canvas(24, 24)
    c.rect(7, 2, 10, 5, M_DARK)       # ammo box from the muzzle
    c.hline(8, 15, 2, M_LIGHT)
    for x in (9, 12, 14):
        c.set(x, 4, M_BRASS)
    c.circle(12, 14, 8, M_MID)
    c.circle(12, 14, 6.2, M_DARK)
    c.circle(12, 14, 3.2, M_JOINT)    # bore
    c.circle(12, 14, 1.4, M_HI)
    c.add_outline(OUTLINE)
    return c


def make_autocannon_back():
    c = Canvas(24, 24)
    c.rect(6, 2, 12, 6, M_DARK)
    c.hline(7, 16, 2, M_LIGHT)
    for x in (8, 11, 14):
        c.set(x, 4, M_BRASS)
        c.set(x + 1, 4, M_BRASS)
    c.rect(4, 8, 16, 12, M_MID)
    c.hline(4, 19, 8, M_HI)
    c.rect(4, 17, 16, 3, M_DARK)
    c.rect(8, 12, 8, 4, M_JOINT)      # rear plate
    c.hline(6, 10, 19, M_JOINT)       # charging handle
    c.add_outline(OUTLINE)
    return c


def make_minigun_front():
    c = Canvas(24, 24)
    c.rect(8, 1, 8, 4, M_DARK)
    c.hline(9, 14, 1, M_LIGHT)
    c.set(10, 3, M_BRASS)
    c.set(13, 3, M_BRASS)
    c.circle(12, 14, 9, M_DARK)
    c.circle(12, 14, 8, M_MID)
    for x, y in ((12, 8), (17, 11), (17, 16), (12, 19), (7, 16), (7, 11)):
        _bore(c, x, y, 2.3, M_LIGHT, M_JOINT)
    c.circle(12, 14, 1.5, M_STEELB)
    c.add_outline(OUTLINE)
    return c


def make_minigun_back():
    c = Canvas(24, 24)
    c.rect(7, 1, 10, 5, M_DARK)
    c.hline(8, 15, 1, M_LIGHT)
    for x in (9, 12, 14):
        c.set(x, 3, M_BRASS)
    c.circle(12, 14, 8, M_MID)
    c.circle(12, 14, 6, M_DARK)
    for x in (8, 11, 14):
        c.vline(x, 10, 17, M_JOINT)   # motor ribs
    c.rect(8, 19, 8, 3, M_JOINT)
    c.hline(9, 14, 20, M_BRASS)
    c.add_outline(OUTLINE)
    return c


def make_sniper_front():
    c = Canvas(24, 24)
    c.circle(12, 7, 5, M_DARK)        # scope
    c.circle(12, 7, 3.4, M_MID)
    c.circle(12, 7, 1.6, M_STEELB)
    c.rect(9, 12, 6, 3, M_MID)        # barrel under the optic
    c.circle(12, 16, 3.2, M_DARK)
    c.circle(12, 16, 1.3, M_JOINT)
    c.vline(6, 16, 22, M_JOINT)       # bipod
    c.vline(17, 16, 22, M_JOINT)
    c.hline(5, 7, 22, M_DARK)
    c.hline(16, 18, 22, M_DARK)
    c.add_outline(OUTLINE)
    return c


def make_sniper_back():
    c = Canvas(24, 24)
    c.rect(4, 7, 16, 10, M_DARK)      # buttpad
    c.rect(6, 8, 12, 7, M_MID)
    c.hline(6, 17, 8, M_LIGHT)
    c.circle(12, 6, 3.2, M_DARK)      # eyepiece
    c.circle(12, 6, 1.5, M_JOINT)
    c.rect(10, 17, 4, 5, M_JOINT)     # grip
    c.rect(11, 18, 2, 3, M_DARK)
    c.add_outline(OUTLINE)
    return c


def make_rocket_front():
    c = Canvas(24, 24)
    c.rect(3, 2, 18, 20, M_MID)
    c.hline(3, 20, 2, M_HI)
    c.rect(3, 19, 18, 3, M_DARK)
    c.rect(6, 1, 12, 2, M_JOINT)     # rail
    for x in (8, 15):
        for y in (6, 11, 16):
            c.circle(x, y, 2.4, M_JOINT)
            c.circle(x, y, 1.2, M_RUST)
    c.add_outline(OUTLINE)
    return c


def make_rocket_back():
    c = Canvas(24, 24)
    c.rect(3, 2, 18, 20, M_DARK)
    c.hline(3, 20, 2, M_LIGHT)
    c.rect(4, 4, 16, 15, M_MID)
    c.rect(6, 1, 12, 2, M_JOINT)
    for x in (8, 15):
        for y in (7, 12, 17):
            c.circle(x, y, 2.0, M_JOINT)
            c.circle(x, y, 0.8, M_DARK)  # capped exhaust
    c.add_outline(OUTLINE)
    return c


def make_enemy_normal_side():
    """Horned crawler in profile, facing +x."""
    c = Canvas(40, 32)
    c.line(10, 16, 4, 6, E_BLK)
    c.line(11, 16, 6, 8, E_PURP_D)
    c.line(12, 16, 8, 10, E_PURP_M)
    c.ellipse(18, 16, 10, 6, E_BLK)
    c.ellipse(18, 15, 8, 4, E_BLK2)
    c.rect(12, 11, 12, 4, E_RED_D)
    c.rect(14, 12, 8, 2, E_RED_M)
    c.rect(24, 12, 10, 8, E_PURP_D)
    c.rect(26, 13, 6, 4, E_PURP_M)
    c.rect(30, 14, 3, 2, E_EYE)
    c.set(31, 14, E_RED_L)
    c.rect(31, 19, 5, 3, E_PURP_L)
    c.rect(33, 21, 4, 3, E_RED_D)
    c.rect(12, 20, 5, 2, E_BLK2)
    c.rect(10, 22, 2, 6, E_PURP_D)
    c.set(9, 27, E_RED_D)
    c.rect(22, 20, 5, 2, E_BLK2)
    c.rect(24, 22, 2, 6, E_PURP_D)
    c.set(23, 27, E_RED_D)
    c.add_outline(OUTLINE)
    return c


def make_enemy_normal_back():
    c = Canvas(32, 32)
    c.rect(6, 5, 3, 6, E_BLK2)
    c.rect(7, 8, 4, 4, E_PURP_D)
    c.ellipse(16, 16, 9, 8, E_BLK)
    c.ellipse(16, 15, 7, 6, E_BLK2)
    c.rect(12, 10, 4, 8, E_RED_D)
    c.rect(13, 11, 3, 5, E_RED_M)
    c.rect(4, 16, 4, 2, E_BLK2)
    c.rect(3, 18, 2, 6, E_PURP_D)
    c.rect(7, 22, 4, 2, E_BLK2)
    c.rect(6, 24, 2, 5, E_PURP_D)
    c.mirror_x()
    c.add_outline(OUTLINE)
    return c


def make_enemy_elite_side():
    """Armored stalker in profile, facing +x."""
    c = Canvas(36, 32)
    c.rect(8, 6, 10, 14, E_BLK)
    c.rect(10, 7, 8, 10, E_BLK2)
    c.rect(12, 9, 5, 3, E_RED_D)
    c.rect(13, 10, 3, 1, E_RED_M)
    c.rect(12, 14, 5, 2, E_RED_M)
    c.rect(16, 4, 8, 7, E_PURP_D)
    c.rect(20, 6, 4, 3, E_EYE)
    c.rect(4, 5, 8, 8, E_PURP_D)
    c.rect(5, 6, 6, 4, E_PURP_M)
    c.rect(3, 4, 3, 4, E_RED_M)       # shoulder spike
    c.rect(18, 14, 8, 4, E_BLK2)
    c.rect(22, 17, 6, 4, E_PURP_D)
    c.rect(26, 20, 5, 3, E_RED_M)     # claw
    c.rect(12, 18, 8, 6, E_BLK2)
    c.rect(13, 19, 5, 4, E_PURP_M)
    c.rect(11, 24, 8, 3, E_PURP_D)
    c.rect(10, 26, 10, 4, E_BLK)
    c.hline(11, 18, 27, E_RED_D)
    c.add_outline(OUTLINE)
    return c


def make_enemy_elite_back():
    c = Canvas(32, 32)
    c.rect(4, 6, 7, 8, E_PURP_D)
    c.rect(5, 7, 5, 4, E_PURP_M)
    c.rect(3, 4, 3, 4, E_RED_M)
    c.rect(11, 5, 5, 16, E_BLK)
    c.rect(12, 6, 4, 12, E_BLK2)
    c.rect(13, 8, 2, 8, E_RED_D)
    c.vline(14, 9, 14, E_RED_M)
    c.rect(10, 20, 6, 5, E_BLK2)
    c.rect(9, 25, 7, 5, E_BLK)
    c.hline(10, 14, 26, E_RED_D)
    c.mirror_x()
    c.add_outline(OUTLINE)
    return c


def make_boss_side():
    """Siege juggernaut in profile, facing +x. Shoulder cannon, flank core, tread foot."""
    c = Canvas(56, 48)
    c.rect(8, 16, 28, 18, E_BLK)
    c.rect(10, 17, 24, 14, E_BLK2)
    c.rect(14, 19, 16, 4, E_RED_D)
    c.rect(16, 20, 12, 2, E_RED_M)
    c.circle(24, 28, 5, E_BLK)
    c.circle(24, 28, 3.6, E_RED_D)
    c.circle(24, 28, 2.0, E_RED_M)
    c.circle(24, 28, 0.9, E_EYE)
    c.rect(30, 14, 12, 12, E_PURP_D)
    c.rect(32, 15, 8, 8, E_PURP_M)
    c.rect(36, 18, 6, 3, E_EYE)
    c.rect(6, 10, 14, 12, E_PURP_D)
    c.rect(8, 11, 10, 8, E_PURP_M)
    c.rect(4, 8, 6, 6, E_RED_D)
    # Cannon hangs from the rear shoulder, clear of the leg.
    c.rect(6, 22, 6, 14, E_BLK2)
    c.vline(8, 24, 34, E_RED_D)
    c.rect(5, 34, 8, 4, E_RED_M)
    c.rect(16, 32, 16, 8, E_BLK2)
    c.rect(18, 33, 12, 5, E_PURP_D)
    c.rect(14, 38, 24, 7, E_BLK)
    c.rect(16, 40, 20, 4, E_BLK2)
    for x in (18, 24, 30, 34):
        c.vline(x, 40, 43, E_PURP_M)
    c.add_outline(OUTLINE)
    return c


def make_boss_back():
    c = Canvas(48, 48)
    # Left half, then mirror. Rear armor, cannon breeches, vents. No face core.
    c.rect(4, 8, 10, 16, E_PURP_D)
    c.rect(6, 10, 7, 12, E_PURP_M)
    c.rect(8, 12, 4, 4, E_RED_D)
    c.rect(6, 24, 5, 10, E_BLK2)      # cannon breech
    c.rect(7, 26, 3, 6, E_BLK)
    c.rect(7, 32, 3, 2, E_RED_M)
    c.rect(14, 10, 10, 20, E_BLK)
    c.rect(16, 12, 8, 16, E_BLK2)
    c.rect(18, 14, 6, 4, E_RED_D)
    c.rect(19, 15, 4, 2, E_RED_M)
    c.rect(18, 22, 6, 4, E_PURP_D)
    c.rect(14, 30, 10, 6, E_BLK)
    c.rect(10, 34, 10, 8, E_BLK2)
    c.rect(12, 36, 6, 4, E_PURP_D)
    c.rect(8, 40, 14, 6, E_BLK)
    for x in (10, 14, 18):
        c.vline(x, 41, 44, E_PURP_M)
    c.mirror_x()
    c.rect(22, 16, 4, 8, E_BLK)
    c.vline(23, 18, 22, E_RED_D)
    c.vline(24, 18, 22, E_RED_D)
    c.add_outline(OUTLINE)
    return c


# =============================================================================
# Build Preview Sheet
# =============================================================================

def main():
    out_dir = os.path.join("Prototype", "art_gen", "preview")
    spr_dir = os.path.join(out_dir, "sprites")
    os.makedirs(spr_dir, exist_ok=True)

    mech = make_mech()
    mech_side = make_mech_side()
    mech_back = make_mech_back()
    w_cannon = make_weapon_cannon()
    w_minigun = make_weapon_minigun()
    w_sniper = make_weapon_sniper()
    w_rocket = make_weapon_rocket()
    w_views = {
        "autocannon": (w_cannon, make_autocannon_front(), make_autocannon_back()),
        "minigun": (w_minigun, make_minigun_front(), make_minigun_back()),
        "sniper": (w_sniper, make_sniper_front(), make_sniper_back()),
        "rocket": (w_rocket, make_rocket_front(), make_rocket_back()),
    }

    p_cannon = make_proj_cannon()
    p_minigun = make_proj_minigun()
    p_sniper = make_proj_sniper()
    p_rocket = make_proj_rocket()

    e_normal = make_enemy_normal()
    e_normal_side = make_enemy_normal_side()
    e_normal_back = make_enemy_normal_back()
    e_elite = make_enemy_elite()
    e_elite_side = make_enemy_elite_side()
    e_elite_back = make_enemy_elite_back()
    ep_orb = make_enemy_proj_orb()
    ep_shard = make_enemy_proj_shard()
    boss = make_boss()
    boss_side = make_boss_side()
    boss_back = make_boss_back()

    sprites = {
        "mech_front_32x32.png": mech,
        "mech_side_40x32.png": mech_side,
        "mech_back_32x32.png": mech_back,
        "weapon_autocannon_50x16.png": w_cannon,
        "weapon_autocannon_front.png": w_views["autocannon"][1],
        "weapon_autocannon_back.png": w_views["autocannon"][2],
        "weapon_minigun_54x22.png": w_minigun,
        "weapon_minigun_front.png": w_views["minigun"][1],
        "weapon_minigun_back.png": w_views["minigun"][2],
        "weapon_sniper_64x20.png": w_sniper,
        "weapon_sniper_front.png": w_views["sniper"][1],
        "weapon_sniper_back.png": w_views["sniper"][2],
        "weapon_rocket_52x24.png": w_rocket,
        "weapon_rocket_front.png": w_views["rocket"][1],
        "weapon_rocket_back.png": w_views["rocket"][2],
        "proj_cannon_16x16.png": p_cannon,
        "proj_minigun_16x16.png": p_minigun,
        "proj_sniper_16x16.png": p_sniper,
        "proj_rocket_16x16.png": p_rocket,
        "enemy_normal_front_32x32.png": e_normal,
        "enemy_normal_side_40x32.png": e_normal_side,
        "enemy_normal_back_32x32.png": e_normal_back,
        "enemy_elite_front_32x32.png": e_elite,
        "enemy_elite_side_36x32.png": e_elite_side,
        "enemy_elite_back_32x32.png": e_elite_back,
        "enemy_proj_orb_16x16.png": ep_orb,
        "enemy_proj_shard_16x16.png": ep_shard,
        "boss_front_64x64.png": boss,
        "boss_side_56x48.png": boss_side,
        "boss_back_48x48.png": boss_back,
    }
    for name, spr in sprites.items():
        spr.save(os.path.join(spr_dir, name))

    # Composite preview sheet on the game's actual arena checker background
    W, H = 1360, 760
    bg_dark = (28, 30, 38, 255)
    bg_light = (34, 37, 46, 255)
    sheet = Canvas(W, H, bg_dark)

    # Subtle 32px checker grid matching Art.Checker()
    for gy in range(0, H, 32):
        for gx in range(0, W, 32):
            if ((gx // 32) + (gy // 32)) % 2 == 1:
                sheet.rect(gx, gy, 32, 32, bg_light)

    panel_bg = (20, 22, 28, 210)
    panel_border = (62, 68, 84, 255)
    txt_title = (196, 202, 214, 255)
    txt_sub = (140, 148, 164, 255)

    def panel(x, y, w, h, title):
        sheet.rect(x, y, w, h, panel_bg)
        sheet.hline(x, x + w - 1, y, panel_border)
        sheet.hline(x, x + w - 1, y + h - 1, panel_border)
        sheet.vline(x, y, y + h - 1, panel_border)
        sheet.vline(x + w - 1, y, y + h - 1, panel_border)
        draw_text(sheet, x + 12, y + 10, title, txt_title, scale=2)

    # Header
    draw_text(sheet, 28, 20, "LAST COORDINATE - ASSET DESIGN PREVIEW (MUTED PIXEL ART)", txt_title, scale=3)

    # Row 1: Mech | Weapons | Weapon Projectiles
    panel(24, 60, 280, 300, "MECH (32X32)")
    sheet.blit_scaled(mech, 24 + 44, 118, 6)

    panel(316, 60, 620, 300, "WEAPONS")
    weapons = [
        ("AUTOCANNON", w_cannon, 332, 100, 4),
        ("MINIGUN", w_minigun, 560, 96, 3),
        ("SNIPER", w_sniper, 332, 200, 4),
        ("ROCKET", w_rocket, 640, 196, 3),
    ]
    for label, spr, wx, wy, sc in weapons:
        sheet.blit_scaled(spr, wx, wy, sc)
        draw_text(sheet, wx, wy + spr.h * sc + 6, label, txt_sub, scale=2)

    panel(948, 60, 388, 300, "WEAPON SHOTS (16X16)")
    projs = [
        ("AUTOCANNON", p_cannon, 980, 110),
        ("MINIGUN", p_minigun, 1160, 110),
        ("SNIPER", p_sniper, 980, 220),
        ("ROCKET", p_rocket, 1160, 220),
    ]
    for label, spr, px, py in projs:
        sheet.blit_scaled(spr, px, py, 5)
        draw_text(sheet, px, py + 82, label, txt_sub, scale=2)

    # Row 2: Enemies | Enemy Projectiles | Boss
    panel(24, 376, 500, 360, "ENEMIES (32X32)")
    sheet.blit_scaled(e_normal, 70, 430, 6)
    draw_text(sheet, 78, 650, "NORMAL CRAWLER", txt_sub, scale=2)
    sheet.blit_scaled(e_elite, 300, 430, 6)
    draw_text(sheet, 310, 650, "ELITE STALKER", txt_sub, scale=2)

    panel(540, 376, 250, 360, "ENEMY SHOTS")
    sheet.blit_scaled(ep_orb, 610, 440, 6)
    draw_text(sheet, 590, 550, "PLASMA ORB", txt_sub, scale=2)
    sheet.blit_scaled(ep_shard, 610, 590, 6)
    draw_text(sheet, 590, 700, "DARK SHARD", txt_sub, scale=2)

    panel(808, 376, 528, 360, "BOSS (64X64)")
    sheet.blit_scaled(boss, 808 + 104, 420, 5)

    preview_path = os.path.join(out_dir, "design_preview.png")
    sheet.save(preview_path)

    # Front / side / back sheet. Side views face +x, the same direction as the weapon pods.
    TW, TH = 1680, 1180
    turn = Canvas(TW, TH, bg_dark)
    for gy in range(0, TH, 32):
        for gx in range(0, TW, 32):
            if ((gx // 32) + (gy // 32)) % 2 == 1:
                turn.rect(gx, gy, 32, 32, bg_light)

    def tpanel(x, y, w, h, title):
        turn.rect(x, y, w, h, panel_bg)
        turn.hline(x, x + w - 1, y, panel_border)
        turn.hline(x, x + w - 1, y + h - 1, panel_border)
        turn.vline(x, y, y + h - 1, panel_border)
        turn.vline(x + w - 1, y, y + h - 1, panel_border)
        draw_text(turn, x + 12, y + 10, title, txt_title, scale=2)

    def show(spr, x, y, scale, label):
        draw_text(turn, x, y, label, txt_sub, scale=2)
        turn.blit_scaled(spr, x, y + 16, scale)

    draw_text(turn, 28, 18, "LAST COORDINATE - FRONT / SIDE / BACK", txt_title, scale=3)

    tpanel(24, 52, 1632, 300, "MECH")
    show(mech, 120, 100, 7, "FRONT")
    show(mech_side, 560, 100, 7, "SIDE")
    show(mech_back, 1120, 100, 7, "BACK")

    tpanel(24, 368, 1632, 340, "WEAPONS")
    for i, name in enumerate(("autocannon", "minigun", "sniper", "rocket")):
        side, front, back = w_views[name]
        x = 48 + i * 400
        show(side, x, 412, 3, name.upper() + " SIDE")
        show(front, x, 540, 4, "FRONT")
        show(back, x + 140, 540, 4, "BACK")

    tpanel(24, 724, 1632, 430, "HOSTILES")
    groups = [
        ("CRAWLER", e_normal, e_normal_side, e_normal_back, 3),
        ("ELITE", e_elite, e_elite_side, e_elite_back, 3),
        ("BOSS", boss, boss_side, boss_back, 3),
    ]
    gx = 48
    gap = 28
    for name, front, side, back, scale in groups:
        show(front, gx, 770, scale, name + " FRONT")
        side_x = gx + front.w * scale + gap
        show(side, side_x, 770, scale, "SIDE")
        show(back, side_x + side.w * scale + gap, 770, scale, "BACK")
        gx = side_x + side.w * scale + gap + back.w * scale + 56

    turn_path = os.path.join(out_dir, "turnaround.png")
    turn.save(turn_path)
    print(f"Saved preview to: {os.path.abspath(preview_path)}")
    print(f"Saved turnaround to: {os.path.abspath(turn_path)}")


if __name__ == "__main__":
    main()
