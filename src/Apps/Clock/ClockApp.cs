using System.Collections.Generic;
using Aura.UI.Screens;
using Aura.UI.Touch;
using GlieseOS.Timekeeping;

namespace GlieseOS.Apps.Clock;

/// <summary>
/// Clock: alarms, a timer, a stopwatch and the time in other cities. It is an app of the
/// system's own and not a package: an app that is left ends, and an alarm has to ring all the
/// same. So what is timed is the system's (<see cref="Timekeeper"/>), and this shows it and
/// changes it, on a watch and on a phone.
/// </summary>
internal sealed class ClockApp : ISystemApp
{
    /// <summary>The app's name, and the path of its layout among the files embedded in the kernel.</summary>
    public const string Name = "Clock";
    public const string LayoutFile = "Clock/Clock.xml";

    /// <summary>How often the first page looks at what its parts say, in milliseconds.</summary>
    private const long SummaryPeriod = 250;

    private readonly List<ClockPart> _parts = [];

    /// <summary>What the rows of the first page say, to write them again only when it changed.</summary>
    private readonly List<string> _summaries = [];

    private AppHost? _app;

    /// <summary>The part whose page is shown, null for the first page.</summary>
    private ClockPart? _shown;
    private long _summarized;

    public void Start(AppHost app)
    {
        _app = app;
        _parts.Add(new AlarmsPart(app));
        _parts.Add(new TimerPart(app));
        _parts.Add(new StopwatchPart(app));
        _parts.Add(new WorldPart(app));

        app.On("open", OnOpen);
        app.On("back", OnBack);
        app.Passed = OnPass;
        app.MinuteChanged = OnMinute;
        ShowParts();
    }

    private void OnOpen()
    {
        int index = _app?.Find("parts-list").SelectedIndex ?? -1;
        if (index >= 0 && index < _parts.Count)
        {
            _shown = _parts[index];
            _shown.Open();
        }
    }

    private void OnBack()
    {
        if (_shown is null)
        {
            _app?.Leave();
        }
        else if (!_shown.Back())
        {
            ShowParts();
        }
    }

    private void OnMinute()
    {
        if (_shown is null)
        {
            FillParts();
        }
        else
        {
            _shown.Refresh();
        }
    }

    private void OnPass()
    {
        if (_shown is not null)
        {
            _shown.Pass();
            return;
        }

        // A timer that runs is followed from the first page too.
        long now = Timekeeper.Milliseconds;
        if (now - _summarized >= SummaryPeriod)
        {
            _summarized = now;
            FillParts();
        }
    }

    private void ShowParts()
    {
        _shown = null;
        _summaries.Clear();
        FillParts();
        _app?.Find("parts").Visible = true;
        _app?.Log("page parts");
    }

    private void FillParts()
    {
        bool changed = _summaries.Count != _parts.Count;
        for (int i = 0; i < _parts.Count; i++)
        {
            string summary = _parts[i].Summary();
            if (i >= _summaries.Count)
            {
                _summaries.Add(summary);
            }
            else if (_summaries[i] != summary)
            {
                _summaries[i] = summary;
                changed = true;
            }
        }

        if (!changed)
        {
            return;
        }

        List<ListRow> rows = [];
        for (int i = 0; i < _parts.Count; i++)
        {
            rows.Add(new ListRow(RowIcon.None, _parts[i].Title, _summaries[i], string.Empty));
        }

        ScreenElement? list = _app?.Find("parts-list");
        list?.SetRows(rows);
    }
}
