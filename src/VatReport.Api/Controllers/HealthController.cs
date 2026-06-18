using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VatReport.Api.Models.Health;
using VatReport.Api.Services;

namespace VatReport.Api.Controllers;

[ApiController]
[Route("health")]
[AllowAnonymous]
public sealed class HealthController(IDatabaseReadinessCheck databaseReadinessCheck) : ControllerBase
{
    [HttpGet("live")]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    public ActionResult<HealthResponse> Live()
    {
        return Ok(HealthResponseBuilder.Live());
    }

    [HttpGet("ready")]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(HealthResponse), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HealthResponse>> Ready(CancellationToken cancellationToken)
    {
        var healthy = await databaseReadinessCheck.IsHealthyAsync(cancellationToken);
        var response = HealthResponseBuilder.Ready(healthy);

        if (healthy)
        {
            return Ok(response);
        }

        return StatusCode(StatusCodes.Status503ServiceUnavailable, response);
    }
}
