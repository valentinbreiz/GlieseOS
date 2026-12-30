// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System.Collections.Generic;
using GlieseOS.Sdk;

namespace ClockApp;

/// <summary>
/// Clock: alarms, a timer, a stopwatch and the time in other cities. The alarms and the timer
/// are the system's, which has them ring with the app closed (<see cref="Alarms"/>): the app
/// shows them and changes them. The stopwatch and the cities are its own, and the system keeps
/// them for it while it is closed (<see cref="KeptState"/>).
/// </summary>
internal static class Program
{
    /// <summary>How often the page shown is looked at again, in milliseconds.</summary>
    private const int PassPeriod = 250;

    /// <summary>The same, for what counts hundredths of a second.</summary>
    private const int TickPeriod = 50;

    private static readonly List<ClockPart> s_parts = [];

    /// <summary>What the rows of the first page say, to write them again only when it changed.</summary>
    private static readonly List<string> s_summaries = [];

    /// <summary>The part whose page is shown, null for the first page.</summary>
    private static ClockPart? s_shown;

    public static void Start()
    {
        KeptState state = new();
        s_parts.Add(new AlarmsPart());
        s_parts.Add(new TimerPart());
        s_parts.Add(new StopwatchPart(state));
        s_parts.Add(new WorldPart(state));

        App.On("open", OnOpen);
        App.On("back", OnBack);
        App.Every(PassPeriod, OnPass);
        App.Every(TickPeriod, () => s_shown?.Tick());
        ShowParts();
    }

    private static void OnOpen()
    {
        int index = App.Find("parts-list").SelectedIndex;
        if (index >= 0 && index < s_parts.Count)
        {
            s_shown = s_parts[index];
            s_shown.Open();
        }
    }

    private static void OnBack()
    {
        if (s_shown is null)
        {
            App.Leave();
        }
        else if (!s_shown.Back())
        {
            ShowParts();
        }
    }

    private static void OnPass()
    {
        if (s_shown is null)
        {
            // A timer that runs is followed from the first page too.
            FillParts();
        }
        else
        {
            s_shown.Pass();
        }
    }

    private static void ShowParts()
    {
        s_shown = null;
        s_summaries.Clear();
        FillParts();
        App.Find("parts").Show();
        App.Log("page parts");
    }

    private static void FillParts()
    {
        bool changed = s_summaries.Count != s_parts.Count;
        for (int i = 0; i < s_parts.Count; i++)
        {
            string summary = s_parts[i].Summary();
            if (i >= s_summaries.Count)
            {
                s_summaries.Add(summary);
            }
            else if (s_summaries[i] != summary)
            {
                s_summaries[i] = summary;
                changed = true;
            }
        }

        if (!changed)
        {
            return;
        }

        List<ListRow> rows = [];
        for (int i = 0; i < s_parts.Count; i++)
        {
            rows.Add(new ListRow(RowIcon.None, s_parts[i].Title, s_summaries[i], string.Empty));
        }

        App.Find("parts-list").SetRows(rows);
    }
}
