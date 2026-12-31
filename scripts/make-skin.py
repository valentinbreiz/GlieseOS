#!/usr/bin/env python3
"""Draws the Pegasi skin, the pictures the phone's components are made of: the touch
components of the UI kit (Aura.UI) and the shell's own.

    scripts/make-skin.py

Writes three files under Resources/Themes:

    PegasiSheet.bmp   every picture, side by side on one sheet
    Pegasi.skin.xml   where each picture is on the sheet and how it stretches
    PegasiAccent.png  how much of each pixel of the sheet is the accent

The first two are in the skin format of the UI kit (Aura.UI). The third is the
phone's own: the sheet is drawn in the first accent color of the phone's
palette, and the kernel paints it in another one with this picture, whose red
is the share of the accent in a pixel and whose green the share of its pressed
color. All three are committed: the kernel build does not run this script. To
change a color, a size or a shape, change it here, run `make skin`, and commit
the script with the three files.

A picture is a few shapes laid one over the other. The edge of a shape is
smoothed over one pixel: a pixel the shape half covers is half transparent.
Only the Python standard library is used, and two runs write the same bytes.

The shapes have the sizes the shell gave them when it drew them in code, out of
whole pixels: a disc of radius r was the pixel at its center and r more on each
side, 2r + 1 across. So a disc here has a radius of r + 0.5, and so has the
corner of a rectangle, which was a quarter of such a disc.
"""
import math
import os
import struct
import sys
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
THEMES = os.path.join(ROOT, "Resources", "Themes")
SKIN = "Pegasi"
SHEET = SKIN + "Sheet"
ACCENT_MASK = SKIN + "Accent"


class AccentColor(tuple):
    """A color the phone's accent replaces: the kernel paints it in the accent the user chose.

    `channel` is where the picture of the accent's shares keeps this color's share of a
    pixel: 0, its red, for the accent, 1, its green, for its pressed color. A shape of another
    color is left as it is, even one of the same red, green and blue.
    """

    channel: int

    def __new__(cls, red, green, blue, channel):
        color = super().__new__(cls, (red, green, blue))
        color.channel = channel
        return color

# The sheet's size. The pictures are packed in rows, GAP transparent pixels apart.
SHEET_WIDTH = 512
SHEET_HEIGHT = 320
GAP = 1

BACKGROUND = (0x0B, 0x12, 0x20)
BAR = (0x07, 0x0C, 0x16)
SURFACE = (0x16, 0x21, 0x3A)
SURFACE_PRESSED = (0x26, 0x38, 0x5E)
SEPARATOR = (0x26, 0x33, 0x52)
WHITE = (0xFF, 0xFF, 0xFF)
DIM = (0x9F, 0xB0, 0xC8)
# The first accent of the phone's palette and its pressed color, which src/Shell/Accent.cs
# gives too: the kernel paints the sheet in another accent from these two.
ACCENT = AccentColor(0x2F, 0x8F, 0xE8, 0)
ACCENT_PRESSED = AccentColor(0x7C, 0xC4, 0xFF, 1)
OFF = (0x4A, 0x56, 0x6E)
QUIET_PRESSED = (0x36, 0x4C, 0x7A)
TILES = [(0x2F, 0x8F, 0xE8), (0x2E, 0xA8, 0x7E), (0xD9, 0x7A, 0x2B)]

# The squares behind the pictures of a list's rows: a folder has the accent, a kind of file a
# color of its own, and a file of no kind the gray of a sheet of paper.
PAPER = (0x5B, 0x6B, 0x8A)
PAPER_FOLD = (0xC2, 0xCC, 0xDE)
DOCUMENT = (0xD2, 0x52, 0x52)
VIDEO = (0x8A, 0x5C, 0xD6)


def box(x, y, width, height, radius=0.0):
    """A rectangle whose corners are quarter circles. Half the size as radius gives a disc or a pill."""
    center_x = x + width / 2
    center_y = y + height / 2
    half_width = width / 2 - radius
    half_height = height / 2 - radius

    def distance(px, py):
        dx = abs(px - center_x) - half_width
        dy = abs(py - center_y) - half_height
        return math.hypot(max(dx, 0.0), max(dy, 0.0)) + min(max(dx, dy), 0.0) - radius

    return distance


def chevron(tip_x, tip_y, size, thickness, opens):
    """An arrow head: two arms that leave the tip at 45 degrees, cut flat where they end.

    The tip is on the row whose center is tip_y, and each arm goes `size` rows away
    from it. `thickness` is the width of an arm along a row. `opens` is 1 for arms
    that go right of the tip (the head points left) and -1 for arms that go left.
    """

    def distance(px, py):
        rise = abs(py - tip_y)
        across = abs(px - (tip_x + opens * rise)) - thickness / 2
        return max(across / math.sqrt(2), rise - size - 0.5)

    return distance


def union(*shapes):
    """Every shape at once."""
    return lambda px, py: min(shape(px, py) for shape in shapes)


def cut(shape, hole):
    """A shape without what another one covers of it."""
    return lambda px, py: max(shape(px, py), -hole(px, py))


def outside(shape):
    """Everything a shape does not cover."""
    return lambda px, py: -shape(px, py)


def within(shape, bounds):
    """What two shapes both cover."""
    return lambda px, py: max(shape(px, py), bounds(px, py))


def ellipse(center_x, center_y, radius_x, radius_y):
    """An ellipse around a point of the picture. Its distance is a close one, which smooths its edge as well."""

    def distance(px, py):
        scale = min(radius_x, radius_y)
        return (math.hypot((px - center_x) / radius_x, (py - center_y) / radius_y) - 1.0) * scale

    return distance


def outline(shape, thickness):
    """The edge of a shape, `thickness` pixels of it, inside the shape."""
    return lambda px, py: abs(shape(px, py) + thickness / 2) - thickness / 2


def stroke(thickness, *points):
    """A line through the points, with round ends and round joints."""

    def distance(px, py):
        nearest = math.inf
        for (x1, y1), (x2, y2) in zip(points, points[1:]):
            edge_x, edge_y = x2 - x1, y2 - y1
            along = ((px - x1) * edge_x + (py - y1) * edge_y) / (edge_x * edge_x + edge_y * edge_y)
            along = max(0.0, min(1.0, along))
            nearest = min(nearest, math.hypot(px - x1 - edge_x * along, py - y1 - edge_y * along))
        return nearest - thickness / 2

    return distance


def polygon(*points):
    """A shape with straight sides, its corners given in order."""

    def distance(px, py):
        nearest = math.inf
        inside = False
        for (x1, y1), (x2, y2) in zip(points, points[1:] + points[:1]):
            edge_x, edge_y = x2 - x1, y2 - y1
            along = ((px - x1) * edge_x + (py - y1) * edge_y) / (edge_x * edge_x + edge_y * edge_y)
            along = max(0.0, min(1.0, along))
            nearest = min(nearest, math.hypot(px - x1 - edge_x * along, py - y1 - edge_y * along))
            # A ray to the right of the point crosses this side.
            if (y1 > py) != (y2 > py) and px < x1 + (py - y1) * edge_x / edge_y:
                inside = not inside
        return -nearest if inside else nearest

    return distance


class Picture:
    """A rectangle of the sheet: layers of (color, shape), the first one at the bottom."""

    def __init__(self, width, height, *layers):
        self.width = width
        self.height = height
        self.layers = layers
        self._rendered = None

    def rows(self):
        """The pixels as rows of (red, green, blue, alpha), the top row first."""
        return self._render()[0]

    def accent_rows(self):
        """How much of each pixel is the accent and its pressed color, as rows of (accent, pressed), 0 to 255."""
        return self._render()[1]

    def _render(self):
        if self._rendered is not None:
            return self._rendered

        pixels = []
        shares = []
        for y in range(self.height):
            row = []
            share_row = []
            for x in range(self.width):
                # Colors are summed already multiplied by their alpha, then divided back. So
                # are the shares of the two accent colors, which a pixel's color is made of
                # in the same proportions.
                red = green = blue = alpha = 0.0
                accent = [0.0, 0.0]
                for color, shape in self.layers:
                    # How much of the pixel the shape covers, from the distance of its
                    # center to the shape's edge: inside is negative.
                    coverage = min(1.0, max(0.0, 0.5 - shape(x + 0.5, y + 0.5)))
                    red = color[0] * coverage + red * (1.0 - coverage)
                    green = color[1] * coverage + green * (1.0 - coverage)
                    blue = color[2] * coverage + blue * (1.0 - coverage)
                    alpha = coverage + alpha * (1.0 - coverage)
                    for channel in range(2):
                        mine = isinstance(color, AccentColor) and color.channel == channel
                        accent[channel] = (coverage if mine else 0.0) + accent[channel] * (1.0 - coverage)

                if alpha > 0.0:
                    pixel = (round(red / alpha), round(green / alpha), round(blue / alpha), round(alpha * 255))
                    share = tuple(round(255 * accent[channel] / alpha) for channel in range(2))
                else:
                    # A pixel outside every shape keeps the bottom shape's color under an
                    # alpha of 0, so an editor that smooths the sheet finds no black there.
                    # It follows the accent when that color is one.
                    bottom = self.layers[0][0]
                    pixel = (*bottom, 0)
                    share = tuple(255 if isinstance(bottom, AccentColor) and bottom.channel == channel else 0 for channel in range(2))
                row.append(pixel)
                share_row.append(share)
            pixels.append(row)
            shares.append(share_row)

        self._rendered = (pixels, shares)
        return self._rendered


class Frame:
    """A named picture and how it fills the rectangle a component gives it.

    With `place`, the picture is one region that keeps its size and sits where
    the two words say: (left | center | right, top | center | bottom).

    Otherwise the picture is cut by its borders into at most nine regions: the
    ones on a border keep their size along it and the middle stretches. No
    border at all is one region that stretches both ways.
    """

    def __init__(self, name, picture, left=0, top=0, right=0, bottom=0, place=None, corners_only=False):
        self.name = name
        self.picture = picture
        self.borders = (left, top, right, bottom)
        self.place = place
        self.corners_only = corners_only

    def regions(self):
        """The regions as (hplacement, vplacement, x, y, width, height), x and y within the picture."""
        width, height = self.picture.width, self.picture.height
        if self.place is not None:
            return [(self.place[0], self.place[1], 0, 0, width, height)]

        left, top, right, bottom = self.borders
        columns = [("left", 0, left), ("stretch", left, width - left - right), ("right", width - right, right)]
        rows = [("top", 0, top), ("stretch", top, height - top - bottom), ("bottom", height - bottom, bottom)]
        if self.corners_only:
            # What is between the corners is not drawn at all: the frame is laid over a component.
            columns = [column for column in columns if column[0] != "stretch"]
            rows = [row for row in rows if row[0] != "stretch"]
        return [
            (hplacement, vplacement, x, y, w, h)
            for vplacement, y, h in rows if h > 0
            for hplacement, x, w in columns if w > 0
        ]


def disc(x, y, radius):
    """A disc around the pixel (x, y), `radius` more pixels on each side of it."""
    return box(x - radius, y - radius, 2 * radius + 1, 2 * radius + 1, radius + 0.5)


def rounded(color, size, radius):
    """A square whose corners are quarters of a disc, to be cut in nine: its corners keep their size."""
    return Picture(size, size, (color, box(0, 0, size, size, radius + 0.5)))


def switch(track, knob_x):
    """A whole switch: the track, a pill, and the knob around the pixel (knob_x, 26)."""
    return Picture(96, 52, (track, box(0, 0, 96, 52, 26)), (WHITE, disc(knob_x, 26, 20)))


ICON = 56
GLYPH = 40
KEY_GLYPH = 32

# A sheet of paper with its corner folded, in a picture of ICON pixels.
PAGE = polygon((18, 12), (32, 12), (40, 20), (40, 44), (18, 44))
PAGE_FOLD = polygon((32, 12), (40, 20), (32, 20))
PAGE_LINES = union(box(22, 25, 14, 3, 1.5), box(22, 31, 14, 3, 1.5), box(22, 37, 9, 3, 1.5))

# A mark that says yes, in a picture of GLYPH pixels and in one of a list's check box.
TICK = stroke(3.5, (11, 20), (17, 26), (29, 13))
BOX_TICK = stroke(3.5, (10, 18), (15.5, 23.5), (26, 12))


def icon(color, *layers):
    """The picture of a row of a list: a square with round corners, and a few shapes on it."""
    return Picture(ICON, ICON, (color, box(0, 0, ICON, ICON, 14.5)), *layers)


def list_icons():
    """What a row of a list shows on its left, by the name an app gives it."""
    folder = union(box(13, 16, 14, 10, 4), box(13, 21, 30, 21, 4))
    picture_frame = box(12, 16, 32, 25, 4)
    hills = polygon((15, 38), (23, 27), (28, 33), (33, 26), (41, 38))
    notes = union(
        disc(20, 38, 4), disc(34, 35, 4), box(22, 19, 3, 19), box(36, 16, 3, 19),
        polygon((22, 17), (39, 14), (39, 20), (22, 23)))
    squares = union(box(14, 14, 12, 12, 3.5), box(30, 14, 12, 12, 3.5), box(14, 30, 12, 12, 3.5), box(30, 30, 12, 12, 3.5))
    # A painter's palette: a disc with a notch in its rim for the thumb and four spots of paint.
    palette = cut(disc(27, 27, 16), union(disc(39, 38, 7), disc(18, 30, 3), disc(19, 21, 3), disc(27, 16, 3), disc(36, 20, 3)))
    # A clock: its rim and its two hands, at ten past ten.
    clock = union(outline(disc(27, 27, 16), 3.5), stroke(3.5, (27.5, 27.5), (27.5, 18)), stroke(3.5, (27.5, 27.5), (34, 31)))
    # The globe: its rim, a meridian and the equator.
    globe = union(
        outline(disc(27, 27, 16), 3), outline(ellipse(27.5, 27.5, 7.5, 16.5), 3),
        within(box(11, 26, 33, 3), disc(27, 27, 16)))
    # A WiFi network: three arcs over a dot, as many lit as it is heard well.
    above = polygon((27.5, 41), (3.5, 17), (3.5, 0), (51.5, 0), (51.5, 17))
    spot = box(24.25, 36.25, 6.5, 6.5, 3.25)
    arcs = [within(outline(box(27.5 - r, 39.5 - r, 2 * r, 2 * r, r), 3.5), above) for r in (11, 18, 25)]

    def wifi(lit):
        dim = arcs[lit:]
        return icon(ACCENT, *([(ACCENT_PRESSED, union(*dim))] if dim else []), (WHITE, union(spot, *arcs[:lit])))

    return [
        Frame("list.icon.folder", icon(ACCENT, (WHITE, folder))),
        Frame("list.icon.file", icon(PAPER, (WHITE, PAGE), (PAPER_FOLD, PAGE_FOLD))),
        Frame("list.icon.text", icon(PAPER, (WHITE, PAGE), (PAPER_FOLD, PAGE_FOLD), (PAPER, PAGE_LINES))),
        Frame("list.icon.document", icon(DOCUMENT, (WHITE, PAGE), (PAPER_FOLD, PAGE_FOLD), (DOCUMENT, PAGE_LINES))),
        Frame("list.icon.picture", icon(TILES[1], (WHITE, picture_frame), (TILES[1], union(hills, disc(21, 23, 2))))),
        Frame("list.icon.music", icon(TILES[2], (WHITE, notes))),
        Frame("list.icon.video", icon(VIDEO, (WHITE, box(12, 17, 32, 22, 5)), (VIDEO, polygon((24, 21), (34, 28), (24, 35))))),
        Frame("list.icon.app", icon(ACCENT, (WHITE, squares))),
        Frame("list.icon.personalization", icon(ACCENT, (WHITE, palette))),
        Frame("list.icon.time", icon(ACCENT, (WHITE, clock))),
        Frame("list.icon.network", icon(ACCENT, (WHITE, globe))),
        Frame("list.icon.wifi.weak", wifi(1)),
        Frame("list.icon.wifi.fair", wifi(2)),
        Frame("list.icon.wifi.strong", wifi(3)),
    ]


def command_glyphs():
    """What a command of a command bar shows over its name, by the name a layout gives it."""
    folder = union(box(4, 7, 15, 9, 3), box(4, 11, 32, 23, 4))
    plus = union(box(14, 21, 12, 3, 1.5), box(18.5, 16.5, 3, 12, 1.5))
    square = box(5, 5, 30, 30, 7)
    bin_body = cut(polygon((10, 14), (30, 14), (28, 35), (12, 35)), union(box(15.5, 18, 3, 13, 1.5), box(21.5, 18, 3, 13, 1.5)))
    pencil = union(stroke(8, (14, 26), (27, 13)), polygon((7, 33), (8.5, 24.5), (15.5, 31.5)))
    drive = union(outline(box(5, 11, 30, 18, 5), 3), disc(28, 20, 2), box(10, 18.5, 10, 3, 1.5))
    # Three quarters of a ring, and an arrow head where it stops, at the top.
    turn = union(cut(outline(disc(20, 20, 13), 3.5), box(20, 0, 20, 20)), polygon((19, 2), (28, 8.25), (19, 14.5)))
    # A diskette: its body with a corner cut, the shutter at the top with its window, and the label.
    diskette = cut(
        polygon((6, 6), (28, 6), (34, 12), (34, 34), (6, 34)),
        union(box(12, 6, 13, 9, 1), box(11, 21, 18, 9, 2)))
    shutter_window = box(19, 7.5, 3, 5.5, 1)
    cross = union(box(18.5, 8, 3, 24, 1.5), box(8, 18.5, 24, 3, 1.5))
    shapes = {
        "new-folder": cut(folder, plus),
        "select": union(outline(square, 3), TICK),
        "select-all": cut(square, TICK),
        "sort": union(box(6, 9.5, 28, 3.5, 1.75), box(6, 18.25, 20, 3.5, 1.75), box(6, 27, 12, 3.5, 1.75)),
        "delete": union(box(7, 9, 26, 3.5, 1.75), box(16, 5, 8, 5, 2), bin_body),
        "rename": pencil,
        "cancel": union(stroke(3.5, (10, 10), (30, 30)), stroke(3.5, (30, 10), (10, 30))),
        "set-up": drive,
        "refresh": turn,
        "save": union(diskette, shutter_window),
        "add": cross,
    }
    return [Frame(f"button.command.{name}", Picture(GLYPH, GLYPH, (WHITE, shape)), place=("center", "center")) for name, shape in shapes.items()]


def key_glyphs():
    """What the keys of the keyboard that type no character show."""
    arrow = polygon((16, 4), (29, 17), (21.5, 17), (21.5, 27), (10.5, 27), (10.5, 17), (3, 17))
    back = polygon((2, 16), (11, 6), (30, 6), (30, 26), (11, 26))
    cross = union(stroke(2.5, (16, 12), (24, 20)), stroke(2.5, (24, 12), (16, 20)))
    enter = union(stroke(3, (26, 8), (26, 19), (7, 19)), stroke(3, (13, 13), (7, 19), (13, 25)))
    shapes = {
        "shift": outline(arrow, 2.5),
        "shift.on": arrow,
        "backspace": union(outline(back, 2.5), cross),
        "enter": enter,
    }
    return [Frame(f"button.key.{name}", Picture(KEY_GLYPH, KEY_GLYPH, (WHITE, shape)), place=("center", "center")) for name, shape in shapes.items()]


def frames():
    """The skin: groups of frames, each under the comment the XML gives it."""
    # A glyph is placed by the middle of its picture, so the picture is padded where the
    # glyph is not centered on the component: the back arrow sits 2 pixels right of the middle.
    back = chevron(6.0, 13.5, 12, 4, 1)
    forward = chevron(11.5, 11.5, 10, 3, -1)

    return [
        ("TouchButton: a rectangle with round corners, lighter while it is pressed", [
            Frame("button.normal", rounded(ACCENT, 36, 16), 17, 17, 17, 17),
            Frame("button.pressed", rounded(ACCENT_PRESSED, 36, 16), 17, 17, 17, 17),
        ]),
        ("AppTile: the square under the letter, one color per tile in turn or the accent for every tile", [
            Frame("button.tile.1", rounded(TILES[0], 60, 28), 29, 29, 29, 29),
            Frame("button.tile.2", rounded(TILES[1], 60, 28), 29, 29, 29, 29),
            Frame("button.tile.3", rounded(TILES[2], 60, 28), 29, 29, 29, 29),
            Frame("button.tile.accent", rounded(ACCENT, 60, 28), 29, 29, 29, 29),
            Frame("button.tile.pressed", rounded(ACCENT_PRESSED, 60, 28), 29, 29, 29, 29),
        ]),
        ("Switch: the whole switch, off and on, at rest and under the finger", [
            Frame("check.off.normal", switch(OFF, 26)),
            Frame("check.off.depressed", switch(ACCENT_PRESSED, 26)),
            Frame("check.on.normal", switch(ACCENT, 69)),
            Frame("check.on.depressed", switch(ACCENT_PRESSED, 69)),
        ]),
        ("Swatches: the screen's color around the corners of a color, the ring of the color chosen and of the one under the finger", [
            Frame("check.swatch.mask", Picture(40, 40, (BACKGROUND, outside(box(0, 0, 40, 40, 14.5)))), 19, 19, 19, 19, corners_only=True),
            Frame("check.swatch.on", Picture(40, 40, (WHITE, outline(box(0, 0, 40, 40, 14.5), 5))), 19, 19, 19, 19),
            Frame("check.swatch.pressed", Picture(40, 40, (DIM, outline(box(0, 0, 40, 40, 14.5), 5))), 19, 19, 19, 19),
        ]),
        ("NavigationBar: what lights up under the finger, and the glyphs of its two buttons", [
            Frame("button.navigation.pressed", rounded(SURFACE_PRESSED, 36, 16), 17, 17, 17, 17),
            Frame("button.navigation.back", Picture(20, 26, (WHITE, back)), place=("center", "center")),
            Frame("button.navigation.back.disabled", Picture(20, 26, (OFF, back)), place=("center", "center")),
            Frame("button.navigation.home", Picture(96, 8, (WHITE, box(0, 0, 96, 8, 4))), place=("center", "center")),
            Frame("button.navigation.home.disabled", Picture(96, 8, (OFF, box(0, 0, 96, 8, 4))), place=("center", "center")),
        ]),
        ("Card and CardRow: the card, the row under the finger, the line between two rows, the arrow of a row that opens something", [
            Frame("list", rounded(SURFACE, 40, 18), 19, 19, 19, 19),
            Frame("list.selection", rounded(SURFACE_PRESSED, 40, 18), 19, 19, 19, 19),
            Frame("list.separator", Picture(4, 1, (SEPARATOR, box(0, 0, 4, 1))), bottom=1),
            Frame("list.arrow", Picture(13, 22, (DIM, forward)), place=("right", "center")),
        ]),
        ("Screen, StatusBar and NavigationBar: their background, one flat color each", [
            Frame("window.screen", Picture(4, 4, (BACKGROUND, box(0, 0, 4, 4)))),
            Frame("window.bar", Picture(4, 4, (BAR, box(0, 0, 4, 4)))),
        ]),
        ("TouchList: the picture of a row, by the name an app gives it", list_icons()),
        ("TouchList: the box of a row that can be marked, the thumb that says where the list is, and the screen's color around the corners of the card, laid over the rows", [
            Frame("check.mark.off", Picture(36, 36, (OFF, outline(box(2, 2, 32, 32, 8.5), 3)))),
            Frame("check.mark.on", Picture(36, 36, (ACCENT, box(2, 2, 32, 32, 8.5)), (WHITE, BOX_TICK))),
            Frame("rail.vertical.thumb", Picture(6, 12, (OFF, box(0, 0, 6, 12, 3))), top=3, bottom=3),
            Frame("list.mask", Picture(40, 40, (BACKGROUND, outside(box(0, 0, 40, 40, 18.5)))), 19, 19, 19, 19, corners_only=True),
        ]),
        ("CommandBar: the picture of a command, by the name a layout gives it", command_glyphs()),
        ("Dialog: its card, its second button, the field a name is typed in and the mark where the next character goes", [
            Frame("window.dialog", rounded(SURFACE, 56, 26), 27, 27, 27, 27),
            Frame("button.quiet.normal", rounded(SURFACE_PRESSED, 36, 16), 17, 17, 17, 17),
            Frame("button.quiet.pressed", rounded(QUIET_PRESSED, 36, 16), 17, 17, 17, 17),
            Frame("input.normal", Picture(28, 28, (ACCENT, box(0, 0, 28, 28, 12.5)), (BACKGROUND, box(2, 2, 24, 24, 10.5))), 13, 13, 13, 13),
            Frame("cursor.caret", Picture(3, 4, (WHITE, box(0, 0, 3, 4)))),
        ]),
        ("TouchKeyboard: a key, the one under the finger, a key that types no character, and what those show", [
            Frame("button.key.normal", rounded(SURFACE_PRESSED, 24, 10), 11, 11, 11, 11),
            Frame("button.key.pressed", rounded(ACCENT, 24, 10), 11, 11, 11, 11),
            Frame("button.key.quiet", rounded(SURFACE, 24, 10), 11, 11, 11, 11),
            *key_glyphs(),
        ]),
    ]


def pack(pictures):
    """Places the pictures on the sheet in rows, the tallest first. Returns {picture: (x, y)}."""
    positions = {}
    x = y = row_height = 0
    for picture in sorted(pictures, key=lambda p: (-p.height, -p.width)):
        if x + picture.width > SHEET_WIDTH:
            x = 0
            y += row_height + GAP
            row_height = 0
        if y + picture.height > SHEET_HEIGHT:
            sys.exit(f"error: the pictures do not fit a {SHEET_WIDTH}x{SHEET_HEIGHT} sheet: raise SHEET_HEIGHT")
        positions[picture] = (x, y)
        x += picture.width + GAP
        row_height = max(row_height, picture.height)
    return positions


def draw_sheet(positions):
    """The sheet's pixels as rows of (red, green, blue, alpha), transparent where no picture is."""
    sheet = [[(0, 0, 0, 0)] * SHEET_WIDTH for _ in range(SHEET_HEIGHT)]
    for picture, (x, y) in positions.items():
        for dy, row in enumerate(picture.rows()):
            sheet[y + dy][x:x + picture.width] = row
    return sheet


def draw_accent(positions):
    """The share of the accent and of its pressed color in each pixel of the sheet, as rows of (accent, pressed)."""
    shares = [[(0, 0)] * SHEET_WIDTH for _ in range(SHEET_HEIGHT)]
    for picture, (x, y) in positions.items():
        for dy, row in enumerate(picture.accent_rows()):
            shares[y + dy][x:x + picture.width] = row
    return shares


def png(shares):
    """The shares as an RGB picture: the accent's in its red, the pressed color's in its green, no blue."""
    raw = bytearray()
    for row in shares:
        raw.append(0)  # no filter on the row
        for accent, pressed in row:
            raw += bytes((accent, pressed, 0))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    header = struct.pack(">IIBBBBB", SHEET_WIDTH, SHEET_HEIGHT, 8, 2, 0, 0, 0)  # 8 bits, truecolor
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")


def bmp(sheet):
    """The sheet as a 32-bit BMP with an alpha channel, the kind the kit's skins are stored in."""
    pixels = bytearray()
    for row in reversed(sheet):  # a BMP holds its bottom row first
        for red, green, blue, alpha in row:
            pixels += bytes((blue, green, red, alpha))

    header_size = 124  # BITMAPV5HEADER, the one that can say where the alpha is
    offset = 14 + header_size
    header = struct.pack("<2sIHHI", b"BM", offset + len(pixels), 0, 0, offset)
    header += struct.pack("<IiiHHIIiiII", header_size, SHEET_WIDTH, SHEET_HEIGHT, 1, 32, 3, len(pixels), 2835, 2835, 0, 0)
    header += struct.pack("<IIII", 0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000)  # red, green, blue, alpha
    header += b"BGRs" + bytes(36 + 12)  # sRGB: no endpoints, no gamma
    header += struct.pack("<IIII", 4, 0, 0, 0)  # intent, no color profile
    return bytes(header + pixels)


XML_HEAD = f"""<?xml version="1.0" encoding="utf-8" ?>

<!--
  The {SKIN} skin: the frames GlieseOS draws its components with, the touch
  components of the UI kit (Aura.UI) and its shell's own.

  This file, {SHEET}.bmp and {ACCENT_MASK}.png are written by
  scripts/make-skin.py. Do not edit them by hand: change the script, run
  "make skin" and commit all four.

  The format is the one of the UI kit's skins (Aura.UI). A frame is one region
  of the sheet or several. A region placed left, right, top or bottom keeps its
  size on that side, one placed center keeps it in the middle, and one marked
  stretch fills what the others leave.

  The kit loads the frames whose name starts with one of the families of
  components it knows (button, check, slider, rail, list, window, input, cursor),
  so every frame is named within one of them.
-->

<skin name="{SKIN}">

  <resources>
    <bitmap name="controls" contentPath="{SHEET}" />
  </resources>

  <frames>
"""

XML_TAIL = """
  </frames>

</skin>
"""


def xml(groups, positions):
    """The skin's XML: every frame with its regions, at their place on the sheet."""
    lines = []
    for comment, group in groups:
        lines.append("")
        lines.append(f"    <!-- {comment} -->")
        for frame in group:
            sheet_x, sheet_y = positions[frame.picture]
            lines.append(f'    <frame name="{frame.name}">')
            for hplacement, vplacement, x, y, width, height in frame.regions():
                lines.append(
                    f'      <region source="controls" hplacement="{hplacement}" vplacement="{vplacement}"'
                    f' x="{sheet_x + x}" y="{sheet_y + y}" w="{width}" h="{height}" />')
            lines.append("    </frame>")
    return XML_HEAD + "\n".join(lines[1:]) + "\n" + XML_TAIL


def main():
    groups = frames()
    names = [frame.name for _, group in groups for frame in group]
    if len(set(names)) != len(names):
        sys.exit("error: two frames have the same name")

    # In the order they are declared, each once: the sheet is the same from one run to the next.
    positions = pack(list(dict.fromkeys(frame.picture for _, group in groups for frame in group)))
    os.makedirs(THEMES, exist_ok=True)
    with open(os.path.join(THEMES, SHEET + ".bmp"), "wb") as file:
        file.write(bmp(draw_sheet(positions)))
    with open(os.path.join(THEMES, SKIN + ".skin.xml"), "w", encoding="utf-8", newline="\n") as file:
        file.write(xml(groups, positions))
    with open(os.path.join(THEMES, ACCENT_MASK + ".png"), "wb") as file:
        file.write(png(draw_accent(positions)))

    used = max(y + picture.height for picture, (_, y) in positions.items())
    print(f"{len(names)} frames, {len(positions)} pictures, {used} of {SHEET_HEIGHT} rows of the sheet used")
    print(f"wrote {os.path.relpath(THEMES, ROOT)}/{SHEET}.bmp, {SKIN}.skin.xml and {ACCENT_MASK}.png")


if __name__ == "__main__":
    main()
