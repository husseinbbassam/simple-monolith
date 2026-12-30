using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductCatalogApi.Data;
using ProductCatalogApi.Models;

namespace ProductCatalogApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ProductController(ApplicationDbContext context) : ControllerBase
{
    // GET: api/Product
    [HttpGet]
    public async Task<ActionResult<IEnumerable<Product>>> GetProducts() => await context.Products.ToListAsync();

    // GET: api/Product/5
    [HttpGet("{id}")]
    public async Task<ActionResult<Product>> GetProduct(int id)
    {
        var product = await context.Products.FindAsync(id);
        return product is null ? NotFound() : product;
    }

    // POST: api/Product
    [HttpPost]
    public async Task<ActionResult<Product>> PostProduct(CreateProductRequest request)
    {
        var product = new Product
        {
            Name = request.Name,
            Price = request.Price,
            StockQuantity = request.StockQuantity
        };
        context.Products.Add(product);
        await context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, product);
    }

    // PUT: api/Product/5
    // Does not change the stock: a client that sends an old number would put sold items back
    [HttpPut("{id}")]
    public async Task<IActionResult> PutProduct(int id, UpdateProductRequest request)
    {
        var updated = await context.Products
            .Where(product => product.Id == id)
            .ExecuteUpdateAsync(set => set
                .SetProperty(product => product.Name, request.Name)
                .SetProperty(product => product.Price, request.Price));

        return updated == 0 ? NotFound() : NoContent();
    }

    // POST: api/Product/5/restock
    [HttpPost("{id}/restock")]
    public async Task<IActionResult> Restock(int id, RestockRequest request)
    {
        var updated = await context.Products
            .Where(product => product.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(
                product => product.StockQuantity, product => product.StockQuantity + request.Quantity));

        return updated == 0 ? NotFound() : NoContent();
    }

    // DELETE: api/Product/5
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        // One statement again, so that an order placed in between cannot lose its product
        var deleted = await context.Products
            .Where(product => product.Id == id && !context.Orders.Any(order => order.ProductId == id))
            .ExecuteDeleteAsync();
        if (deleted == 1)
        {
            return NoContent();
        }

        return await context.Products.AnyAsync(product => product.Id == id)
            ? Problem("The product has orders and cannot be deleted.", statusCode: StatusCodes.Status409Conflict)
            : NotFound();
    }
}

public class UpdateProductRequest
{
    [Required, StringLength(200)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 1_000_000)]
    public decimal Price { get; set; }
}

public class CreateProductRequest : UpdateProductRequest
{
    [Range(0, 1_000_000)]
    public int StockQuantity { get; set; }
}

public class RestockRequest
{
    [Range(1, 1_000_000)]
    public int Quantity { get; set; }
}
