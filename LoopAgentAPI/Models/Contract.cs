namespace LoopAgentAPI.Models;

public class ChatRequest
{
    public string CustomerId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

}

public class ChatResponse
{
    public string Response { get; set; } = string.Empty;
}
