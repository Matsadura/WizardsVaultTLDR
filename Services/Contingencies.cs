using System;
using Blish_HUD.Debug;

namespace WizardsVaultGuide.Services {

    /// <summary>
    /// Tells the user when security software blocks the module, as Blish HUD's module guidelines ask.
    /// Each kind of notice is shown at most once per session.
    /// </summary>
    internal static class Contingencies {

        // The HRESULT Windows returns when a firewall or anti-virus refuses a connection.
        private const int HttpAccessDeniedHResult = -2147467259;

        private static bool _httpNotified, _fileNotified;

        public static void CheckHttp(Exception ex, string actionDescription) {
            if (_httpNotified) return;
            for (var e = ex; e != null; e = e.InnerException) {
                if (e.HResult != HttpAccessDeniedHResult) continue;
                _httpNotified = true;
                Contingency.NotifyHttpAccessDenied(actionDescription);
                return;
            }
        }

        public static void CheckFile(Exception ex, string path, string actionDescription) {
            if (_fileNotified || !(ex is UnauthorizedAccessException)) return;
            _fileNotified = true;
            Contingency.NotifyFileSaveAccessDenied(path, actionDescription);
        }
    }
}
