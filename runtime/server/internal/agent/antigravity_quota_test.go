package agent

import (
	"context"
	"errors"
	"sync"
	"sync/atomic"
	"testing"
	"time"
)

const sampleAntigravityUsageJSON = `{
  "conversation_id": "",
  "status": "SUCCESS",
  "num_turns": 0,
  "command": {
    "name": "usage",
    "data": {
      "description": "Within each group, models share a weekly limit and a 5-hour limit.",
      "groups": [
        {
          "name": "Gemini Models",
          "description": "Models within this group: Gemini 4 Neon, Gemini 4 Carbon, Gemini 3.8 Flash",
          "buckets": [
            {
              "id": "gemini-weekly",
              "name": "Weekly Limit Remaining",
              "window": "weekly",
              "remaining_fraction": 0.752774,
              "reset_time": "2026-12-03T07:15:20Z"
            },
            {
              "id": "gemini-5h",
              "name": "Five Hour Limit Remaining",
              "window": "5h",
              "remaining_fraction": 0.948028,
              "reset_time": "2026-11-28T14:15:20Z"
            }
          ]
        },
        {
          "name": "Claude and GPT models",
          "description": "Models within this group: Claude Opus 5.5, Claude Sonnet 5.5, GPT-OSS 120B",
          "buckets": [
            {
              "id": "3p-weekly",
              "name": "Weekly Limit Remaining",
              "window": "weekly",
              "remaining_fraction": 1,
              "reset_time": "1970-01-01T00:00:00Z"
            },
            {
              "id": "3p-5h",
              "name": "Five Hour Limit Remaining",
              "window": "5h",
              "remaining_fraction": 1,
              "reset_time": "1970-01-01T00:00:00Z"
            }
          ]
        }
      ]
    }
  }
}`

func TestParseAntigravityUsageJSON(t *testing.T) {
	now := time.Date(2026, 11, 28, 12, 46, 0, 0, time.UTC)
	noisy := []byte("some startup log line\n" + sampleAntigravityUsageJSON + "\n")

	status, err := parseAntigravityUsageJSON(noisy, "antigravity", now)
	if err != nil {
		t.Fatalf("parseAntigravityUsageJSON failed: %v", err)
	}
	if status.Agent != "antigravity" {
		t.Fatalf("expected agent antigravity, got %q", status.Agent)
	}
	if status.FetchedAt != now.Unix() {
		t.Fatalf("expected fetched_at %d, got %d", now.Unix(), status.FetchedAt)
	}
	if len(status.Groups) != 2 {
		t.Fatalf("expected 2 groups, got %d", len(status.Groups))
	}

	gemini := status.Groups[0]
	if gemini.ID != "gemini" || gemini.ShortName != "Gemini" {
		t.Fatalf("unexpected gemini group metadata: %+v", gemini)
	}
	if len(gemini.Models) != 3 || gemini.Models[0] != "Gemini 4 Neon" || gemini.Models[2] != "Gemini 3.8 Flash" {
		t.Fatalf("unexpected gemini models: %#v", gemini.Models)
	}
	if gemini.FiveHour == nil || gemini.FiveHour.RemainingPercent != 95 || gemini.FiveHour.ResetAtUnix == 0 {
		t.Fatalf("unexpected gemini 5h bucket: %+v", gemini.FiveHour)
	}
	if gemini.Weekly == nil || gemini.Weekly.RemainingPercent != 75 || gemini.Weekly.ResetAtUnix == 0 {
		t.Fatalf("unexpected gemini weekly bucket: %+v", gemini.Weekly)
	}

	claude := status.Groups[1]
	if claude.ID != "claude_gpt" || claude.ShortName != "Claude & GPT" {
		t.Fatalf("unexpected claude group metadata: %+v", claude)
	}
	if claude.FiveHour == nil || claude.FiveHour.RemainingPercent != 100 || claude.FiveHour.ResetAtUnix != 0 || claude.FiveHour.ResetTime != "" {
		t.Fatalf("expected epoch reset time omitted for full bucket, got: %+v", claude.FiveHour)
	}
	if claude.Weekly == nil || claude.Weekly.RemainingPercent != 100 || claude.Weekly.ResetAtUnix != 0 {
		t.Fatalf("unexpected claude weekly bucket: %+v", claude.Weekly)
	}
}

func TestPoolAntigravityQuotaCacheSingleflightAndInvalidation(t *testing.T) {
	pool := NewPool(Config{
		Agents: []Definition{
			{Name: "antigravity", Command: "agy", Protocol: ProtocolACP},
		},
	})
	defer pool.CloseAll()

	var calls atomic.Int32
	currentTime := time.Date(2026, 11, 28, 12, 0, 0, 0, time.UTC)
	var timeMu sync.Mutex
	gate := make(chan struct{})

	pool.agyQuota.now = func() time.Time {
		timeMu.Lock()
		defer timeMu.Unlock()
		return currentTime
	}
	pool.agyQuota.run = func(_ context.Context, command string, _ map[string]string) ([]byte, error) {
		if command != "agy" {
			return nil, errors.New("unexpected command: " + command)
		}
		if calls.Add(1) == 1 {
			<-gate
		}
		return []byte(sampleAntigravityUsageJSON), nil
	}

	// Concurrent callers share one in-flight command.
	var wg sync.WaitGroup
	errs := make([]error, 2)
	for i := 0; i < 2; i++ {
		wg.Add(1)
		go func(idx int) {
			defer wg.Done()
			_, errs[idx] = pool.AntigravityQuota(context.Background(), "antigravity", false)
		}(i)
	}
	time.Sleep(25 * time.Millisecond)
	close(gate)
	wg.Wait()

	for i, err := range errs {
		if err != nil {
			t.Fatalf("caller %d failed: %v", i, err)
		}
	}
	if got := calls.Load(); got != 1 {
		t.Fatalf("expected 1 command invocation for concurrent callers, got %d", got)
	}

	// Subsequent call within TTL hits cache.
	if _, err := pool.AntigravityQuota(context.Background(), "antigravity", false); err != nil {
		t.Fatalf("cached call failed: %v", err)
	}
	if got := calls.Load(); got != 1 {
		t.Fatalf("expected cache hit, got %d calls", got)
	}

	// Force refresh bypasses cache.
	if _, err := pool.AntigravityQuota(context.Background(), "antigravity", true); err != nil {
		t.Fatalf("force refresh failed: %v", err)
	}
	if got := calls.Load(); got != 2 {
		t.Fatalf("expected 2 calls after force refresh, got %d", got)
	}

	// Changing agent env invalidates cache.
	if err := pool.SetAgentEnv("antigravity", map[string]string{"FOO": "bar"}); err != nil {
		t.Fatalf("SetAgentEnv failed: %v", err)
	}
	if _, err := pool.AntigravityQuota(context.Background(), "antigravity", false); err != nil {
		t.Fatalf("post-env call failed: %v", err)
	}
	if got := calls.Load(); got != 3 {
		t.Fatalf("expected cache invalidation on SetAgentEnv, got %d calls", got)
	}

	// Advancing past TTL triggers refresh.
	timeMu.Lock()
	currentTime = currentTime.Add(antigravityQuotaCacheTTL + time.Second)
	timeMu.Unlock()
	if _, err := pool.AntigravityQuota(context.Background(), "antigravity", false); err != nil {
		t.Fatalf("post-ttl call failed: %v", err)
	}
	if got := calls.Load(); got != 4 {
		t.Fatalf("expected 4 calls after TTL expiry, got %d", got)
	}
}
