using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace LocalAIAgentClient
{
    internal sealed partial class ShellWindow : Window
    {
        private readonly Grid bar = new Grid { Height = 40 };
        private readonly Grid body = new Grid();
        private readonly TextBlock navigationError = new TextBlock { Margin = new Thickness(8, 4, 8, 4), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        private readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly StackPanel notice = new StackPanel { MaxWidth = 620, Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock title = new TextBlock { FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBox detail = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 250, Margin = new Thickness(0,12,0,16), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        private readonly WrapPanel actions = new WrapPanel();
        private readonly Button btnLocal, btnRelay, menu;
        private WindowState savedState;
        private bool fullscreen, closeAfterInstall;
        private string barSignature, noticeChoices;
        internal BrowserPage Current;
        internal bool ShowingPage => notice.Visibility != Visibility.Visible;
        private DesktopApp App => DesktopApp.Instance;

        internal ShellWindow(Uri link)
        {
            Title = "Local AI Agent"; Width = 1120; Height = 760; MinWidth = 520; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = SystemParameters.WindowResizeBorderThickness, CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            var dock = new DockPanel();
            DockPanel.SetDock(bar, Dock.Top); dock.Children.Add(bar);
            DockPanel.SetDock(navigationError, Dock.Bottom); dock.Children.Add(navigationError);
            dock.Children.Add(body); Content = dock;
            var left = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6,0,4,0) };
            btnLocal = Button("本机", "切换到本机", () => Switch(false, true));
            btnRelay = Button("远程", "切换到远程", () => Switch(true, true));
            left.Children.Add(btnLocal); left.Children.Add(btnRelay);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.Children.Add(left);
            tabs.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(tabs, 1); bar.Children.Add(tabs);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            menu = Button("⋯", "窗口菜单", ShowMenu);
            right.Children.Add(menu);
            right.Children.Add(Button("−", "最小化", () => SystemCommands.MinimizeWindow(this)));
            right.Children.Add(Button("□", "最大化或还原", () => { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }));
            right.Children.Add(Button("×", "关闭窗口", Close));
            Grid.SetColumn(right, 2); bar.Children.Add(right);
            notice.Children.Add(title); notice.Children.Add(detail); notice.Children.Add(actions);
            body.Children.Add(notice); Panel.SetZIndex(notice, 2);
            Loaded += (_, __) => Run(() => {
                SystemEvents.PowerModeChanged += PowerChanged;
                Backend.Changed += HostChanged; Backend.Progress += InstallProgress;
                if (link != null) Receive(link);
                else if (File.Exists(ModeFile)) Switch(File.ReadAllText(ModeFile) == "relay", false);
                else Notice("打开工作台", "", ("本机工作台", () => Switch(false, true)), ("登录远程 Relay", () => Switch(true, true)));
            });
            Activated += (_, __) => App.Recent = this;
            SizeChanged += (_, __) => UpdateBar();
            Closing += (_, e) => {
                if (Backend.Installing && App.Windows.OfType<ShellWindow>().Count() == 1) {
                    e.Cancel = true;
                    if (!closeAfterInstall) {
                        closeAfterInstall = true;
                        Backend.Cancel();
                        Hide();
                    }
                }
            };
            Closed += (_, __) => {
                SystemEvents.PowerModeChanged -= PowerChanged;
                closed = true; Backend.Changed -= HostChanged; Backend.Progress -= InstallProgress;
                foreach (var page in pages.ToArray()) page.Dispose();
                if (App.Recent == this) App.Recent = App.Windows.OfType<ShellWindow>().FirstOrDefault(w => w != this);
                if (App.Recent == null && Backend.Installing) Backend.Cancel();
            };
            PreviewKeyDown += (_, e) => {
                if (!(e.OriginalSource is WebView2)) HandleShortcut(e);
            };
        }

        internal void HandleShortcut(KeyEventArgs e)
        {
            var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
            Action action;
            if (ctrl && e.Key == Key.N) action = () => App.NewWindow();
            else if (ctrl && e.Key == Key.W) action = Close;
            else if (ctrl && e.Key == Key.F) action = Find;
            else if (e.Key == Key.F5 || (ctrl && e.Key == Key.R)) action = Refresh;
            else if (e.Key == Key.F11) action = Fullscreen;
            else if (ctrl && e.Key == Key.D1) action = () => Switch(false, true);
            else if (ctrl && e.Key == Key.D2) action = () => Switch(true, true);
            else return;
            e.Handled = true;
            // Return to the browser before running an action that may call WebView2.
            Dispatcher.BeginInvoke(new Action(() => Run(action)));
        }

        private Button Button(string text, string label, Action action)
        {
            var b = new Button { Content = text, ToolTip = label, Padding = new Thickness(6,2,6,2), MinWidth = 26, MinHeight = 26,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1,0,1,0) };
            AutomationProperties.SetName(b, label);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (_, __) => Run(action); return b;
        }

        private void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(new Action(HostChanged));
        }

        private void ShowMenu()
        {
            var m = new ContextMenu();
            void Item(string text, string key, Action click) {
                var item = new MenuItem { Header = text, InputGestureText = key }; item.Click += (_, __) => Run(click); m.Items.Add(item);
            }
            Item("新建窗口", "Ctrl+N", () => App.NewWindow()); Item("刷新", "Ctrl+R", Refresh); Item("页内查找", "Ctrl+F", Find);
            Item("全屏", "F11", Fullscreen); Item("本机", "Ctrl+1", () => Switch(false, true)); Item("远程", "Ctrl+2", () => Switch(true, true));
            Item("取消当前页下载", "", () => Current?.CancelDownloads()); Item("关闭窗口", "Ctrl+W", Close);
            m.PlacementTarget = menu; m.IsOpen = true;
        }

        private void Fullscreen()
        {
            if (!fullscreen) { savedState = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
            else { WindowState = WindowState.Normal; WindowStyle = WindowStyle.SingleBorderWindow; WindowState = savedState; }
            fullscreen = !fullscreen; bar.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Refresh() { if (Current != null && ShowingPage) Current.Core.Reload(); else Switch(remote, false); }
        private void Find() { if (Current != null && ShowingPage) Run(() => Current.Core.Find.StartAsync(App.Browser.CreateFindOptions())); }

        internal void UpdateBar()
        {
            if (btnLocal == null || btnRelay == null || menu == null) return;
            var selected = remote ? btnRelay : btnLocal;
            var status = ShowingPage && Current?.Loaded == true ? "已连接" : "未就绪";
            void ModeButton(Button button, string label, bool active)
            {
                string state = active ? status : "";
                if (button.Tag as string == state) return;
                button.Tag = state;
                if (!active) { button.Content = label; return; }
                var group = new StackPanel { Orientation = Orientation.Horizontal };
                group.Children.Add(new System.Windows.Shapes.Ellipse {
                    Width = 7, Height = 7, Margin = new Thickness(0, 0, 5, 0),
                    Fill = status == "已连接" ? Brushes.SeaGreen : Brushes.DarkGoldenrod
                });
                group.Children.Add(new TextBlock { Text = label });
                button.Content = group;
            }
            ModeButton(btnLocal, "本机", modeChosen && !remote); ModeButton(btnRelay, "远程", remote);
            AutomationProperties.SetName(btnLocal, remote ? "本机" : "本机，" + status);
            AutomationProperties.SetName(btnRelay, remote ? "远程，" + status : "远程");
            selected.ToolTip = status;
            btnLocal.FontWeight = !remote ? FontWeights.Bold : FontWeights.Normal;
            btnRelay.FontWeight = remote ? FontWeights.Bold : FontWeights.Normal;
            var bg = Current?.Theme ?? SystemColors.ControlColor; bar.Background = new SolidColorBrush(bg);
            if (!remote) { tabs.Children.Clear(); tabs.Visibility = Visibility.Collapsed; barSignature = null; return; }
            tabs.Visibility = Visibility.Visible;
            var count = Math.Max(1, (int)((ActualWidth - 335) / 128));
            var visible = nodes.Take(count).ToList();
            if (Current?.Node != null && !visible.Contains(Current) && visible.Count > 0) visible[visible.Count-1] = Current;
            var sig = string.Join("|", nodes.Select(p => p.Profile)) + ":" + Current?.Profile + ":" + count;
            if (sig == barSignature) return;
            barSignature = sig; tabs.Children.Clear();
            foreach (var p in visible) {
                var label = p.Label + " · " + App.Accounts.Find(p.Account)?.email;
                var select = Button(p.Label, label, () => ActivatePage(p));
                select.MaxWidth = 96;
                select.Content = new TextBlock { Text = p.Label, TextTrimming = TextTrimming.CharacterEllipsis };
                if (Current == p) { select.FontWeight = FontWeights.Bold; AutomationProperties.SetItemStatus(select, "已选中"); }
                tabs.Children.Add(select); tabs.Children.Add(Button("×", "关闭 " + label, () => CloseNode(p)));
            }
            if (nodes.Count > visible.Count) {
                Button more = null;
                more = Button("⌄", "更多节点", () => {
                    var m = new ContextMenu { PlacementTarget = more };
                    foreach (var p in nodes.Except(visible)) {
                        var item = new MenuItem { Header = p.Label + " · " + App.Accounts.Find(p.Account)?.email };
                        item.Click += (_s, _e) => Run(() => ActivatePage(p)); m.Items.Add(item);
                    } m.IsOpen = true;
                }); tabs.Children.Add(more);
            }
            tabs.Children.Add(Button("＋", "添加节点或账号", SelectAccount));
        }

        private void Notice(string heading, string text, params (string label, Action action)[] choices)
        {
            if (Current != null) Current.View.Visibility = Visibility.Collapsed;
            navigationError.Visibility = Visibility.Collapsed;
            notice.Visibility = Visibility.Visible; title.Text = heading; detail.Text = text;
            detail.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            var labels = string.Join("|", choices.Select(c => c.label));
            if (noticeChoices != labels) {
                noticeChoices = labels;
                actions.Children.Clear();
                foreach (var choice in choices) actions.Children.Add(Button(choice.label, choice.label, choice.action));
            }
            UpdateBar();
        }

        private void Run(Action action) => Run(() => { action(); return Task.CompletedTask; });

        internal async void Run(Func<Task> task)
        {
            try { await task(); }
            catch (Exception ex) { if (!closed) Error(ex); }
        }
        internal void Error(Exception ex) => MessageBox.Show(this, ex.Message, "Local AI Agent", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
