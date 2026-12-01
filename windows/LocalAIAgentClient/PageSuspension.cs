using System;

namespace LocalAIAgentClient
{
    internal static class PageSuspension
    {
        // 短暂切换窗口时保留活动页面，只有持续最小化才挂起。
        internal static readonly TimeSpan MinimizeDelay = TimeSpan.FromSeconds(30);

        internal static bool Eligible(bool node, bool local, bool popup, bool disposed, int downloads) =>
            (node || local) && !popup && !disposed && downloads == 0;
    }
}
