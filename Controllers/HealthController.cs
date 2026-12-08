using Microsoft.AspNetCore.Mvc;
namespace Dokanti.Controllers;
[ApiController]
[Route("api/health")]
public sealed class HealthController : ControllerBase
{
    [HttpGet] public IActionResult Get() => Ok(new { status = "ok", app = "Dokanti", mode = "accounts-mvp" });
}
