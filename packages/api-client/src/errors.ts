/** An RFC 7807 problem response from the API. `code` is stable and safe to branch on; `detail` is for humans. */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    public readonly code: string,
    message: string,
    public readonly errors?: Record<string, string[]>,
    public readonly traceId?: string,
  ) {
    super(message);
    this.name = "ApiError";
  }

  static async fromResponse(res: Response): Promise<ApiError> {
    let body: Record<string, unknown> = {};
    try {
      body = await res.json();
    } catch {
      /* not JSON */
    }
    const detail = (body.detail as string) || (body.title as string) || res.statusText || "Request failed";
    return new ApiError(
      res.status,
      (body.code as string) || codeFromStatus(res.status),
      detail,
      body.errors as Record<string, string[]> | undefined,
      body.traceId as string | undefined,
    );
  }

  get isUnauthorized() {
    return this.status === 401;
  }
  get isRateLimited() {
    return this.status === 429;
  }
}

function codeFromStatus(status: number) {
  switch (status) {
    case 400: return "bad_request";
    case 401: return "unauthorized";
    case 403: return "forbidden";
    case 404: return "not_found";
    case 409: return "conflict";
    case 422: return "unprocessable";
    case 429: return "rate_limited";
    default: return status >= 500 ? "server_error" : "error";
  }
}
