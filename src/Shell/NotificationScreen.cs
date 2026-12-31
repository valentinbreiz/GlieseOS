using Aura.UI.Screens;
using GlieseOS.Apps;
using GlieseOS.Notifications;
using GlieseOS.Timekeeping;

namespace GlieseOS.Shell;

/// <summary>
/// What a watch shows over its face when the phone has a notification. It goes by itself once there
/// was time to read it, or by Back, and the notification stays in the book. Its button dismisses the
/// notification, on the phone too.
/// </summary>
internal sealed class NotificationScreen
{
    private const string LayoutFile = "Notification.xml";

    /// <summary>How long it stays when nobody touches it, in milliseconds: a while, and more for each character there is to read.</summary>
    private const long ShortestStay = 8000;
    private const long StayPerCharacter = 40;

    private readonly NotificationBook _book;
    private readonly int _id;
    private readonly long _stay;
    private long _since = Timekeeper.Milliseconds;
    private bool _isLeft;

    public AppHost Host { get; }

    /// <summary>Whether a finger or the crown is at it: another notification does not take its place then.</summary>
    public bool IsRead { get; private set; }

    /// <summary>Whether it was left, dismissed, taken back by the phone, or there for long enough.</summary>
    public bool IsOver => _isLeft || !_book.Has(_id) || Timekeeper.Milliseconds - _since >= _stay;

    /// <param name="others">How many more came that were not shown.</param>
    /// <param name="width">The width a component of the screen spans.</param>
    public NotificationScreen(NotificationBook book, PhoneNotification notification, int others, int width)
    {
        _book = book;
        _id = notification.Id;
        _stay = ShortestStay + (StayPerCharacter * (notification.Title.Length + notification.Text.Length));
        Host = new AppHost("Notification", width, LayoutFile, EmbeddedFiles.ReadText(LayoutFile));
        Host.On("close", () => _isLeft = true);
        Host.On("dismiss", OnDismiss);
        Host.Screen.Title = notification.App;
        Host.Find("title").Text = notification.Title;
        ScreenElement text = Host.Find("text");
        text.Text = notification.Text;
        text.Visible = notification.Text.Length != 0;
        ScreenElement more = Host.Find("others");
        more.Text = $"and {others} more";
        more.Visible = others > 0;
    }

    /// <summary>Call it once a pass.</summary>
    /// <param name="isTouched">Whether a finger is on the panel or the crown turns: the time to read starts again.</param>
    public void Pass(bool isTouched)
    {
        if (isTouched)
        {
            IsRead = true;
            _since = Timekeeper.Milliseconds;
        }
    }

    private void OnDismiss()
    {
        _book.Dismiss(_id);
        Host.Log("dismissed");
    }
}
