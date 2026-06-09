using LoopAgentAPI.Models;
using System.Collections.Concurrent;

namespace LoopAgentAPI.Services;

public interface ILogTrackerService
{
    void AddLog(
        string customerId,
        string stepType,
        string details,
        long tokens = 0,
        double latencyMs = 0
        );
    List<AgentLog> GetLogs();

}

public class LogTrackerService : ILogTrackerService
{
    private readonly ConcurrentBag<AgentLog> _logs = [];
    public void AddLog(string customerId, string stepType, string details, long tokens = 0, double latencyMs = 0)
    {
        _logs.Add(new AgentLog
        {
            CustomerId = customerId,
            StepType = stepType,
            Details = details,
            TokenCost = tokens,
            LatencyMs = latencyMs

        });
      
    }
    public List<AgentLog> GetLogs() => _logs.OrderByDescending( log => log.Timestamp).ToList();
}
