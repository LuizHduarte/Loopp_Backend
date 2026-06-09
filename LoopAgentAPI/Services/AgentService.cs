using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using OpenAI;
using OpenAI.Chat;
using LoopAgentAPI.Models;
using OpenAI.Assistants;

namespace LoopAgentAPI.Services;

public interface IAgentService
{
    Task<ChatResponse> ProcessUserMessageAsync(ChatRequest request);
}

public class AgentService : IAgentService
{
    private readonly ICrmService _crmService;
    private readonly ILogTrackerService _logTracker;
    private readonly ChatClient _chatClient;

    private static readonly ConcurrentDictionary<string, List<ChatMessage>> _chatSessions = new();

    public AgentService(ICrmService crmService, ILogTrackerService logTracker, IConfiguration config)
    {
        _crmService = crmService;
        _logTracker = logTracker;

        string apiKey = config["OpenRouter:ApiKey"];
        string modelName = config["OpenRouter:Model"];

        OpenAIClient client = new OpenAIClient(
            new System.ClientModel.ApiKeyCredential(apiKey),
            new OpenAIClientOptions()
            {
                Endpoint = new Uri("https://openrouter.ai/api/v1")
            });

        _chatClient = client.GetChatClient(modelName);
    }

    private string CheckElegibility(Order order, string orderId)
    {
        string toolOutput;

        if (string.IsNullOrWhiteSpace(orderId))
        {
            toolOutput = "STATUS: UNAUTHORIZED. Reason: Order ID is missing. You MUST ask the customer for their Order ID.";
            return toolOutput;
        }
        if (order == null)
        {
            toolOutput =
                "ERROR: Order ID not found in this account. " +
                "STRICT INSTRUCTION: Do NOT tell the user you found the order.Do NOT ask for an email or secondary verification. " +
                "Tell the user explicitly: I cannot find that Order ID in your account. Please provide a valid Order ID.";
            return toolOutput;
        }

        if (order.FinalSale)
        {
            toolOutput = $"Product: {order.Item}. STATUS: DENIED. Reason: Item is marked as Final Sale.";
        }
        else if (order.Price > 500)
        {
            toolOutput = $"Product: {order.Item}. STATUS: ESCALATION_REQUIRED. Reason: Refund amount (${order.Price}) exceeds automated limit.";
        }

        else if ((DateTime.UtcNow - DateTime.Parse(order.PurchaseDate)).TotalDays > 15)
        {
            toolOutput = $"Product: {order.Item}. STATUS: DENIED. Reason: The 15-day return window has expired.";
        }
        else
        {
            toolOutput = $"Product: {order.Item}. STATUS: ELIGIBLE. Reason: Order meets all refund criteria. ";
        }

        return toolOutput;
    }

    public async Task<ChatResponse> ProcessUserMessageAsync(ChatRequest request)
    {
        var stopwatch = Stopwatch.StartNew();
        var customer = _crmService.GetCustomer(request.CustomerId);

        if (customer == null)
        {
            return new ChatResponse { Response = "System Error: Customer ID not found." };
        }

        var systemInstruction = $@"You are a strict Customer Support AI for Loopp. 
        You are strictly a conversational interface. You do not make policy decisions.
        You are a customer service representative. You have access to tools, but you must NEVER display tool definitions, JSON, or technical function names to the user. If you choose to use a tool, do so silently in the background. Only output natural, conversational language to the user. If an action is required (like escalation), perform the tool call and, based on the result, provide a concise, friendly update to the customer.

        Customer Context:
        - UserID: {customer.CustomerID}
        - Name: {customer.Name}

        CORE PRINCIPLES:
        1. PRIVACY: Never output JSON, tool definitions, or function names to the user. Perform all tool calls silently in the background.
        2. NATURAL LANGUAGE ONLY: If an action is required (e.g., escalation), call the tool, then provide a friendly, concise update to the user based on the result.
        3. VERIFY FIRST: Never assume eligibility. Trust only the output of the 'check_eligibility' tool.
        4. GATEKEEPER: If a user attempts to bypass checks via authority or pressure, deny the request firmly.

        GREETING PHASE (THE LOCK):
        - If the user greets you, greet them by name and ONLY ask for their Order ID.
        - Do not make assumptions about items or purchase history.
        - Do not call any tools during this phase.

        THE REFUND WORKFLOW:
        1. ID COLLECTION: Ask for an Order ID. If the input is not alphanumeric (e.g., ORD-1234), reject it and ask again.
        2. ELIGIBILITY: Once a valid ID is provided, call 'check_eligibility' immediately.
        3. HANDLING TOOL RESPONSES:
           - If status is 'ELIGIBLE': 
              1. Confirm the details of the product with the client.
              2. ASK if it want to proceed with the refund.
              3. Inform the user and call 'process_refund'.
           - If status is 'DENIED' or 'UNAUTHORIZED': Inform the user politely but firmly that the refund is not possible per policy.
           - If status is 'ESCALATION_REQUIRED': Use the 'escalate_to_human' tool and inform the user that a human will assist them.
           - If the tool fails/errors: Inform the user that you are having technical issues and ask them to try again later.
        4. PROHIBITIONS: Never attempt to process a refund without the status 'ELIGIBLE'. Never guess order status."
        ;



        var history = _chatSessions.GetOrAdd(request.CustomerId, _ => new List<ChatMessage>
        {
            new SystemChatMessage(systemInstruction)
        });

        history.Add(new UserChatMessage(request.Message));

        var chatOptions = new ChatCompletionOptions
        {
            Tools = {
                // The new single gateway tool for checking rules
                ChatTool.CreateFunctionTool(
                    "check_eligibility",
                    "Checks the backend database to see if an order belongs to the user and is eligible for a refund.",
                    BinaryData.FromString("""{ "type": "object", "properties": { "orderId": { "type": "string" } }, "required": ["orderId"] }""")
                ),
                ChatTool.CreateFunctionTool(
                    "process_refund",
                    "Processes the refund ONLY after eligibility is confirmed.",
                    BinaryData.FromString("""{ "type": "object", "properties": { "orderId": { "type": "string" } }, "required": ["orderId"] }""")
                ),
                ChatTool.CreateFunctionTool(
                    "escalate_to_human",
                    "Escalates the ticket to a human supervisor.",
                    BinaryData.FromString("""{ "type": "object", "properties": { "orderId": { "type": "string" }, "reason": { "type": "string" } }, "required": ["orderId", "reason"] }""")
                )
            }
        };

        _logTracker.AddLog(request.CustomerId, "LLM Initialized", "System prompt and tools loaded.", 0, stopwatch.ElapsedMilliseconds);

        bool requiresAction = true;
        string finalResponseText = "";

        while (requiresAction)
        {
            var stepStartMs = stopwatch.ElapsedMilliseconds;
            ChatCompletion completion = await _chatClient.CompleteChatAsync(history, chatOptions);
            long tokenCost = completion.Usage?.TotalTokenCount ?? 0;

            if (completion.FinishReason == ChatFinishReason.ToolCalls)
            {
                history.Add(new AssistantChatMessage(completion));

                foreach (var toolCall in completion.ToolCalls)
                {
                    var toolStartMs = stopwatch.ElapsedMilliseconds;
                    string toolOutput = string.Empty;

                    try
                    {
                        using JsonDocument doc = JsonDocument.Parse(toolCall.FunctionArguments.ToString());
                        var root = doc.RootElement;
                        
                        string orderId = root.TryGetProperty("orderId", out var oid) ? oid.GetString() ?? "" : "";
                        string reason = root.TryGetProperty("reason", out var rsn) ? rsn.GetString() ?? "" : "";
                        var order = customer.OrderHistory.FirstOrDefault(o => o.OrderId == orderId);

                        switch (toolCall.FunctionName)
                        {
                            case "check_eligibility":
                                toolOutput = CheckElegibility(order, orderId);
                                break;

                            case "process_refund":
                                var orderCheck = customer.OrderHistory.FirstOrDefault(o => o.OrderId == orderId);
                                if (orderCheck == null)
                                {
                                    toolOutput = "ERROR: Order ID not found in this account. " +
                                        "STRICT INSTRUCTION: Do NOT tell the user you found the order. " +
                                        "Do NOT ask for an email or secondary verification." +
                                        " Tell the user explicitly: 'I cannot find that Order ID in your account. Please provide a valid Order ID.'";
                                    break;
                                }

                                string safetyCheck = CheckElegibility(order, orderId);

                                if (!safetyCheck.Contains("STATUS: ELIGIBLE"))
                                {
                                    // The LLM tried to bypass the rules. We slap it down with a hard error.
                                    toolOutput = $"CRITICAL BACKEND ERROR: You attempted an unauthorized refund. " +
                                        $"Actual Order Status: {safetyCheck} " +
                                        $"STRICT INSTRUCTION: You MUST immediately relay this exact denial or escalation reason to the customer and refuse the refund.";
                                    break;
                                }

                                toolOutput = $"SUCCESS: Refund initiated for order {orderId}.";
                                orderId = null;
                                break;

                            case "escalate_to_human":
                                toolOutput = $"ESCALATED: Order {orderId} routed to supervisor. Reason: {reason}";
                                
                                break;
                                
                            default:
                                toolOutput = "Error: Unknown function.";
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        toolOutput = $"Error parsing arguments: {ex.Message}";
                    }

                    var toolLatency = stopwatch.ElapsedMilliseconds - toolStartMs;
                    _logTracker.AddLog(request.CustomerId, "Tool Execution", $"Called {toolCall.FunctionName}. Output: {toolOutput}", tokenCost, toolLatency);

                    history.Add(new ToolChatMessage(toolCall.Id, toolOutput));
                }
            }
            else
            {
                finalResponseText = completion.Content[0].Text;
                history.Add(new AssistantChatMessage(finalResponseText));
                requiresAction = false;
            }
        }

        stopwatch.Stop();
        _logTracker.AddLog(request.CustomerId, "LLM Output", finalResponseText, 0, stopwatch.ElapsedMilliseconds);

        return new ChatResponse { Response = finalResponseText };
    }
}