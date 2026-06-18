# Health API LLD

This document defines the health endpoints for the ASP.NET Core API.
The implementation uses a dedicated controller so the contract stays easy to
test and keep stable.

## Goals

- Expose a liveness endpoint for container and platform probes.
- Expose a readiness endpoint that verifies PostgreSQL reachability.
- Return a small, stable JSON payload.
- Avoid leaking connection strings, hostnames, credentials, or stack traces.

## Endpoints

### GET /health/live

Liveness probe. Confirms the process is running and the web host can answer.

Behavior:

- No dependency checks.
- Return HTTP 200 when the app is up.

Response:

```json
{
  "status": "ok"
}
```

### GET /health/ready

Readiness probe. Confirms the app can serve traffic and PostgreSQL is
reachable.

Behavior:

- Execute a short-lived PostgreSQL check.
- Return HTTP 200 when the database check succeeds.
- Return HTTP 503 when the database check fails or times out.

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

- `HealthController` owns `/health/live` and `/health/ready`.
- `HealthResponseBuilder` shapes the JSON contract.
- `PostgresDatabaseReadinessCheck` opens a short-lived Npgsql connection and
  runs `SELECT 1`.
- Authentication can be disabled with `Authentication__Enabled=false`.

## Testing

- Unit tests cover response shaping.
- Contract tests cover the HTTP status codes and JSON payloads.

