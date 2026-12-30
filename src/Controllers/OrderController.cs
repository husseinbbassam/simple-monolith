using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductCatalogApi.Data;
using ProductCatalogApi.Models;

namespace ProductCatalogApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OrderController(ApplicationDbContext context, ILogger<OrderController> logger) : ControllerBase
{
    // POST: api/Order/PlaceOrder
    [HttpPost("PlaceOrder")]
    public async Task<ActionResult<Order>> PlaceOrder(PlaceOrderRequest request)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();

        // Check and deduct in one SQL statement. Reading the stock first and saving it afterwards
        // lets parallel orders see the same number and sell the same item more than once.
        var updated = await context.Products
            .Where(product => product.Id == request.ProductId && product.StockQuantity > 0)
            .ExecuteUpdateAsync(set => set.SetProperty(
                product => product.StockQuantity, product => product.StockQuantity - 1));

        var product = await context.Products.FindAsync(request.ProductId);
        if (product is null)
        {
            return Problem($"Product {request.ProductId} not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (updated == 0)
        {
            return Problem($"Product '{product.Name}' is out of stock.", statusCode: StatusCodes.Status409Conflict);
        }

        var order = new Order
        {
            CustomerName = request.CustomerName,
            ProductId = product.Id,
            OrderDate = DateTime.UtcNow
        };

        context.Orders.Add(order);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        logger.LogInformation("Simulated e-mail to {Customer}: order {OrderId} for {Product} is confirmed",
            order.CustomerName, order.Id, product.Name);

        return CreatedAtAction(nameof(GetOrder), new { id = order.Id }, order);
    }

    // GET: api/Order/5
    [HttpGet("{id}")]
    public async Task<ActionResult<Order>> GetOrder(int id)
    {
        var order = await context.Orders
            .Include(order => order.Product)
            .FirstOrDefaultAsync(order => order.Id == id);

        return order is null ? NotFound() : order;
    }

    // GET: api/Order
    [HttpGet]
    public async Task<ActionResult<IEnumerable<Order>>> GetOrders() =>
        await context.Orders.Include(order => order.Product).ToListAsync();
}

public class PlaceOrderRequest
{
    [Required, StringLength(200)]
    public string CustomerName { get; set; } = string.Empty;

    public int ProductId { get; set; }
}
