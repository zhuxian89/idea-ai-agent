package collab

import (
	"strings"
	"testing"
	"time"

	agenttypes "mindfs/server/internal/agent/types"
)

func TestSummarizeToolCall(t *testing.T) {
	actions := []agenttypes.ActivityAction{{Path: "/src/secondary.go", Query: "roundSessionKey"}}
	facts := &agenttypes.ActivityFactsV1{Actions: &actions}
	for _, tc := range []struct {
		name       string
		tool       agenttypes.ToolCall
		op, object string
	}{
		{"ACP title", agenttypes.ToolCall{Kind: "read", Title: "File ../../../Users/a/project/main.go"}, "read", "main.go"},
		{"Windows directory", agenttypes.ToolCall{Kind: "list", Title: `C:\project\web\`}, "list", "web"},
		{"location wins", agenttypes.ToolCall{Kind: "edit", Activity: facts, Locations: []agenttypes.ToolCallLocation{{Path: "/src/first.go"}}}, "file_change", "first.go"},
		{"native path", agenttypes.ToolCall{Kind: "read", Activity: facts}, "read", "secondary.go"},
		{"search query", agenttypes.ToolCall{Kind: "execute", Activity: &agenttypes.ActivityFactsV1{Actions: &actions, Operation: "search"}}, "search", "roundSessionKey"},
		{"zsh", agenttypes.ToolCall{Kind: "execute", Title: "/bin/zsh -lc 'ls -la a && git status -sb'"}, "execute", "ls -la a"},
		{"absolute executable", agenttypes.ToolCall{Kind: "execute", Title: "/bin/zsh -lc '/Applications/UTM.app/Contents/MacOS/utmctl list'"}, "execute", "utmctl list"},
		{"quoted executable", agenttypes.ToolCall{Kind: "execute", Title: `"/Applications/Test Tools/bin/check" --help`}, "execute", "check --help"},
		{"Windows executable", agenttypes.ToolCall{Kind: "execute", Title: `"C:\Program Files\Tools\check.exe" status`}, "execute", "check.exe status"},
		{"escaped space in executable", agenttypes.ToolCall{Kind: "execute", Title: `/Applications/test\ tool --help`}, "execute", "test tool --help"},
		{"relative executable", agenttypes.ToolCall{Kind: "execute", Title: "cd project && ./tools/check status"}, "execute", "check status"},
		{"directory prefixes", agenttypes.ToolCall{Kind: "execute", Title: "cd 'my dir'; cd runtime/web && npx tsc --noEmit && node --test x"}, "execute", "npx tsc --noEmit"},
		{"unicode cap", agenttypes.ToolCall{Kind: "execute", Title: strings.Repeat("测", 30)}, "execute", strings.Repeat("测", 26) + "…"},
		{"external", agenttypes.ToolCall{Kind: "other", Activity: &agenttypes.ActivityFactsV1{Operation: "mcp"}}, "mcp", ""},
	} {
		t.Run(tc.name, func(t *testing.T) {
			tc.tool.Status = "running"
			got := summarizeToolCall(tc.tool)
			if got.op != tc.op || got.object != tc.object {
				t.Fatalf("got %+v", got)
			}
		})
	}
	for _, word := range []string{"Authorization", "Token", "key=", "password", "passwd", "api_key", "Bearer", "secret"} {
		if got := commandObject("echo " + strings.Repeat("x", 28) + word); got != "" {
			t.Errorf("%s: sensitive command was displayed", word)
		}
	}
	for _, query := range []string{"Authorization header", "api_key", "my password"} {
		if got := summarizeToolCall(agenttypes.ToolCall{Kind: "search", Title: query, Status: "running"}); got.op != "search" || got.object != "" {
			t.Errorf("%s: sensitive search was displayed: %+v", query, got)
		}
	}
	for _, kind := range []agenttypes.ToolKind{"ask_user", "todo", "think", "switch_mode", "other"} {
		if got := summarizeToolCall(agenttypes.ToolCall{Kind: kind, Status: "running"}); got.op != "" {
			t.Errorf("%s: %+v", kind, got)
		}
	}
}

func TestCardActivityGate(t *testing.T) {
	const interval = 30 * time.Millisecond
	events := make(chan activityHint, 10)
	observe, finish := newActivityGate(interval, func(h activityHint) { events <- h })
	want := func(state, object string) {
		t.Helper()
		select {
		case h := <-events:
			if h.state != state || h.object != object {
				t.Fatalf("got %+v; want %s %q", h, state, object)
			}
		case <-time.After(time.Second):
			t.Fatalf("timed out waiting for %s %q", state, object)
		}
	}
	read := agenttypes.ToolCall{CallID: "a", Kind: "read", Title: "a.go", Status: "running"}
	observe(read)
	want("running", "a.go")
	observe(read)
	observe(agenttypes.ToolCall{CallID: "a", Status: "complete"})
	observe(agenttypes.ToolCall{CallID: "b", Kind: "execute", Title: "go test", Status: "running"})
	want("running", "go test")
	observe(agenttypes.ToolCall{CallID: "b", Status: "failed"})
	want("recent", "go test")
	observe(agenttypes.ToolCall{CallID: "b", Status: "complete"})
	select {
	case h := <-events:
		t.Fatalf("duplicate %+v", h)
	case <-time.After(2 * interval):
	}
	observe(read)
	want("running", "a.go")
	observe(agenttypes.ToolCall{CallID: "a", Status: "complete"})
	finish()
	want("clear", "")
	if len(events) != 0 {
		t.Fatal("pending hint survived clear")
	}
}

func TestCardActivitySlowSinkDoesNotBlockToolCallback(t *testing.T) {
	entered, release := make(chan struct{}), make(chan struct{})
	observe, finish := newActivityGate(time.Second, func(h activityHint) {
		if h.state == "running" {
			close(entered)
			<-release
		}
	})
	observe(agenttypes.ToolCall{CallID: "a", Kind: "read", Status: "running"})
	<-entered
	returned := make(chan struct{})
	go func() { observe(agenttypes.ToolCall{CallID: "a", Status: "complete"}); close(returned) }()
	select {
	case <-returned:
	case <-time.After(time.Second):
		t.Error("callback blocked on socket delivery")
	}
	close(release)
	finish()
}

func TestCardActivityFinishDoesNotWaitForStuckClear(t *testing.T) {
	release := make(chan struct{})
	observe, finish := newActivityGate(time.Millisecond, func(h activityHint) {
		if h.state == "clear" {
			<-release
		}
	})
	observe(agenttypes.ToolCall{CallID: "a", Kind: "read", Status: "running"})
	time.Sleep(50 * time.Millisecond)
	finished := make(chan struct{})
	go func() { finish(); close(finished) }()
	select {
	case <-finished:
	case <-time.After(2 * time.Second):
		t.Error("finish waited for a stuck clear delivery")
	}
	close(release)
}
