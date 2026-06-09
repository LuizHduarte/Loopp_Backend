using LoopAgentAPI.Models;
using LoopAgentAPI.Services;
using Microsoft.AspNetCore.Mvc;


namespace LoopAgentAPI.Controllers;

[ApiController]
[Route("Api/[controller]")]
public class ChatController : ControllerBase
{
    private readonly IAgentService _agentService;

    public ChatController (IAgentService agentService)
    {
        _agentService = agentService;
    }

    [HttpPost]
    public async Task<ActionResult<ChatResponse>> Ppost([FromBody] ChatRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerId) || string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest("CustomerId and Message are required.");
        }

        var response = await _agentService.ProcessUserMessageAsync(request);
        return Ok(response);
    }
}
