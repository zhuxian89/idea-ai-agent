package collab

import (
	"regexp"
	"strings"
	"sync"
	"time"

	agenttypes "mindfs/server/internal/agent/types"
)

type activitySink interface {
	CollabActivity(rootID, runID, scope, key, state, op, object string)
}

var shellCommand = regexp.MustCompile(`(?s)^(?:/bin/)?(?:sh|bash|zsh) -l?c (.+)$`)
var leadingCD = regexp.MustCompile(`^cd\s+(?:"[^"]*"|'[^']*'|[^\s;&|]+)\s*(?:&&|;)\s*`)
var commandSeparator = regexp.MustCompile(`&&|[;|\r\n]`)
var commandProgram = regexp.MustCompile(`^(?:"[^"]+"|'[^']+'|(?:\\[ \t]|[^\s"'])+)`)
var sensitiveCommand = regexp.MustCompile(`(?i)token|secret|passw(?:or)?d|authorization|api[_-]?key|bearer|key=`)

func shortObject(s string) string {
	s = strings.TrimSpace(s)
	count := 0
	for i := range s {
		if count == 26 {
			return s[:i] + "…"
		}
		count++
	}
	return s
}

func commandObject(command string) string {
	if sensitiveCommand.MatchString(command) {
		return ""
	}
	command = strings.TrimSpace(command)
	if match := shellCommand.FindStringSubmatch(command); match != nil {
		command = match[1]
		if len(command) < 2 || (command[0] != '\'' && command[0] != '"') || command[len(command)-1] != command[0] {
			return ""
		}
		command = strings.TrimSpace(command[1 : len(command)-1])
	}
	for {
		prefix := leadingCD.FindStringIndex(command)
		if prefix == nil {
			break
		}
		command = command[prefix[1]:]
	}
	if end := commandSeparator.FindStringIndex(command); end != nil {
		command = command[:end[0]]
	}
	command = strings.TrimSpace(command)
	word := commandProgram.FindString(command)
	program := strings.Trim(word, `"'`)
	if strings.Contains(program, "/") {
		program = strings.ReplaceAll(program, `\ `, " ")
	}
	if i := strings.LastIndexAny(program, "/\\"); i >= 0 {
		command = program[i+1:] + command[len(word):]
	}
	return shortObject(command)
}

type activityHint struct{ state, op, object string }

func summarizeToolCall(tool agenttypes.ToolCall) activityHint {
	op := string(tool.Kind)
	if facts := tool.Activity; facts != nil {
		switch facts.Operation {
		case "read", "list", "file_change", "search", "execute", "web_search", "fetch", "mcp", "task":
			op = facts.Operation
		}
	}
	var actions []agenttypes.ActivityAction
	if tool.Activity != nil && tool.Activity.Actions != nil {
		actions = *tool.Activity.Actions
	}
	var object string
	switch op {
	case "edit", "delete", "move":
		op = "file_change"
		fallthrough
	case "read", "list", "file_change":
		var file string
		if len(tool.Locations) > 0 {
			file = tool.Locations[0].Path
		}
		if file == "" {
			for _, action := range actions {
				if action.Path != "" {
					file = action.Path
					break
				}
			}
		}
		if file == "" {
			file = strings.TrimPrefix(tool.Title, "File ")
		}
		file = strings.TrimRight(strings.TrimSpace(file), "/\\")
		object = shortObject(file[strings.LastIndexAny(file, "/\\")+1:])
	case "execute":
		object = commandObject(tool.Title)
	case "search":
		object = tool.Title
		if len(actions) > 0 && actions[0].Query != "" {
			object = actions[0].Query
		}
		if sensitiveCommand.MatchString(object) {
			object = ""
		}
		object = shortObject(object)
	case "web_search", "fetch", "mcp", "task":
	default:
		return activityHint{}
	}
	state := "recent"
	if agenttypes.IsRunningToolStatus(tool.Status) {
		state = "running"
	} else if agenttypes.NativeToolOutcome(tool.Status) == "" {
		return activityHint{}
	}
	return activityHint{state, op, object}
}

func (s *Service) activityHook(rootID, runID, scope, key string) (func(agenttypes.ToolCall), func()) {
	sink, ok := s.runner.(activitySink)
	if !ok {
		return func(agenttypes.ToolCall) {}, func() {}
	}
	return newActivityGate(1500*time.Millisecond, func(h activityHint) {
		sink.CollabActivity(rootID, runID, scope, key, h.state, h.op, h.object)
	})
}

// One worker per turn serializes delivery (including clear) and keeps socket writes
// off the agent's callback. During the interval only the latest hint is retained.
func newActivityGate(interval time.Duration, send func(activityHint)) (func(agenttypes.ToolCall), func()) {
	var mu sync.Mutex
	var latest activityHint
	var callID string
	wake := make(chan struct{}, 1)
	stop, done := make(chan struct{}), make(chan struct{})

	go func() {
		defer close(done)
		var last activityHint
		var next time.Time
		defer func() {
			if last.op != "" {
				send(activityHint{state: "clear"})
			}
		}()
		for {
			select {
			case <-stop:
				return
			case <-wake:
			}
			if delay := time.Until(next); delay > 0 {
				timer := time.NewTimer(delay)
				select {
				case <-stop:
					timer.Stop()
					return
				case <-timer.C:
				}
			}
			select {
			case <-stop:
				return
			default:
			}
			mu.Lock()
			h := latest
			mu.Unlock()
			if h != last {
				send(h)
				last, next = h, time.Now().Add(interval)
			}
		}
	}()
	observe := func(tool agenttypes.ToolCall) {
		h := summarizeToolCall(tool)
		mu.Lock()
		defer mu.Unlock()
		// ACP completion updates may contain only an ID and final status.
		if tool.CallID != "" && tool.CallID == callID && agenttypes.NativeToolOutcome(tool.Status) != "" {
			if h.op == "" || h.op == latest.op && h.object == "" && tool.Title == "" {
				h = latest
				h.state = "recent"
			}
		}
		if h.op == "" || h == latest && callID == tool.CallID {
			return
		}
		callID, latest = tool.CallID, h
		select {
		case wake <- struct{}{}:
		default:
		}
	}
	return observe, func() {
		close(stop)
		// Keep the clear ordered before a retry of the same card, but never let a stuck
		// client socket hold the stage open; the worker still finishes in the background.
		select {
		case <-done:
		case <-time.After(300 * time.Millisecond):
		}
	}
}
