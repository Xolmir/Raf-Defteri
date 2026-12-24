# SPDX-FileCopyrightText: 2026 Xolmir
# SPDX-License-Identifier: MIT
"""Rebuild the 41 illustrated covers with Python 3, Pillow and Noto Sans/Serif.
The nine photographic covers are separate, checked-in originals.
Run from any directory. Set NOTO_DIR if the Noto TTFs are installed elsewhere.
"""
import math
import os
import random
import re
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

WEB = Path(__file__).resolve().parents[1] / "src/RafDefteri.Web"
OUT = WEB / "wwwroot/images/covers"
FONTS = Path(os.getenv("NOTO_DIR", "/usr/share/fonts/noto"))
# Sky, ink, focal colour, middle distance, foreground
PALETTES = [
    "f2dfb4 312027 c93429 a44528 331f27",
    "14293a f9e7c2 ff9350 417a83 0b192a",
    "852837 ffe8c5 ffad68 501d31 23192a",
    "efd7ac 1b363c d65134 38716a 172d37",
    "212036 f3e1d5 f38788 735480 161429",
    "d5e0da 172641 e04034 527689 17263f",
    "19423c f6e9c9 fbb94f 598371 102821",
    "f5b240 2d1931 fff0bf ce522d 301a2a",
    "202224 fef3d1 f54a29 595958 121316",
    "54385a ffeddb f9ae7c b06167 241c35",
    "18375a e6f3ea 97e5cd 38779e 0a1c37",
]
# Keep the image choice independent of server-side book ordering.
DESIGNS = {
    2: ("mill", 0), 3: ("orbit", 1), 4: ("fire", 8), 5: ("city", 5),
    6: ("clock", 7), 7: ("eye", 5), 9: ("beetle", 3), 10: ("castle", 4),
    11: ("sea", 7), 12: ("city", 6), 13: ("arch", 2), 14: ("stairs", 8),
    15: ("roulette", 6), 16: ("peaks", 0), 18: ("sun", 1), 19: ("arch", 9),
    20: ("city", 2), 21: ("city", 10), 22: ("sea", 1), 23: ("mill", 7),
    24: ("bolt", 6), 25: ("castle", 8), 27: ("orbit", 10), 28: ("robot", 5),
    31: ("orbit", 2), 32: ("peaks", 10), 33: ("orbit", 4), 34: ("bolt", 0),
    35: ("rose", 2), 36: ("cat", 4), 37: ("rose", 6), 38: ("peaks", 3),
    39: ("sun", 0), 42: ("chess", 8), 43: ("letter", 9), 44: ("sea", 6),
    45: ("peaks", 4), 46: ("fruit", 3), 47: ("stairs", 5), 48: ("clock", 1),
    49: ("city", 0),
}


def circle(draw, x, y, r, colour, width=0):
    box = (x-r, y-r, x+r, y+r)
    if width:
        draw.ellipse(box, outline=colour, width=width)
    else:
        draw.ellipse(box, fill=colour)


def radial(angle, radius, x=200, y=349):
    return x + math.cos(angle)*radius, y + math.sin(angle)*radius


def landscape(d, kind, colours, rng):
    bg, ink, sun, mid, dark = colours
    x = rng.randint(115, 280)
    circle(d, x, 302, 106, sun)
    for r in (118, 124, 130):
        circle(d, x, 302, r, sun, 1)
    if kind == "sea":
        d.rectangle((0, 337, 400, 600), mid)
        for y in range(338, 520, 5):
            for _ in range(6):
                u = rng.randrange(400)
                d.line((u, y, u+rng.randrange(8, 62), y), sun if abs(u-x) < 54 else dark, 2)
        d.polygon([(102, 397), (238, 397), (216, 420), (124, 420)], dark)
        d.polygon([(170, 389), (170, 252), (109, 389)], dark)
        d.polygon([(177, 389), (177, 276), (229, 389)], "#fff2ca")
    elif kind in ("city", "castle"):
        for layer, colour in enumerate((mid, dark)):
            for i in range(-10, 410, 33):
                h = rng.randint(279, 390) + layer*74
                if kind == "castle":
                    h += abs(200-i)//2 - 44
                    d.polygon([(i-3, h), (i+16, h-61), (i+36, h)], colour)
                d.rectangle((i, h, i+32, 600), colour)
                for j in range(h+10, 495, 19):
                    if rng.random() < .46:
                        d.rectangle((i+11, j, i+15, j+8), sun)
    else:
        for j, colour in enumerate((mid, dark)):
            points = [(i, 345+j*90 + 46*math.sin(i/54+j*3)) for i in range(-5, 415, 4)]
            if kind in ("bolt", "peaks"):
                points = [(i, rng.randint(250, 371)+98*j) for i in range(-15, 450, 57)]
            d.polygon(points+[(420, 600), (0, 600)], colour)
        if kind == "mill":
            d.polygon([(124, 450), (142, 296), (180, 296), (199, 450)], dark)
            for j in range(4):
                a = j*math.pi/2+.55
                d.polygon([radial(a+t, r, 161, 297) for t, r in
                           [(0, 0), (.09, 110), (.32, 110), (.35, 59)]], dark)
            circle(d, 161, 297, 7, sun)
        elif kind == "bolt":
            d.polygon([(243, 177), (128, 357), (194, 343), (148, 495),
                       (275, 291), (210, 308)], "#fff5d6")
        elif kind == "sun":
            for i in range(35):
                d.line((rng.randrange(400), 589, 200, 406), mid, 1)


def illustration(d, kind, colours, rng):
    bg, ink, pop, mid, dark = colours
    ivory = "#ffeecb"
    if kind in ("mill", "city", "castle", "peaks", "sea", "bolt", "sun"):
        landscape(d, kind, colours, rng)
        return
    if kind == "orbit":
        for _ in range(120):
            circle(d, rng.randrange(400), rng.randrange(185, 517), rng.choice([1, 1, 2]), ink)
        for r in (119, 139, 146):
            circle(d, 200, 349, r, mid, 2)
        circle(d, 200, 349, 99, pop)
        circle(d, 232, 336, 84, dark)
        for t in range(4):
            d.arc((-23, 294-t*3, 423, 411+t*3), 345, 195, ink, 2)
        circle(d, 104, 248, 18, ink)
    elif kind in ("arch", "stairs"):
        for k, c in enumerate((mid, pop, dark, bg, dark)):
            r = 165-29*k
            circle(d, 200, 357, r, c)
            d.rectangle((200-r, 357, 200+r, 520), c)
        circle(d, 200, 367, 24, pop)
        for j in range(9):
            x = 50+11*j
            d.rectangle((200-x, 410+j*13, 200+x, 422+j*13), mid if j%2 else dark)
        if kind == "stairs":
            for j in range(11):
                d.rectangle((j*36, 225+j*29, 37+j*36, 520), dark)
                d.line((j*36, 225+j*29, 37+j*36, 225+j*29), pop, 3)
    elif kind in ("clock", "roulette", "rose"):
        circle(d, 200, 349, 156, dark)
        circle(d, 200, 349, 146, pop, 2)
        for j in range(60):
            a = j*math.pi/30
            if kind == "rose":
                circle(d, *radial(a, 67), 67, pop, 2)
            else:
                d.line([radial(a, 110 if j%5 == 0 else 124), radial(a, 137)], ivory, 3)
                if kind == "roulette":
                    d.pieslice((98, 247, 302, 451), j*6, j*6+6, pop if j%2 else mid)
        if kind == "clock":
            d.line([(128, 316), (200, 349), (264, 260)], pop, 9)
            d.line([(200, 349), (163, 455)], ivory, 2)
        circle(d, 200, 349, 21, pop)
        circle(d, 200, 349, 8, ivory)
    elif kind == "fire":
        d.polygon([(142, 439), (88, 364), (136, 241), (151, 308), (224, 161),
                   (216, 290), (268, 239), (315, 365), (256, 441)], pop)
        d.polygon([(180, 448), (132, 365), (164, 332), (176, 371),
                   (212, 263), (258, 363), (222, 445)], "#ffb535")
        for x in (41, 359):
            d.polygon([(200, 477), (x, 411), (x, 357), (200, 434)], ivory)
            d.line([(x, 427), (200, 493)], pop, 6)
        for _ in range(20):
            circle(d, rng.choice((rng.randrange(40, 108), rng.randrange(295, 365))),
                   rng.randrange(185, 337), rng.randrange(2, 5), pop)
    elif kind == "beetle":
        circle(d, 200, 349, 141, pop)
        for sign in (-1, 1):
            for j in range(3):
                h = 275+65*j
                d.line([(200, h), (200+sign*101, h), (200+sign*144, h+(j-1)*64)], dark, 10)
            d.arc((135+sign*48, 183, 265+sign*48, 337), 180, 360, dark, 5)
        d.ellipse((121, 235, 279, 479), dark)
        d.line((200, 311, 200, 480), pop, 3)
        d.arc((116, 251, 284, 315), 0, 180, pop, 4)
    elif kind == "letter":
        circle(d, 200, 349, 150, pop)
        d.rectangle((48, 257, 352, 449), ivory)
        d.line([(48, 449), (200, 326), (352, 449)], mid, 3)
        d.polygon([(48, 257), (200, 383), (352, 257)], "#e9c9a6")
        circle(d, 200, 376, 29, dark)
        circle(d, 200, 376, 21, pop, 2)
    elif kind == "chess":
        for j in range(8):
            for k in range(8):
                x, y = 48+j*38, 197+k*38
                d.rectangle((x, y, x+38, y+38), ivory if (j+k)%2 else mid)
        circle(d, 200, 288, 45, pop)
        d.polygon([(177, 313), (223, 313), (234, 408), (262, 438), (138, 438), (166, 408)], pop)
        d.rectangle((130, 435, 270, 452), pop)
    elif kind in ("fruit", "eye", "cat", "robot"):
        circle(d, 200, 349, 147, pop)
        if kind == "fruit":
            d.line((200, 229, 242, 173), dark, 8)
            d.ellipse((111, 174, 208, 214), mid)
            for j in range(9):
                d.line([radial(j*.698, 14), radial(j*.698, 122)], ivory, 3)
            circle(d, 200, 349, 125, ivory, 4)
        elif kind == "eye":
            d.polygon([(20, 349), (124, 283), (276, 283), (380, 349),
                       (276, 415), (124, 415)], ivory)
            circle(d, 200, 349, 64, dark)
            d.rectangle((10, 326, 390, 372), bg)
        else:
            if kind == "cat":
                d.polygon([(82, 208), (185, 289), (215, 289), (316, 208),
                           (304, 396), (200, 475), (96, 396)], dark)
            else:
                d.rectangle((71, 254, 329, 444), dark)
                for j in range(6):
                    d.rectangle((147+j*19, 388, 156+j*19, 416), ivory)
            for x in (149, 251):
                circle(d, x, 330, 27, ivory)
                d.ellipse((x-6, 308, x+6, 352), pop)


def lettering(d, title, author, ink, index):
    face = "Serif-Bold" if index in (10, 11, 13, 14, 15, 16, 18, 19, 20, 21, 22, 23,
                                      25, 35, 36, 37, 38, 39, 43, 44, 45, 46, 48, 49) else "Sans-Black"
    if face == "Sans-Black":
        title = title.replace("i", "İ").upper()
    words = title.split()
    options = [[title]] + [[" ".join(words[:i]), " ".join(words[i:])] for i in range(1, len(words))]
    for size in range(94, 15, -1):
        font = ImageFont.truetype(FONTS / f"Noto{face}.ttf", size)
        lines = next((lines for lines in options if size*1.13*len(lines) <= 151
                      and all(d.textlength(line, font=font) <= 352 for line in lines)), None)
        if lines:
            break
    for i, line in enumerate(lines):
        y = 97 + (i-(len(lines)-1)/2)*size*1.13
        d.text((202, y), line, font=font, anchor="mm", fill=ink)
    for size in range(29, 10, -1):
        font = ImageFont.truetype(FONTS / "NotoSans-Bold.ttf", size)
        if d.textlength(author, font=font) <= 346:
            break
    d.text((203, 555), author, font=font, anchor="mm", fill="#fff0da")


def generate(index, title, author):
    kind, palette = DESIGNS[index]
    colours = ["#"+c for c in PALETTES[palette].split()]
    bg, ink, _, _, dark = colours
    rng = random.Random(index)
    image = Image.new("RGB", (400, 600), bg)
    d = ImageDraw.Draw(image)
    illustration(d, kind, colours, rng)
    d.rectangle((0, 516, 400, 600), dark)
    lettering(d, title, author, ink, index)
    d = ImageDraw.Draw(image, "RGBA")
    for x in range(17):
        d.line((x, 0, x, 600), (0, 0, 0, 89-5*x))
    d.line((17, 0, 17, 600), (255, 255, 255, 58), 2)
    grain = Image.frombytes("L", image.size, rng.randbytes(400*600))
    image = Image.blend(image, grain.convert("RGB"), .066)
    image.save(OUT / f"{index}.jpg", quality=89, optimize=True)


if __name__ == "__main__":
    OUT.mkdir(parents=True, exist_ok=True)
    mapping = (WEB / "CoverArt.cs").read_text(encoding="utf-8")
    books = re.findall(r'\("([^"]+)", "([^"]+)"\) => "/images/covers/(\d+)\.jpg"', mapping)
    for title, author, key in books:
        if int(key) in DESIGNS:
            generate(int(key), title, author)
        with Image.open(OUT / f"{key}.jpg") as cover:
            assert cover.size == (400, 600)
            cover.verify()
    assert len(books) == 50
