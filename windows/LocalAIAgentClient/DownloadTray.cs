using Microsoft.Web.WebView2.Core;
using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LocalAIAgentClient
{
    internal sealed class DownloadTray : ScrollViewer
    {
        private readonly StackPanel rows = new StackPanel();

        internal DownloadTray()
        {
            Content = rows;
            MaxHeight = 156;
            Visibility = Visibility.Collapsed;
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            SetResourceReference(BackgroundProperty, "Chrome");
            SetResourceReference(ForegroundProperty, "Text");
        }

        internal Action Track(CoreWebView2DownloadOperation download, string filename)
        {
            var row = new DockPanel { Margin = new Thickness(14, 4, 14, 4) };
            var cancel = new Button { Content = "取消", Style = (Style)FindResource("Secondary") };
            AutomationProperties.SetName(cancel, "取消下载 " + filename);
            cancel.Click += (_, __) => download.Cancel();
            DockPanel.SetDock(cancel, Dock.Right); row.Children.Add(cancel);
            var label = new TextBlock { Margin = new Thickness(0, 0, 12, 2), TextTrimming = TextTrimming.CharacterEllipsis };
            var progress = new ProgressBar { Height = 4 };
            AutomationProperties.SetName(progress, filename);
            row.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center,
                Children = { label, progress } });
            void Update(object sender, object args)
            {
                var total = download.TotalBytesToReceive.GetValueOrDefault();
                progress.IsIndeterminate = total <= 0;
                progress.Value = total > 0 ? 100.0 * download.BytesReceived / total : 0;
                var amount = total > 0 ? $"{progress.Value:F0}%" : $"{download.BytesReceived / 1024.0:F0} KB";
                label.Text = $"正在下载 {filename}  ·  {amount}";
            }
            Update(null, null);
            download.BytesReceivedChanged += Update;
            rows.Children.Add(row);
            Visibility = Visibility.Visible;
            return () => {
                download.BytesReceivedChanged -= Update;
                rows.Children.Remove(row);
                if (rows.Children.Count == 0) Visibility = Visibility.Collapsed;
            };
        }
    }
}
