using LoopAgentAPI.Models;
using LoopAgentAPI.Services;
using Microsoft.AspNetCore.Mvc;


namespace LoopAgentAPI.Controllers;


[ApiController]
[Route("api/[Controller]")]
public class LogsController : ControllerBase
{
    private readonly ILogTrackerService _logTracker;

    public LogsController (ILogTrackerService logTracker)
    {
        _logTracker = logTracker;
    }

    [HttpGet("{customerId}")]
    public ActionResult<List<AgentLog>> Get(string customerId)
    {
        var customerLogs = _logTracker.GetLogs()
                                      .Where(log => log.CustomerId.Equals(customerId, StringComparison.OrdinalIgnoreCase))
                                      .ToList();
        return Ok (_logTracker.GetLogs());
    }
}
