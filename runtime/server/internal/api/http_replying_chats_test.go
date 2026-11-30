package api

import (
	"context"
	"encoding/json"
	"net/http/httptest"
	"net/url"
	"path/filepath"
	"testing"

	"mindfs/server/internal/fs"
	"mindfs/server/internal/session"
)

func TestReplyingChatsForProject(t *testing.T) {
	registry := fs.NewRegistry(filepath.Join(t.TempDir(), "dirs.json"))
	root, err := registry.UpsertWithMetaLocation(t.TempDir(), fs.MetaLocationProject)
	if err != nil {
		t.Fatal(err)
	}
	app := &AppContext{Dirs: registry}
	manager, err := app.GetSessionManager(root.ID)
	if err != nil {
		t.Fatal(err)
	}
	hub := app.GetSessionStreamHub()
	for _, input := range []session.CreateInput{
		{Key: "chat", Type: session.TypeChat, Name: "正在回复"},
		{Key: "idle", Type: session.TypeChat},
		{Key: "child", Type: session.TypeChat, ParentSessionKey: "chat"},
		{Key: "stage", Type: session.TypeChat, Source: session.SourceCollabStage},
		{Key: "review", Type: session.TypeChat, Source: session.SourceCollabReview},
		{Key: "command", Type: session.TypeCommand},
	} {
		if _, err := manager.Create(context.Background(), input); err != nil {
			t.Fatal(err)
		}
		if input.Key != "idle" {
			hub.SetPendingReply(root.ID, input.Key, "")
		}
	}
	hub.SetPendingReply("other", "other-chat", "其他项目")
	rec := httptest.NewRecorder()
	req := httptest.NewRequest("GET", "/api/replying-sessions?single_chat=1&root="+url.QueryEscape(root.ID), nil)
	(&HTTPHandler{AppContext: app}).handleReplyingSessions(rec, req)
	var result struct {
		Sessions []struct{ SessionKey, SessionTitle string }
	}
	if err := json.Unmarshal(rec.Body.Bytes(), &result); err != nil {
		t.Fatal(err)
	}
	if rec.Code != 200 || len(result.Sessions) != 1 || result.Sessions[0].SessionKey != "chat" || result.Sessions[0].SessionTitle != "正在回复" {
		t.Fatalf("unexpected response: %d %s", rec.Code, rec.Body.String())
	}
}
