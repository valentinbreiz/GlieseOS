using System;
using System.Collections.Generic;

namespace GlieseOS.Notifications;

/// <summary>
/// The notifications of the phone, the last that came first. They are kept in memory: a restart
/// drops them. The link with the phone fills the book from its own thread, and the shell and the
/// apps read it from another, so every member can be called from any.
/// </summary>
internal sealed class NotificationBook
{
    /// <summary>The most that are kept: the oldest goes when one more comes.</summary>
    public const int Most = 20;

    private readonly object _change = new();
    private readonly Func<long> _now;
    private readonly List<PhoneNotification> _all = [];

    /// <summary>How many of the first ones the device has not shown.</summary>
    private int _unseen;
    private bool _arrived;
    private int _revision;

    /// <param name="now">The time, in milliseconds since any moment.</param>
    public NotificationBook(Func<long> now)
    {
        _now = now;
    }

    /// <summary>Hears of each one that was dismissed on the device, by its id: the phone is to drop it too.</summary>
    public Action<int>? Dismissed { get; set; }

    /// <summary>A count that grows each time the book changes.</summary>
    public int Revision
    {
        get
        {
            lock (_change)
            {
                return _revision;
            }
        }
    }

    /// <summary>Since the start: those that came, those dismissed on the device, and those the phone took back.</summary>
    public int Came { get; private set; }

    public int DismissedHere { get; private set; }

    public int TakenBack { get; private set; }

    /// <summary>Takes one the phone tells of. It replaces the one that has its id.</summary>
    public void Add(PhoneNotification notification)
    {
        lock (_change)
        {
            RemoveAt(PlaceOf(notification.Id));
            if (_all.Count == Most)
            {
                RemoveAt(Most - 1);
            }

            _all.Insert(0, notification with { Came = _now() });
            _unseen++;
            _arrived = true;
            _revision++;
            Came++;
        }
    }

    /// <summary>The phone does not have it any more.</summary>
    public void TakeBack(int id)
    {
        lock (_change)
        {
            if (RemoveAt(PlaceOf(id)))
            {
                TakenBack++;
            }
        }
    }

    /// <summary>Who wears the device is done with it.</summary>
    /// <returns>False when no notification has that id.</returns>
    public bool Dismiss(int id)
    {
        lock (_change)
        {
            if (!RemoveAt(PlaceOf(id)))
            {
                return false;
            }

            DismissedHere++;
        }

        Dismissed?.Invoke(id);
        return true;
    }

    /// <summary>Dismisses them all.</summary>
    public void DismissAll()
    {
        foreach (PhoneNotification notification in All())
        {
            Dismiss(notification.Id);
        }
    }

    /// <summary>Drops them all, and tells nobody: their phone is not the device's any more.</summary>
    public void Clear()
    {
        lock (_change)
        {
            _all.Clear();
            _unseen = 0;
            _arrived = false;
            _revision++;
        }
    }

    /// <summary>The notifications as they are now.</summary>
    public PhoneNotification[] All()
    {
        lock (_change)
        {
            return _all.ToArray();
        }
    }

    public bool Has(int id)
    {
        lock (_change)
        {
            return PlaceOf(id) >= 0;
        }
    }

    /// <summary>How long ago it came, in seconds.</summary>
    public uint AgeOf(PhoneNotification notification)
    {
        return (uint)Math.Clamp((_now() - notification.Came) / 1000, 0, uint.MaxValue);
    }

    /// <summary>Whether one came since the last call.</summary>
    public bool TakeArrival()
    {
        lock (_change)
        {
            bool arrived = _arrived;
            _arrived = false;
            return arrived;
        }
    }

    /// <summary>The last that came and was not shown. All count as shown from then on.</summary>
    /// <param name="others">How many more were not.</param>
    /// <returns>Null when there is none.</returns>
    public PhoneNotification? TakeUnseen(out int others)
    {
        lock (_change)
        {
            others = Math.Max(0, _unseen - 1);
            PhoneNotification? last = _unseen > 0 ? _all[0] : null;
            _unseen = 0;
            return last;
        }
    }

    private int PlaceOf(int id)
    {
        return _all.FindIndex(notification => notification.Id == id);
    }

    /// <summary>Takes one out by its place, -1 for none.</summary>
    private bool RemoveAt(int place)
    {
        if (place < 0)
        {
            return false;
        }

        _all.RemoveAt(place);
        _unseen -= place < _unseen ? 1 : 0;
        _revision++;
        return true;
    }
}
