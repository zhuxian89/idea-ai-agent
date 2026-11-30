using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace LocalAIAgentClient
{
    // Run the shell's real EnterRemote and RestoreNodes with in-memory Relay and page creation.
    internal sealed partial class ShellWindow
    {
        private readonly DesktopApp App = new();
        private readonly List<BrowserPage> nodes = new(), recent = new(), pages = new();
        private int revision;
        private bool closed;
        private BrowserPage Current, lastRelay;
        private readonly List<string> pickerAccounts = new();
        private Action<string> onCreate, onNavigate, onActivate;

        private Task<BrowserPage> NewPage(string profile, Uri origin, string account, string node)
        {
            onCreate?.Invoke(account);
            var page = new BrowserPage(profile, account, node, onNavigate);
            pages.Add(page);
            return Task.FromResult(page);
        }
        private void RemovePage(BrowserPage p) => pages.Remove(p);
        private void ActivatePage(BrowserPage p)
        {
            revision++;
            Current = lastRelay = p;
            rememberNodes = true;
            onActivate?.Invoke(p.Account);
        }
        private Task StartPicker(string account) { pickerAccounts.Add(account); return Task.CompletedTask; }
        private void Notice(NoticeKind kind, string heading, string text, string hint) { }
        private void UpdateBar() { }

        internal static async Task VerifyRemote(string root, Action<bool, string> check)
        {
            DesktopApp.Root = root;
            var tabs = new[] { new SavedTab { account = "a", node = "same" },
                new SavedTab { account = "b", node = "same", active = true } };
            ClientState.Save(TabsFile, tabs);
            ShellWindow NewWindow() => new() { restoreLastSession = true };

            var shell = NewWindow();
            await shell.EnterRemote();
            check(shell.nodes.Select(p => p.Account).SequenceEqual(new[] { "a", "b" }) &&
                shell.nodes.Select(p => p.Profile).Distinct().Count() == 2 && shell.Current == shell.nodes[1],
                "both accounts restore their own same-ID node in order, selecting the active one");

            shell = NewWindow();
            shell.App.Accounts.LoadError = "Unreadable test account file";
            shell.App.Accounts.Saved = Array.Empty<Account>();
            var savedTabs = File.ReadAllBytes(TabsFile);
            await shell.EnterRemote();
            shell.SaveNodes();
            check(File.ReadAllBytes(TabsFile).SequenceEqual(savedTabs) && shell.pickerAccounts.Count == 1 &&
                !shell.restoreLastSession, "unreadable accounts open the picker and preserve saved tabs on close");

            foreach (var reason in new[] { "expired", "revoked", "missing node", "wrong identity" }) {
                shell = NewWindow();
                var accounts = shell.App.Accounts;
                if (reason == "expired") accounts.Find("b").expiry = DateTime.UtcNow.AddDays(-1);
                if (reason == "revoked") accounts.Identities["b"] = null;
                if (reason == "missing node") accounts.Lists["b"].Clear();
                if (reason == "wrong identity") accounts.Identities["b"] = accounts.Find("a");
                await shell.EnterRemote();
                check(shell.nodes.Single().Account == "a" && shell.Current == null &&
                    shell.pickerAccounts.SequenceEqual(new[] { "b" }) && shell.rememberNodes,
                    reason + " opens the selected account's picker while keeping the other node");
                if (reason == "expired") check(!accounts.Requests.Contains("b"), "expired account skipped before verification");
            }

            foreach (var step in new[] { "relay data", "relay JSON", "create page", "navigate page", "activate page" }) {
                shell = NewWindow();
                var accounts = shell.App.Accounts;
                Exception error = step switch { "relay data" => new InvalidDataException(), "relay JSON" => new ArgumentException(), _ => new COMException() };
                void FailSecond(string account) { if (account == "b") throw error; }
                if (step == "create page") shell.onCreate = FailSecond;
                else if (step == "navigate page") shell.onNavigate = FailSecond;
                else if (step == "activate page") shell.onActivate = FailSecond;
                else accounts.OnVerify = FailSecond;
                DesktopApp.LastError = null;
                await shell.EnterRemote();
                shell.SaveNodes();
                check(DesktopApp.LastError == error && shell.pickerAccounts.SequenceEqual(new[] { "b" }) && !shell.restoreLastSession &&
                    !shell.rememberNodes && shell.pages.Count == 0 && shell.nodes.Count == 0 && shell.recent.Count == 0 &&
                    shell.Current == null && shell.lastRelay == null && File.ReadAllBytes(TabsFile).SequenceEqual(savedTabs),
                    step + " logs the failed restore, drops staged pages and opens the picker");
                await shell.EnterRemote();
                check(accounts.Requests.Count == 2, "entering remote again skips the failed automatic restore");
            }

            shell = NewWindow();
            shell.App.Accounts.OnVerify = _ => shell.revision++;
            await shell.EnterRemote();
            check(shell.pages.Count == 0 && shell.pickerAccounts.Count == 0, "superseded restore cannot replace the current view");
            shell = NewWindow();
            shell.onCreate = account => { if (account == "b") shell.revision++; };
            await shell.EnterRemote();
            check(shell.pages.Count == 0 && shell.nodes.Count == 0 && shell.recent.Count == 0 &&
                shell.pickerAccounts.Count == 0 && shell.restoreLastSession && !shell.rememberNodes,
                "switching away during second page creation discards both staged pages");
            shell.onCreate = null;
            await shell.EnterRemote();
            check(shell.nodes.Count == 2 && shell.Current?.Account == "b" && !shell.restoreLastSession,
                "returning to remote retries the interrupted restore and selects the saved account");
            shell = NewWindow();
            shell.App.Accounts.OnVerify = _ => shell.closed = true;
            await shell.EnterRemote();
            check(shell.pages.Count == 0 && shell.pickerAccounts.Count == 0, "closed window does not receive restored pages");
        }
    }

    internal enum NoticeKind { Busy }

    internal sealed class DesktopApp
    {
        internal static string Root;
        internal static Exception LastError;
        internal readonly RelayAccounts Accounts = new();
        internal static void Log(string operation, Exception error) => LastError = error;
    }

    internal sealed class Account(string id)
    {
        internal readonly string id = id, session = "session-" + id;
        internal DateTime expiry = DateTime.UtcNow.AddDays(1);
    }

    internal sealed class RelayAccounts
    {
        internal sealed class Node { internal string id = "same", name = "Shared name"; }
        internal Account[] Saved = { new("a"), new("b") };
        internal string LoadError;
        internal readonly Dictionary<string, Account> Identities;
        internal readonly Dictionary<string, List<Node>> Lists;
        internal readonly List<string> Requests = new();
        internal Action<string> OnVerify;

        internal RelayAccounts()
        {
            Identities = Saved.ToDictionary(a => a.id);
            Lists = Saved.ToDictionary(a => a.id, _ => new List<Node> { new() });
        }
        internal Account Find(string id) => Saved.FirstOrDefault(a => a.id == id);
        internal Task<(Account account, List<Node> nodes)> Verify(string session, bool listNodes)
        {
            var id = Saved.Single(a => a.session == session).id;
            Requests.Add(id);
            OnVerify?.Invoke(id);
            return Task.FromResult((Identities[id], Lists[id]));
        }
        internal void Apply(BrowserPage core, Account account) { }
    }

    internal sealed class BrowserPage(string profile, string account, string node, Action<string> onNavigate)
    {
        internal readonly string Profile = profile, Account = account, Node = node;
        internal string Label;
        internal BrowserPage Core => this;
        internal void Navigate(string url) => onNavigate?.Invoke(Account);
    }
}
