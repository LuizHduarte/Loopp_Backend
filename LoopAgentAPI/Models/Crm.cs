namespace LoopAgentAPI.Models;

public class Customer
{
    public string CustomerID { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email {  get; set; } = string.Empty;
    public List<Order> OrderHistory { get; set; } = [];
}

public class Order
{
    public string OrderId { get; set; } = string.Empty;
    public string Item { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string PurchaseDate { get; set; } = string.Empty;
    public bool FinalSale { get; set; }
}
