# Health API LLD

This legacy reference is kept for compatibility. The controller-based contract
now lives in `docs/lld/api/health.lld.md`.

This document defines the health endpoints for an ASP.NET Core API.
It separates process liveness from dependency readiness and keeps the payloads
safe for public probe access.

## Goals

- Expose a liveness endpoint for container and platform probes.
- Expose a readiness endpoint that verifies required dependencies.
- Return a small, stable JSON payload.
- Avoid leaking connection strings, hostnames, credentials, or stack traces.
- Make the implementation straightforward in ASP.NET Core middleware.

## Endpoints

### GET /health/live

Liveness probe. Confirms the process is running and the web host can answer.

Behavior:

- No dependency checks.
- Return HTTP 200 when the app is up.
- Return HTTP 503 only when the host cannot serve the request.

Response:

```json
{
  "status": "ok"
}
```

### GET /health/ready

Readiness probe. Confirms the app can serve production traffic and required
dependencies are reachable.

Required checks:

- SQL Database

Optional checks:

- Redis
- Message broker
- External HTTP dependencies

Behavior:

- Run only readiness-tagged checks.
- Return HTTP 200 when all required checks pass.
- Return HTTP 503 when any required check fails or times out.

Response, healthy:

```json
{
  "status": "ok",
  "checks": {
    "sql_database": "ok"
  }
}
```

Response, unhealthy:

```json
{
  "status": "fail",
  "checks": {
    "sql_database": "fail"
  }
}
```

## Response Contract

- `status` is `ok` or `fail`.
- `checks` is omitted from liveness responses.
- `checks` contains one entry per readiness check.
- Use a stable check name in `snake_case`.

## ASP.NET Core Implementation

Register health checks in `Program.cs` or the host builder.

Suggested structure:

```csharp
builder.Services
    .AddHealthChecks()
    .AddCheck<SqlDatabaseHealthCheck>(
        name: "sql_database",
        tags: new[] { "ready" });

var app = builder.Build();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    AllowCachingResponses = false,
    ResponseWriter = HealthResponseWriter.WriteLiveAsync
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    AllowCachingResponses = false,
    ResponseWriter = HealthResponseWriter.WriteReadyAsync
});
```

## SQL Database Check

Implement the SQL check as a dedicated `IHealthCheck` or as a thin wrapper over
the existing data access layer.

Requirements:

- Open a short-lived connection.
- Execute a minimal query such as `SELECT 1`.
- Respect a per-check timeout budget.
- Treat connection failures, authentication failures, and command timeouts as
  unhealthy.

Recommended timeout:

- SQL Database: 500ms

## Error Handling

- Do not throw raw exceptions out of the response writer.
- Do not return stack traces or provider-specific exception text.
- Log failures at warning level with a stable error code.
- Keep probe responses deterministic so orchestration systems can parse them.

## Deployment Notes

- Liveness endpoint should stay public to the platform.
- Readiness endpoint should also stay public in most deployments, but only
  expose the minimal health payload.
- Use environment-based configuration for connection strings and service URLs.
- If the API sits behind an ingress, align probe paths with the ingress rules.

## Testing

Minimum coverage:

- `/health/live` returns `200` and `{"status":"ok"}`.
- `/health/ready` returns `200` when SQL connectivity succeeds.
- `/health/ready` returns `503` when SQL connectivity fails.
- Health responses never include secrets or hostnames.
- The response writer emits valid JSON.

## Acceptance Criteria

- Ready for ASP.NET Core implementation without redesign.
- Clear separation between liveness and readiness.
- One documented dependency check path for SQL Database.
- No broken intra-doc links.

### Security & Compliance

- This endpoint is internal-only; reachable only from service pods in the same namespace via network policy.
