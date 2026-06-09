namespace LoopAgentAPI.Models;

public class AgentLog
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string CustomerId { get; set; } = string.Empty;
    public string StepType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public long TokenCost { get; set; }
    public double LatencyMs {get; set; }
}
