using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using ProductCatalogApi.Models;

namespace ProductCatalogApi.Tests;

/// <summary>Calls the API over HTTP. Every test has its own SQLite file.</summary>
public sealed class ApiTests : IDisposable
{
    private readonly string _database = Path.Combine(Path.GetTempPath(), $"catalog-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<Product> _api;
    private readonly HttpClient _client;

    public ApiTests()
    {
        _api = new WebApplicationFactory<Product>().WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={_database}"));
        _client = _api.CreateClient();
    }

    public void Dispose()
    {
        _api.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_database);
    }

    [Fact]
    public async Task Parallel_orders_never_sell_more_than_the_stock()
    {
        var product = await CreateAsync(stock: 5);

        var responses = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => OrderAsync(product.Id))));

        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(35, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(0, await StockAsync(product.Id));
        Assert.Equal(5, (await _client.GetFromJsonAsync<List<Order>>("/api/Order"))!.Count);
    }

    [Fact]
    public async Task An_update_does_not_put_sold_items_back()
    {
        var product = await CreateAsync(stock: 5);
        await OrderAsync(product.Id);

        // The client still has the product as it was before the order
        product.Name = "New name";
        var response = await _client.PutAsJsonAsync($"/api/Product/{product.Id}", product);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(4, await StockAsync(product.Id));
    }

    [Fact]
    public async Task Restocking_adds_to_the_stock()
    {
        var product = await CreateAsync(stock: 1);

        await _client.PostAsJsonAsync($"/api/Product/{product.Id}/restock", new { quantity = 3 });

        Assert.Equal(4, await StockAsync(product.Id));
    }

    [Fact]
    public async Task A_product_with_orders_cannot_be_deleted()
    {
        var product = await CreateAsync(stock: 1);
        await OrderAsync(product.Id);
        var unused = await CreateAsync(stock: 1);

        Assert.Equal(HttpStatusCode.Conflict, (await _client.DeleteAsync($"/api/Product/{product.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/Product/{unused.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/Product/{unused.Id}")).StatusCode);
    }

    [Theory]
    [InlineData("", 10, 1)]
    [InlineData("Laptop", -1, 1)]
    [InlineData("Laptop", 10, -5)]
    public async Task An_invalid_product_is_rejected(string name, decimal price, int stockQuantity)
    {
        var response = await _client.PostAsJsonAsync("/api/Product", new { name, price, stockQuantity });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_invalid_order_is_rejected()
    {
        var product = await CreateAsync(stock: 1);

        Assert.Equal(HttpStatusCode.BadRequest, (await OrderAsync(product.Id, customer: "")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await OrderAsync(product.Id + 1)).StatusCode);
        Assert.Equal(1, await StockAsync(product.Id));
    }

    private async Task<Product> CreateAsync(int stock)
    {
        var response = await _client.PostAsJsonAsync("/api/Product", new { name = "Laptop", price = 10, stockQuantity = stock });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Product>())!;
    }

    private Task<HttpResponseMessage> OrderAsync(int productId, string customer = "Ada") =>
        _client.PostAsJsonAsync("/api/Order/PlaceOrder", new { customerName = customer, productId });

    private async Task<int> StockAsync(int productId) =>
        (await _client.GetFromJsonAsync<Product>($"/api/Product/{productId}"))!.StockQuantity;
}
