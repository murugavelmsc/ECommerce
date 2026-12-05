export type ApiErrorShape = {
  title?: string;
  detail?: string;
  status?: number;
  code?: string;
  traceId?: string;
};

const authTokenStorageKey = 'marketmate-auth-token';
const apiBaseUrl = import.meta.env.VITE_API_BASE_URL?.trim() ??
  (import.meta.env.DEV ? 'http://localhost:5150' : '');

export function resolveApiAssetUrl(url: string | null | undefined): string {
  if (!url) return '';
  try {
    return new URL(url).href;
  } catch {
    return new URL(url, apiBaseUrl || window.location.origin).href;
  }
}

export function setAuthToken(token: string): void {
  localStorage.setItem(authTokenStorageKey, token);
}

export function clearAuthToken(): void {
  localStorage.removeItem(authTokenStorageKey);
}

export function hasAuthToken(): boolean {
  return Boolean(localStorage.getItem(authTokenStorageKey));
}

export class ApiError extends Error {
  public readonly status: number;
  public readonly code?: string;
  public readonly traceId?: string;

  constructor(message: string, status: number, code?: string, traceId?: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.traceId = traceId;
  }
}

export async function apiRequest<T>(input: string, init?: RequestInit): Promise<T> {
  if (!apiBaseUrl) {
    throw new Error('VITE_API_BASE_URL must be configured for the production frontend.');
  }

  const token = localStorage.getItem(authTokenStorageKey);
  const isFormData = init?.body instanceof FormData;
  const response = await fetch(`${apiBaseUrl}${input}`, {
    ...init,
    credentials: 'include',
    headers: {
      ...(!isFormData ? { 'Content-Type': 'application/json' } : {}),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(init?.headers ?? {}),
    },
  });

  if (!response.ok) {
    const responseText = await response.text();
    let message = responseText.trim();
    let code: string | undefined;
    let traceId: string | undefined;
    try {
      const problem: unknown = JSON.parse(responseText);
      if (typeof problem === 'string') {
        message = problem;
      } else if (problem && typeof problem === 'object') {
        const shape = problem as ApiErrorShape;
        message = shape.title ?? shape.detail ?? message;
        code = shape.code;
        traceId = shape.traceId;
      }
    } catch {
      if (!message) {
        message = 'The request could not be completed.';
      }
    }

    throw new ApiError(
      message || 'The request could not be completed.',
      response.status,
      code,
      traceId,
    );
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export async function apiDownload(input: string): Promise<Blob> {
  if (!apiBaseUrl) {
    throw new Error('VITE_API_BASE_URL must be configured for the production frontend.');
  }

  const token = localStorage.getItem(authTokenStorageKey);
  const response = await fetch(`${apiBaseUrl}${input}`, {
    credentials: 'include',
    headers: token ? { Authorization: `Bearer ${token}` } : {},
  });
  if (!response.ok) {
    const message = (await response.text()).trim();
    throw new ApiError(message || 'The download could not be completed.', response.status);
  }

  return response.blob();
}
