import { useEffect, useRef, useState } from "react";
import { normalizePathForRoot, parseFileLocation } from "../../app/fileNavigation";
import { useI18n } from "../../i18n";
import { fetchFile, type FilePayload } from "../../services/file";
import type { FileEditStore } from "../../services/fileEditing";
import { RemoteFileViewer } from "../remote/RemoteFileViewer";

type Props = {
  rootId: string;
  rootPath?: string;
  target: string;
  store: FileEditStore;
  onFileClick: (path: string) => void;
  onClose: () => void;
};

export function CollabFileDialog({ rootId, rootPath, target, store, onFileClick, onClose }: Props) {
  const { t } = useI18n();
  const dialogRef = useRef<HTMLDialogElement>(null);
  const [file, setFile] = useState<FilePayload | null>(null);
  const [error, setError] = useState<string | null>(null);
  const { path, targetLine, targetColumn } = parseFileLocation(target);
  const filePath = normalizePathForRoot(path, rootPath);

  useEffect(() => {
    const dialog = dialogRef.current!;
    dialog.showModal();
    return () => dialog.close();
  }, []);

  useEffect(() => {
    let active = true;
    fetchFile({ rootId, path: filePath }).then((result) => {
      if (!active) return;
      if (result) setFile({ ...result, targetLine, targetColumn });
      else setError("");
    }).catch((reason) => {
      if (active) setError(String(reason instanceof Error ? reason.message : reason));
    });
    return () => { active = false; };
  }, [rootId, filePath, targetLine, targetColumn]);

  return (
    <dialog ref={dialogRef} className="collab-modal collab-modal--doc collab-file-dialog"
      aria-label={filePath} onCancel={(event) => {
        if (event.target !== event.currentTarget) return;
        event.preventDefault();
        onClose();
      }}>
      <div className="collab-modal-head">
        <span className="collab-mono" title={filePath}>{filePath}</span>
        <button type="button" className="collab-btn-secondary" onClick={onClose}>{t("fileViewer.backToConversation")}</button>
      </div>
      {file ? (
        <div className="collab-modal-body collab-modal-body--file">
          <RemoteFileViewer file={file} store={store} onUpdated={setFile} onSaved={setFile} onFileClick={onFileClick} />
        </div>
      ) : (
        <div className="collab-modal-body" role={error === null ? "status" : "alert"}>
          {error === null ? t("common.loading") : [t("common.loadingFailed"), error].filter(Boolean).join(" · ")}
        </div>
      )}
    </dialog>
  );
}
