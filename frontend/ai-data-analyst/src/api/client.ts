import type { ApiEnvelope } from './types';

/**
 * Base URL of the API. Empty by default: in development Vite proxies /api, and in the container
 * nginx does, so the browser always talks to its own origin. Set VITE_API_BASE_URL only when the
 * API is deployed on a different host.
 */
export const API_BASE_URL: string = import.meta.env.VITE_API_BASE_URL ?? '';

/**
 * A failed API call, carrying the envelope's message and field errors so a form can show them next
 * to the right input rather than as a generic banner.
 */
export class ApiError extends Error {
  readonly status: number;
  readonly errorCode?: string;
  readonly validationErrors?: Record<string, string[]>;
  readonly traceId?: string;

  constructor(
    message: string,
    status: number,
    errorCode?: string,
    validationErrors?: Record<string, string[]>,
    traceId?: string,
  ) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.errorCode = errorCode;
    this.validationErrors = validationErrors;
    this.traceId = traceId;
  }

  /** The dataset exists but is still processing — callers retry rather than show an error. */
  get isNotReady(): boolean {
    return this.errorCode === 'dataset_not_ready';
  }
}

async function parseEnvelope<T>(response: Response): Promise<ApiEnvelope<T> | null> {
  const text = await response.text();

  if (!text) {
    return null;
  }

  try {
    return JSON.parse(text) as ApiEnvelope<T>;
  } catch {
    return null;
  }
}

/**
 * Sends a request and unwraps the response envelope. Every endpoint returns the same envelope, so
 * this is the only place that needs to know its shape.
 */
export async function request<T>(path: string, init?: RequestInit): Promise<T> {
  let response: Response;

  try {
    response = await fetch(`${API_BASE_URL}${path}`, {
      ...init,
      headers: {
        Accept: 'application/json',
        ...(init?.body && !(init.body instanceof FormData) ? { 'Content-Type': 'application/json' } : {}),
        ...init?.headers,
      },
    });
  } catch {
    throw new ApiError('The server could not be reached. Check that the API is running.', 0, 'network_error');
  }

  const envelope = await parseEnvelope<T>(response);

  if (!response.ok || !envelope?.success) {
    const message =
      envelope?.message ??
      (response.status === 429 ? 'Too many requests. Wait a moment and try again.' : `Request failed (${response.status}).`);

    throw new ApiError(message, response.status, envelope?.errorCode, envelope?.validationErrors, envelope?.traceId);
  }

  return envelope.data as T;
}

export const get = <T>(path: string) => request<T>(path);

export const post = <T>(path: string, body?: unknown) =>
  request<T>(path, { method: 'POST', body: body === undefined ? undefined : JSON.stringify(body) });

export const del = <T>(path: string) => request<T>(path, { method: 'DELETE' });

/**
 * Uploads a file with progress reporting.
 *
 * fetch has no upload-progress events, so this uses XMLHttpRequest — the one place in the app that
 * does. The progress bar is not decoration: a 40 MB upload on a slow connection takes long enough
 * that a static spinner looks like a hang.
 */
export function uploadWithProgress<T>(
  path: string,
  file: File,
  onProgress: (percent: number) => void,
): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    const form = new FormData();
    form.append('file', file);

    xhr.open('POST', `${API_BASE_URL}${path}`);
    xhr.setRequestHeader('Accept', 'application/json');

    xhr.upload.onprogress = (event) => {
      if (event.lengthComputable) {
        onProgress(Math.round((event.loaded / event.total) * 100));
      }
    };

    xhr.onload = () => {
      let envelope: ApiEnvelope<T> | null = null;

      try {
        envelope = JSON.parse(xhr.responseText) as ApiEnvelope<T>;
      } catch {
        envelope = null;
      }

      if (xhr.status >= 200 && xhr.status < 300 && envelope?.success) {
        resolve(envelope.data as T);
        return;
      }

      reject(
        new ApiError(
          envelope?.message ?? `Upload failed (${xhr.status}).`,
          xhr.status,
          envelope?.errorCode,
          envelope?.validationErrors,
          envelope?.traceId,
        ),
      );
    };

    xhr.onerror = () => reject(new ApiError('The upload could not reach the server.', 0, 'network_error'));

    xhr.send(form);
  });
}
