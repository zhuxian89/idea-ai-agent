//go:build windows

package agent

import (
	"os/exec"
	"syscall"
)

func configureQuotaCommandPlatform(cmd *exec.Cmd) {
	if cmd == nil {
		return
	}
	cmd.SysProcAttr = &syscall.SysProcAttr{
		HideWindow: true,
	}
}
