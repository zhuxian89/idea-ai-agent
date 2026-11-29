package collab

import (
	"errors"
	"fmt"
	"os"
	"path/filepath"
	"strings"
)

func requirementDocName(version int) string {
	return fmt.Sprintf("需求确认文档-v%d.md", version)
}

func requirementDocPath(id string, version int) string {
	return ".mindfs/requirements/" + id + "/" + requirementDocName(version)
}

func readRequirementDoc(root, id string, version int) (string, error) {
	dir, err := ensureSafeCollabDir(root, "requirements", id, false, true)
	if err != nil {
		return "", err
	}
	path := filepath.Join(dir, requirementDocName(version))
	if err := rejectSymlinkTarget(path); err != nil {
		return "", err
	}
	data, err := os.ReadFile(path)
	return string(data), err
}

func writeRequirementDoc(root, id string, version int, text string) error {
	dir, err := ensureSafeCollabDir(root, "requirements", id, true, true)
	if err != nil {
		return err
	}
	f, err := os.CreateTemp(dir, ".draft-*")
	if err != nil {
		return err
	}
	defer os.Remove(f.Name())
	_, err = f.WriteString(text)
	closeErr := f.Close()
	if err != nil {
		return err
	}
	if closeErr != nil {
		return closeErr
	}
	return os.Rename(f.Name(), filepath.Join(dir, requirementDocName(version)))
}

func saveRequirementEdit(root, id string, in RequirementAction) error {
	if in.Version == 0 || strings.TrimSpace(*in.Document) == "" || in.BaseDocument == nil {
		return errors.New("需求文档不能为空")
	}
	current, err := readRequirementDoc(root, id, in.Version)
	if err != nil {
		return err
	}
	if current == *in.Document {
		return nil
	}
	if current != *in.BaseDocument {
		return errors.New("需求文档已被修改，请重新打开后确认")
	}
	return writeRequirementDoc(root, id, in.Version, *in.Document)
}
