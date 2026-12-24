using System.Collections.Generic;
using GlieseOS.Drivers;

namespace GlieseOS.Tests;

/// <summary>The stages a driver named, kept for a check to read.</summary>
internal sealed class ListLog : IDriverLog
{
    public List<string> Lines { get; } = [];

    public void Stage(string text)
    {
        Lines.Add(text);
    }

    public bool Mentions(string text)
    {
        foreach (string line in Lines)
        {
            if (line.Contains(text))
            {
                return true;
            }
        }

        return false;
    }
}
