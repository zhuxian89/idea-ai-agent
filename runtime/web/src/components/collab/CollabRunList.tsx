import React, { useState } from "react";
import type { AgentStatus } from "../../services/agents";
import type { CollabRun } from "../../services/collab";
import { formatCollabMemberBadge } from "./collabModelDisplay";

export type RunFilter = "all" | "wait" | "running";

export interface RunProject {
  id: string;
  name: string;
  path?: string;
}

/** 其他项目的列表读取状态：读取中、已读到、失败（带原因，不当成「没有记录」）。 */
export type OtherProjectRuns =
  | { state: "loading" }
  | { state: "error"; message: string }
  | { state: "ready"; items: CollabRun[] };

const FOLD_LIMIT = 6;

interface TaskRow {
  run: CollabRun;
  requirement?: CollabRun;
}

export function collabTaskRows(runs: CollabRun[]): TaskRow[] {
  const requirements = runs.filter((run) => run.mode === "requirement");
  const byId = new Map(requirements.map((run) => [run.id, run]));
  // Older runs carry the handoff ID on the requirement only.
  const byTarget = new Map(requirements.map((run) => [run.steps[0]?.requirement?.handed_run_id, run]));
  const linked = new Set<string>();
  const rows = runs.map((run) => {
    const sourceId = run.snapshot?.requirement_run_id;
    const requirement = (sourceId && byId.get(sourceId)) || byTarget.get(run.id);
    if (requirement) linked.add(requirement.id);
    return { run, requirement };
  });
  return rows.filter(({ run }) => !linked.has(run.id));
}

/** 一条记录的类型：开大会 / 快速模式 / 开大会已转入快速实现。 */
export function runKind(run: CollabRun): { key: "quick" | "group" | "both" | "requirement"; label: string } {
  if (run.mode === "requirement") return { key: "requirement", label: "需求理解" };
  if (run.mode === "group") return run.quick_run_id ? { key: "both", label: "大会 → 快速" } : { key: "group", label: "大会" };
  return { key: "quick", label: "快速" };
}

/** 状态说明：类型已由标签表示，这里只写进度。 */
export function runStatusLabel(run: CollabRun): string {
  if (run.mode === "requirement") {
    const state = run.steps[0]?.requirement;
    if (state?.handed_run_id) return state.handed_mode === "quick" ? "已交给快速模式" : "已交给开大会";
    return run.status === "running" ? "模型回复中" : state?.version ? "需求文档待确认" : "需求对话中";
  }
  if (run.mode === "group") {
    if (run.quick_run_id) {
      switch (run.quick_run_status) {
        case "completed": return "实现已完成";
        case "failed": return "实现出错";
        case "waiting_user": return "实现中 · 等你继续";
        default: return "实现中";
      }
    }
    if (run.current_step === "ready") return "正式计划待确认";
    return run.status === "running" ? `第 ${run.round || 1} 轮讨论中` : "等待作者";
  }
  if (run.status === "waiting_user") return run.current_step === "decisions" ? "分歧待你拍板" : "等你继续";
  if (run.status === "running") {
    const current = run.steps?.find((step) => step.key === run.current_step);
    return current ? `正在：${current.title}` : "执行中";
  }
  if (run.status === "completed") {
    if (run.test_status === "passed") return "已完成 · 测试通过";
    if (run.test_status === "failed") return "已完成 · 测试失败";
    return "已完成 · 一写一审";
  }
  if (run.status === "failed") return "执行出错";
  return "待开始";
}

export function runMatchesFilter(run: CollabRun, filter: RunFilter): boolean {
  const status = run.quick_run_status || run.status;
  if (filter === "wait") return status === "waiting_user";
  if (filter === "running") return status === "running";
  return true;
}

interface Props {
  projects: RunProject[];
  currentRootId: string | null;
  currentRows: TaskRow[];
  others: Record<string, OtherProjectRuns>;
  filter: RunFilter;
  activeRunId: string | null;
  agents: AgentStatus[];
  onOpen: (rootId: string, runId: string) => void;
  onDelete: (event: React.MouseEvent, rootId: string, runId: string) => void;
  onRetry: () => void;
}

function formatCompactRunTime(raw?: string): string {
  if (!raw) return "";
  const ts = Date.parse(raw);
  if (!Number.isFinite(ts)) return "";
  const diffSec = Math.max(0, Math.floor((Date.now() - ts) / 1000));
  if (diffSec < 60) return "刚刚";
  const mins = Math.floor(diffSec / 60);
  if (mins < 60) return `${mins}m`;
  const hours = Math.floor(mins / 60);
  if (hours < 24) return `${hours}h`;
  const days = Math.floor(hours / 24);
  if (days < 30) return `${days}d`;
  const d = new Date(ts);
  return `${d.getMonth() + 1}/${d.getDate()}`;
}

function RunKindIcon({ kind }: { kind: { key: "quick" | "group" | "both" | "requirement"; label: string } }) {
  return (
    <span
      className="collab-run-kind"
      data-kind={kind.key}
      role="img"
      aria-label={kind.label}
      title={kind.label}
    >
      {kind.key === "requirement" ? <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true"><path d="M5 3h10l4 4v14H5z M8 11h8 M8 15h6" /></svg> : kind.key === "quick" ? (
        <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2" />
        </svg>
      ) : (
        <>
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
            <circle cx="9" cy="8" r="3" />
            <path d="M3.5 18.5c.8-2.7 2.9-4.2 5.5-4.2s4.7 1.5 5.5 4.2" />
            <circle cx="17" cy="9" r="2.5" />
            <path d="M15.5 14.8c2.1.2 3.8 1.4 4.6 3.7" />
          </svg>
          {kind.key === "both" ? (
            <span className="collab-run-kind-sub" aria-hidden="true">
              <svg width="8" height="8" viewBox="0 0 24 24" fill="currentColor">
                <polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2" />
              </svg>
            </span>
          ) : null}
        </>
      )}
    </span>
  );
}

function RunRow({ run, title, rootId, active, agents, onOpen, onDelete }: {
  run: CollabRun;
  title: string;
  rootId: string;
  active: boolean;
  agents: AgentStatus[];
  onOpen: Props["onOpen"];
  onDelete: Props["onDelete"];
}) {
  const kind = runKind(run);
  const effectiveStatus = run.quick_run_status || run.status;
  const showDot = effectiveStatus === "running" || effectiveStatus === "waiting_user" || effectiveStatus === "failed";
  const statusText = runStatusLabel(run);
  const members = (run.snapshot?.members || [])
    .map((member) => formatCollabMemberBadge(member, agents, { resolveDefaultFromAgent: false }))
    .join(" → ");
  const timeText = formatCompactRunTime(run.updated_at || run.created_at);
  const rowTooltip = [title, `${kind.label} · ${statusText}`, members].filter(Boolean).join("\n");
  return (
    <div
      className={`collab-run-item ${active ? "active" : ""}`}
      data-kind={kind.key}
      title={rowTooltip}
      onClick={() => onOpen(rootId, run.id)}
      onKeyDown={(event) => {
        if (event.target === event.currentTarget && (event.key === "Enter" || event.key === " ")) {
          event.preventDefault();
          onOpen(rootId, run.id);
        }
      }}
      role="button"
      tabIndex={0}
    >
      <RunKindIcon kind={kind} />
      <span className="collab-run-title">{title}</span>
      {showDot ? (
        <span className={`collab-run-dot ${effectiveStatus}`} title={statusText} aria-hidden="true" />
      ) : null}
      {timeText ? <span className="collab-run-time">{timeText}</span> : null}
      {effectiveStatus !== "running" ? (
        <button
          type="button"
          className="collab-icon-btn collab-run-delete"
          title="删除记录"
          aria-label="删除记录"
          onClick={(event) => onDelete(event, rootId, run.id)}
        >
          ×
        </button>
      ) : null}
    </div>
  );
}

function ProjectGroup({ project, current, runs, totalRuns, filter, activeRunId, agents, onOpen, onDelete }: {
  project: RunProject;
  current: boolean;
  runs: TaskRow[];
  totalRuns: number;
  filter: RunFilter;
  activeRunId: string | null;
  agents: AgentStatus[];
  onOpen: Props["onOpen"];
  onDelete: Props["onDelete"];
}) {
  const [collapsed, setCollapsed] = useState(false);
  const [expanded, setExpanded] = useState(false);
  const activeIndex = runs.findIndex(({ run, requirement }) => run.id === activeRunId || requirement?.id === activeRunId);
  const showAll = expanded || activeIndex >= FOLD_LIMIT;
  const visible = showAll ? runs : runs.slice(0, FOLD_LIMIT);
  const waiting = runs.filter(({ run }) => (run.quick_run_status || run.status) === "waiting_user").length;
  return (
    <section className="collab-run-group" data-current={current ? "1" : undefined} aria-label={project.name}>
      <button
        type="button"
        className="collab-run-group-head"
        aria-expanded={!collapsed}
        title={project.path || project.name}
        onClick={() => setCollapsed((value) => !value)}
      >
        <svg className="collab-run-group-chevron" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
          <path d="m6 9 6 6 6-6" />
        </svg>
        <span className="collab-run-group-name">{project.name}</span>
        {current ? <span className="collab-run-group-current">当前</span> : null}
        {waiting > 0 ? <span className="collab-run-group-wait" title={`${waiting} 条等你处理`}>{waiting}</span> : null}
        <span className="collab-run-group-count">{runs.length}</span>
      </button>
      {collapsed ? null : (
        <div className="collab-run-group-body">
          {runs.length === 0 ? (
            <div className="collab-run-empty" role="status">
              {totalRuns > 0 && filter !== "all"
                ? `「${project.name}」没有符合筛选的记录`
                : `「${project.name}」暂无协作记录`}
            </div>
          ) : (
            <>
              {visible.map(({ run, requirement }) => (
                <RunRow key={requirement?.id || run.id} run={run} title={requirement?.title || run.title} rootId={project.id} active={activeRunId === run.id || activeRunId === requirement?.id} agents={agents} onOpen={onOpen} onDelete={onDelete} />
              ))}
              {runs.length > visible.length ? (
                <button type="button" className="collab-run-more" onClick={() => setExpanded(true)}>
                  还有 {runs.length - visible.length} 条
                </button>
              ) : null}
            </>
          )}
        </div>
      )}
    </section>
  );
}

/** 多 Agent 侧栏的记录列表：所有项目按项目分组，当前项目在最上，每条带类型标签。 */
export function CollabRunList({ projects, currentRootId, currentRows, others, filter, activeRunId, agents, onOpen, onDelete, onRetry }: Props) {
  const currentProject = projects.find((item) => item.id === currentRootId) || (currentRootId ? { id: currentRootId, name: "当前项目" } : null);
  const groups: Array<{ project: RunProject; current: boolean; all: TaskRow[] }> = [];
  if (currentProject) groups.push({ project: currentProject, current: true, all: currentRows });
  let loading = 0;
  let failed = 0;
  for (const project of projects) {
    if (project.id === currentRootId) continue;
    const entry = others[project.id];
    if (!entry || entry.state === "loading") { loading += 1; continue; }
    if (entry.state === "error") { failed += 1; continue; }
    // 其他项目没有记录就不占位，避免一长串空分组。
    if (entry.items.length > 0) groups.push({ project, current: false, all: collabTaskRows(entry.items) });
  }
  const everyoneEmpty = groups.every((group) => group.all.length === 0) && loading === 0 && failed === 0;
  return (
    <div className="collab-run-list">
      {everyoneEmpty && !currentProject ? <div className="collab-run-empty" role="status">暂无协作记录</div> : null}
      {groups.map((group) => (
        <ProjectGroup
          key={group.project.id}
          project={group.project}
          current={group.current}
          runs={group.all.filter(({ run }) => runMatchesFilter(run, filter))}
          totalRuns={group.all.length}
          filter={filter}
          activeRunId={group.current ? activeRunId : null}
          agents={agents}
          onOpen={onOpen}
          onDelete={onDelete}
        />
      ))}
      {loading > 0 ? <div className="collab-run-note" role="status">正在读取其他项目的记录…</div> : null}
      {failed > 0 ? (
        <div className="collab-run-note collab-run-note--error" role="alert">
          {failed} 个项目的记录读取失败
          <button type="button" className="collab-ghost-btn" onClick={onRetry}>重试</button>
        </div>
      ) : null}
    </div>
  );
}
