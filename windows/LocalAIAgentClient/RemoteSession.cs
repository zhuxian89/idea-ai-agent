using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LocalAIAgentClient
{
    internal sealed partial class ShellWindow
    {
        private bool restoreLastSession, rememberNodes;
        private static string TabsFile => Path.Combine(DesktopApp.Root, "relay-tabs.json");

        private void SaveNodes()
        {
            if (!rememberNodes) return;
            var selected = recent.LastOrDefault();
            ClientState.Save(TabsFile, nodes.Select(p => new SavedTab {
                account = p.Account, node = p.Node, active = p == selected
            }).ToArray());
        }

        private async Task EnterRemote()
        {
            var fallback = App.Accounts.Saved.FirstOrDefault()?.id;
            var saved = restoreLastSession && App.Accounts.LoadError == null ? ClientState.Read<SavedTab[]>(TabsFile) : null;
            if (saved?.Length > 0) {
                var generation = ++revision;
                var selected = saved.FirstOrDefault(tab => tab?.active == true);
                fallback = selected?.account ?? fallback;
                Notice(NoticeKind.Busy, "正在恢复远程节点…", "", null);
                var restored = await RestoreNodes(saved, generation);
                if (closed || generation != revision) return;
                var page = selected == null ? null : restored?.Find(p => p.Account == selected.account && p.Node == selected.node);
                if (page != null) {
                    try {
                        ActivatePage(page);
                        restoreLastSession = false;
                        return;
                    } catch (Exception ex) {
                        DesktopApp.Log("显示已恢复的远程节点", ex);
                        if (Current == page) Current = null;
                        if (lastRelay == page) lastRelay = null;
                        foreach (var item in restored) {
                            nodes.Remove(item);
                            recent.Remove(item);
                            RemovePage(item);
                        }
                        rememberNodes = false;
                    }
                } else if (restored != null) {
                    rememberNodes = true;
                }
                UpdateBar();
            }
            restoreLastSession = false;
            await StartPicker(fallback);
        }

        private async Task<List<BrowserPage>> RestoreNodes(SavedTab[] saved, int generation)
        {
            var accounts = new Dictionary<string, (string session, List<RelayAccounts.Node> nodes)>();
            var staged = new List<(BrowserPage page, Uri address, string session, string label)>();
            try {
                foreach (var tab in saved) {
                    var address = tab?.Address();
                    if (address == null) continue;
                    var account = App.Accounts.Find(tab.account);
                    if (account == null || account.expiry.ToUniversalTime() <= DateTime.UtcNow) continue;
                    if (!accounts.TryGetValue(account.id, out var verified)) {
                        var result = await App.Accounts.Verify(account.session, true);
                        if (closed || generation != revision) return null;
                        verified = (account.session, result.account?.id == account.id ? result.nodes : null);
                        accounts.Add(account.id, verified);
                    }
                    var node = verified.nodes?.Find(n => n.id == tab.node);
                    if (node == null || App.Accounts.Find(account.id)?.session != verified.session) continue;
                    var profile = Routes.Profile(account.id, node.id);
                    if (staged.Any(item => item.page.Profile == profile)) continue;
                    var page = await NewPage(profile, Routes.Relay, account.id, node.id);
                    staged.Add((page, address, verified.session, string.IsNullOrEmpty(node.name) ? node.id : node.name));
                    if (closed || generation != revision) return null;
                }

                var ready = new List<BrowserPage>();
                foreach (var item in staged) {
                    var page = item.page;
                    var account = App.Accounts.Find(page.Account);
                    if (account?.session != item.session || account.expiry.ToUniversalTime() <= DateTime.UtcNow) continue;
                    App.Accounts.Apply(page.Core, account);
                    page.Label = item.label;
                    page.Core.Navigate(item.address.AbsoluteUri);
                    ready.Add(page);
                }
                nodes.AddRange(ready);
                recent.AddRange(ready);
                return ready;
            } catch (Exception ex) {
                DesktopApp.Log("恢复远程节点", ex);
                return null;
            } finally {
                foreach (var item in staged)
                    if (!nodes.Contains(item.page)) RemovePage(item.page);
            }
        }
    }
}
