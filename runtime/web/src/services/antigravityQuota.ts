import { protectedJSON } from "./api";
import { appPath } from "./base";

export type AntigravityQuotaBucket = {
  id: string;
  name: string;
  window: "5h" | "weekly" | string;
  remaining_fraction: number;
  remaining_percent: number;
  reset_time?: string;
  reset_at_unix?: number;
};

export type AntigravityQuotaGroup = {
  id: string;
  name: string;
  short_name: string;
  description?: string;
  models?: string[];
  five_hour?: AntigravityQuotaBucket;
  weekly?: AntigravityQuotaBucket;
  buckets?: AntigravityQuotaBucket[];
};

export type AntigravityQuotaStatus = {
  agent: string;
  fetched_at: number;
  description?: string;
  groups: AntigravityQuotaGroup[];
};

const CLIENT_CACHE_TTL_MS = 5 * 60 * 1000;

type CacheRecord = {
  status: AntigravityQuotaStatus;
  cachedAtMs: number;
};

const quotaCache = new Map<string, CacheRecord>();
const inflightRequests = new Map<string, Promise<AntigravityQuotaStatus>>();

function normalizeAgentKey(agent: string): string {
  return String(agent || "antigravity").trim().toLowerCase() || "antigravity";
}

export function isAntigravityAgent(agentName?: string): boolean {
  return String(agentName || "").trim().toLowerCase() === "antigravity";
}

export function getCachedAntigravityQuota(agent = "antigravity"): AntigravityQuotaStatus | null {
  return quotaCache.get(normalizeAgentKey(agent))?.status ?? null;
}

export function isAntigravityQuotaFresh(agent = "antigravity", nowMs = Date.now()): boolean {
  const entry = quotaCache.get(normalizeAgentKey(agent));
  if (!entry) return false;
  return nowMs - entry.cachedAtMs < CLIENT_CACHE_TTL_MS;
}

export function clearAntigravityQuotaCache(agent?: string): void {
  if (!agent) {
    quotaCache.clear();
    inflightRequests.clear();
    return;
  }
  const key = normalizeAgentKey(agent);
  quotaCache.delete(key);
  inflightRequests.delete(key);
}

export async function fetchAntigravityQuota(
  agent = "antigravity",
  options?: { refresh?: boolean },
): Promise<AntigravityQuotaStatus> {
  const key = normalizeAgentKey(agent);
  const refresh = Boolean(options?.refresh);

  if (!refresh && isAntigravityQuotaFresh(key)) {
    const cached = quotaCache.get(key);
    if (cached) return cached.status;
  }

  const inflightKey = refresh ? `${key}:refresh` : key;
  const existing = inflightRequests.get(inflightKey) ?? (!refresh ? inflightRequests.get(`${key}:refresh`) : undefined);
  if (existing) {
    return existing;
  }

  const params = new URLSearchParams({ agent: agent.trim() || "antigravity" });
  if (refresh) {
    params.set("refresh", "1");
  }

  const task = protectedJSON<AntigravityQuotaStatus>(
    `${appPath("/api/agents/antigravity/quota")}?${params.toString()}`,
  ).then((status) => {
    quotaCache.set(key, { status, cachedAtMs: Date.now() });
    return status;
  }).finally(() => {
    inflightRequests.delete(inflightKey);
  });

  inflightRequests.set(inflightKey, task);
  return task;
}

function normalizeModelToken(value?: string): string {
  return String(value || "")
    .trim()
    .toLowerCase()
    .replace(/\s*\((low|medium|high|xhigh|max)\)\s*$/i, "")
    .replace(/[^a-z0-9]+/g, " ")
    .trim();
}

export function matchAntigravityQuotaGroup(
  groups: AntigravityQuotaGroup[],
  modelId?: string,
  modelName?: string,
): AntigravityQuotaGroup | null {
  if (!groups || groups.length === 0) return null;

  const candidates = [modelName, modelId]
    .map(normalizeModelToken)
    .filter(Boolean);

  if (candidates.length > 0) {
    for (const group of groups) {
      const groupModels = (group.models ?? []).map(normalizeModelToken).filter(Boolean);
      for (const candidate of candidates) {
        if (groupModels.some((entry) => entry === candidate || candidate.includes(entry) || entry.includes(candidate))) {
          return group;
        }
      }
    }

    const joined = candidates.join(" ");
    if (/\b(gemini|orchestrator)\b/.test(joined)) {
      const gemini = groups.find((group) => group.id === "gemini" || /gemini/i.test(group.name));
      if (gemini) return gemini;
    }
    if (/\b(claude|opus|sonnet|haiku|gpt|o1|o3|o4)\b/.test(joined)) {
      const thirdParty = groups.find((group) => group.id === "claude_gpt" || /claude|gpt/i.test(group.name));
      if (thirdParty) return thirdParty;
    }
  }

  return groups[0] ?? null;
}
