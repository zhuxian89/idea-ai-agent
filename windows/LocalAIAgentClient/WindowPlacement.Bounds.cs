using System;
using System.Drawing;
using System.Runtime.Serialization;

namespace LocalAIAgentClient
{
    [DataContract]
    internal sealed partial class WindowPlacement
    {
        [DataMember] private int left { get; set; }
        [DataMember] private int top { get; set; }
        [DataMember] private int right { get; set; }
        [DataMember] private int bottom { get; set; }
        [DataMember] private bool maximized { get; set; }

        internal bool CaptionReachable(Rectangle screen, Rectangle work)
        {
            if (right <= left || bottom <= top) return false;
            // WINDOWPLACEMENT expresses the normal bounds in workspace coordinates.
            work.Offset(screen.Left - work.Left, screen.Top - work.Top);
            const int reachableWidth = 96, captionHeight = 32;
            return Math.Min((long)right, work.Right) - Math.Max(left, work.Left) >= reachableWidth &&
                top < work.Bottom && (long)top + captionHeight > work.Top;
        }
    }
}
