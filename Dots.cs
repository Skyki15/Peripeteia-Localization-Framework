using System;
using System.Collections.Generic;

namespace LocalizationFramework;

/// <summary>A letter on a font's letter sheet: where it is there (pixels, from the bottom left) and how it sits on the line.</summary>
internal readonly record struct Shape(int X, int Y, int W, int H, float Width, float Height, float Left, float Top, float Advance);

/// <summary>A piece to copy from the old letter sheet to the new one.</summary>
internal readonly record struct Piece(int FromX, int FromY, int W, int H, int ToX, int ToY);

/// <summary>
/// Builds letters like ä out of what the font has: the letter itself and its own full stop, twice, above it.
/// Only the plan (pixels and sizes), so it can be tested without the game.
/// </summary>
internal static class Dots
{
    private const string With = "äëïöüÿÄËÏÖÜŸ", Without = "aeiouyAEIOUY";

    /// <summary>The letter under the dots, or '\0' if this isn't a letter with two dots.</summary>
    public static char Base(char letter)
    {
        int i = With.IndexOf(letter);
        return i < 0 ? '\0' : Without[i];
    }

    /// <summary>
    /// The new letter. Its bottom left corner goes to (x, y) of the new sheet; around it <paramref name="border"/> pixels
    /// must stay free, because a letter fades out into them (that's how the font draws smooth edges).
    /// </summary>
    public static (Shape shape, List<Piece> pieces) Plan(Shape letter, Shape dot, int border, int x, int y)
    {
        int gap = Math.Max(2, (int)Math.Round(dot.W * 0.45));  // between the two dots
        int lift = Math.Max(2, (int)Math.Round(dot.H * 0.5));  // between the letter and the dots
        int dots = 2 * dot.W + gap;
        int side = Math.Max(0, (dots - letter.W + 1) / 2);     // the dots stick out on a narrow letter
        int w = letter.W + 2 * side, h = letter.H + lift + dot.H;
        int dotX = (int)Math.Round((w - dots) / 2.0), dotY = letter.H + lift;

        // The fading edges of the pieces must not overwrite each other: they meet in the middle of the space between them.
        int above = Math.Min(border, lift / 2), below = Math.Min(border, lift - above);
        int right = Math.Min(border, gap / 2), left = Math.Min(border, gap - right);
        var pieces = new List<Piece>
        {
            new(letter.X - border, letter.Y - border, letter.W + 2 * border, letter.H + border + above, x + side - border, y - border),
            new(dot.X - border, dot.Y - below, border + dot.W + right, below + dot.H + border, x + dotX - border, y + dotY - below),
            new(dot.X - left, dot.Y - below, left + dot.W + border, below + dot.H + border, x + dotX + dot.W + gap - left, y + dotY - below)
        };

        // Pixels to font units, exactly as the font does it for the letter itself, so the letter keeps its size and place.
        float ux = letter.Width / letter.W, uy = letter.Height / letter.H;
        var shape = new Shape(x, y, w, h, w * ux, h * uy, letter.Left - side * ux, letter.Top + (h - letter.H) * uy, letter.Advance);
        return (shape, pieces);
    }

    /// <summary>Lines the new letters up on the sheet, row by row.</summary>
    public static (List<Shape> shapes, List<Piece> pieces) Arrange(List<char> letters, Func<char, Shape> shapeOf, int width, int height, int border)
    {
        var shapes = new List<Shape>();
        var pieces = new List<Piece>();
        var dot = shapeOf('.');
        int space = border + 1, x = space, y = space, row = 0;
        foreach (var c in letters)
        {
            var letter = shapeOf(Base(c));
            var (size, _) = Plan(letter, dot, border, 0, 0);
            if (x + size.W + space > width)
            {
                x = space;
                y += row + 2 * space;
                row = 0;
            }
            if (y + size.H + space > height) throw new InvalidOperationException("the new letters don't fit on one sheet");
            var (shape, copy) = Plan(letter, dot, border, x, y);
            shapes.Add(shape);
            pieces.AddRange(copy);
            x += size.W + 2 * space;
            row = Math.Max(row, size.H);
        }
        return (shapes, pieces);
    }
}
