namespace ElasticSpike;

public sealed record SeedData(List<Product> Products, List<Order> Orders, List<Customer> Customers, List<Employee> Employees);

/// <summary>Deterministic rows: a fixed seed, the same rows on every run and in both stores.</summary>
public static class Seeder
{
    public const int RowsPerType = 500;

    private static readonly string[] Adjectives = ["Smart", "Classic", "Ultra", "Eco", "Pro", "Mini", "Super", "Vintage"];
    private static readonly string[] Nouns = ["Lamp", "Chair", "Phone", "Watch", "Kettle", "Desk", "Camera", "Speaker"];
    private static readonly string[] Categories = ["Electronics", "Home", "Office", "Outdoor", "Toys"];
    private static readonly string[] Words = ["durable", "wireless", "compact", "premium", "budget", "steel", "wooden", "portable"];
    private static readonly string[] FirstNames = ["Ali", "Sara", "Omar", "Noor", "Zaid", "Huda", "Karim", "Layla", "Yusuf", "Mariam"];
    private static readonly string[] LastNames = ["Hassan", "Kareem", "Saleh", "Jaber", "Nouri", "Haddad", "Mansour", "Aziz"];
    private static readonly string[] Cities = ["Baghdad", "Basra", "Erbil", "Najaf", "Mosul", "Karbala"];
    private static readonly string[] Departments = ["Finance", "IT", "Sales", "HR", "Ops"];

    private static readonly DateTime Start = new(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static SeedData Build()
    {
        var r = new Random(20261221);

        // Whole seconds, UTC, with a time of day, so Date and DateTime comparisons differ.
        DateTime When() => Start.AddDays(r.Next(0, 1095)).AddSeconds(r.Next(0, 86400));

        string Cased(string s) => r.Next(0, 4) switch { 0 => s.ToUpperInvariant(), 1 => s.ToLowerInvariant(), _ => s };

        double Money(double min, double max) => Math.Round(min + r.NextDouble() * (max - min), 2);

        var products = new List<Product>();
        for (int i = 1; i <= RowsPerType; i++)
        {
            double price = Money(1, 1000);
            products.Add(new Product
            {
                Id = i,
                // Starts with an adjective and ends with a noun, in mixed case, so the case-insensitive
                // operators find rows the sensitive ones miss.
                Name = Cased($"{Adjectives[r.Next(Adjectives.Length)]} {i:D3} {Nouns[r.Next(Nouns.Length)]}"),
                Description = $"A {Words[r.Next(Words.Length)]} and {Words[r.Next(Words.Length)]} item number {i}",
                Category = Categories[r.Next(Categories.Length)],
                Price = price,
                Stock = r.Next(0, 200),
                IsActive = r.Next(0, 3) != 0,
                CreatedAt = When(),
                Status = (ProductStatus)r.Next(0, 3),
                DiscountPrice = r.Next(0, 3) == 0 ? Math.Round(price * 0.8, 2) : null,
            });
        }

        var customers = new List<Customer>();
        for (int i = 1; i <= RowsPerType; i++)
        {
            string first = FirstNames[r.Next(FirstNames.Length)];
            string last = LastNames[r.Next(LastNames.Length)];
            customers.Add(new Customer
            {
                Id = i,
                FirstName = first,
                LastName = last,
                Email = $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}{i}@example.com",
                City = Cities[r.Next(Cities.Length)],
                Age = r.Next(18, 80),
                IsActive = r.Next(0, 4) != 0,
                JoinedAt = When(),
                Tier = (CustomerTier)r.Next(0, 3),
                Phone = r.Next(0, 3) == 0 ? null : $"+9647{r.Next(10000000, 99999999)}",
            });
        }

        var orders = new List<Order>();
        for (int i = 1; i <= RowsPerType; i++)
        {
            DateTime ordered = When();
            var status = (OrderStatus)r.Next(0, 4);
            orders.Add(new Order
            {
                Id = i,
                OrderNumber = $"ORD-{i:D5}",
                CustomerId = r.Next(1, RowsPerType + 1),
                TotalAmount = Money(5, 5000),
                Quantity = r.Next(1, 20),
                IsPaid = r.Next(0, 2) == 0,
                OrderDate = ordered,
                Status = status,
                ShippedAt = status is OrderStatus.Shipped or OrderStatus.Delivered ? ordered.AddHours(r.Next(1, 240)) : null,
            });
        }

        var employees = new List<Employee>();
        for (int i = 1; i <= RowsPerType; i++)
        {
            employees.Add(new Employee
            {
                Id = i,
                FullName = $"{FirstNames[r.Next(FirstNames.Length)]} {LastNames[r.Next(LastNames.Length)]}",
                Department = Departments[r.Next(Departments.Length)],
                Salary = Money(500, 10000),
                Level = r.Next(1, 8),
                IsRemote = r.Next(0, 2) == 0,
                HiredAt = When(),
                Role = (EmployeeRole)r.Next(0, 4),
                ManagerId = i <= 10 ? null : r.Next(1, 11),
            });
        }

        return new SeedData(products, orders, customers, employees);
    }
}
