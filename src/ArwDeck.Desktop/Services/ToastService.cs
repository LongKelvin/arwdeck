using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;

namespace ArwDeck.Services;

/// <summary>Toasts in the bottom-right corner of the active window (Avalonia's notification manager, one per window).</summary>
public sealed class ToastService : IToastService
{
    readonly ConditionalWeakTable<Window, WindowNotificationManager> _managers = new();

    public void Show(ToastOptions o)
    {
        if (DialogWindow.ActiveWindow is not { } window) return;
        var manager = _managers.GetValue(window, w => new WindowNotificationManager(TopLevel.GetTopLevel(w))
        {
            Position = NotificationPosition.BottomRight, MaxItems = 3,
        });
        var type = o.Type switch
        {
            ToastType.Success => NotificationType.Success,
            ToastType.Warning => NotificationType.Warning,
            ToastType.Error => NotificationType.Error,
            _ => NotificationType.Information,
        };
        var message = o.ActionText != null ? $"{o.Message}\n{o.ActionText} (click)" : o.Message;
        manager.Show(new Notification(o.Title, message, type, TimeSpan.FromSeconds(o.Type == ToastType.Error ? 8 : 5), o.OnAction));
    }
}
