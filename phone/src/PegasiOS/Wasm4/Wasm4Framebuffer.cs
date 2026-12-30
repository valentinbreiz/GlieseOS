// This code is licensed under the BSD 3-Clause license (see LICENSE for details)
// Ported from the native runtime of WASM-4 (runtimes/native/src/framebuffer.c), copyright (c) Bruno Garcia,
// under the ISC license: see LICENSE.md in this folder.

using System;

namespace PegasiOS.Wasm4;

/// <summary>
/// The console's drawing functions over a cartridge's memory: the lines, the rectangles, the
/// ovals, the text and the sprites, each drawn in the draw colors the cartridge set. Made over
/// the memory for the time of one call: it reads the draw colors once.
/// </summary>
/// <remarks>
/// WASM-4 has two runtimes, and they do not draw every shape the same: the native one, in C,
/// overflows its 32-bit integers on a large oval and rounds half of an odd number down, where
/// the web one, which wasm4.org plays cartridges with, computes in floating point. This port
/// follows the web runtime, pixel for pixel, with integers wide enough to be exact.
/// </remarks>
internal readonly ref struct Wasm4Framebuffer
{
    private const int Width = Wasm4Console.ScreenSize;
    private const int Height = Wasm4Console.ScreenSize;

    /// <summary>
    /// The longest line walked, in pixels: a longer one is not drawn. The reference walks any
    /// line to its end, which for one across the whole range of integers takes minutes.
    /// </summary>
    private const long MaxLineLength = 1 << 20;

    /// <summary>The largest width and height an oval is drawn at, for the same reason.</summary>
    private const int MaxOvalSize = 1 << 16;

    private readonly Span<byte> _pixels;
    private readonly int _drawColors;

    /// <param name="memory">The cartridge's memory.</param>
    public Wasm4Framebuffer(Span<byte> memory)
    {
        _pixels = memory.Slice(Wasm4Memory.Framebuffer, Wasm4Memory.FramebufferLength);
        _drawColors = memory[Wasm4Memory.DrawColors] | (memory[Wasm4Memory.DrawColors + 1] << 8);
    }

    /// <summary>Sets every pixel to the first color of the palette.</summary>
    public void Clear()
    {
        _pixels.Clear();
    }

    /// <summary>A horizontal line of <paramref name="length"/> pixels to the right of (x, y), in draw color 1.</summary>
    public void HLine(int x, int y, int length)
    {
        int dc0 = _drawColors & 0xf;
        if (dc0 == 0)
        {
            return;
        }

        DrawHLineClipped((dc0 - 1) & 0x3, x, y, (long)x + length);
    }

    /// <summary>A vertical line of <paramref name="length"/> pixels down from (x, y), in draw color 1.</summary>
    public void VLine(int x, int y, int length)
    {
        long end = (long)y + length;
        if (end <= 0 || x < 0 || x >= Width)
        {
            return;
        }

        int dc0 = _drawColors & 0xf;
        if (dc0 == 0)
        {
            return;
        }

        int startY = Math.Max(0, y);
        int endY = (int)Math.Min(Height, end);
        int strokeColor = (dc0 - 1) & 0x3;
        for (int yy = startY; yy < endY; yy++)
        {
            DrawPoint(strokeColor, x, yy);
        }
    }

    /// <summary>A rectangle filled with draw color 1 and outlined with draw color 2.</summary>
    public void Rect(int x, int y, int width, int height)
    {
        int startX = Math.Max(0, x);
        int startY = Math.Max(0, y);
        long endXUnclamped = (long)x + width;
        long endYUnclamped = (long)y + height;
        int endX = (int)Math.Max(0, Math.Min(endXUnclamped, Width));
        int endY = (int)Math.Max(0, Math.Min(endYUnclamped, Height));

        int dc0 = _drawColors & 0xf;
        int dc1 = (_drawColors >> 4) & 0xf;

        if (dc0 != 0)
        {
            int fillColor = (dc0 - 1) & 0x3;
            for (int yy = startY; yy < endY; yy++)
            {
                DrawHLine(fillColor, startX, yy, endX);
            }
        }

        if (dc1 != 0)
        {
            int strokeColor = (dc1 - 1) & 0x3;

            // Left edge
            if (x >= 0 && x < Width)
            {
                for (int yy = startY; yy < endY; yy++)
                {
                    DrawPoint(strokeColor, x, yy);
                }
            }

            // Right edge
            if (endXUnclamped > 0 && endXUnclamped <= Width)
            {
                for (int yy = startY; yy < endY; yy++)
                {
                    DrawPoint(strokeColor, (int)endXUnclamped - 1, yy);
                }
            }

            // Top edge
            if (y >= 0 && y < Height)
            {
                DrawHLine(strokeColor, startX, y, endX);
            }

            // Bottom edge
            if (endYUnclamped > 0 && endYUnclamped <= Height)
            {
                DrawHLine(strokeColor, startX, (int)endYUnclamped - 1, endX);
            }
        }
    }

    /// <summary>
    /// An oval in the rectangle given, filled with draw color 1 and outlined with draw color 2:
    /// the midpoint algorithm, which walks the edge in one quadrant and mirrors it in the
    /// three others.
    /// </summary>
    public void Oval(int x, int y, int width, int height)
    {
        int dc0 = _drawColors & 0xf;
        int dc1 = (_drawColors >> 4) & 0xf;

        if (dc1 == 0xf || width > MaxOvalSize || height > MaxOvalSize)
        {
            return;
        }

        // As in the reference, an outline color of 0 does not leave the outline out: it is
        // drawn in the palette's last color.
        int strokeColor = (dc1 - 1) & 0x3;
        int fillColor = (dc0 - 1) & 0x3;

        long a = (long)width - 1;
        long b = (long)height - 1;
        long b1 = b % 2; // Compensates for the precision lost in the division below

        // Half the height rounded down, for a negative height too.
        long north = (long)y + (height >> 1);
        long west = x;
        long east = (long)x + width - 1;
        long south = north - b1; // Moves the bottom line up by one, over the top line, for an even height

        // The error's increments, also known as the decision parameters
        long a2 = a * a;
        long b2 = b * b;

        long dx = 4 * (1 - a) * b2;
        long dy = 4 * (b1 + 1) * a2;

        // The error of one step
        long err = dx + dy + (b1 * a2);

        a = 8 * a2;
        b1 = 8 * b2;

        // Each pass moves the scan a row, a column or both, so a quadrant is walked in fewer
        // passes than the oval's width and height together: the count bounds the loop.
        long passes = Math.Max(0, (long)width) + Math.Max(0, (long)height) + 4;
        do
        {
            DrawPointClipped(strokeColor, east, north); // I. Quadrant
            DrawPointClipped(strokeColor, west, north); // II. Quadrant
            DrawPointClipped(strokeColor, west, south); // III. Quadrant
            DrawPointClipped(strokeColor, east, south); // IV. Quadrant

            long start = west + 1;
            long length = east - start;

            // The fill, when there is room between west and east
            if (dc0 != 0 && length > 0)
            {
                DrawHLineClipped(fillColor, start, north, east); // I and III. Quadrant
                DrawHLineClipped(fillColor, start, south, east); // II and IV. Quadrant
            }

            long err2 = 2 * err;

            if (err2 <= dy)
            {
                // Move the vertical scan
                north += 1;
                south -= 1;
                dy += a;
                err += dy;
            }

            if (err2 >= dx || err2 > dy)
            {
                // Move the horizontal scan
                west += 1;
                east -= 1;
                dx += b1;
                err += dx;
            }

            passes--;
        }
        while (west <= east && passes > 0);

        // North and south have to go all the way, or a flat oval misses its top and bottom.
        // The distance between them grows by two each pass, up to the height.
        while (north - south < height)
        {
            DrawPointClipped(strokeColor, west - 1, north); // II. Quadrant
            DrawPointClipped(strokeColor, east + 1, north); // I. Quadrant
            north += 1;
            DrawPointClipped(strokeColor, west - 1, south); // III. Quadrant
            DrawPointClipped(strokeColor, east + 1, south); // IV. Quadrant
            south -= 1;
        }
    }

    /// <summary>A line from (x1, y1) to (x2, y2), both ends drawn, in draw color 1.</summary>
    public void Line(int x1, int y1, int x2, int y2)
    {
        int dc0 = _drawColors & 0xf;
        if (dc0 == 0)
        {
            return;
        }

        int strokeColor = (dc0 - 1) & 0x3;

        if (y1 > y2)
        {
            (x1, x2) = (x2, x1);
            (y1, y2) = (y2, y1);
        }

        long dx = Math.Abs((long)x2 - x1);
        long dy = (long)y2 - y1;
        int sx = x1 < x2 ? 1 : -1;

        if (dx + dy > MaxLineLength)
        {
            return;
        }

        // The reference's error starts at half of dx or of -dy, which is not a whole number
        // when that one is odd: the error is kept doubled, and compared with doubled bounds.
        long err = dx > dy ? dx : -dy;

        // A step moves a column, a row or both towards the end: the line has at most as many
        // steps as columns and rows to cross.
        for (long step = 0; step <= dx + dy; step++)
        {
            DrawPointClipped(strokeColor, x1, y1);
            if (x1 == x2 && y1 == y2)
            {
                break;
            }

            long e2 = err;
            if (e2 > -2 * dx)
            {
                err -= 2 * dy;
                x1 += sx;
            }

            if (e2 < 2 * dy)
            {
                err += 2 * dx;
                y1++;
            }
        }
    }

    /// <summary>
    /// Text in the console's font from (x, y), a byte a character: it ends at a zero byte or
    /// with the bytes given, and a line feed starts a new line under the first.
    /// </summary>
    public void Text(ReadOnlySpan<byte> text, int x, int y)
    {
        int currentX = x;
        for (int i = 0; i < text.Length && text[i] != 0; i++)
        {
            DrawCharacter(text[i], x, ref currentX, ref y);
        }
    }

    /// <summary>The same for text of 16 bits a character, little-endian.</summary>
    public void TextUtf16(ReadOnlySpan<byte> text, int x, int y)
    {
        int currentX = x;
        for (int i = 0; i + 1 < text.Length; i += 2)
        {
            int character = text[i] | (text[i + 1] << 8);
            if (character == 0)
            {
                break;
            }

            DrawCharacter(character, x, ref currentX, ref y);
        }
    }

    /// <summary>
    /// Copies a sprite onto the screen. A pixel of the sprite is 1 or 2 bits, the leftmost in
    /// the high bits, and names one of the draw colors: the pixel is drawn in that color, or
    /// left as it was when the draw color is 0.
    /// </summary>
    /// <param name="sprite">The sprite's pixels. A pixel read past their end counts as 0.</param>
    /// <param name="dstX">Where the sprite's left edge lands on the screen.</param>
    /// <param name="dstY">Where its top edge lands.</param>
    /// <param name="width">The width of the part of the sprite to draw.</param>
    /// <param name="height">Its height.</param>
    /// <param name="srcX">The column of that part in the sprite.</param>
    /// <param name="srcY">Its row.</param>
    /// <param name="srcStride">The width of the whole sprite, from one row to the next.</param>
    /// <param name="bpp2">True for 2 bits a pixel, false for 1.</param>
    /// <param name="flipX">Mirrors the part left to right.</param>
    /// <param name="flipY">Mirrors it top to bottom.</param>
    /// <param name="rotate">Turns it a quarter turn anti-clockwise, after the flips.</param>
    public void Blit(
        ReadOnlySpan<byte> sprite, int dstX, int dstY, int width, int height, int srcX, int srcY, int srcStride,
        bool bpp2, bool flipX, bool flipY, bool rotate)
    {
        // The clipping below subtracts the position from zero.
        if (dstX == int.MinValue || dstY == int.MinValue)
        {
            return;
        }

        // Clip the rectangle to the screen
        int clipXMin, clipYMin, clipXMax, clipYMax;
        if (rotate)
        {
            flipX = !flipX;
            clipXMin = Math.Max(0, dstY) - dstY;
            clipYMin = Math.Max(0, dstX) - dstX;
            clipXMax = Math.Min(width, Height - dstY);
            clipYMax = Math.Min(height, Width - dstX);
        }
        else
        {
            clipXMin = Math.Max(0, dstX) - dstX;
            clipYMin = Math.Max(0, dstY) - dstY;
            clipXMax = Math.Min(width, Width - dstX);
            clipYMax = Math.Min(height, Height - dstY);
        }

        // Go over the pixels of the rectangle
        for (int y = clipYMin; y < clipYMax; y++)
        {
            for (int x = clipXMin; x < clipXMax; x++)
            {
                // Where the pixel lands on the screen
                int tx = dstX + (rotate ? y : x);
                int ty = dstY + (rotate ? x : y);

                // Where it comes from in the sprite
                int sx = srcX + (flipX ? width - x - 1 : x);
                int sy = srcY + (flipY ? height - y - 1 : y);

                // Sample the sprite for a color index
                int colorIndex;
                int bitIndex = (sy * srcStride) + sx;
                if (bpp2)
                {
                    int shift = 6 - ((bitIndex & 0x03) << 1);
                    colorIndex = (ReadSprite(sprite, bitIndex >> 2) >> shift) & 0x3;
                }
                else
                {
                    int shift = 7 - (bitIndex & 0x07);
                    colorIndex = (ReadSprite(sprite, bitIndex >> 3) >> shift) & 0x1;
                }

                // The color drawn is the draw color the index names
                int dc = (_drawColors >> (colorIndex << 2)) & 0x0f;
                if (dc != 0)
                {
                    DrawPoint((dc - 1) & 0x03, tx, ty);
                }
            }
        }
    }

    private static int ReadSprite(ReadOnlySpan<byte> sprite, int index)
    {
        return (uint)index < (uint)sprite.Length ? sprite[index] : 0;
    }

    /// <summary>Draws one character of a text and moves to the place of the next.</summary>
    /// <param name="character">The character's code.</param>
    /// <param name="lineX">Where the lines of the text start.</param>
    /// <param name="currentX">Where the character lands, moved to where the next one does.</param>
    /// <param name="y">The row of the line, moved down by a line feed.</param>
    private void DrawCharacter(int character, int lineX, ref int currentX, ref int y)
    {
        if (character == '\n')
        {
            y += Wasm4Font.GlyphSize;
            currentX = lineX;
            return;
        }

        // A character the font has no glyph for takes its place and draws nothing.
        if (character >= Wasm4Font.FirstCharacter && character <= byte.MaxValue)
        {
            int glyphRow = (character - Wasm4Font.FirstCharacter) * Wasm4Font.GlyphSize;
            Blit(
                Wasm4Font.Glyphs, currentX, y, Wasm4Font.GlyphSize, Wasm4Font.GlyphSize, 0, glyphRow, Wasm4Font.GlyphSize,
                false, false, false, false);
        }

        currentX += Wasm4Font.GlyphSize;
    }

    /// <summary>Sets a pixel that is on the screen.</summary>
    private void DrawPoint(int color, int x, int y)
    {
        int index = ((Width * y) + x) >> 2;
        int shift = (x & 0x3) << 1;
        int mask = 0x3 << shift;
        _pixels[index] = (byte)((color << shift) | (_pixels[index] & ~mask));
    }

    /// <summary>Sets a pixel if it is on the screen.</summary>
    private void DrawPointClipped(int color, long x, long y)
    {
        if (x >= 0 && x < Width && y >= 0 && y < Height)
        {
            DrawPoint(color, (int)x, (int)y);
        }
    }

    /// <summary>Sets the pixels of a row from startX to endX, endX left out, all on the screen.</summary>
    private void DrawHLine(int color, int startX, int y, int endX)
    {
        int fillEnd = endX - (endX & 3);
        int fillStart = Math.Min((startX + 3) & ~3, fillEnd);

        // Whole bytes in the middle are filled four pixels at a time.
        if (fillEnd - fillStart > 3)
        {
            for (int xx = startX; xx < fillStart; xx++)
            {
                DrawPoint(color, xx, y);
            }

            int from = ((Width * y) + fillStart) >> 2;
            int to = ((Width * y) + fillEnd) >> 2;
            _pixels[from..to].Fill((byte)(color * 0x55));
            startX = fillEnd;
        }

        for (int xx = startX; xx < endX; xx++)
        {
            DrawPoint(color, xx, y);
        }
    }

    /// <summary>The same for a row and ends that may be off the screen.</summary>
    private void DrawHLineClipped(int color, long startX, long y, long endX)
    {
        if (y < 0 || y >= Height)
        {
            return;
        }

        startX = Math.Max(startX, 0);
        endX = Math.Min(endX, Width);
        if (startX < endX)
        {
            DrawHLine(color, (int)startX, (int)y, (int)endX);
        }
    }
}
