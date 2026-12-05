import React, { useEffect, useState } from "react";
import { checkPublishedStandaloneVersion, checkStandaloneRelease, compareStandaloneVersions } from "../../services/standaloneRelease";
import { fetchLatestFromNode } from "../../services/standaloneUpdate";
import { bootstrapService } from "../../services/bootstrap";
import { useI18n } from "../../i18n";
import { StandaloneUpdateAction, useStandaloneUpdate } from "./StandaloneUpdateAction";

export function useBrowserUpdate(version?: string, platform?: string) {
  const [latest, setLatest] = useState("");
  const [checking, setChecking] = useState(false);
  const [error, setError] = useState("");
  const [attempt, setAttempt] = useState(0);
  const [available, setAvailable] = useState(false);
  useEffect(() => {
    if (!version) return;
    const controller = new AbortController();
    let active = true;
    setChecking(true); setError("");
    const timeout = window.setTimeout(() => controller.abort(), 20000);
    // A page opened through Relay asks the node for the latest version. Only a backend that has
    // no such route (older than this change) is checked from the browser, as before.
    const fetchVersion = async () => {
      if (platform) return checkStandaloneRelease(platform, controller.signal);
      if (!bootstrapService.canUseProtectedAPI()) {
        const bootstrap = await bootstrapService.start();
        if (bootstrap.phase === "error") throw new Error(bootstrap.error);
      }
      const published = await fetchLatestFromNode(controller.signal);
      return published ?? checkPublishedStandaloneVersion(controller.signal);
    };
    fetchVersion().then(value => {
      if (active) { setAvailable(compareStandaloneVersions(version, value) < 0); setLatest(value); }
    }).catch(cause => { if (active) setError(String(cause)); })
      .finally(() => { window.clearTimeout(timeout); if (active) setChecking(false); });
    return () => { active = false; controller.abort(); window.clearTimeout(timeout); };
  }, [attempt, platform, version]);
  return { latest, checking, error, available, check: () => setAttempt(value => value + 1) };
}

export function RemotePublishedUpdate({ version }: { version: string }) {
  const { locale } = useI18n();
  const state = useBrowserUpdate(version);
  return <RemoteBrowserUpdate state={state} version={version} zh={locale === "zh-CN"} publicAccess />;
}

export function RemoteBrowserUpdate({ state, version, zh, publicAccess = false }: {
  state: ReturnType<typeof useBrowserUpdate>; version: string; zh: boolean; publicAccess?: boolean;
}) {
  const label = (cn: string, en: string) => zh ? cn : en;
  const { latest, checking, error, available, check } = state;
  const update = useStandaloneUpdate(version);
  const releaseURL = `https://github.com/zhuxian89/local-ai-agent/releases/tag/standalone-v${latest}`;
  const upToDate = label("已是最新版本", "Up to date");
  // Up to date is a small mark next to the version (the words stay for screen readers and as the
  // tooltip); a new version is news, so it keeps its own visible line.
  const status = latest && !error ? (available
    ? <p className="remote-release" role="status">{label(`有新版本 ${latest}`, `New version: ${latest}`)}</p>
    : <p className="remote-note remote-up-to-date" role="status" title={upToDate}><span className="remote-sr-only">{upToDate}</span></p>) : null;
  return <section className={`remote-setting-row remote-update-row${publicAccess ? " remote-published-update" : ""}`} aria-label={label("独立后台更新", "Standalone updates")}>
    <div className="remote-setting-body">{!publicAccess && <p>{label("独立后台", "Standalone service")}</p>}<p className="remote-note remote-version">{version}</p>
      {!publicAccess && status}
    </div>
    <button type="button" className="remote-text-button" disabled={checking} onClick={check}>{checking ? label("检查中…", "Checking…") : label("检查更新", "Check for updates")}</button>
    {publicAccess && status}
    {update.ui.supported && (update.ui.step !== "idle" || (available && !error)) ? (
      <div className="remote-update-action">
        <StandaloneUpdateAction ui={update.ui} latest={latest} available={available && !error} zh={zh} onStart={update.start} releaseURL={releaseURL} />
      </div>
    ) : available && !error ? <div className="remote-update-action">{!publicAccess && <p className="remote-note">{label("在 IDEA 的远程设置中点击更新，即可自动安装。", "Update from IDEA’s remote settings for automatic installation.")}</p>}
      <a href={releaseURL} target="_blank" rel="noreferrer">{label("查看新版", "View release")}</a></div> : null}
    {error ? <div className="remote-update-error"><p role="alert">{label("无法检查更新，请重试。", "Could not check for updates. Try again.")}</p><details><summary>{label("查看详情", "Details")}</summary><pre>{error}</pre></details></div> : null}
  </section>;
}
