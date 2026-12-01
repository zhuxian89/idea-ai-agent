using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace LocalAIAgentClient
{
    internal enum NoticeKind { Busy, Idle, Error }

    internal sealed partial class ShellWindow : Window
    {
        private const double ReservedTabSpace = 424, NodeTabWidth = 146, CompactWindowWidth = 700;
        private const double CompactLabelWidth = 64, NormalLabelWidth = 96;
        private WindowPlacement beforeFullscreen;
        private IntPtr Handle => new WindowInteropHelper(this).Handle;
        private static readonly Thickness ResizeFrame = new Thickness(8);
        private readonly Grid bar = new Grid { Height = 44 };
        private readonly Button updateNotice = new Button { Visibility = Visibility.Collapsed };
        private Version availableVersion;
        private Task<Version> checkingUpdate;
        internal readonly DownloadTray Downloads = new DownloadTray();
        private readonly Grid body = new Grid();
        private readonly TextBlock navigationError = new TextBlock { Padding = new Thickness(16, 8, 16, 8), TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, FontSize = 12.5 };
        private readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        private readonly Grid notice = new Grid();
        private readonly StackPanel welcome = new StackPanel { MaxWidth = 440, Margin = new Thickness(24, 24, 24, 56), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly StackPanel status = new StackPanel { MaxWidth = 520, Margin = new Thickness(24, 24, 24, 40), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly Border statusIcon = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(14), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) };
        private readonly TextBlock title = new TextBlock { FontSize = 22, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        private readonly TextBlock hint = new TextBlock { FontSize = 13.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        private readonly Border busy = new Border { Height = 3, CornerRadius = new CornerRadius(2), Margin = new Thickness(56, 22, 56, 0), ClipToBounds = true };
        private readonly Border indicator = new Border { Width = 120, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = new TranslateTransform() };
        private readonly TextBox detail = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 220, MinHeight = 60, Margin = new Thickness(0, 22, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"), FontSize = 12, Padding = new Thickness(12, 10, 12, 10),
            BorderThickness = new Thickness(1) };
        private readonly StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 26, 0, 0) };
        private readonly Button btnLocal, btnRelay, menu, minimize, maximize;
        private readonly Border segment = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        private readonly TextBlock brandName = new TextBlock { Text = "Local AI Agent", FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        private WindowState savedState;
        private readonly System.Windows.Threading.DispatcherTimer minimizeTimer = new System.Windows.Threading.DispatcherTimer { Interval = PageSuspension.MinimizeDelay };
        internal bool MinimizeIdle { get; private set; }
        private bool fullscreen, closeAfterInstall;
        private bool trackingMaximizePress;
        private string barSignature, noticeChoices, themeSignature;
        internal BrowserPage Current;
        internal bool ShowingPage => notice.Visibility != Visibility.Visible;
        private DesktopApp App => DesktopApp.Instance;

        internal ShellWindow(Uri link, bool firstWindow)
        {
            restoreLastSession = firstWindow && link == null;
            Title = "Local AI Agent"; Width = 1120; Height = 760; MinWidth = 520; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily(ShellStyle.TextFont); FontSize = 14;
            UseLayoutRounding = true; SnapsToDevicePixels = true;
            Resources.MergedDictionaries.Add(ShellStyle.Styles());
            var logo = ShellStyle.Logo();
            if (logo != null) Icon = logo;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, GlassFrameThickness = new Thickness(0, 0, 0, 1),
                ResizeBorderThickness = ResizeFrame, CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            SourceInitialized += (_, __) => {
                if (Environment.OSVersion.Version.Build >= 22000)
                    HwndSource.FromHwnd(Handle).AddHook(MaximizeHitTest);
                if (firstWindow) WindowPlacement.Restore(Handle);
            };
            ApplyPalette(ShellStyle.SystemDark(), null);
            var dock = new DockPanel { Name = "Root" };
            DockPanel.SetDock(bar, Dock.Top); dock.Children.Add(bar);
            DockPanel.SetDock(navigationError, Dock.Bottom); dock.Children.Add(navigationError);
            updateNotice.Style = (Style)FindResource("Secondary");
            updateNotice.Click += (_, __) => Run(() => DesktopApp.External(ClientUpdates.ReleasePage(availableVersion)));
            DockPanel.SetDock(updateNotice, Dock.Bottom); dock.Children.Add(updateNotice);
            DockPanel.SetDock(Downloads, Dock.Bottom); dock.Children.Add(Downloads);
            dock.Children.Add(body); Content = dock; root = dock;
            Res(navigationError, TextBlock.BackgroundProperty, "WarnBg"); Res(navigationError, TextBlock.ForegroundProperty, "WarnText");
            Res(body, Panel.BackgroundProperty, "Surface"); Res(bar, Panel.BackgroundProperty, "Chrome");
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition());
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 8, 0) };
            if (logo != null) left.Children.Add(new Image { Source = logo, Width = 20, Height = 20, Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center });
            Res(brandName, TextBlock.ForegroundProperty, "Text"); left.Children.Add(brandName);
            btnLocal = Segment("本机", "切换到本机", () => Switch(false, true));
            btnRelay = Segment("远程", "切换到远程", () => Switch(true, true));
            var pair = new StackPanel { Orientation = Orientation.Horizontal };
            pair.Children.Add(btnLocal); pair.Children.Add(btnRelay);
            segment.Child = pair; Res(segment, Border.BackgroundProperty, "SegTrack"); left.Children.Add(segment);
            bar.Children.Add(left);
            tabs.VerticalAlignment = VerticalAlignment.Center; tabs.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(tabs, 1); bar.Children.Add(tabs);
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            menu = Tool(ShellStyle.MenuGlyph, "窗口菜单", ShowMenu); menu.Margin = new Thickness(0, 0, 8, 0);
            right.Children.Add(menu);
            minimize = Caption(ShellStyle.MinimizeGlyph, "最小化", false, () => SystemCommands.MinimizeWindow(this));
            maximize = Caption(ShellStyle.MaximizeGlyph, "最大化或还原", false, ToggleMaximized);
            right.Children.Add(minimize); right.Children.Add(maximize);
            right.Children.Add(Caption(ShellStyle.CloseGlyph, "关闭窗口", true, Close));
            Grid.SetColumn(right, 2); bar.Children.Add(right);
            BuildNotice();
            body.Children.Add(notice); Panel.SetZIndex(notice, 2);
            minimizeTimer.Tick += (_, __) => {
                minimizeTimer.Stop();
                MinimizeIdle = WindowState == WindowState.Minimized;
                if (MinimizeIdle && Current != null) Run(Current.SuspendIfHidden);
            };
            StateChanged += (_, __) => OnStateChanged();
            OnStateChanged();
            Loaded += (_, __) => Run(() => {
                SystemEvents.PowerModeChanged += PowerChanged; SystemEvents.UserPreferenceChanged += PreferenceChanged;
                healthTimer.Tick += (_, e) => Run(CheckHealth);
                Backend.Changed += HostChanged; Backend.Progress += InstallProgress;
                if (link != null) Receive(link);
                else if (File.Exists(ModeFile)) Switch(File.ReadAllText(ModeFile) == "relay", false);
                else Welcome();
                if (firstWindow && Environment.GetEnvironmentVariable("LOCAL_AI_CLIENT_SKIP_UPDATE_CHECK") != "1")
                    Run(() => CheckUpdate(false));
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
                if (!e.Cancel && firstWindow) {
                    (fullscreen ? beforeFullscreen : WindowPlacement.Capture(Handle))?.Save();
                    SaveNodes();
                }
            };
            Closed += (_, __) => {
                SystemEvents.PowerModeChanged -= PowerChanged; SystemEvents.UserPreferenceChanged -= PreferenceChanged;
                healthTimer.Stop(); minimizeTimer.Stop();
                closed = true; Backend.Changed -= HostChanged; Backend.Progress -= InstallProgress;
                foreach (var page in pages.ToArray()) page.Dispose();
                if (App.Recent == this) App.Recent = App.Windows.OfType<ShellWindow>().FirstOrDefault(w => w != this);
                if (App.Recent == null && Backend.Installing) Backend.Cancel();
            };
            PreviewKeyDown += (_, e) => {
                if (!(e.OriginalSource is WebView2)) HandleShortcut(e);
            };
        }

        private DockPanel root;
        private bool systemDark = ShellStyle.SystemDark(), busyRunning;
        private string statusSignature;

        private void Res(FrameworkElement element, DependencyProperty property, string key) => element.SetResourceReference(property, key);

        private void ApplyPalette(bool dark, Color? page)
        {
            var p = dark ? ShellStyle.Dark : ShellStyle.Light;
            var chrome = page ?? p.Chrome; var surface = page ?? p.Surface;
            var signature = dark + "|" + chrome + "|" + surface;
            if (signature == themeSignature) return;
            themeSignature = signature;
            ShellStyle.Apply(Resources, p, chrome, surface);
            Res(this, BackgroundProperty, "Surface");
        }

        private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General) return;
            Dispatcher.BeginInvoke(new Action(() => { systemDark = ShellStyle.SystemDark(); themeSignature = null; UpdateBar(); }));
        }

        [DllImport("user32.dll")] private static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();

        private void ToggleMaximized()
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        }

        private IntPtr MaximizeHitTest(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int wmNcHitTest = 0x84, wmNcMouseMove = 0xA0, wmNcMouseLeave = 0x2A2, htMaxButton = 9;
            const int wmNcLeftDown = 0xA1, wmMouseMove = 0x200, wmLeftUp = 0x202, wmCaptureChanged = 0x215;
            if (message == wmNcLeftDown && wParam.ToInt64() == htMaxButton) {
                SetCapture(hwnd);
                trackingMaximizePress = true;
                maximize.Tag = "native-pressed";
                handled = true;
            } else if (trackingMaximizePress && (message == wmMouseMove || message == wmLeftUp)) {
                // Capturing a non-client press delivers the drag and release as client messages.
                var cursor = System.Windows.Forms.Cursor.Position;
                var inside = new Rect(maximize.RenderSize).Contains(maximize.PointFromScreen(new Point(cursor.X, cursor.Y)));
                if (message == wmLeftUp) {
                    trackingMaximizePress = false;
                    ReleaseCapture();
                    maximize.Tag = null;
                    if (inside) ToggleMaximized();
                } else maximize.Tag = inside ? "native-pressed" : null;
                handled = true;
            } else if (trackingMaximizePress && message == wmCaptureChanged) {
                trackingMaximizePress = false;
                maximize.Tag = null;
            } else if (!trackingMaximizePress && (message == wmNcMouseMove || message == wmNcMouseLeave)) {
                var hover = message == wmNcMouseMove && wParam.ToInt64() == htMaxButton;
                if (hover != Equals(maximize.Tag, "native-hover")) maximize.Tag = hover ? "native-hover" : null;
            }
            if (message == wmNcHitTest && !fullscreen && maximize?.IsVisible == true) {
                var packed = lParam.ToInt64();
                var point = maximize.PointFromScreen(new Point((short)packed, (short)(packed >> 16)));
                if (new Rect(maximize.RenderSize).Contains(point)) {
                    handled = true;
                    return (IntPtr)htMaxButton;
                }
            }
            return IntPtr.Zero;
        }

        private void OnStateChanged()
        {
            ((TextBlock)maximize.Content).Text = WindowState == WindowState.Maximized ? ShellStyle.RestoreGlyph : ShellStyle.MaximizeGlyph;
            MinimizeIdle = false;
            minimizeTimer.Stop();
            if (WindowState == WindowState.Minimized) minimizeTimer.Start();
            else if (ShowingPage) Current?.RestoreFromMinimize();
            // In a normal window the WebView2 child HWND and title-bar buttons must leave
            // the chrome's resize hit area free, including the corners.
            if (fullscreen) root.Margin = new Thickness(0);
            else if (WindowState == WindowState.Maximized) root.Margin = SystemParameters.WindowResizeBorderThickness;
            else root.Margin = ResizeFrame;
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

        private Button Styled(string style, object content, string label, Action action)
        {
            var b = new Button { Content = content, ToolTip = label, Style = (Style)FindResource(style), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(b, label);
            WindowChrome.SetIsHitTestVisibleInChrome(b, true); b.Click += (_, __) => Run(action); return b;
        }

        private TextBlock Glyph(string code, double size)
        {
            var g = new TextBlock { Text = code, FontFamily = new FontFamily(ShellStyle.IconFont), FontSize = size };
            return g;
        }

        private Button Caption(string code, string label, bool close, Action action)
        {
            var b = Styled(close ? "CaptionClose" : "Caption", Glyph(code, 10), label, action);
            b.VerticalAlignment = VerticalAlignment.Stretch; b.ToolTip = null; return b;
        }
        private Button Tool(string code, string label, Action action) => Styled("Tool", Glyph(code, 14), label, action);
        private Button Segment(string text, string label, Action action) { var b = Styled("Segment", text, label, action); b.FontWeight = FontWeights.Normal; return b; }

        private ContextMenu NewMenu(UIElement target)
        {
            var m = new ContextMenu { PlacementTarget = target, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            m.Resources = Resources; return m;
        }

        private void ShowMenu()
        {
            var m = NewMenu(menu);
            void Item(string text, string key, Action click) {
                var item = new MenuItem { Header = text, InputGestureText = key }; item.Click += (_, __) => Run(click); m.Items.Add(item);
            }
            Item("新建窗口", "Ctrl+N", () => App.NewWindow()); Item("刷新", "Ctrl+R", Refresh); Item("页内查找", "Ctrl+F", Find);
            Item("全屏", "F11", Fullscreen); Item("本机", "Ctrl+1", () => Switch(false, true)); Item("远程", "Ctrl+2", () => Switch(true, true));
            Item("检查客户端更新", "", () => Run(() => CheckUpdate(true)));
            Item("取消当前页下载", "", () => Current?.CancelDownloads()); Item("关闭窗口", "Ctrl+W", Close);
            m.IsOpen = true;
        }

        private async Task CheckUpdate(bool manual)
        {
            try {
                if (checkingUpdate == null) checkingUpdate = FetchUpdate();
                var latest = await checkingUpdate;
                if (closed) return;
                availableVersion = latest;
                updateNotice.Visibility = latest == null ? Visibility.Collapsed : Visibility.Visible;
                if (latest != null) updateNotice.Content = $"Windows 客户端 {latest} 可用 · 打开下载页";
                else if (manual) MessageBox.Show(this, $"当前已是最新版本 {DesktopApp.Version}。", Title);
            } catch (Exception ex) {
                if (manual && !closed) Error(ex);
                else DesktopApp.Log("检查 Windows 客户端更新", ex);
            } finally { checkingUpdate = null; }
        }

        private static async Task<Version> FetchUpdate()
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) }) {
                http.DefaultRequestHeaders.UserAgent.ParseAdd(DesktopApp.UserAgent);
                return await ClientUpdates.FindAsync(http, new Version(DesktopApp.Version));
            }
        }

        private void Fullscreen()
        {
            if (!fullscreen) { beforeFullscreen = WindowPlacement.Capture(Handle); savedState = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
            else { WindowState = WindowState.Normal; WindowStyle = WindowStyle.SingleBorderWindow; WindowState = savedState; }
            fullscreen = !fullscreen; bar.Visibility = fullscreen ? Visibility.Collapsed : Visibility.Visible; OnStateChanged();
        }

        private void Refresh() { if (Current != null && ShowingPage) Current.Core.Reload(); else Switch(remote, false); }
        private void Find() { if (Current != null && ShowingPage) Run(() => Current.Core.Find.StartAsync(App.Browser.CreateFindOptions())); }

        private void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(new Action(HostChanged));
        }

        internal void UpdateBar()
        {
            if (btnLocal == null || btnRelay == null || menu == null) return;
            Color? page = ShowingPage ? Current?.Theme : null;
            ApplyPalette(page.HasValue ? ShellStyle.IsDark(page.Value) : systemDark, page);
            segment.Visibility = modeChosen ? Visibility.Visible : Visibility.Collapsed;
            brandName.Visibility = modeChosen ? Visibility.Collapsed : Visibility.Visible;
            var selected = remote ? btnRelay : btnLocal;
            var status = ShowingPage && Current?.Loaded == true ? "已连接" : "未就绪";
            void ModeButton(Button button, string label, bool active)
            {
                string state = (active ? "on:" : "off:") + (active ? status : "");
                if (button.Uid == state) return;
                button.Uid = state; button.Tag = active ? "on" : "off";
                if (!active) { button.Content = label; return; }
                var group = new StackPanel { Orientation = Orientation.Horizontal };
                group.Children.Add(new System.Windows.Shapes.Ellipse {
                    Width = 7, Height = 7, Margin = new Thickness(0, 1, 6, 0),
                    Fill = new SolidColorBrush(status == "已连接" ? Color.FromRgb(0x2E, 0x9E, 0x6B) : Color.FromRgb(0xC5, 0x8B, 0x1B))
                });
                group.Children.Add(new TextBlock { Text = label });
                button.Content = group;
            }
            ModeButton(btnLocal, "本机", modeChosen && !remote); ModeButton(btnRelay, "远程", modeChosen && remote);
            AutomationProperties.SetName(btnLocal, remote ? "本机" : "本机，" + status);
            AutomationProperties.SetName(btnRelay, remote ? "远程，" + status : "远程");
            selected.ToolTip = status;
            btnLocal.FontWeight = modeChosen && !remote ? FontWeights.SemiBold : FontWeights.Normal;
            btnRelay.FontWeight = modeChosen && remote ? FontWeights.SemiBold : FontWeights.Normal;
            if (!remote) { tabs.Children.Clear(); tabs.Visibility = Visibility.Collapsed; barSignature = null; return; }
            tabs.Visibility = Visibility.Visible;
            var count = Math.Max(1, (int)((ActualWidth - ReservedTabSpace) / NodeTabWidth));
            var labelWidth = ActualWidth < CompactWindowWidth ? CompactLabelWidth : NormalLabelWidth;
            var visible = nodes.Take(count).ToList();
            if (Current?.Node != null && !visible.Contains(Current) && visible.Count > 0) visible[visible.Count-1] = Current;
            var sig = string.Join("|", nodes.Select(p => p.Profile)) + ":" + Current?.Profile + ":" + count + ":" + labelWidth;
            if (sig == barSignature) return;
            barSignature = sig; tabs.Children.Clear();
            foreach (var p in visible) {
                var label = p.Label + " · " + App.Accounts.Find(p.Account)?.email;
                var active = Current == p;
                var text = new TextBlock { Text = p.Label, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = labelWidth };
                var select = Styled("TabLabel", text, label, () => ActivatePage(p));
                var close = Styled("TabClose", Glyph(ShellStyle.CloseTabGlyph, 9), "关闭 " + label, () => CloseNode(p));
                select.Tag = close.Tag = active ? "on" : "off";
                if (active) { select.FontWeight = FontWeights.SemiBold; AutomationProperties.SetItemStatus(select, "已选中"); }
                tabs.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, 0), Children = { select, close } });
            }
            if (nodes.Count > visible.Count) {
                Button more = null;
                more = Tool(ShellStyle.MoreTabsGlyph, "更多节点", () => {
                    var m = NewMenu(more);
                    foreach (var p in nodes.Except(visible)) {
                        var item = new MenuItem { Header = p.Label + " · " + App.Accounts.Find(p.Account)?.email };
                        item.Click += (_s, _e) => Run(() => ActivatePage(p)); m.Items.Add(item);
                    } m.IsOpen = true;
                }); tabs.Children.Add(more);
            }
            tabs.Children.Add(Tool(ShellStyle.AddTabGlyph, "添加节点或账号", SelectAccount));
        }

        // ---- first-run and status pages ----

        private FrameworkElement Choice(string icon, string heading, string text, bool primary, Action action)
        {
            var tile = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center,
                Child = ShellStyle.Icon(icon, 20, primary ? "Accent" : "Sub") };
            Res(tile, Border.BackgroundProperty, primary ? "Tint" : "Chrome");
            var head = new TextBlock { Text = heading, FontSize = 16, FontWeight = FontWeights.SemiBold };
            var sub = new TextBlock { Text = text, FontSize = 13, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            Res(sub, TextBlock.ForegroundProperty, "Sub");
            var texts = new StackPanel { Margin = new Thickness(14, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Children = { head, sub } };
            var arrow = ShellStyle.Icon("arrow", 15, "Sub"); arrow.VerticalAlignment = VerticalAlignment.Center;
            var grid = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
            Grid.SetColumn(texts, 1); Grid.SetColumn(arrow, 2);
            grid.Children.Add(tile); grid.Children.Add(texts); grid.Children.Add(arrow);
            var button = Styled("Choice", grid, heading, action);
            button.VerticalAlignment = VerticalAlignment.Stretch; button.ToolTip = null;
            return button;
        }

        private void BuildNotice()
        {
            var logo = ShellStyle.Logo();
            if (logo != null) welcome.Children.Add(new Image { Source = logo, Width = 72, Height = 72, Margin = new Thickness(0, 0, 0, 14), HorizontalAlignment = HorizontalAlignment.Center });
            var heading = new TextBlock { Text = "打开工作台", FontSize = 30, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            var lead = new TextBlock { Text = "选择要连接的设备", FontSize = 14, Margin = new Thickness(0, 8, 0, 28), HorizontalAlignment = HorizontalAlignment.Center };
            Res(heading, TextBlock.ForegroundProperty, "Text"); Res(lead, TextBlock.ForegroundProperty, "Sub");
            welcome.Children.Add(heading); welcome.Children.Add(lead);
            var divider = new Border { Height = 1 }; Res(divider, Border.BackgroundProperty, "Line");
            var list = new StackPanel {
                Children = {
                    Choice("monitor", "本机工作台", "使用这台电脑上的项目和 Agent", true, () => Switch(false, true)),
                    divider,
                    Choice("network", "远程工作台", "登录 Relay，连接其他设备", false, () => Switch(true, true))
                }
            };
            var card = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), ClipToBounds = true, Child = list };
            Res(card, Border.BackgroundProperty, "Paper"); Res(card, Border.BorderBrushProperty, "Line");
            welcome.Children.Add(card);

            Res(title, TextBlock.ForegroundProperty, "Text"); Res(hint, TextBlock.ForegroundProperty, "Sub");
            Res(busy, Border.BackgroundProperty, "Line"); Res(indicator, Border.BackgroundProperty, "Accent");
            busy.Child = indicator;
            Res(detail, TextBox.BackgroundProperty, "Log"); Res(detail, TextBox.ForegroundProperty, "Text"); Res(detail, TextBox.BorderBrushProperty, "Line");
            Res(detail, TextBox.CaretBrushProperty, "Text");
            status.Children.Add(statusIcon); status.Children.Add(title); status.Children.Add(hint); status.Children.Add(busy);
            status.Children.Add(detail); status.Children.Add(actions);
            notice.Children.Add(welcome); notice.Children.Add(status);
            welcome.Visibility = status.Visibility = Visibility.Collapsed;
            notice.Visibility = Visibility.Collapsed;
        }

        private void Welcome()
        {
            Current?.Hide();
            navigationError.Visibility = Visibility.Collapsed;
            SetBusy(false); status.Visibility = Visibility.Collapsed;
            welcome.Visibility = Visibility.Visible; notice.Visibility = Visibility.Visible;
            UpdateBar();
        }

        private void SetBusy(bool on)
        {
            busy.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on == busyRunning) return;
            busyRunning = on;
            var move = (TranslateTransform)indicator.RenderTransform;
            if (!on) { move.BeginAnimation(TranslateTransform.XProperty, null); return; }
            var animation = new System.Windows.Media.Animation.DoubleAnimation(-120, 420, new Duration(TimeSpan.FromSeconds(1.5))) {
                RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }
            };
            move.BeginAnimation(TranslateTransform.XProperty, animation);
        }

        private void Notice(NoticeKind kind, string heading, string text, string note, params (string label, Action action)[] choices) =>
            NoticeWithIcon(kind, null, heading, text, note, choices);

        private void NoticeWithIcon(NoticeKind kind, string icon, string heading, string text, string note, params (string label, Action action)[] choices)
        {
            Current?.Hide();
            navigationError.Visibility = Visibility.Collapsed;
            welcome.Visibility = Visibility.Collapsed; status.Visibility = Visibility.Visible; notice.Visibility = Visibility.Visible;
            title.Text = heading; text = CleanLog(text); detail.Text = text; hint.Text = note ?? "";
            hint.Visibility = string.IsNullOrEmpty(note) ? Visibility.Collapsed : Visibility.Visible;
            detail.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            SetBusy(kind == NoticeKind.Busy);
            icon = icon ?? (kind == NoticeKind.Busy ? "monitor" : kind == NoticeKind.Idle ? "power" : "alert");
            var error = kind == NoticeKind.Error;
            var iconSignature = icon + "|" + error;
            if (statusSignature != iconSignature) {
                statusSignature = iconSignature;
                statusIcon.Child = ShellStyle.Icon(icon, 26, error ? "WarnText" : "Accent");
                Res(statusIcon, Border.BackgroundProperty, error ? "WarnBg" : "Tint");
            }
            var labels = string.Join("|", choices.Select(c => c.label)) + "|" + kind;
            if (noticeChoices != labels) {
                noticeChoices = labels;
                actions.Children.Clear();
                for (var i = 0; i < choices.Length; i++) {
                    var choice = choices[i];
                    var b = Styled(i == 0 && kind != NoticeKind.Busy ? "Primary" : "Secondary", choice.label, choice.label, choice.action);
                    b.ToolTip = null; if (i > 0) b.Margin = new Thickness(10, 0, 0, 0);
                    actions.Children.Add(b);
                }
            }
            UpdateBar();
        }

        // Windows PowerShell wraps progress records as CLIXML when its output is redirected; they are noise to the reader.
        private static string CleanLog(string text) =>
            string.IsNullOrEmpty(text) ? text : string.Join("\n", text.Split('\n').Where(l => !l.StartsWith("#< CLIXML") && !l.StartsWith("<Objs ")).Select(l => l.TrimEnd('\r'))).Trim();

        private void Run(Action action) => Run(() => { action(); return Task.CompletedTask; });

        internal async void Run(Func<Task> task)
        {
            try { await task(); }
            catch (Exception ex) { if (!closed && App.BrowserReady?.IsFaulted != true) Error(ex); }
        }
        internal void Error(Exception ex)
        {
            DesktopApp.Log("窗口操作失败", ex);
            MessageBox.Show(this, ex.Message, "Local AI Agent", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
