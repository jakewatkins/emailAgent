using AgentServices.Models;
using AgentServices.Services;
using Microsoft.AspNetCore.Mvc;

namespace AgentServices.Controllers;

[ApiController]
[Route("api/list")]
public class ListController : ControllerBase
{
    private readonly ListService _listService;
    private readonly ILogger<ListController> _logger;

    public ListController(ListService listService, ILogger<ListController> logger)
    {
        _listService = listService;
        _logger = logger;
    }

    [HttpGet("isInList")]
    public IActionResult IsInList([FromQuery] string? listName, [FromQuery] string? value)
    {
        if (string.IsNullOrEmpty(listName) || string.IsNullOrEmpty(value))
            return BadRequest("listName and value are required.");

        var sanitized = ListService.SanitizeListName(listName);
        if (string.IsNullOrEmpty(sanitized))
            return BadRequest("listName is invalid.");

        try
        {
            var found = _listService.Search(sanitized, value);
            return found is null ? NotFound() : Ok(new ListResult(found.Value));
        }
        catch (DirectoryNotFoundException ex)
        {
            _logger.LogError(ex, "DataDirectory {DataDirectory} does not exist or is not accessible", _listService.DataDirectory);
            return StatusCode(500);
        }
    }

    [HttpGet("classify")]
    public IActionResult Classify([FromQuery] string? value)
    {
        if (string.IsNullOrEmpty(value))
            return BadRequest("value is required.");

        try
        {
            var classification = _listService.Classify(value);
            return classification is null
                ? Ok(new ClassifyResult("", false))
                : Ok(new ClassifyResult(classification, true));
        }
        catch (DirectoryNotFoundException ex)
        {
            _logger.LogError(ex, "DataDirectory {DataDirectory} does not exist or is not accessible", _listService.DataDirectory);
            return StatusCode(500);
        }
    }

    [HttpPost("addToClassification")]
    public IActionResult AddToClassification([FromQuery] string value, [FromQuery] string classification)
    {
        if (string.IsNullOrEmpty(classification) || string.IsNullOrEmpty(value))
            return BadRequest("Classification and Value are required.");    

        try
        {
            _listService.AddToClassification(classification, value);
            return Ok();
        }
        catch (DirectoryNotFoundException ex)
        {
            _logger.LogError(ex, "DataDirectory {DataDirectory} does not exist or is not accessible", _listService.DataDirectory);
            return StatusCode(500);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add value to classification {Classification} in data directory {DataDirectory}", classification, _listService.DataDirectory);
            return StatusCode(500);
        }   
    }
}
