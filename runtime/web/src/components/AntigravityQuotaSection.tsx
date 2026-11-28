import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useI18n } from "../i18n";
import {
  fetchAntigravityQuota,
  getCachedAntigravityQuota,
  isAntigravityQuotaFresh,
  matchAntigravityQuotaGroup,
  type AntigravityQuotaBucket,
  type AntigravityQuotaGroup,
  type AntigravityQuotaStatus,
} from "../services/antigravityQuota";
import "./AntigravityQuotaSection.css";

type Props = {
  agent: string;
  modelId?: string;
  modelName?: string;
  expanded: boolean;
  onToggle: () => void;
  topBorder?: boolean;
};

type QuotaLevel = "ok" | "warn" | "danger";

function bucketLevel(percent?: number): QuotaLevel {
  if (typeof percent !== "number" || !Number.isFinite(percent)) return "ok";
  if (percent <= 0) return "danger";
  if (percent < 20) return "warn";
  return "ok";
}

function formatAgeLabel(
  fetchedAtUnix: number | undefined,
  nowMs: number,
  t: ReturnType<typeof useI18n>["t"],
): string {
  if (!fetchedAtUnix) return "";
  const elapsedSec = Math.max(0, Math.floor((nowMs - fetchedAtUnix * 1000) / 1000));
  if (elapsedSec < 60) return t("agyQuota.justNow");
  const mins = Math.floor(elapsedSec / 60);
  if (mins < 60) return t("agyQuota.minutesAgo", { count: mins });
  const hours = Math.floor(mins / 60);
  return t("agyQuota.hoursAgo", { count: hours });
}

function formatResetHint(
  bucket: AntigravityQuotaBucket | undefined,
  nowMs: number,
  locale: string,
  t: ReturnType<typeof useI18n>["t"],
): string {
  if (!bucket || !bucket.reset_at_unix || bucket.remaining_percent >= 20) return "";
  const diffMs = bucket.reset_at_unix * 1000 - nowMs;
  if (diffMs <= 0) return "";
  const totalMinutes = Math.max(1, Math.ceil(diffMs / 60_000));
  if (totalMinutes < 60) {
    return t("agyQuota.resetsInMinutes", { count: totalMinutes });
  }
  const totalHours = Math.floor(totalMinutes / 60);
  if (totalHours < 24) {
    return t("agyQuota.resetsInHours", { count: totalHours });
  }
  const weekday = new Intl.DateTimeFormat(locale, { weekday: "short" }).format(
    new Date(bucket.reset_at_unix * 1000),
  );
  return t("agyQuota.resetsOnDay", { day: weekday });
}

function formatResetTitle(
  bucket: AntigravityQuotaBucket | undefined,
  locale: string,
  t: ReturnType<typeof useI18n>["t"],
): string | undefined {
  if (!bucket || !bucket.reset_at_unix) return undefined;
  const formatted = new Intl.DateTimeFormat(locale, {
    month: "short",
    day: "numeric",
    hour: "2-digit",
    minute: "2-digit",
  }).format(new Date(bucket.reset_at_unix * 1000));
  return t("agyQuota.resetAt", { time: formatted });
}

function groupFiveHourBucket(group: AntigravityQuotaGroup): AntigravityQuotaBucket | undefined {
  return group.five_hour ?? group.buckets?.find((item) => item.window === "5h");
}

function groupWeeklyBucket(group: AntigravityQuotaGroup): AntigravityQuotaBucket | undefined {
  return group.weekly ?? group.buckets?.find((item) => item.window === "weekly");
}

export function AntigravityQuotaSection({
  agent,
  modelId,
  modelName,
  expanded,
  onToggle,
  topBorder = true,
}: Props) {
  const { t, locale } = useI18n();
  const [status, setStatus] = useState<AntigravityQuotaStatus | null>(() => getCachedAntigravityQuota(agent));
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState("");
  const [nowMs, setNowMs] = useState(() => Date.now());
  const requestSeqRef = useRef(0);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const loadQuota = useCallback(async (refresh: boolean) => {
    const seq = ++requestSeqRef.current;
    setLoading(true);
    setError("");
    try {
      const next = await fetchAntigravityQuota(agent, { refresh });
      if (!mountedRef.current || seq !== requestSeqRef.current) return;
      setStatus(next);
      setNowMs(Date.now());
    } catch (err) {
      if (!mountedRef.current || seq !== requestSeqRef.current) return;
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      if (mountedRef.current && seq === requestSeqRef.current) {
        setLoading(false);
      }
    }
  }, [agent]);

  useEffect(() => {
    const cached = getCachedAntigravityQuota(agent);
    setStatus(cached);
    setError("");
    if (!cached || !isAntigravityQuotaFresh(agent)) {
      void loadQuota(false);
    }
  }, [agent, loadQuota]);

  useEffect(() => {
    if (!status?.fetched_at) return;
    setNowMs(Date.now());
    const timer = window.setInterval(() => setNowMs(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, [status?.fetched_at]);

  const groups = status?.groups ?? [];
  const activeGroup = useMemo(
    () => matchAntigravityQuotaGroup(groups, modelId, modelName),
    [groups, modelId, modelName],
  );

  const activeFiveHour = activeGroup ? groupFiveHourBucket(activeGroup) : undefined;
  const activeWeekly = activeGroup ? groupWeeklyBucket(activeGroup) : undefined;
  const ageLabel = loading
    ? t("agyQuota.refreshing")
    : formatAgeLabel(status?.fetched_at, nowMs, t);

  const handleHeaderKeyDown = (event: React.KeyboardEvent<HTMLDivElement>) => {
    if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      onToggle();
    }
  };

  return (
    <div data-antigravity-quota="true">
      <div
        role="button"
        tabIndex={0}
        aria-expanded={expanded}
        className="agy-quota-header"
        data-expanded={expanded ? "true" : "false"}
        style={topBorder ? undefined : { borderTop: "none" }}
        onClick={onToggle}
        onKeyDown={handleHeaderKeyDown}
      >
        <span className="agy-quota-title">{t("agyQuota.title")}</span>
        <span className="agy-quota-header-right">
          {expanded ? (
            <button
              type="button"
              className="agy-quota-refresh-btn"
              data-spinning={loading ? "true" : "false"}
              disabled={loading}
              aria-label={t("agyQuota.refreshLabel")}
              title={t("agyQuota.refreshHint")}
              onClick={(event) => {
                event.stopPropagation();
                void loadQuota(true);
              }}
            >
              {ageLabel ? <span>{ageLabel}</span> : null}
              <svg
                width="11"
                height="11"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth="1.8"
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="M20 7v5h-5M4 17v-5h5M6.1 6.1A8 8 0 0 1 19.5 9M4.5 15a8 8 0 0 0 13.4 2.9" />
              </svg>
            </button>
          ) : activeGroup && (activeFiveHour || activeWeekly) ? (
            <span className="agy-quota-summary">
              {activeFiveHour ? (
                <span>
                  {t("agyQuota.fiveHourShort")}{" "}
                  <span
                    className="agy-quota-summary-val"
                    data-level={bucketLevel(activeFiveHour.remaining_percent)}
                  >
                    {activeFiveHour.remaining_percent}%
                  </span>
                </span>
              ) : null}
              {activeFiveHour && activeWeekly ? <span>·</span> : null}
              {activeWeekly ? (
                <span>
                  {t("agyQuota.weeklyShort")}{" "}
                  <span
                    className="agy-quota-summary-val"
                    data-level={bucketLevel(activeWeekly.remaining_percent)}
                  >
                    {activeWeekly.remaining_percent}%
                  </span>
                </span>
              ) : null}
            </span>
          ) : (
            <span className="agy-quota-summary">
              {loading ? t("agyQuota.loadingShort") : "—"}
            </span>
          )}
          <svg
            width="12"
            height="12"
            viewBox="0 0 12 12"
            fill="none"
            aria-hidden="true"
            style={{
              flexShrink: 0,
              color: expanded ? "var(--accent-color, #3b82f6)" : "#9ca3af",
              transform: expanded ? "rotate(90deg)" : "rotate(0deg)",
              transition: "transform 0.16s ease",
            }}
          >
            <path
              d="M4 2.5 8 6 4 9.5"
              stroke="currentColor"
              strokeWidth="1.5"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
          </svg>
        </span>
      </div>

      {expanded ? (
        <div className="agy-quota-body">
          {loading && groups.length === 0 ? (
            <div className="agy-quota-status-text">{t("agyQuota.loading")}</div>
          ) : groups.length > 0 ? (
            <>
              {groups.map((group) => {
                const isActive = activeGroup?.id === group.id;
                const fiveHour = groupFiveHourBucket(group);
                const weekly = groupWeeklyBucket(group);
                const fiveHourLevel = bucketLevel(fiveHour?.remaining_percent);
                const weeklyLevel = bucketLevel(weekly?.remaining_percent);
                const fiveHourReset = formatResetHint(fiveHour, nowMs, locale, t);
                const weeklyReset = formatResetHint(weekly, nowMs, locale, t);

                return (
                  <div
                    key={group.id || group.name}
                    className="agy-quota-pool"
                    data-quota-pool={group.id || group.name}
                    data-active={isActive ? "true" : "false"}
                  >
                    <div className="agy-quota-pool-head">
                      <span className="agy-quota-dot" aria-hidden="true" />
                      <span className="agy-quota-pool-name" title={group.description || group.name}>
                        {group.short_name || group.name}
                      </span>
                    </div>
                    <div className="agy-quota-metrics">
                      {fiveHour ? (
                        <div className="agy-quota-metric" title={formatResetTitle(fiveHour, locale, t)}>
                          <div className="agy-quota-metric-row">
                            <span className="agy-quota-metric-label">{t("agyQuota.fiveHourShort")}</span>
                            <span className="agy-quota-metric-pct" data-level={fiveHourLevel}>
                              {fiveHour.remaining_percent}%
                            </span>
                          </div>
                          <div className="agy-quota-track" aria-hidden="true">
                            <div
                              className="agy-quota-fill"
                              data-level={fiveHourLevel}
                              style={{ width: `${Math.max(0, Math.min(100, fiveHour.remaining_percent))}%` }}
                            />
                          </div>
                          {fiveHourReset ? <span className="agy-quota-reset">{fiveHourReset}</span> : null}
                        </div>
                      ) : null}
                      {weekly ? (
                        <div className="agy-quota-metric" title={formatResetTitle(weekly, locale, t)}>
                          <div className="agy-quota-metric-row">
                            <span className="agy-quota-metric-label">{t("agyQuota.weeklyShort")}</span>
                            <span className="agy-quota-metric-pct" data-level={weeklyLevel}>
                              {weekly.remaining_percent}%
                            </span>
                          </div>
                          <div className="agy-quota-track" aria-hidden="true">
                            <div
                              className="agy-quota-fill"
                              data-level={weeklyLevel}
                              style={{ width: `${Math.max(0, Math.min(100, weekly.remaining_percent))}%` }}
                            />
                          </div>
                          {weeklyReset ? <span className="agy-quota-reset">{weeklyReset}</span> : null}
                        </div>
                      ) : null}
                    </div>
                  </div>
                );
              })}
              {error ? (
                <div className="agy-quota-error" role="alert">
                  <span>{t("agyQuota.loadFailed")}</span>
                  <button
                    type="button"
                    className="agy-quota-retry"
                    onClick={() => void loadQuota(true)}
                  >
                    {t("agyQuota.retry")}
                  </button>
                </div>
              ) : null}
            </>
          ) : error ? (
            <div className="agy-quota-error" role="alert">
              <span>{t("agyQuota.loadFailed")}</span>
              <button
                type="button"
                className="agy-quota-retry"
                onClick={() => void loadQuota(true)}
              >
                {t("agyQuota.retry")}
              </button>
            </div>
          ) : (
            <div className="agy-quota-status-text">{t("agyQuota.unavailable")}</div>
          )}
        </div>
      ) : null}
    </div>
  );
}
