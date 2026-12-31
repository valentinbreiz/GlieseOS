namespace GlieseOS.Notifications;

/// <summary>What the phone paired over Bluetooth said of one of its notifications, ready to be shown.</summary>
/// <param name="Id">The number the phone's app knows it by.</param>
/// <param name="App">The app of the phone it is from.</param>
/// <param name="Title">Its first line: who wrote, or what it is about.</param>
/// <param name="Text">The rest, on as many lines as it has. Empty for none.</param>
internal sealed record PhoneNotification(int Id, string App, string Title, string Text)
{
    /// <summary>When it came, on the clock of the book that keeps it, in milliseconds.</summary>
    public long Came { get; init; }
}
