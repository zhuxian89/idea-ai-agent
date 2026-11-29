using System;
using System.Web;

namespace LocalAIAgentClient
{
    internal enum LocalResponse { Ignore, Retry, Unauthorized, Interrupted, Failed, Document }

    internal sealed class LocalNavigation
    {
        private ulong navigationId;
        private bool downloadConfirmed;
        internal Uri Requested { get; private set; }
        internal readonly Renewal Renewal = new Renewal();

        internal void Begin(ulong id, Uri url)
        {
            navigationId = id;
            Requested = url;
            downloadConfirmed = false;
        }

        // WebView2 can report ConnectionAborted before or after it announces the download.
        internal bool ConfirmDownload(Uri url)
        {
            if (Requested != url) return false;
            downloadConfirmed = true;
            return true;
        }

        internal LocalResponse Response(ulong id, int status, bool success, bool connectionAborted)
        {
            if (id != navigationId) return LocalResponse.Ignore;
            if (status == 401) return Renewal.TryAgain() ? LocalResponse.Retry : LocalResponse.Unauthorized;
            if (!success && connectionAborted && status < 400) {
                if (downloadConfirmed) return LocalResponse.Ignore;
                if (Requested.AbsolutePath.EndsWith("/api/file", StringComparison.Ordinal) &&
                    HttpUtility.ParseQueryString(Requested.Query)["download"] == "1") return LocalResponse.Interrupted;
            }
            return success && status < 400 ? LocalResponse.Document : LocalResponse.Failed;
        }
    }
}
