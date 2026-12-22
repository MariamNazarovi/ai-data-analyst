import { useRef, useState, type DragEvent, type KeyboardEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../../api/client';
import { api, keys } from '../../api/endpoints';
import { formatBytes } from '../../lib/format';
import { Icon } from '../ui/Icon';
import { Button } from '../ui/primitives';
import { useToast } from '../ui/Toast';

const ACCEPTED = ['.csv', '.xlsx'];
const MAX_BYTES = 50 * 1024 * 1024;

/**
 * Checks the file in the browser before sending it. The server validates again, properly, and is
 * the authority — this only saves the user from waiting on an upload that is certain to be refused.
 */
function precheck(file: File): string | null {
  const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();

  if (!ACCEPTED.includes(extension)) {
    return `"${file.name}" is not a CSV or Excel (.xlsx) file.`;
  }

  if (file.size === 0) {
    return `"${file.name}" is empty.`;
  }

  if (file.size > MAX_BYTES) {
    return `"${file.name}" is ${formatBytes(file.size)}; the limit is ${formatBytes(MAX_BYTES)}.`;
  }

  return null;
}

export function UploadDropzone() {
  const inputRef = useRef<HTMLInputElement>(null);
  const [dragging, setDragging] = useState(false);
  const [progress, setProgress] = useState<number | null>(null);
  const [fileName, setFileName] = useState<string | null>(null);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();

  const uploading = progress !== null;

  const upload = async (file: File) => {
    const problem = precheck(file);

    if (problem) {
      toast.error('File not accepted', problem);
      return;
    }

    setFileName(file.name);
    setProgress(0);

    try {
      const dataset = await api.uploadDataset(file, setProgress);

      await queryClient.invalidateQueries({ queryKey: keys.datasetsRoot });
      await queryClient.invalidateQueries({ queryKey: keys.dashboard });

      toast.success('Upload complete', 'Profiling has started — the page will update when it finishes.');
      navigate(`/datasets/${dataset.id}`);
    } catch (error) {
      const message = error instanceof ApiError ? error.message : 'The upload failed.';
      toast.error('Upload failed', message);
    } finally {
      setProgress(null);
      setFileName(null);

      if (inputRef.current) {
        inputRef.current.value = '';
      }
    }
  };

  const onDrop = (event: DragEvent<HTMLDivElement>) => {
    event.preventDefault();
    setDragging(false);

    if (uploading) {
      return;
    }

    const file = event.dataTransfer.files[0];

    if (file) {
      void upload(file);
    }
  };

  const openPicker = () => {
    if (!uploading) {
      inputRef.current?.click();
    }
  };

  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault();
      openPicker();
    }
  };

  return (
    <div
      className={`dropzone${dragging ? ' dragging' : ''}${uploading ? ' disabled' : ''}`}
      onDragOver={(event) => {
        event.preventDefault();
        setDragging(true);
      }}
      onDragLeave={() => setDragging(false)}
      onDrop={onDrop}
      onClick={openPicker}
      onKeyDown={onKeyDown}
      role="button"
      tabIndex={0}
      aria-label="Upload a CSV or Excel file"
      aria-busy={uploading}
    >
      <input
        ref={inputRef}
        type="file"
        accept={ACCEPTED.join(',')}
        hidden
        onChange={(event) => {
          const file = event.target.files?.[0];
          if (file) {
            void upload(file);
          }
        }}
      />

      <div className="dropzone-icon">
        <Icon name={uploading ? 'loader' : 'upload'} size={22} spin={uploading} />
      </div>

      {uploading ? (
        <>
          <strong>Uploading {fileName}</strong>
          <div className="progress" role="progressbar" aria-valuenow={progress ?? 0} aria-valuemin={0} aria-valuemax={100}>
            <div className="progress-bar" style={{ width: `${progress}%` }} />
          </div>
          <span className="small muted">{progress}%</span>
        </>
      ) : (
        <>
          <strong>Drop a CSV or Excel file here</strong>
          <span className="small secondary">
            Up to {formatBytes(MAX_BYTES)}. The file is profiled automatically and never modified.
          </span>
          <Button variant="primary" icon="upload" onClick={(event) => { event.stopPropagation(); openPicker(); }}>
            Choose file
          </Button>
        </>
      )}
    </div>
  );
}
