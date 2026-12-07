using System;
using Blish_HUD;
using Blish_HUD.Controls;

namespace WizardsVaultGuide.UI {

    internal static class ChatLinkClipboard {

        private static readonly Logger Logger = Logger.GetLogger(typeof(ChatLinkClipboard));

        public static async void Copy(string chatLink) {
            try {
                bool ok = await ClipboardUtil.WindowsClipboardService.SetTextAsync(chatLink);
                ScreenNotification.ShowNotification(ok ? "Copied waypoint to clipboard!" : "Couldn't access the clipboard.",
                                                    ok ? ScreenNotification.NotificationType.Info : ScreenNotification.NotificationType.Warning);
            } catch (Exception ex) {
                Logger.Warn(ex, "Failed to copy chat link.");
                ScreenNotification.ShowNotification("Couldn't access the clipboard.", ScreenNotification.NotificationType.Warning);
            }
        }
    }
}
