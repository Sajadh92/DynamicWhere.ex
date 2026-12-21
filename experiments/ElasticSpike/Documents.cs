using System.Text.Json.Serialization;

namespace ElasticSpike;

// Flat documents both stores can hold: scalars only, one nullable member each, enums as strings.
// The JSON names are the Elastic field names; EF Core reads the C# names.

[JsonConverter(typeof(JsonStringEnumConverter<ProductStatus>))]
public enum ProductStatus { Draft, Active, Discontinued }

[JsonConverter(typeof(JsonStringEnumConverter<OrderStatus>))]
public enum OrderStatus { Pending, Shipped, Delivered, Cancelled }

[JsonConverter(typeof(JsonStringEnumConverter<CustomerTier>))]
public enum CustomerTier { Bronze, Silver, Gold }

[JsonConverter(typeof(JsonStringEnumConverter<EmployeeRole>))]
public enum EmployeeRole { Engineer, Manager, Analyst, Support }

public class Product
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    // Mapped as text with a .keyword subfield.
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("price")] public double Price { get; set; }
    [JsonPropertyName("stock")] public int Stock { get; set; }
    [JsonPropertyName("isActive")] public bool IsActive { get; set; }
    [JsonPropertyName("createdAt")] public DateTime CreatedAt { get; set; }
    [JsonPropertyName("status")] public ProductStatus Status { get; set; }
    [JsonPropertyName("discountPrice")] public double? DiscountPrice { get; set; }
}

public class Order
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("orderNumber")] public string OrderNumber { get; set; } = "";
    [JsonPropertyName("customerId")] public int CustomerId { get; set; }
    [JsonPropertyName("totalAmount")] public double TotalAmount { get; set; }
    [JsonPropertyName("quantity")] public int Quantity { get; set; }
    [JsonPropertyName("isPaid")] public bool IsPaid { get; set; }
    [JsonPropertyName("orderDate")] public DateTime OrderDate { get; set; }
    [JsonPropertyName("status")] public OrderStatus Status { get; set; }
    [JsonPropertyName("shippedAt")] public DateTime? ShippedAt { get; set; }
}

public class Customer
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("firstName")] public string FirstName { get; set; } = "";
    [JsonPropertyName("lastName")] public string LastName { get; set; } = "";
    [JsonPropertyName("email")] public string Email { get; set; } = "";
    [JsonPropertyName("city")] public string City { get; set; } = "";
    [JsonPropertyName("age")] public int Age { get; set; }
    [JsonPropertyName("isActive")] public bool IsActive { get; set; }
    [JsonPropertyName("joinedAt")] public DateTime JoinedAt { get; set; }
    [JsonPropertyName("tier")] public CustomerTier Tier { get; set; }
    [JsonPropertyName("phone")] public string? Phone { get; set; }
}

public class Employee
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("fullName")] public string FullName { get; set; } = "";
    [JsonPropertyName("department")] public string Department { get; set; } = "";
    [JsonPropertyName("salary")] public double Salary { get; set; }
    [JsonPropertyName("level")] public int Level { get; set; }
    [JsonPropertyName("isRemote")] public bool IsRemote { get; set; }
    [JsonPropertyName("hiredAt")] public DateTime HiredAt { get; set; }
    [JsonPropertyName("role")] public EmployeeRole Role { get; set; }
    [JsonPropertyName("managerId")] public int? ManagerId { get; set; }
}
