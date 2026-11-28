package api

import (
	"encoding/json"
	"net/http"
	"net/http/httptest"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"testing"

	"mindfs/server/internal/agent"
)

func TestHandleAntigravityQuotaGet(t *testing.T) {
	if runtime.GOOS == "windows" {
		t.Skip("shell fake binary test runs on Unix")
	}

	dir := t.TempDir()
	counterFile := filepath.Join(dir, "count.txt")
	fakeBin := filepath.Join(dir, "fake-agy.sh")
	script := `#!/bin/sh
n=0
if [ -f "$COUNTER_FILE" ]; then
  n=$(cat "$COUNTER_FILE")
fi
n=$((n + 1))
printf '%s' "$n" > "$COUNTER_FILE"
if [ "$1" = "-p" ] && [ "$2" = "/usage" ] && [ "$3" = "--output-format" ] && [ "$4" = "json" ]; then
  pct="0.95"
  if [ "$n" -gt 1 ]; then
    pct="0.88"
  fi
  printf '{"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models","description":"Models within this group: Gemini 4 Neon","buckets":[{"id":"gemini-5h","name":"Five Hour Limit Remaining","window":"5h","remaining_fraction":%s,"reset_time":"2026-11-28T14:15:20Z"},{"id":"gemini-weekly","name":"Weekly Limit Remaining","window":"weekly","remaining_fraction":0.75,"reset_time":"2026-12-03T07:15:20Z"}]}]}}}' "$pct"
  exit 0
fi
echo "unexpected args: $@" >&2
exit 2
`
	if err := os.WriteFile(fakeBin, []byte(script), 0700); err != nil {
		t.Fatalf("write fake agy script: %v", err)
	}

	pool := agent.NewPool(agent.Config{
		Agents: []agent.Definition{
			{
				Name:     "antigravity",
				Command:  fakeBin,
				Protocol: agent.ProtocolACP,
				Env: map[string]string{
					"COUNTER_FILE": counterFile,
				},
			},
		},
	})
	defer pool.CloseAll()

	handler := &HTTPHandler{AppContext: &AppContext{Agents: pool}}
	router := handler.Routes()

	doGet := func(rawURL string) *httptest.ResponseRecorder {
		req := httptest.NewRequest(http.MethodGet, rawURL, nil)
		rec := httptest.NewRecorder()
		router.ServeHTTP(rec, req)
		return rec
	}

	first := doGet("/api/agents/antigravity/quota")
	if first.Code != http.StatusOK {
		t.Fatalf("expected 200, got %d: %s", first.Code, first.Body.String())
	}
	var status agent.AntigravityQuotaStatus
	if err := json.Unmarshal(first.Body.Bytes(), &status); err != nil {
		t.Fatalf("decode response: %v", err)
	}
	if len(status.Groups) != 1 || status.Groups[0].FiveHour == nil || status.Groups[0].FiveHour.RemainingPercent != 95 {
		t.Fatalf("unexpected first quota payload: %+v", status)
	}

	// Second request without refresh=1 hits cache.
	second := doGet("/api/agents/antigravity/quota?agent=antigravity")
	if second.Code != http.StatusOK {
		t.Fatalf("expected 200 on cached call, got %d", second.Code)
	}
	var cached agent.AntigravityQuotaStatus
	if err := json.Unmarshal(second.Body.Bytes(), &cached); err != nil {
		t.Fatalf("decode cached response: %v", err)
	}
	if cached.Groups[0].FiveHour.RemainingPercent != 95 {
		t.Fatalf("expected cached percent 95, got %d", cached.Groups[0].FiveHour.RemainingPercent)
	}

	// refresh=1 forces re-execution and sees updated quota.
	refreshed := doGet("/api/agents/antigravity/quota?agent=antigravity&refresh=1")
	if refreshed.Code != http.StatusOK {
		t.Fatalf("expected 200 on refresh, got %d: %s", refreshed.Code, refreshed.Body.String())
	}
	var updated agent.AntigravityQuotaStatus
	if err := json.Unmarshal(refreshed.Body.Bytes(), &updated); err != nil {
		t.Fatalf("decode refreshed response: %v", err)
	}
	if updated.Groups[0].FiveHour.RemainingPercent != 88 {
		t.Fatalf("expected refreshed percent 88, got %d", updated.Groups[0].FiveHour.RemainingPercent)
	}

	// Unknown agent returns 502.
	missing := doGet("/api/agents/antigravity/quota?agent=missing-agent")
	if missing.Code != http.StatusBadGateway || !strings.Contains(missing.Body.String(), "agent not configured") {
		t.Fatalf("expected 502 for unconfigured agent, got %d: %s", missing.Code, missing.Body.String())
	}
}
