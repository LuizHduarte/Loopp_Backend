using System.Text.Json;
using LoopAgentAPI.Models;

namespace LoopAgentAPI.Services;

public interface ICrmService
{
    Customer? GetCustomer(string customerId);
    Order? GetOrder(string orderId);
}

public class CrmService : ICrmService
{
    private List<Customer> _customers = [];

    public CrmService()
    {
        LoadData();
    }

    private void LoadData()
    {
        var jSonPath = Path.Combine(AppContext.BaseDirectory, "Infra", "crm_db.json");
        if (File.Exists(jSonPath)) 
        {
            var json = File.ReadAllText(jSonPath);
            _customers = JsonSerializer.Deserialize<List<Customer>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
    }

    public Customer? GetCustomer(string customerId) =>
        _customers.FirstOrDefault( 
            customer => 
                customer.CustomerID.Equals(
                    customerId, 
                    StringComparison.OrdinalIgnoreCase
                )
            );

    public Order? GetOrder(string orderId) =>
        _customers.SelectMany(
            customer => 
                customer.OrderHistory).FirstOrDefault(
                    order =>
                        order.OrderId.Equals(
                            orderId, 
                            StringComparison.OrdinalIgnoreCase
                            )
                    );
}
