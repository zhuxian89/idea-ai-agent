import { useEffect, useState } from "react";

export function TurnElapsed({ since, prefix = "" }: { since: string; prefix?: string }) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  const start = Date.parse(/(?:Z|[+-]\d\d:?\d\d)$/.test(since) ? since : `${since}Z`);
  if (!Number.isFinite(start)) return null;
  const seconds = Math.max(0, Math.floor((now - start) / 1000));
  return <>{prefix}{Math.floor(seconds / 60)}:{String(seconds % 60).padStart(2, "0")}</>;
}
