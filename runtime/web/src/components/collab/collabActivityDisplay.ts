import { createContext } from "react";
import type { ActivityOperation } from "../../services/activityFacts";
import type { CollabActivity, CollabActivityEvent } from "../../services/collab";

const verbs: Record<ActivityOperation, string> = {
  read: "读取", list: "查看", search: "搜索", file_change: "修改", execute: "运行",
  web_search: "联网查找", fetch: "联网查找", mcp: "调用外部工具", task: "子任务", other: "处理",
};

export function activityVerb(op: ActivityOperation) {
  return verbs[op];
}

export function activityLabel(event: CollabActivity) {
  const prefix = event.state === "recent" ? "最近：" : "";
  return prefix + [activityVerb(event.op), event.object].filter(Boolean).join(" ");
}

// The workbench receives events once. Only mounted cards whose snapshots change re-render.
export class CollabActivities {
  private events = new Map<string, CollabActivity>();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  get(run: string, scope: CollabActivityEvent["scope"], key: string) {
    return this.events.get(`${run}:${scope}:${key}`);
  }

  update(event: CollabActivityEvent) {
    const key = `${event.run_id}:${event.scope}:${event.key}`;
    if (event.state === "clear") {
      if (!this.events.delete(key)) return;
    } else {
      const old = this.events.get(key);
      if (old?.state === event.state && old.op === event.op && old.object === event.object) return;
      this.events.set(key, event);
    }
    this.listeners.forEach(notify => notify());
  }

  reset() {
    this.events.clear();
    this.listeners.forEach(notify => notify());
  }
}

export const CollabActivityContext = createContext(new CollabActivities());
