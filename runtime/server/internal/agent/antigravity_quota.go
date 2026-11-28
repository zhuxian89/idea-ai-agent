package agent

import (
	"bytes"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"os"
	"os/exec"
	"strings"
	"sync"
	"time"
)

const (
	antigravityQuotaCacheTTL = 5 * time.Minute
	antigravityQuotaTimeout  = 20 * time.Second
)

type AntigravityQuotaBucket struct {
	ID                string  `json:"id"`
	Name              string  `json:"name"`
	Window            string  `json:"window"`
	RemainingFraction float64 `json:"remaining_fraction"`
	RemainingPercent  int     `json:"remaining_percent"`
	ResetTime         string  `json:"reset_time,omitempty"`
	ResetAtUnix       int64   `json:"reset_at_unix,omitempty"`
}

type AntigravityQuotaGroup struct {
	ID          string                   `json:"id"`
	Name        string                   `json:"name"`
	ShortName   string                   `json:"short_name"`
	Description string                   `json:"description,omitempty"`
	Models      []string                 `json:"models,omitempty"`
	FiveHour    *AntigravityQuotaBucket  `json:"five_hour,omitempty"`
	Weekly      *AntigravityQuotaBucket  `json:"weekly,omitempty"`
	Buckets     []AntigravityQuotaBucket `json:"buckets,omitempty"`
}

type AntigravityQuotaStatus struct {
	Agent       string                  `json:"agent"`
	FetchedAt   int64                   `json:"fetched_at"`
	Description string                  `json:"description,omitempty"`
	Groups      []AntigravityQuotaGroup `json:"groups"`
}

type antigravityQuotaCacheEntry struct {
	status    AntigravityQuotaStatus
	fetchedAt time.Time
}

type antigravityQuotaInflight struct {
	done   chan struct{}
	status AntigravityQuotaStatus
	err    error
}

type antigravityQuotaStore struct {
	mu       sync.Mutex
	entries  map[string]antigravityQuotaCacheEntry
	inflight map[string]*antigravityQuotaInflight
	now      func() time.Time
	ttl      time.Duration
	run      func(ctx context.Context, command string, env map[string]string) ([]byte, error)
}

func newAntigravityQuotaStore() *antigravityQuotaStore {
	return &antigravityQuotaStore{
		entries:  make(map[string]antigravityQuotaCacheEntry),
		inflight: make(map[string]*antigravityQuotaInflight),
		now:      time.Now,
		ttl:      antigravityQuotaCacheTTL,
		run:      runAntigravityUsageCommand,
	}
}

func (s *antigravityQuotaStore) invalidate(agentName string) {
	if s == nil {
		return
	}
	key := strings.TrimSpace(agentName)
	s.mu.Lock()
	defer s.mu.Unlock()
	if key == "" {
		clear(s.entries)
		return
	}
	delete(s.entries, key)
}

func (s *antigravityQuotaStore) get(
	ctx context.Context,
	agentName, command string,
	env map[string]string,
	forceRefresh bool,
) (AntigravityQuotaStatus, error) {
	nowFn := s.now
	if nowFn == nil {
		nowFn = time.Now
	}
	ttl := s.ttl
	if ttl <= 0 {
		ttl = antigravityQuotaCacheTTL
	}
	runFn := s.run
	if runFn == nil {
		runFn = runAntigravityUsageCommand
	}

	s.mu.Lock()
	if !forceRefresh {
		if cached, ok := s.entries[agentName]; ok && nowFn().Sub(cached.fetchedAt) < ttl {
			status := cached.status
			s.mu.Unlock()
			return status, nil
		}
	}
	if call, ok := s.inflight[agentName]; ok {
		s.mu.Unlock()
		select {
		case <-ctx.Done():
			return AntigravityQuotaStatus{}, ctx.Err()
		case <-call.done:
			return call.status, call.err
		}
	}
	call := &antigravityQuotaInflight{done: make(chan struct{})}
	s.inflight[agentName] = call
	s.mu.Unlock()

	runCtx, cancel := context.WithTimeout(context.Background(), antigravityQuotaTimeout)
	go func() {
		defer cancel()
		raw, err := runFn(runCtx, command, env)
		var status AntigravityQuotaStatus
		if err == nil {
			fetchedAt := nowFn().UTC()
			status, err = parseAntigravityUsageJSON(raw, agentName, fetchedAt)
			if err == nil {
				s.mu.Lock()
				s.entries[agentName] = antigravityQuotaCacheEntry{
					status:    status,
					fetchedAt: fetchedAt,
				}
				s.mu.Unlock()
			}
		}
		s.mu.Lock()
		call.status = status
		call.err = err
		delete(s.inflight, agentName)
		close(call.done)
		s.mu.Unlock()
	}()

	select {
	case <-ctx.Done():
		return AntigravityQuotaStatus{}, ctx.Err()
	case <-call.done:
		return call.status, call.err
	}
}

func (p *Pool) AntigravityQuota(ctx context.Context, agentName string, forceRefresh bool) (AntigravityQuotaStatus, error) {
	if p == nil {
		return AntigravityQuotaStatus{}, errors.New("agent pool not configured")
	}
	agentName = strings.TrimSpace(agentName)
	if agentName == "" {
		agentName = "antigravity"
	}
	command, env, err := p.antigravityQuotaCommand(agentName)
	if err != nil {
		return AntigravityQuotaStatus{}, err
	}
	return p.agyQuota.get(ctx, agentName, command, env, forceRefresh)
}

func (p *Pool) antigravityQuotaCommand(agentName string) (string, map[string]string, error) {
	p.mu.Lock()
	defer p.mu.Unlock()
	if p.closed {
		return "", nil, errors.New("agent pool closed")
	}
	def, ok := p.cfg.GetAgent(agentName)
	if !ok {
		return "", nil, errors.New("agent not configured: " + agentName)
	}
	command := strings.TrimSpace(def.Command)
	if command == "" {
		return "", nil, errors.New("agent command not configured: " + agentName)
	}
	return command, cloneEnv(def.Env), nil
}

func runAntigravityUsageCommand(ctx context.Context, command string, env map[string]string) ([]byte, error) {
	cmd := exec.CommandContext(ctx, command, "-p", "/usage", "--output-format", "json")
	configureQuotaCommandPlatform(cmd)
	if len(env) > 0 {
		cmd.Env = os.Environ()
		for key, value := range env {
			cmd.Env = append(cmd.Env, key+"="+value)
		}
	}
	var stdout, stderr bytes.Buffer
	cmd.Stdout = &stdout
	cmd.Stderr = &stderr
	if err := cmd.Run(); err != nil {
		detail := strings.TrimSpace(stderr.String())
		if detail == "" {
			detail = strings.TrimSpace(stdout.String())
		}
		if detail != "" {
			return nil, fmt.Errorf("read antigravity quota: %w: %s", err, detail)
		}
		return nil, fmt.Errorf("read antigravity quota: %w", err)
	}
	return stdout.Bytes(), nil
}

type agyUsagePayload struct {
	Status  string `json:"status"`
	Command *struct {
		Name string `json:"name"`
		Data *struct {
			Description string `json:"description"`
			Groups      []struct {
				Name        string `json:"name"`
				Description string `json:"description"`
				Buckets     []struct {
					ID                string  `json:"id"`
					Name              string  `json:"name"`
					Window            string  `json:"window"`
					RemainingFraction float64 `json:"remaining_fraction"`
					ResetTime         string  `json:"reset_time"`
				} `json:"buckets"`
			} `json:"groups"`
		} `json:"data"`
	} `json:"command"`
}

func parseAntigravityUsageJSON(raw []byte, agentName string, fetchedAt time.Time) (AntigravityQuotaStatus, error) {
	trimmed := bytes.TrimSpace(raw)
	if len(trimmed) == 0 {
		return AntigravityQuotaStatus{}, errors.New("empty antigravity usage output")
	}
	if start := bytes.IndexByte(trimmed, '{'); start > 0 {
		trimmed = trimmed[start:]
	}
	if end := bytes.LastIndexByte(trimmed, '}'); end >= 0 && end < len(trimmed)-1 {
		trimmed = trimmed[:end+1]
	}

	var payload agyUsagePayload
	if err := json.Unmarshal(trimmed, &payload); err != nil {
		return AntigravityQuotaStatus{}, fmt.Errorf("parse antigravity usage json: %w", err)
	}
	if payload.Command == nil || payload.Command.Data == nil {
		return AntigravityQuotaStatus{}, errors.New("antigravity usage data missing")
	}

	groups := make([]AntigravityQuotaGroup, 0, len(payload.Command.Data.Groups))
	for _, rawGroup := range payload.Command.Data.Groups {
		groupName := strings.TrimSpace(rawGroup.Name)
		group := AntigravityQuotaGroup{
			ID:          antigravityGroupID(groupName),
			Name:        groupName,
			ShortName:   antigravityGroupShortName(groupName),
			Description: strings.TrimSpace(rawGroup.Description),
			Models:      parseAntigravityGroupModels(rawGroup.Description),
			Buckets:     make([]AntigravityQuotaBucket, 0, len(rawGroup.Buckets)),
		}
		for _, rawBucket := range rawGroup.Buckets {
			fraction := rawBucket.RemainingFraction
			if math.IsNaN(fraction) || math.IsInf(fraction, 0) {
				fraction = 0
			}
			fraction = math.Max(0, math.Min(1, fraction))
			percent := int(math.Round(fraction * 100))

			bucket := AntigravityQuotaBucket{
				ID:                strings.TrimSpace(rawBucket.ID),
				Name:              strings.TrimSpace(rawBucket.Name),
				Window:            normalizeAntigravityWindow(rawBucket.Window, rawBucket.Name, rawBucket.ID),
				RemainingFraction: fraction,
				RemainingPercent:  percent,
			}
			if resetTime, resetUnix := parseAntigravityResetTime(rawBucket.ResetTime); resetUnix > 0 {
				bucket.ResetTime = resetTime
				bucket.ResetAtUnix = resetUnix
			}
			group.Buckets = append(group.Buckets, bucket)
			copied := bucket
			switch bucket.Window {
			case "5h":
				if group.FiveHour == nil {
					group.FiveHour = &copied
				}
			case "weekly":
				if group.Weekly == nil {
					group.Weekly = &copied
				}
			}
		}
		groups = append(groups, group)
	}

	return AntigravityQuotaStatus{
		Agent:       agentName,
		FetchedAt:   fetchedAt.Unix(),
		Description: strings.TrimSpace(payload.Command.Data.Description),
		Groups:      groups,
	}, nil
}

func antigravityGroupID(name string) string {
	lower := strings.ToLower(strings.TrimSpace(name))
	switch {
	case strings.Contains(lower, "gemini"):
		return "gemini"
	case strings.Contains(lower, "claude") || strings.Contains(lower, "gpt"):
		return "claude_gpt"
	default:
		var b strings.Builder
		for _, r := range lower {
			if (r >= 'a' && r <= 'z') || (r >= '0' && r <= '9') {
				b.WriteRune(r)
			} else if b.Len() > 0 {
				b.WriteByte('_')
			}
		}
		return strings.Trim(b.String(), "_")
	}
}

func antigravityGroupShortName(name string) string {
	lower := strings.ToLower(strings.TrimSpace(name))
	switch {
	case strings.Contains(lower, "gemini"):
		return "Gemini"
	case strings.Contains(lower, "claude") && strings.Contains(lower, "gpt"):
		return "Claude & GPT"
	case strings.Contains(lower, "claude"):
		return "Claude"
	default:
		return strings.TrimSpace(name)
	}
}

func parseAntigravityGroupModels(description string) []string {
	desc := strings.TrimSpace(description)
	if desc == "" {
		return nil
	}
	idx := strings.IndexByte(desc, ':')
	if idx >= 0 {
		desc = desc[idx+1:]
	}
	parts := strings.Split(desc, ",")
	models := make([]string, 0, len(parts))
	for _, part := range parts {
		item := strings.TrimSpace(part)
		item = strings.TrimSuffix(item, ".")
		if item != "" {
			models = append(models, item)
		}
	}
	if len(models) == 0 {
		return nil
	}
	return models
}

func normalizeAntigravityWindow(window, name, id string) string {
	combined := strings.ToLower(strings.TrimSpace(window + " " + name + " " + id))
	switch {
	case strings.Contains(combined, "5h") || strings.Contains(combined, "five hour") || strings.Contains(combined, "5-hour"):
		return "5h"
	case strings.Contains(combined, "weekly") || strings.Contains(combined, "week"):
		return "weekly"
	default:
		return strings.ToLower(strings.TrimSpace(window))
	}
}

func parseAntigravityResetTime(raw string) (string, int64) {
	value := strings.TrimSpace(raw)
	if value == "" {
		return "", 0
	}
	parsed, err := time.Parse(time.RFC3339, value)
	if err != nil {
		return "", 0
	}
	unix := parsed.Unix()
	if unix <= 0 {
		return "", 0
	}
	return parsed.UTC().Format(time.RFC3339), unix
}
