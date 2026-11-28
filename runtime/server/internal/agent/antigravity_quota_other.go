//go:build !windows

package agent

import "os/exec"

func configureQuotaCommandPlatform(_ *exec.Cmd) {}
