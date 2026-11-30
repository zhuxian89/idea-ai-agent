import { useContext, useSyncExternalStore } from "react";
import type { CollabActivityEvent } from "../../services/collab";
import { toolReaction } from "../../services/activityReaction";
import { ActivityEmoji } from "../ActivityEmoji";
import { activityLabel, activityVerb, CollabActivityContext } from "./collabActivityDisplay";
import { TurnElapsed } from "./TurnElapsed";

interface Props {
  runId: string;
  scope: CollabActivityEvent["scope"];
  cardKey: string;
  startedAt?: string;
}

export function CollabActivityLine({ runId, scope, cardKey, startedAt }: Props) {
  const activities = useContext(CollabActivityContext);
  const event = useSyncExternalStore(activities.subscribe, () => activities.get(runId, scope, cardKey));
  if (!event) return null;
  return <div className="collab-activity" data-scope={scope} data-state={event.state} title={activityLabel(event)}>
    <ActivityEmoji emoji={toolReaction(event.op).emoji} />
    <span className="collab-activity-label">{event.state === "recent" && "最近："}{activityVerb(event.op)}{event.object && <> <strong>{event.object}</strong></>}</span>
    {startedAt && <span className="collab-activity-elapsed"><TurnElapsed since={startedAt} /></span>}
  </div>;
}
