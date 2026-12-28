using AgentServices.Services;
using Microsoft.AspNetCore.Mvc;

namespace AgentServices.Controllers;

[ApiController]
[Route("api/health")]
public class HealthController : ControllerBase
{
    private readonly ListService _listService;
    private readonly ILogger<HealthController> _logger;

    public HealthController(ListService listService, ILogger<HealthController> logger)
    {
        _listService = listService;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Check()
    {
        var dir = _listService.DataDirectory;
        try
        {
            if (!Directory.Exists(dir))
            {
                _logger.LogError("Health check failed: DataDirectory {DataDirectory} does not exist", dir);
                return StatusCode(500);
            }

            if (!Directory.EnumerateFiles(dir).Any())
            {
                _logger.LogError("Health check failed: DataDirectory {DataDirectory} contains no files", dir);
                return StatusCode(500);
            }

            return Ok();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Health check failed: DataDirectory {DataDirectory} is not accessible", dir);
            return StatusCode(500);
        }
    }
}
