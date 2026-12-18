"""8-frame cycles for the live prototype.

Size rule in use: A. Every frame is the live still's pixel canvas at 16 pixels
per unit (hostile, Mech, elite, ranged, cannon shot). The cannon housing keeps
the pod rule, ppu = width / 1.05, on the live 760x227 canvas. The Boss stills
keep their generator canvases, with ppu chosen so the drawn width stays 2.5.

Rule B (ppu = frame width / locked world width, generator canvas) was measured
and not used. On the normal hostile the generator side still is 40x32. Mapped
to the locked 0.8 width its opaque body is about 0.70 x 0.48, against the live
still's 0.80 x 0.80. The same rule on the Mech side still (40x32 into a locked
width of 1) is 1.00 x 0.80, so a side frame 0 would fail the 1x1 Mech still.
It also leaves 16 pixels per unit, which the still check requires of the Mech,
the normal hostile, and the cannon shot.

Container in use: eight PNGs. A strip of eight equal cells is written next to
the contact sheet for the comparison. An unsliced strip is eight cells wide, so
at 16 pixels per unit and scale 0.8 it would be 6.4 world units wide and fail
the normal-hostile still. Slicing it back into cells matches the eight PNGs.
The runtime loads the eight files so each sprite's width is one cell.

The cycle runs at 12 frames a second.

The generator has no ranged-hostile still. The ranged cycle below is drawn in
the same palette so the live check can lock a picture. It is not a make_* still.
"""
import os
import struct
import uuid
import zlib

import generate_design_preview as gen

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, ".."))
PREVIEW = os.path.join(HERE, "preview", "walk")
FRAMES = os.path.join(
    ROOT, "LastCoordinate_Prototype", "Assets", "StreamingAssets", "frames"
)
POD = os.path.join(
    ROOT, "LastCoordinate_Prototype", "Assets", "StreamingAssets", "cannon-pod.png"
)

# Stride big enough to survive the fit onto the 16px live canvas.
HOSTILE_STRIDE = (
    (0, 0, 0),
    (-3, 3, 1),
    (-5, 4, 0),
    (-2, 0, -2),
    (3, -3, 0),
    (5, -4, 1),
    (2, -1, 0),
    (-1, 2, -2),
)
MECH_STRIDE = (
    (0, 0),
    (4, 1),
    (6, 0),
    (3, -2),
    (-2, 1),
    (-4, 1),
    (-6, 0),
    (-3, -2),
)
ELITE_STRIDE = (
    (0, 0, 0),
    (-3, 3, 1),
    (-4, 2, 0),
    (-1, -2, -2),
    (3, -3, 0),
    (4, -4, 1),
    (1, -2, 0),
    (-2, 2, -2),
)
RANGED_STRIDE = HOSTILE_STRIDE


def clone(c):
    d = gen.Canvas(c.w, c.h)
    d.px[:] = c.px
    return d


def opaque_box(c):
    minx, miny, maxx, maxy = c.w, c.h, -1, -1
    for y in range(c.h):
        for x in range(c.w):
            if c.get(x, y)[3] == 0:
                continue
            minx = min(minx, x)
            miny = min(miny, y)
            maxx = max(maxx, x)
            maxy = max(maxy, y)
    if maxx < 0:
        return 0, 0, 0, 0
    return minx, miny, maxx, maxy


def translate(c, dx, dy):
    d = gen.Canvas(c.w, c.h)
    for y in range(c.h):
        for x in range(c.w):
            col = c.get(x, y)
            if col[3]:
                d.set(x + dx, y + dy, col)
    return d


def shift_regions(c, regions):
    """regions: (x0, x1, y0, y1, dx, dy) with x1/y1 exclusive."""
    grabbed = []
    for x0, x1, y0, y1, dx, dy in regions:
        pts = []
        for y in range(max(0, y0), min(c.h, y1)):
            for x in range(max(0, x0), min(c.w, x1)):
                col = c.get(x, y)
                if col[3]:
                    pts.append((x, y, col))
        grabbed.append((pts, dx, dy))
    for pts, _dx, _dy in grabbed:
        for x, y, _col in pts:
            i = (y * c.w + x) * 4
            c.px[i : i + 4] = b"\x00\x00\x00\x00"
    for pts, dx, dy in grabbed:
        for x, y, col in pts:
            c.set(x + dx, y + dy, col)


def fit_all(frames, dw, dh):
    """One crop and one scale for the whole cycle, so the body does not pop."""
    boxes = [opaque_box(f) for f in frames]
    box = (
        min(b[0] for b in boxes),
        min(b[1] for b in boxes),
        max(b[2] for b in boxes),
        max(b[3] for b in boxes),
    )
    cw, ch = box[2] - box[0] + 1, box[3] - box[1] + 1
    scale = min(dw / cw, dh / ch)
    sw = max(1, int(round(cw * scale)))
    sh = max(1, int(round(ch * scale)))
    sw = min(sw, dw)
    sh = min(sh, dh)
    ox = (dw - sw) // 2
    oy = (dh - sh) // 2
    out = []
    for src in frames:
        dst = gen.Canvas(dw, dh)
        for y in range(sh):
            sy = box[1] + min(ch - 1, int((y + 0.5) * ch / sh))
            for x in range(sw):
                sx = box[0] + min(cw - 1, int((x + 0.5) * cw / sw))
                col = src.get(sx, sy)
                if col[3]:
                    dst.set(ox + x, oy + y, col)
        out.append(dst)
    return out


def to_grey(c):
    g = gen.Canvas(c.w, c.h)
    for y in range(c.h):
        for x in range(c.w):
            r, gc, b, a = c.get(x, y)
            if a == 0:
                continue
            v = int(round(0.299 * r + 0.587 * gc + 0.114 * b))
            g.set(x, y, (v, v, v, a))
    return g


def flip_x(c):
    d = gen.Canvas(c.w, c.h)
    for y in range(c.h):
        for x in range(c.w):
            col = c.get(x, y)
            if col[3]:
                d.set(c.w - 1 - x, y, col)
    return d


def scale_nn(c, n):
    d = gen.Canvas(c.w * n, c.h * n)
    for y in range(c.h):
        for x in range(c.w):
            col = c.get(x, y)
            if col[3] == 0:
                continue
            d.rect(x * n, y * n, n, n, col)
    return d


def sheet(frames, scale, gap=4):
    cell_w = frames[0].w * scale
    cell_h = frames[0].h * scale
    c = gen.Canvas(len(frames) * (cell_w + gap) + gap, cell_h + gap * 2, (20, 22, 28, 255))
    for i, f in enumerate(frames):
        big = scale_nn(f, scale)
        # blit
        ox = gap + i * (cell_w + gap)
        oy = gap
        for y in range(big.h):
            for x in range(big.w):
                col = big.get(x, y)
                if col[3]:
                    c.set(ox + x, oy + y, col)
    return c


def hostile_frame(rear_dx, front_dx, bob):
    c = clone(gen.make_enemy_normal_side())
    if rear_dx or front_dx:
        shift_regions(
            c,
            (
                (0, 18, 19, 32, rear_dx, 0),
                (18, 40, 19, 32, front_dx, 0),
            ),
        )
    if bob:
        c = translate(c, 0, bob)
    return c


def mech_frame(boot_dx, bob):
    c = clone(gen.make_mech_side())
    if boot_dx:
        shift_regions(c, ((0, 40, 22, 32, boot_dx, 0),))
    if bob:
        c = translate(c, 0, bob)
    return c


def elite_frame(rear_dx, front_dx, bob):
    c = clone(gen.make_enemy_elite_side())
    if rear_dx or front_dx:
        shift_regions(
            c,
            (
                (0, 20, 22, 32, rear_dx, 0),
                (20, 36, 16, 32, front_dx, 0),
            ),
        )
    if bob:
        c = translate(c, 0, bob)
    return c


def draw_ranged_side(rear_dx, front_dx, bob):
    """No generator still exists for the ranged hostile. Same palette, facing +x."""
    c = gen.Canvas(40, 32)
    by = bob
    c.ellipse(15, 14 + by, 6, 5, gen.E_BLK)
    c.ellipse(15, 13 + by, 4, 3, gen.E_BLK2)
    c.rect(18, 8 + by, 7, 7, gen.E_PURP_D)
    c.rect(20, 10 + by, 4, 3, gen.E_PURP_M)
    c.rect(22, 11 + by, 2, 2, gen.E_EYE)
    # Shard launcher, barrel toward +x.
    c.rect(22, 14 + by, 12, 3, gen.E_BLK2)
    c.rect(24, 15 + by, 8, 1, gen.E_RED_D)
    c.rect(33, 13 + by, 4, 5, gen.E_RED_M)
    c.set(36, 15 + by, gen.E_EYE)
    c.rect(10 + rear_dx, 18 + by, 4, 2, gen.E_BLK2)
    c.rect(11 + rear_dx, 20 + by, 2, 7, gen.E_PURP_D)
    c.set(10 + rear_dx, 26 + by, gen.E_RED_D)
    c.rect(18 + front_dx, 18 + by, 4, 2, gen.E_BLK2)
    c.rect(20 + front_dx, 20 + by, 2, 7, gen.E_PURP_D)
    c.set(21 + front_dx, 26 + by, gen.E_RED_D)
    c.add_outline(gen.OUTLINE)
    return c


def draw_ranged_front():
    c = gen.Canvas(32, 32)
    c.ellipse(16, 15, 7, 8, gen.E_BLK)
    c.ellipse(16, 14, 5, 6, gen.E_BLK2)
    c.rect(11, 5, 10, 7, gen.E_PURP_D)
    c.rect(12, 7, 8, 3, gen.E_PURP_M)
    c.rect(13, 8, 6, 2, gen.E_EYE)
    c.rect(14, 20, 4, 7, gen.E_PURP_D)
    c.rect(9, 22, 4, 6, gen.E_BLK2)
    c.rect(19, 22, 4, 6, gen.E_BLK2)
    c.rect(14, 16, 4, 4, gen.E_RED_D)  # launcher seen end-on
    c.rect(15, 17, 2, 2, gen.E_EYE)
    c.mirror_x()
    c.add_outline(gen.OUTLINE)
    return c


def draw_ranged_back():
    c = gen.Canvas(32, 32)
    c.ellipse(16, 15, 7, 8, gen.E_BLK)
    c.rect(11, 5, 10, 7, gen.E_PURP_D)
    c.rect(13, 20, 6, 7, gen.E_BLK2)
    c.rect(9, 22, 4, 6, gen.E_PURP_D)
    c.rect(19, 22, 4, 6, gen.E_PURP_D)
    c.rect(13, 12, 6, 8, gen.E_RED_D)  # launcher stock
    c.mirror_x()
    c.add_outline(gen.OUTLINE)
    return c


def read_png(path):
    data = open(path, "rb").read()
    pos = 8
    w = h = None
    idat = b""
    while pos < len(data):
        n = struct.unpack(">I", data[pos : pos + 4])[0]
        tag = data[pos + 4 : pos + 8]
        chunk = data[pos + 8 : pos + 8 + n]
        pos += 12 + n
        if tag == b"IHDR":
            w, h = struct.unpack(">II", chunk[:8])
        elif tag == b"IDAT":
            idat += chunk
        elif tag == b"IEND":
            break
    raw = zlib.decompress(idat)
    rows = []
    stride = w * 4
    i = 0
    prev = bytearray(stride)
    for _y in range(h):
        filt = raw[i]
        i += 1
        row = bytearray(raw[i : i + stride])
        i += stride
        if filt == 1:
            for x in range(stride):
                left = row[x - 4] if x >= 4 else 0
                row[x] = (row[x] + left) & 255
        elif filt == 2:
            for x in range(stride):
                row[x] = (row[x] + prev[x]) & 255
        elif filt == 3:
            for x in range(stride):
                left = row[x - 4] if x >= 4 else 0
                row[x] = (row[x] + ((left + prev[x]) // 2)) & 255
        elif filt == 4:
            for x in range(stride):
                a = row[x - 4] if x >= 4 else 0
                b = prev[x]
                c = prev[x - 4] if x >= 4 else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if pa <= pb and pa <= pc else b if pb <= pc else c
                row[x] = (row[x] + pr) & 255
        elif filt != 0:
            raise SystemExit("unsupported png filter %s" % filt)
        rows.append(bytes(row))
        prev = row
    c = gen.Canvas(w, h)
    c.px[:] = b"".join(rows)
    return c


def cannon_frames(pod):
    """Recoil the receiver. The muzzle columns stay put so the barrel tip does not drift."""
    w, h = pod.w, pod.h
    # Barrel begins where the body thins. Measured on cannon-pod.png: height collapses near x=360.
    split = 360
    recoil = (0, 18, 36, 36, 24, 12, 0, 0)
    flash = (0, 0, 1, 2, 3, 2, 1, 0)
    frames = []
    for rec, fl in zip(recoil, flash):
        c = gen.Canvas(w, h)
        for y in range(h):
            for x in range(w):
                col = pod.get(x, y)
                if col[3] == 0:
                    continue
                nx = x - rec if x < split else x
                c.set(nx, y, col)
        if fl:
            paint_flash(c, fl)
        frames.append(c)
    return frames


def weapon_fire_frames(src):
    """Recoil everything left of the muzzle. Frame 0 is the generator still."""
    w, h = src.w, src.h
    # Keep the muzzle, and open the gap at the brake rather than across the barrel.
    split = max(1, w - 6)
    recoil = (0, 1, 1, 2, 1, 1, 0, 0)
    flash = (0, 0, 1, 2, 2, 1, 1, 0)
    frames = []
    for rec, fl in zip(recoil, flash):
        c = gen.Canvas(w, h)
        for y in range(h):
            for x in range(w):
                col = src.get(x, y)
                if col[3] == 0:
                    continue
                c.set(x - rec if x < split else x, y, col)
        if fl:
            paint_muzzle(c, fl)
        frames.append(c)
    if bytes(frames[0].px) != bytes(src.px):
        raise SystemExit("weapon frame 0 drifted from the generator still")
    return frames


def paint_muzzle(c, level):
    cx, cy = c.w - 3, c.h // 2
    rad = 1 + level
    core = (255, 236, 196, 255)
    mid = (232, 186, 110, 255)
    for y in range(cy - rad - 1, cy + rad + 2):
        for x in range(cx - rad, c.w):
            d2 = (x - cx) ** 2 + (y - cy) ** 2
            if d2 > rad * rad:
                continue
            c.set(x, y, core if d2 <= 1 else mid)


def pulse_shot(base):
    """Fit a generator shot onto the live 8x8 canvas and run a glint along it."""
    fitted = base if base.w == 8 and base.h == 8 else fit_all([base], 8, 8)[0]
    grey = to_grey(fitted)
    frames = []
    for i in range(8):
        c = translate(grey, (i % 3) - 1, 1 if i % 2 else 0)
        glint = 1 + (i % 5)
        for y in range(c.h):
            col = c.get(glint, y)
            if col[3] == 0:
                continue
            c.set(glint, y, (255, 255, 255, 255))
            if i % 2 == 0:
                c.set(min(c.w - 1, glint + 1), y, (255, 255, 255, 255))
        frames.append(c)
    return frames


def draw_bolter_shell():
    """No generator shot exists for the bolter. Same 8x8 canvas as the other direct pictures."""
    c = gen.Canvas(8, 8)
    c.rect(1, 3, 2, 2, (146, 78, 48, 255))
    c.rect(2, 2, 3, 4, gen.M_MID)
    c.rect(3, 3, 2, 2, gen.M_LIGHT)
    c.rect(5, 3, 2, 2, gen.M_RUST)
    c.set(6, 3, gen.M_VIS_HI)
    c.add_outline(gen.OUTLINE)
    return c


def save_named_shots(name, frames):
    for i, g in enumerate(frames):
        if g.w != 8 or g.h != 8:
            raise SystemExit(f"{name} shot canvas {g.w}x{g.h}")
        g.save(os.path.join(FRAMES, f"{name}_shot_{i}.png"))
    sheet(frames, 12).save(os.path.join(PREVIEW, f"{name}_shot.png"))


def save_weapon_fire(name, frames):
    for i, g in enumerate(frames):
        if g.w != frames[0].w or g.h != frames[0].h:
            raise SystemExit(f"{name} fire canvas")
        g.save(os.path.join(FRAMES, f"{name}_fire_{i}.png"))
    sheet(frames, 3).save(os.path.join(PREVIEW, f"{name}_fire.png"))


def bolter_compare():
    wide = read_png(os.path.join(HERE, "preview", "sprites", "weapon_bolter.png"))
    short = read_png(os.path.join(HERE, "preview", "sprites", "weapon_bolter_72x36.png"))
    scale = 4
    gap = 24
    label_h = 28
    width = gap + wide.w * scale + gap + short.w * scale + gap
    height = gap + label_h + max(wide.h, short.h) * scale + gap
    sheet_c = gen.Canvas(width, height, (20, 22, 28, 255))
    txt = (220, 224, 232, 255)

    def blit(src, ox, oy):
        big = scale_nn(src, scale)
        for y in range(big.h):
            for x in range(big.w):
                col = big.get(x, y)
                if col[3]:
                    sheet_c.set(ox + x, oy + y, col)

    gen.draw_text(sheet_c, gap, 8, "116X56", txt, 2)
    gen.draw_text(sheet_c, gap + wide.w * scale + gap, 8, "72X36", txt, 2)
    blit(wide, gap, gap + label_h)
    blit(short, gap + wide.w * scale + gap, gap + label_h)
    path = os.path.join(PREVIEW, "bolter_compare.png")
    sheet_c.save(path)
    print(f"bolter compare {wide.w}x{wide.h} and {short.w}x{short.h} -> {path}")


def paint_flash(c, level):
    # Muzzle sits on the right edge. The burst stays inside the canvas.
    cx, cy = c.w - 18, 118
    rad = 18 + level * 16
    core = (255, 236, 196, 255)
    mid = (232, 186, 110, 255)
    edge = (186, 120, 64, 220)
    for y in range(cy - rad, cy + rad):
        for x in range(cx - rad, min(c.w, cx + rad)):
            d2 = (x - cx) ** 2 + (y - cy) ** 2
            if d2 > rad * rad:
                continue
            if d2 < (rad * 0.35) ** 2:
                col = core
            elif d2 < (rad * 0.7) ** 2:
                col = mid
            else:
                col = edge
            c.set(x, y, col)


def shot_frames():
    """Generator cannon shot, fitted to the live 8x8 canvas, with a glint that travels."""
    base = to_grey(fit_all([gen.make_proj_cannon()], 8, 8)[0])
    frames = []
    for i in range(8):
        c = translate(base, (i % 3) - 1, 1 if i % 2 else 0)
        glint = 1 + (i % 6)
        for y in range(c.h):
            col = c.get(glint, y)
            if col[3]:
                c.set(glint, y, (255, 255, 255, 255))
                if i % 2 == 0:
                    c.set(min(c.w - 1, glint + 1), y, (255, 255, 255, 255))
        frames.append(c)
    return frames


def save_cycle(name, color_frames, grey_frames):
    os.makedirs(FRAMES, exist_ok=True)
    os.makedirs(PREVIEW, exist_ok=True)
    for i, g in enumerate(grey_frames):
        if g.w != grey_frames[0].w or g.h != grey_frames[0].h:
            raise SystemExit(f"{name} frame {i} canvas {g.w}x{g.h} != frame 0")
        g.save(os.path.join(FRAMES, f"{name}_side_{i}.png"))
    # Equal-cell strip, for the container comparison. Not loaded by the game.
    cell_w, cell_h = grey_frames[0].w, grey_frames[0].h
    strip = gen.Canvas(cell_w * len(grey_frames), cell_h)
    for i, g in enumerate(grey_frames):
        for y in range(cell_h):
            for x in range(cell_w):
                col = g.get(x, y)
                if col[3]:
                    strip.set(i * cell_w + x, y, col)
    strip.save(os.path.join(PREVIEW, f"{name}_side_strip.png"))
    sheet(color_frames, 6).save(os.path.join(PREVIEW, f"{name}_cycle.png"))
    mirror = sheet([color_frames[0], flip_x(color_frames[0]), color_frames[4]], 8)
    mirror.save(os.path.join(PREVIEW, f"{name}_mirror.png"))
    differ = 0
    a, b = grey_frames[0].px, grey_frames[1].px
    differ = sum(1 for u, v in zip(a, b) if u != v)
    print(f"{name}: {len(grey_frames)} frames {cell_w}x{cell_h}, frame0 vs frame1 bytes differ {differ}")


def save_still(name, color, grey):
    grey.save(os.path.join(FRAMES, name + ".png"))
    scale_nn(color, 4).save(os.path.join(PREVIEW, name + ".png"))


def main():
    os.makedirs(FRAMES, exist_ok=True)
    os.makedirs(PREVIEW, exist_ok=True)

    hostile = [hostile_frame(*s) for s in HOSTILE_STRIDE]
    if bytes(hostile[0].px) != bytes(gen.make_enemy_normal_side().px):
        raise SystemExit("hostile frame 0 drifted from make_enemy_normal_side")
    hostile_fit = fit_all(hostile, 16, 16)
    save_cycle("hostile", hostile_fit, [to_grey(f) for f in hostile_fit])
    save_still("hostile_front", *grey_pair(fit_all([gen.make_enemy_normal()], 16, 16)[0]))
    save_still("hostile_back", *grey_pair(fit_all([gen.make_enemy_normal_back()], 16, 16)[0]))

    mech = [mech_frame(*s) for s in MECH_STRIDE]
    if bytes(mech[0].px) != bytes(gen.make_mech_side().px):
        raise SystemExit("mech frame 0 drifted from make_mech_side")
    mech_fit = fit_all(mech, 16, 16)
    save_cycle("mech", mech_fit, [to_grey(f) for f in mech_fit])
    save_still("mech_front", *grey_pair(fit_all([gen.make_mech()], 16, 16)[0]))
    save_still("mech_back", *grey_pair(fit_all([gen.make_mech_back()], 16, 16)[0]))

    elite = [elite_frame(*s) for s in ELITE_STRIDE]
    if bytes(elite[0].px) != bytes(gen.make_enemy_elite_side().px):
        raise SystemExit("elite frame 0 drifted from make_enemy_elite_side")
    elite_fit = fit_all(elite, 16, 16)
    save_cycle("elite", elite_fit, [to_grey(f) for f in elite_fit])
    save_still("elite_front", *grey_pair(fit_all([gen.make_enemy_elite()], 16, 16)[0]))
    save_still("elite_back", *grey_pair(fit_all([gen.make_enemy_elite_back()], 16, 16)[0]))

    ranged = [draw_ranged_side(*s) for s in RANGED_STRIDE]
    ranged_fit = fit_all(ranged, 16, 16)
    save_cycle("ranged", ranged_fit, [to_grey(f) for f in ranged_fit])
    save_still("ranged_front", *grey_pair(fit_all([draw_ranged_front()], 16, 16)[0]))
    save_still("ranged_back", *grey_pair(fit_all([draw_ranged_back()], 16, 16)[0]))

    # Boss keeps the generator canvas. ppu is applied in the game, not here.
    for name, maker in (
        ("boss_front", gen.make_boss),
        ("boss_side", gen.make_boss_side),
        ("boss_back", gen.make_boss_back),
    ):
        src = maker()
        save_still(name, src, to_grey(src))
    sheet(
        [to_grey(gen.make_boss()), to_grey(gen.make_boss_side()), to_grey(gen.make_boss_back())],
        2,
    ).save(os.path.join(PREVIEW, "boss_views.png"))

    shots = shot_frames()
    for i, g in enumerate(shots):
        if g.w != 8 or g.h != 8:
            raise SystemExit("cannon shot canvas")
        g.save(os.path.join(FRAMES, f"cannon_shot_{i}.png"))
    sheet(shots, 12).save(os.path.join(PREVIEW, "cannon_shot.png"))

    for name, maker in (
        ("sniper", gen.make_weapon_sniper),
        ("minigun", gen.make_weapon_minigun),
        ("rocket", gen.make_weapon_rocket),
    ):
        save_weapon_fire(name, weapon_fire_frames(maker()))
    save_named_shots("sniper", pulse_shot(gen.make_proj_sniper()))
    save_named_shots("minigun", pulse_shot(gen.make_proj_minigun()))
    save_named_shots("rocket", pulse_shot(gen.make_proj_rocket()))
    save_named_shots("bolter", pulse_shot(draw_bolter_shell()))
    bolter_compare()

    pod = read_png(POD)
    fires = cannon_frames(pod)
    if fires[0].w != pod.w or fires[0].h != pod.h:
        raise SystemExit("cannon frame canvas")
    # Frame 0 is the untouched pod file. Only frames 1..7 are new files.
    if bytes(fires[0].px) != bytes(pod.px):
        raise SystemExit("cannon frame 0 drifted from cannon-pod.png")
    for i in range(1, 8):
        fires[i].save(os.path.join(FRAMES, f"cannon_fire_{i}.png"))
    # Preview is scaled down so the 760px housing fits the sheet.
    small = []
    for f in fires:
        s = gen.Canvas(f.w // 8, f.h // 8)
        for y in range(s.h):
            for x in range(s.w):
                col = f.get(x * 8 + 4, y * 8 + 4)
                if col[3]:
                    s.set(x, y, col)
        small.append(s)
    sheet(small, 2).save(os.path.join(PREVIEW, "cannon_fire.png"))
    print(f"cannon pod {pod.w}x{pod.h}, fire frames 1-7 written, frame 0 is cannon-pod.png")
    write_metas(FRAMES)
    print(f"frames -> {FRAMES}")
    print(f"preview -> {PREVIEW}")


def write_metas(folder):
    """Unity DefaultImporter metas so the first editor open does not invent new guids."""
    folder_meta = folder + ".meta"
    if not os.path.exists(folder_meta):
        write_meta(folder_meta, folder=True)
    for name in sorted(os.listdir(folder)):
        path = os.path.join(folder, name)
        if not os.path.isfile(path) or name.endswith(".meta"):
            continue
        meta = path + ".meta"
        if not os.path.exists(meta):
            write_meta(meta, folder=False)


def write_meta(path, folder):
    guid = uuid.uuid4().hex
    body = (
        "fileFormatVersion: 2\n"
        f"guid: {guid}\n"
        + ("folderAsset: yes\n" if folder else "")
        + "DefaultImporter:\n"
        "  externalObjects: {}\n"
        "  userData: \n"
        "  assetBundleName: \n"
        "  assetBundleVariant: \n"
    )
    with open(path, "w", newline="\n") as f:
        f.write(body)


def grey_pair(color):
    return color, to_grey(color)


if __name__ == "__main__":
    main()
