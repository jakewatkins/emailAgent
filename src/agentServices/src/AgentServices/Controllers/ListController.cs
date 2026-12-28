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

        if (!ListService.TryNormalizeName(listName, out var name))
        {
            _logger.LogWarning("Rejected invalid list name {ListName}", listName);
            return BadRequest("listName is invalid.");
        }

        try
        {
            var found = _listService.Search(name, value);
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

        if (!ListService.TryNormalizeName(classification, out var name))
        {
            _logger.LogWarning("Rejected invalid classification name {Classification}", classification);
            return BadRequest("Classification is invalid.");
        }

        try
        {
            _listService.AddToClassification(name, value);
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

    [HttpPost("addClassification")]
    public IActionResult AddClassification([FromQuery] string? classification) =>
        WithValidName(classification, "add classification", name =>
        {
            var created = _listService.AddClassification(name);
            _logger.LogInformation("Classification {Classification} {Outcome}", name, created ? "created" : "already exists");
            return Ok(new MessageResult(created ? "created" : "already exists"));
        });

    [HttpGet("getClassifications")]
    public IActionResult GetClassifications()
    {
        try
        {
            return Ok(new ClassificationsResult(null, _listService.GetClassifications()));
        }
        catch (Exception ex)
        {
            return ServerError(ex, "list classifications", null);
        }
    }

    [HttpGet("getClassificationList")]
    public IActionResult GetClassificationList([FromQuery] string? classification) =>
        WithValidName(classification, "read classification", name =>
        {
            var emails = _listService.GetClassificationList(name);
            return emails is null
                ? NotFound(new EmailsResult("doesn't exist", []))
                : Ok(new EmailsResult(null, emails));
        });

    [HttpDelete("deleteClassification")]
    public IActionResult DeleteClassification([FromQuery] string? classification) =>
        WithValidName(classification, "delete classification", name =>
        {
            var deleted = _listService.DeleteClassification(name);
            _logger.LogInformation("Classification {Classification} {Outcome}", name, deleted ? "deleted" : "doesn't exist");
            return Ok(new MessageResult(deleted ? "deleted" : "doesn't exist"));
        });

    [HttpGet("matchDomain")]
    public IActionResult MatchDomain([FromQuery] string? domain)
    {
        if (!ListService.TryNormalizeDomain(domain, out var normalized))
        {
            _logger.LogWarning("Rejected invalid domain {Domain}", domain);
            return BadRequest(new MessageResult("domain is missing or invalid; use the part of the address after '@', such as example.com"));
        }

        try
        {
            return Ok(new DomainMatchResult(null, _listService.MatchDomain(normalized)));
        }
        catch (Exception ex)
        {
            return ServerError(ex, "match domain", normalized);
        }
    }

    // Validates the name (400 if invalid) and turns any failure into a logged 500
    private IActionResult WithValidName(string? classification, string operation, Func<string, IActionResult> action)
    {
        if (!ListService.TryNormalizeName(classification, out var name))
        {
            _logger.LogWarning("Rejected invalid classification name {Classification}", classification);
            return BadRequest(new MessageResult("classification is missing or invalid; use letters, digits, '-' and '_' only"));
        }

        try
        {
            return action(name);
        }
        catch (Exception ex)
        {
            return ServerError(ex, operation, name);
        }
    }

    private ObjectResult ServerError(Exception ex, string operation, string? target)
    {
        _logger.LogError(ex, "Failed to {Operation} {Target} in data directory {DataDirectory}", operation, target, _listService.DataDirectory);
        return StatusCode(500, new MessageResult("internal error"));
    }
}

