# Simple Monolith

[![CI](https://github.com/husseinbbassam/simple-monolith/actions/workflows/ci.yml/badge.svg)](https://github.com/husseinbbassam/simple-monolith/actions/workflows/ci.yml)

A small product and order API in one ASP.NET Core project, with Entity Framework Core and SQLite. It runs on .NET 10
and needs no other software.

It is a learning project. The interesting part is a common mistake: selling more than you have.

## The overselling problem

The first version read the stock, checked it, and saved the new number:

```csharp
if (product.StockQuantity < 1) return BadRequest("Out of stock");
product.StockQuantity -= 1;
await context.SaveChangesAsync();
```

Parallel orders read the same number before any of them saves. With 5 items in stock and 40 orders at the same time,
one run accepted 28 orders and still showed 4 items in stock.

Now the check and the change are one SQL statement, in the same transaction as the order:

```csharp
var updated = await context.Products
    .Where(product => product.Id == request.ProductId && product.StockQuantity > 0)
    .ExecuteUpdateAsync(set => set.SetProperty(
        product => product.StockQuantity, product => product.StockQuantity - 1));
```

If no row was changed, there was nothing left. The same 40 orders now give exactly 5 sales and 35 "out of stock" answers.
[A test](tests/ProductCatalogApi.Tests/ApiTests.cs) checks this.

Editing a product had a similar problem: a client that sent back an old stock number undid the orders in between.
So `PUT` no longer changes the stock, and there is a separate `restock` call that adds to it.

## Run it

You need the .NET 10 SDK.

```bash
dotnet run --project src
```

```bash
curl -X POST http://localhost:5108/api/Product \
  -H "Content-Type: application/json" \
  -d '{"name": "Laptop", "price": 1299.99, "stockQuantity": 10}'

curl -X POST http://localhost:5108/api/Order/PlaceOrder \
  -H "Content-Type: application/json" \
  -d '{"customerName": "Ada", "productId": 1}'
```

The database is the file `src/productcatalog.db`, created on the first start. Delete it to start again.

| Request | What it does |
|---|---|
| `GET /api/Product`, `GET /api/Product/{id}` | Read products |
| `POST /api/Product` | Create a product |
| `PUT /api/Product/{id}` | Change name and price |
| `POST /api/Product/{id}/restock` | Add to the stock |
| `DELETE /api/Product/{id}` | Delete a product, or 409 if it has orders |
| `POST /api/Order/PlaceOrder` | Order one item: 404 for an unknown product, 409 if it is out of stock |
| `GET /api/Order`, `GET /api/Order/{id}` | Read orders |

## Tests

```bash
dotnet test
```

The tests call the API over HTTP, each with its own SQLite file.

## Limits

- An order is always for one item of one product.
- The confirmation e-mail is only a log message.
- There is no login, and lists have no paging.
- The database is created without migrations, so a changed model needs a new database file.

## License

[MIT](LICENSE)
