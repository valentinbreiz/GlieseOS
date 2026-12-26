namespace GlieseOS.Fractals;

/// <summary>
/// The text an L-system grows into, read a letter at a time: its start, each of whose letters
/// that has a rule is replaced by what the rule says, that many times over. The text is never
/// written, as the longest has millions of letters: only the rules being read are kept.
/// </summary>
internal sealed class LSystemReader
{
    private readonly string _start;
    private readonly (char Letter, string Text)[] _rules;
    private readonly int _iterations;

    /// <summary>The texts being read, the innermost last, and where the next letter of each is.</summary>
    private readonly string[] _texts;
    private readonly int[] _places;
    private int _depth;

    public LSystemReader(string start, (char Letter, string Text)[] rules, int iterations)
    {
        _start = start;
        _rules = rules;
        _iterations = iterations;
        _texts = new string[iterations + 1];
        _places = new int[iterations + 1];
        Restart();
    }

    /// <summary>A reader that is where another one is.</summary>
    public LSystemReader(LSystemReader other) : this(other._start, other._rules, other._iterations)
    {
        other._texts.CopyTo(_texts, 0);
        other._places.CopyTo(_places, 0);
        _depth = other._depth;
    }

    /// <summary>Goes back to the first letter.</summary>
    public void Restart()
    {
        _depth = 0;
        _texts[0] = _start;
        _places[0] = 0;
    }

    /// <returns>False once the text is over.</returns>
    public bool TryRead(out char letter)
    {
        while (_depth >= 0)
        {
            string text = _texts[_depth];
            int place = _places[_depth];
            if (place == text.Length)
            {
                _depth--;
                continue;
            }

            _places[_depth] = place + 1;
            letter = text[place];
            string? replacement = _depth < _iterations ? RuleOf(letter) : null;
            if (replacement is null)
            {
                return true;
            }

            _depth++;
            _texts[_depth] = replacement;
            _places[_depth] = 0;
        }

        letter = default;
        return false;
    }

    private string? RuleOf(char letter)
    {
        for (int i = 0; i < _rules.Length; i++)
        {
            if (_rules[i].Letter == letter)
            {
                return _rules[i].Text;
            }
        }

        return null;
    }
}
