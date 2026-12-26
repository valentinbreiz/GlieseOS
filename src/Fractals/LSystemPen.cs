using System;
using System.Collections.Generic;

namespace GlieseOS.Fractals;

/// <summary>
/// The pen of an L-system: it goes where the text says, from anywhere in it, a line at a time.
/// A letter of the pen draws a line forward, or only goes there when it is a small one. + and -
/// turn, [ keeps where the pen is, and ] takes it back there.
/// </summary>
internal sealed class LSystemPen
{
    private const double WholeTurn = 360;

    private readonly LSystemReader _reader;
    private readonly string _letters;

    /// <summary>The directions the pen can take, each a turn after the one before.</summary>
    private readonly double[] _cosines;
    private readonly double[] _sines;

    /// <summary>What was kept, the last one last.</summary>
    private readonly List<(int Direction, double X, double Y)> _kept;
    private int _direction;

    /// <summary>Where the pen is.</summary>
    public double X { get; private set; }

    public double Y { get; private set; }

    /// <summary>Where the last line comes from, and whether it is to be drawn.</summary>
    public double FromX { get; private set; }

    public double FromY { get; private set; }

    public bool Draws { get; private set; }

    /// <param name="letters">The letters that move the pen.</param>
    /// <param name="angle">What a turn is, in degrees: a whole number of them makes 360.</param>
    /// <param name="firstAngle">Where the pen goes before any turn. 0 is to the right, and 90 down.</param>
    public LSystemPen(LSystemReader reader, string letters, double angle, double firstAngle)
    {
        _reader = reader;
        _letters = letters;
        _kept = [];
        int directions = (int)Math.Round(WholeTurn / angle);
        _cosines = new double[directions];
        _sines = new double[directions];
        for (int i = 0; i < directions; i++)
        {
            double radians = (firstAngle + (i * angle)) * Math.PI / (WholeTurn / 2);
            _cosines[i] = Math.Cos(radians);
            _sines[i] = Math.Sin(radians);
        }
    }

    /// <summary>A pen that is where another one is, and goes on by itself.</summary>
    public LSystemPen(LSystemPen other)
    {
        _reader = new LSystemReader(other._reader);
        _letters = other._letters;
        _cosines = other._cosines;
        _sines = other._sines;
        _kept = [.. other._kept];
        _direction = other._direction;
        X = other.X;
        Y = other.Y;
    }

    /// <summary>Goes back to where the text starts.</summary>
    public void Restart()
    {
        _reader.Restart();
        _kept.Clear();
        _direction = 0;
        X = 0;
        Y = 0;
    }

    /// <summary>Goes to the end of the next line.</summary>
    /// <returns>False once the text is over.</returns>
    public bool TryMove()
    {
        while (_reader.TryRead(out char letter))
        {
            if (letter == '+')
            {
                _direction = _direction == _cosines.Length - 1 ? 0 : _direction + 1;
            }
            else if (letter == '-')
            {
                _direction = _direction == 0 ? _cosines.Length - 1 : _direction - 1;
            }
            else if (letter == '[')
            {
                _kept.Add((_direction, X, Y));
            }
            else if (letter == ']')
            {
                (_direction, X, Y) = _kept[^1];
                _kept.RemoveAt(_kept.Count - 1);
            }
            else if (_letters.Contains(letter))
            {
                FromX = X;
                FromY = Y;
                X += _cosines[_direction];
                Y += _sines[_direction];
                Draws = char.IsAsciiLetterUpper(letter);
                return true;
            }
        }

        return false;
    }
}
