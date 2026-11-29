import { useState } from "react";
import { AgentIcon } from "../AgentIcon";
import type { AgentStatus } from "../../services/agents";
import type { CollabMemberSlot } from "../../services/collab";
import { AgentSelector } from "../AgentSelector";
import { normalizeSlotAfterAgentChange, normalizeSlotForSubmission, resolveEffectiveSlotEffort } from "./collabModelDisplay";
import { describeMeetingMember, meetingMemberAlias, meetingPermissionChoices } from "./meetingDisplay";

export function defaultCollabMembers(agents: AgentStatus[], group: boolean): CollabMemberSlot[] {
  const first = agents.find((agent) => agent.available)?.name || agents[0]?.name || "codex";
  const second = agents.find((agent) => agent.available && agent.name !== first)?.name || first;
  return [first, second].map((agent, index) => normalizeSlotForSubmission({
    slot_id: group ? `member-${index + 1}` : index === 0 ? "primary" : "reviewer",
    role: group ? "member" : index === 0 ? "primary" : "reviewer",
    agent,
  }, agents));
}

interface Props {
  agents: AgentStatus[];
  members: CollabMemberSlot[];
  author: string;
  compact?: boolean;
  onMembers: (members: CollabMemberSlot[]) => void;
  onAuthor: (id: string) => void;
  unavailable?: Record<string, string | undefined>;
}

function MeetingMemberFields({ slot, alias, agents, unavailable, update }: {
  slot: CollabMemberSlot;
  alias: string;
  agents: AgentStatus[];
  unavailable?: string;
  update: (slot: CollabMemberSlot) => void;
}) {
  return <>
    <AgentSelector
      agent={slot.agent}
      model={slot.model || ""}
      effort={slot.effort || ""}
      fastService={slot.fast_service || ""}
      agents={agents}
      menuPlacement="bottom"
      viewportMenu
      showLabel
      showChevron
      defaultExpandOptions
      allowDefaultModel
      warnUnavailable={Boolean(unavailable)}
      onAgentChange={(agent, model) => update(normalizeSlotAfterAgentChange(slot, agent, model, agents))}
      onEffortChange={(effort) => update({ ...slot, effort })}
      onFastServiceChange={(fast) => update({ ...slot, fast_service: fast || "" })}
    />
    <label className="meeting-permission">
      权限
      <select aria-label={`${alias}权限`} value={slot.permission_mode || ""}
        onChange={(event) => update({ ...slot, permission_mode: event.target.value })}>
        {meetingPermissionChoices(slot, agents).map(({ id, label }) => <option key={id} value={id}>{label}</option>)}
      </select>
    </label>
  </>;
}

export function MeetingMemberSettings({
  agents, members, author, compact, onMembers, onAuthor, unavailable,
}: Props) {
  const [draft, setDraft] = useState<CollabMemberSlot | null>(null);
  const editIndex = draft ? members.findIndex((member) => member.slot_id === draft.slot_id) : -1;

  function addMember() {
    let next = members.length + 1;
    while (members.some((member) => member.slot_id === `member-${next}`)) next++;
    const slot = { ...defaultCollabMembers(agents, true)[0], slot_id: `member-${next}` };
    if (compact) setDraft(slot);
    else onMembers([...members, slot]);
  }

  function removeMember(id: string) {
    const kept = members.filter((member) => member.slot_id !== id);
    onMembers(kept);
    if (author === id) onAuthor(kept[0].slot_id);
    setDraft(null);
  }

  function updateMember(next: CollabMemberSlot) {
    onMembers(members.map((member) => member.slot_id === next.slot_id ? next : member));
  }

  if (compact) return <section className="meeting-member-picker" aria-label="参会成员">
    <div className="meeting-picker-heading">
      <h3>参会成员</h3>
      <button type="button" className="collab-quiet-link" onClick={addMember}>＋ 添加成员</button>
    </div>
    <div className="meeting-picker-list">
      {members.map((slot, index) => {
        const info = describeMeetingMember(slot, index, agents);
        const lead = slot.slot_id === author;
        const effort = resolveEffectiveSlotEffort(slot, agents);
        return <div key={slot.slot_id} className="meeting-picker-item">
          <div className="meeting-picker-row">
            <button type="button" className="meeting-picker-person" title={info.title}
              aria-label={`设${info.label}为主笔`} aria-pressed={lead} onClick={() => onAuthor(slot.slot_id)}>
              <AgentIcon agentName={slot.agent} aria-hidden="true" />
              <span className="meeting-picker-name">{info.modelLabel}</span>
              {effort && <small>{effort}</small>}
              {lead && <span className="meeting-picker-author">主笔</span>}
            </button>
            <button type="button" className="collab-quiet-link" aria-label={`编辑${info.alias}`} onClick={() => setDraft(slot)}>编辑</button>
          </div>
          {unavailable?.[slot.slot_id] && <div className="meeting-error">{unavailable[slot.slot_id]}</div>}
        </div>;
      })}
    </div>
    <small>轻点成员即可设为主笔</small>
    {draft && <div className="collab-modal-backdrop" onClick={() => setDraft(null)}>
      <div className="collab-modal meeting-member-dialog" role="dialog" aria-modal="true"
        aria-label={editIndex < 0 ? "添加成员" : "编辑成员"} onClick={(event) => event.stopPropagation()}>
        <div className="collab-modal-head">{editIndex < 0 ? "添加成员" : "编辑成员"}</div>
        <div className="collab-modal-body">
          <MeetingMemberFields slot={draft} agents={agents} alias={meetingMemberAlias(editIndex < 0 ? members.length : editIndex)}
            update={setDraft} />
        </div>
        <div className="meeting-member-actions">
          {editIndex >= 0 && members.length > 2 && <button type="button" className="collab-quiet-link" onClick={() => removeMember(draft.slot_id)}>移除成员</button>}
          <button type="button" className="collab-btn-secondary" onClick={() => setDraft(null)}>取消</button>
          <button type="button" className="collab-btn-primary" onClick={() => {
            if (editIndex < 0) onMembers([...members, draft]);
            else updateMember(draft);
            setDraft(null);
          }}>确定</button>
        </div>
      </div>
    </div>}
  </section>;

  return <>
    <div className="collab-slot-row meeting-slot-row">
      {members.map((slot, index) => {
        const alias = meetingMemberAlias(index);
        return <div key={slot.slot_id} className={`collab-slot-card ${unavailable?.[slot.slot_id] ? "invalid" : ""}`}>
          <div className="collab-slot-heading">
            <span>{alias}</span>
            {members.length > 2 && <button type="button" className="collab-quiet-link" aria-label={`移除${alias}`}
              onClick={() => removeMember(slot.slot_id)}>移除</button>}
          </div>
          <MeetingMemberFields slot={slot} alias={alias} agents={agents} unavailable={unavailable?.[slot.slot_id]} update={updateMember} />
          {unavailable?.[slot.slot_id] && <span className="meeting-error">{unavailable[slot.slot_id]}</span>}
        </div>;
      })}
    </div>
    <div className="meeting-settings">
      <button className="collab-btn-secondary" type="button" onClick={addMember}>添加成员</button>
      <label>主笔 <select value={author} onChange={(event) => onAuthor(event.target.value)}>
        {members.map((member, index) => <option key={member.slot_id} value={member.slot_id}>
          {describeMeetingMember(member, index, agents).label}
        </option>)}
      </select></label>
    </div>
  </>;
}
